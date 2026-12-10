// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { mockFilms } from '@/mocks/fixtures'
import { listMockUserFilms } from '@/mocks/libraryStore'
import { manyPickerFilms } from '@/mocks/overrides'
import { server } from '@/mocks/server'
import { PickFilmsPage, TastePage } from '@/features/taste'

afterEach(cleanup)

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>
}

function renderAt(path: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/taste" element={<TastePage />} />
          <Route path="/taste/pick" element={<PickFilmsPage />} />
          <Route path="/import" element={<p>import screen</p>} />
          <Route path="/deck" element={<p>just swipe</p>} />
          <Route path="/films/:tmdbId" element={<p>film page</p>} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const popular = () => screen.findByRole('list', { name: 'Popular films' })

async function pick(user: ReturnType<typeof userEvent.setup>, count: number) {
  for (let i = 0; i < count; i++) {
    const [first] = within(await popular()).getAllByRole('button', { pressed: false })
    if (!first) throw new Error('no film left to pick')
    await user.click(first)
  }
}

describe('The film picker', () => {
  it('the empty state offers the picker as a third way out', async () => {
    const user = userEvent.setup()
    renderAt('/taste')
    expect(await screen.findByRole('link', { name: 'Import from Letterboxd' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Just swipe instead' })).toBeTruthy()
    await user.click(screen.getByRole('link', { name: 'Pick films you love' }))
    expect(screen.getByTestId('where').textContent).toBe('/taste/pick')
    expect(await screen.findByRole('heading', { name: 'Pick films you love' })).toBeTruthy()
  })

  it('submits only at 10 films, counting "7 of 10" on the way, then opens By taste on the board', async () => {
    const user = userEvent.setup()
    renderAt('/taste/pick')
    const submit = await screen.findByRole('button', { name: 'Use these films' })
    await pick(user, 7)
    expect(screen.getByText('7 of 10')).toBeTruthy()
    expect((submit as HTMLButtonElement).disabled).toBe(true)
    await pick(user, 2)
    expect((submit as HTMLButtonElement).disabled).toBe(true)
    await pick(user, 1)
    expect(screen.getByText('10 of 20')).toBeTruthy()
    expect(within(screen.getByRole('list', { name: 'Your picks' })).getAllByRole('button')).toHaveLength(10)
    await user.click(submit)
    await waitFor(() => expect(screen.getByTestId('where').textContent).toBe('/taste'))
    expect(listMockUserFilms().filter((f) => f.liked)).toHaveLength(10) // the picks became likes
    expect(await screen.findByRole('list', { name: 'Recommended for you' })).toBeTruthy() // ready now
  })

  it('unpicks on a second tap', async () => {
    const user = userEvent.setup()
    renderAt('/taste/pick')
    await pick(user, 2)
    const picks = screen.getByRole('list', { name: 'Your picks' })
    const [firstPick] = within(picks).getAllByRole('button', { pressed: true })
    if (!firstPick) throw new Error('nothing picked')
    await user.click(firstPick)
    expect(screen.getByText('1 of 10')).toBeTruthy()
  })

  it('takes at most 20 films', async () => {
    server.use(manyPickerFilms(25))
    const user = userEvent.setup()
    renderAt('/taste/pick')
    await pick(user, 20)
    expect(screen.getByText('20 of 20')).toBeTruthy()
    const rest = within(await popular()).getAllByRole('button')
    expect(rest).toHaveLength(5)
    expect(rest.every((b) => (b as HTMLButtonElement).disabled)).toBe(true)
    expect((screen.getByRole('button', { name: 'Use these films' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('searches the catalog by title', async () => {
    const user = userEvent.setup()
    renderAt('/taste/pick')
    await popular()
    const target = mockFilms[3]
    if (!target) throw new Error('mock catalog too small')
    await user.type(screen.getByLabelText('Search films'), target.title)
    const matches = await screen.findByRole('list', { name: 'Matching films' })
    await waitFor(() => expect(within(matches).getAllByRole('button')[0]?.getAttribute('aria-label')).toContain(target.title))
  })
})
