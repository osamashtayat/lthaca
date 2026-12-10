// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { getMockSession, MOCK_GUEST, setMockSession } from '@/mocks/authStore'
import { getMockUserFilm } from '@/mocks/libraryStore'
import { failLibraryUpdate } from '@/mocks/overrides'
import { server } from '@/mocks/server'
import { FilmPage } from './pages/FilmPage'

const notifyError = vi.hoisted(() => vi.fn<(message?: unknown) => void>())
vi.mock('@/shared/notify', () => ({
  notify: { apiError: notifyError, error: notifyError, success: vi.fn<(message: string) => void>(), info: vi.fn<(message: string) => void>() },
}))

afterEach(() => {
  cleanup()
  notifyError.mockClear()
})

function Where() {
  const l = useLocation()
  return <p data-testid="where">{`${l.pathname}${l.search}`}</p>
}

function renderFilm(path = '/films/550', client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })) {
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/films/:tmdbId" element={<FilmPage />} />
          <Route path="/sign-in" element={<p>sign in</p>} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const chip = (name: string) => screen.findByRole('button', { name: new RegExp(name) })

describe('FilmPage', () => {
  it('shows the film facts', async () => {
    renderFilm()
    expect(await screen.findByRole('heading', { name: 'Fight Club' })).toBeTruthy()
    expect(screen.getByText('1999 · 139 min')).toBeTruthy()
    expect(screen.getByText('8.4')).toBeTruthy()
    expect(screen.getByText('Drama')).toBeTruthy()
  })

  it('toggles Like and keeps it across a reload', async () => {
    const user = userEvent.setup()
    renderFilm()
    const like = await chip('Like')
    await waitFor(() => expect((like as HTMLButtonElement).disabled).toBe(false))
    await user.click(like)
    await waitFor(() => expect(like.getAttribute('aria-pressed')).toBe('true'))

    cleanup() // a "reload": new QueryClient, same mock server state
    renderFilm()
    const again = await chip('Like')
    await waitFor(() => expect(again.getAttribute('aria-pressed')).toBe('true'))
  })

  it('rolls back and toasts when the PUT fails', async () => {
    server.use(failLibraryUpdate())
    const user = userEvent.setup()
    renderFilm()
    const saved = await chip('Saved')
    await waitFor(() => expect((saved as HTMLButtonElement).disabled).toBe(false))
    await user.click(saved)
    await waitFor(() => expect(notifyError).toHaveBeenCalledTimes(1))
    expect(saved.getAttribute('aria-pressed')).toBe('false')
  })

  it('rates with the keyboard, which also marks the film seen', async () => {
    const user = userEvent.setup()
    renderFilm()
    const group = await screen.findByRole('radiogroup', { name: 'Your rating' })
    await waitFor(() => expect((screen.getByRole('radio', { name: '1 of 5 stubs' }) as HTMLInputElement).disabled).toBe(false))
    await user.tab() // walk to the rating group's single tab stop
    while (!group.contains(document.activeElement)) await user.tab()
    // One half step at a time, each saved before the next (the rating is a PUT with optimistic update and refetch).
    for (const value of ['1', '1.5']) {
      await user.keyboard('{ArrowRight}')
      await waitFor(() => expect((screen.getByRole('radio', { name: `${value} of 5 stubs` }) as HTMLInputElement).checked).toBe(true), { timeout: 3000 })
    }
    await waitFor(async () => expect((await chip('Seen it')).getAttribute('aria-pressed')).toBe('true'))
  })

  it('lets a visitor like a film: an anonymous session first, then the like (ADR-0039)', async () => {
    setMockSession(null)
    const user = userEvent.setup()
    renderFilm()
    await user.click(await chip('Like'))
    await waitFor(async () => expect((await chip('Like')).getAttribute('aria-pressed')).toBe('true'))
    expect(screen.getByTestId('where').textContent).toBe('/films/550')
    expect(getMockSession()?.kind).toBe('anonymous')
    expect(getMockUserFilm(550)?.liked).toBe(true)
  })

  it("tells a room guest the server's reason instead of liking", async () => {
    setMockSession(MOCK_GUEST)
    const user = userEvent.setup()
    renderFilm()
    await user.click(await chip('Like'))
    await waitFor(() => expect(notifyError).toHaveBeenCalledWith(expect.objectContaining({ code: 'auth.guest_session' })))
    expect(getMockUserFilm(550)?.liked).toBe(false)
  })

  it('opens the trailer in a privacy-enhanced embed, or says there is none', async () => {
    const user = userEvent.setup()
    renderFilm()
    await user.click(await chip('Trailer'))
    const frame = await screen.findByTitle('Fight Club — Trailer')
    expect(frame.getAttribute('src')).toContain('youtube-nocookie.com/embed/')

    cleanup()
    renderFilm('/films/496243')
    await user.click(await chip('Trailer'))
    expect(await screen.findByText('No trailer for this film yet.')).toBeTruthy()
  })

  it('shows the not-found message for an unknown film', async () => {
    renderFilm('/films/1')
    expect(await screen.findByRole('alert')).toBeTruthy()
  })
})
