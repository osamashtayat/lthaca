// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { RequireSession, SignInPage } from '@/features/auth'
import { getMockSession, MOCK_ANONYMOUS, setMockSession } from '@/mocks/authStore'
import { mockFilms } from '@/mocks/fixtures'
import { putMockUserFilm } from '@/mocks/libraryStore'
import { CinemaPage } from './pages/CinemaPage'

afterEach(cleanup)

function Where() {
  const l = useLocation()
  return <p data-testid="where">{`${l.pathname}${l.search}`}</p>
}

function renderCinema(path = '/cinema') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route element={<RequireSession />}>
            <Route path="/cinema" element={<CinemaPage />} />
          </Route>
          <Route path="/sign-in" element={<SignInPage />} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const state = (patch: Partial<{ liked: boolean; onWatchlist: boolean; seen: boolean; rating: number | null }>) => ({
  liked: false, onWatchlist: false, seen: false, rating: null, ...patch,
})
const titles = () => within(screen.getByRole('list')).getAllByRole('link').map((a) => a.textContent ?? '')

describe('My Cinema', () => {
  it('shows the empty state on a fresh account', async () => {
    renderCinema()
    expect(await screen.findByText('Nothing on the reel yet')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Import from Letterboxd' }).getAttribute('href')).toBe('/import')
  })

  it('switches shelves and shows the counts', async () => {
    putMockUserFilm(550, state({ liked: true }))
    putMockUserFilm(27205, state({ onWatchlist: true }))
    putMockUserFilm(496243, state({ onWatchlist: true, seen: true }))
    const user = userEvent.setup()
    renderCinema()
    expect(await screen.findByText('Fight Club')).toBeTruthy()
    expect(screen.getByLabelText('Liked 1')).toBeTruthy()
    expect(screen.getByLabelText('Saved 2')).toBeTruthy()
    expect(screen.getByLabelText('Seen 1')).toBeTruthy()

    await user.click(screen.getByLabelText('Saved 2'))
    await waitFor(() => expect(titles().join()).toContain('Parasite'))
    expect(titles().join()).toContain('Inception')
    expect(titles().join()).not.toContain('Fight Club')

    await user.click(screen.getByLabelText('Seen 1'))
    await waitFor(() => expect(titles()).toHaveLength(1))
    expect(screen.getByTestId('where').textContent).toBe('/cinema?shelf=seen')
  })

  it('filters by genre and sorts', async () => {
    putMockUserFilm(550, state({ liked: true, rating: 2 }))
    putMockUserFilm(27205, state({ liked: true, rating: 5 }))
    putMockUserFilm(496243, state({ liked: true }))
    const user = userEvent.setup()
    renderCinema()
    await screen.findByText('Parasite')
    expect(titles()[0]).toContain('Parasite') // most recently added first

    await user.selectOptions(screen.getByLabelText('Sort'), 'rating')
    await waitFor(() => expect(titles()[0]).toContain('Inception'))
    await user.selectOptions(screen.getByLabelText('Sort'), 'title')
    await waitFor(() => expect(titles()[0]).toContain('Fight Club'))

    await screen.findByRole('option', { name: 'Science Fiction' })
    await user.selectOptions(screen.getByLabelText('Genre'), 'Science Fiction')
    await waitFor(() => expect(titles()).toHaveLength(1))
    expect(titles()[0]).toContain('Inception')
  })

  it('shows a half rating as "YOU · 3.5/5"', async () => {
    putMockUserFilm(550, state({ liked: true, rating: 3.5 }))
    renderCinema()
    expect(await screen.findByText('YOU · 3.5/5')).toBeTruthy()
  })

  it('pages with load more', async () => {
    for (const film of mockFilms) putMockUserFilm(film.tmdbId, state({ liked: true }))
    const user = userEvent.setup()
    renderCinema()
    await screen.findByRole('list')
    expect(titles()).toHaveLength(9)
    await user.click(screen.getByRole('button', { name: 'Load more' }))
    await waitFor(() => expect(titles()).toHaveLength(mockFilms.length))
    expect(screen.queryByRole('button', { name: 'Load more' })).toBeNull()
  })

  it('opens for a visitor with an anonymous session and the account nudge (ADR-0039)', async () => {
    setMockSession(null)
    renderCinema('/cinema?shelf=seen')
    expect(await screen.findByRole('heading', { name: 'My Cinema' })).toBeTruthy()
    expect(screen.getByText('Save your picks: create an account')).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/cinema?shelf=seen')
    expect(getMockSession()?.kind).toBe('anonymous')
  })

  it('shows no nudge to an account', async () => {
    renderCinema()
    await screen.findByRole('heading', { name: 'My Cinema' })
    expect(screen.queryByText('Save your picks: create an account')).toBeNull()
  })

  it('an anonymous user who registers comes back to My Cinema and the library is read again', async () => {
    setMockSession(MOCK_ANONYMOUS)
    const user = userEvent.setup()
    renderCinema('/cinema?shelf=liked')
    await screen.findByRole('heading', { name: 'My Cinema' })
    await user.click(screen.getByRole('link', { name: 'Create account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeTruthy()
    // The server moves the anonymous user's picks to the account on register; the client only reads again.
    const [film] = mockFilms
    if (!film) throw new Error('no film')
    putMockUserFilm(film.tmdbId, { liked: true, onWatchlist: false, seen: false, rating: null })
    await user.type(screen.getByLabelText('Email'), 'sam@example.com')
    await user.type(screen.getByLabelText('Name'), 'Sam')
    await user.type(screen.getByLabelText('Password'), 'Password1!')
    await user.type(screen.getByLabelText('Confirm password'), 'Password1!')
    await user.click(screen.getByRole('button', { name: 'Create account' }))
    expect(await screen.findByText(film.title)).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/cinema?shelf=liked')
    expect(screen.queryByText('Save your picks: create an account')).toBeNull()
    expect(getMockSession()?.kind).toBe('user')
  })
})
