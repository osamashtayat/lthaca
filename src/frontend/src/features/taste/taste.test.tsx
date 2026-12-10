// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { MOCK_SIGNALS_NEEDED, setMockTaste } from '@/mocks/tasteStore'
import { getMockUserFilm, isOnMockWatchlist, putMockUserFilm } from '@/mocks/libraryStore'
import { mockFilms } from '@/mocks/fixtures'
import { server } from '@/mocks/server'
import { noTasteRecommendations, notReadyTasteRecommendations, tooManyExcludedTasteRecommendations } from '@/mocks/overrides'
import { TastePage } from './pages/TastePage'

afterEach(cleanup)

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>
}

function FilmStub() {
  const navigate = useNavigate()
  return (
    <div>
      <p>film page</p>
      <button type="button" onClick={() => void navigate(-1)}>
        Back
      </button>
    </div>
  )
}

function renderTaste() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/taste']}>
        <Routes>
          <Route path="/taste" element={<TastePage />} />
          <Route path="/import" element={<p>import screen</p>} />
          <Route path="/deck" element={<p>just swipe</p>} />
          <Route path="/deck/:deckId" element={<p>the deck</p>} />
          <Route path="/browse" element={<p>browse</p>} />
          <Route path="/films/:tmdbId" element={<FilmStub />} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const READY = {
  ready: true,
  signalCount: 14,
  signalsNeeded: 10,
  loggedCount: 214,
  topGenres: [
    { genre: 'Drama', percent: 41 },
    { genre: 'Thriller', percent: 22 },
  ],
  notForYou: ['Horror', 'Heists'],
}

describe('By taste, not ready', () => {
  it('shows "Import your Letterboxd" instead of a deck, with where the user stands', async () => {
    renderTaste()
    expect(await screen.findByRole('heading', { name: 'Import your Letterboxd' })).toBeTruthy()
    expect(screen.getByText('We need a few films you love first.')).toBeTruthy()
    expect(screen.getByText('0/10')).toBeTruthy()
    expect(screen.queryByRole('list', { name: 'Recommended for you' })).toBeNull()
  })

  it('both buttons navigate: Import → /import, Just swipe instead → /deck', async () => {
    const user = userEvent.setup()
    renderTaste()
    await user.click(await screen.findByRole('link', { name: 'Import from Letterboxd' }))
    expect(screen.getByTestId('where').textContent).toBe('/import')
    cleanup()
    renderTaste()
    await user.click(await screen.findByRole('link', { name: 'Just swipe instead' }))
    expect(screen.getByTestId('where').textContent).toBe('/deck')
  })

  it('the "?" opens the export steps and closing it gives focus back to the button', async () => {
    const user = userEvent.setup()
    renderTaste()
    const help = await screen.findByRole('button', { name: 'How to get your Letterboxd file' })
    await user.click(help)
    expect(await screen.findByRole('heading', { name: 'Get your Letterboxd ZIP' })).toBeTruthy()
    expect(screen.getByText(/Settings → Data → Export your data/)).toBeTruthy()
    expect(screen.getByText(/The file isn't saved/)).toBeTruthy()
    await user.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(document.activeElement).toBe(help))
  })

  it('decides from the API alone: ten loved films in the mock library make it ready', async () => {
    for (const film of mockFilms.slice(0, MOCK_SIGNALS_NEEDED)) {
      putMockUserFilm(film.tmdbId, { liked: true, onWatchlist: false, seen: true, rating: null })
    }
    renderTaste()
    expect(await screen.findByRole('list', { name: 'Recommended for you' })).toBeTruthy()
  })
})

const card = async (title: string) => (await screen.findByRole('link', { name: new RegExp(title) })).closest('li') as HTMLElement

describe('By taste, ready', () => {
  it('shows the taste receipt and the server\'s recommendations, without a deck button', async () => {
    setMockTaste(READY)
    renderTaste()
    expect(await screen.findByText("From 214 films you've logged")).toBeTruthy()
    expect(screen.getByText('Drama')).toBeTruthy()
    expect(screen.getByText('41%')).toBeTruthy()
    expect(screen.getByText('Not for you: Horror, Heists')).toBeTruthy()
    const list = await screen.findByRole('list', { name: 'Recommended for you' })
    const [first] = within(list).getAllByRole('listitem') as [HTMLElement]
    expect(within(first).getByText('Fight Club')).toBeTruthy()
    expect(within(first).getByText('97% match')).toBeTruthy()
    expect(within(first).getByText('Because you loved The Godfather')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Deal my deck' })).toBeNull()
  })

  it('tapping a card opens the film page', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    await user.click(await screen.findByRole('link', { name: /Inception/ }))
    expect(screen.getByTestId('where').textContent).toBe('/films/27205')
  })

  it('Save puts the film on the watchlist and takes it off again', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    const save = within(await card('Fight Club')).getByRole('button', { name: 'Save' })
    await user.click(save)
    await waitFor(() => expect(isOnMockWatchlist(550)).toBe(true))
    expect(save.getAttribute('aria-pressed')).toBe('true')
    await user.click(within(await card('Fight Club')).getByRole('button', { name: 'Saved' }))
    await waitFor(() => expect(isOnMockWatchlist(550)).toBe(false))
  })

  it('Seen it marks the film seen, keeps the watchlist flag, and the card leaves the refetched list', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    const fightClub = await card('Fight Club')
    await user.click(within(fightClub).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(isOnMockWatchlist(550)).toBe(true))
    await user.click(within(fightClub).getByRole('button', { name: 'Seen it' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Fight Club/ })).toBeNull())
    expect(getMockUserFilm(550)).toMatchObject({ seen: true, onWatchlist: true, liked: false, rating: null })
  })

  it('Not for me dismisses the film and it never comes back', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    await user.click(within(await card('Inception')).getByRole('button', { name: 'Not for me' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Inception/ })).toBeNull())
    cleanup()
    renderTaste()
    expect(await card('Fight Club')).toBeTruthy()
    expect(screen.queryByRole('link', { name: /Inception/ })).toBeNull()
  })

  it('an empty list says it is still learning and links to the import', async () => {
    setMockTaste(READY)
    server.use(noTasteRecommendations())
    renderTaste()
    expect(await screen.findByRole('heading', { name: 'Still learning your taste' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Import from Letterboxd' }).getAttribute('href')).toBe('/import')
  })

  it('falls back to the import screen when the list answers taste.not_ready', async () => {
    setMockTaste(READY)
    // The server changed its mind meanwhile: the taste refetch then says not ready.
    server.use(notReadyTasteRecommendations(() => setMockTaste({ ...READY, ready: false, signalCount: 9, topGenres: [], notForYou: [] })))
    renderTaste()
    expect(await screen.findByRole('heading', { name: 'Import your Letterboxd' })).toBeTruthy()
  })
})

const shownHrefs = async () => {
  const list = await screen.findByRole('list', { name: 'Recommended for you' })
  return within(list)
    .getAllByRole('link')
    .map((link) => link.getAttribute('href'))
}

/** Pages through "Show me others" until nothing is left, however many films the mock catalog holds. */
async function showOthersUntilEverything(user: ReturnType<typeof userEvent.setup>) {
  for (let page = 0; page <= mockFilms.length; page++) {
    if (screen.queryByRole('heading', { name: "That's everything for now" })) return
    const before = await shownHrefs()
    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    // The next page (or the empty state) has replaced this one.
    await waitFor(() => expect(screen.queryByRole('link', { name: (_, el) => el.getAttribute('href') === before[0] })).toBeNull())
  }
  throw new Error('"Show me others" never ran out of films')
}

describe('By taste, "Show me others" (ADR-0036)', () => {
  it('shows films not shown before this visit, without dismissing the first ones', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    const first = await shownHrefs()
    expect(first.length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Fight Club/ })).toBeNull())
    const second = await shownHrefs()
    expect(second.length).toBeGreaterThan(0)
    expect(second.filter((href) => first.includes(href))).toEqual([])
    // Nothing was stored: a fresh visit gets the first list again.
    cleanup()
    renderTaste()
    expect(await shownHrefs()).toEqual(first)
  })

  it('says "That\'s everything for now" once every film was shown, and Start over brings the first list back', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    const first = await shownHrefs()
    await showOthersUntilEverything(user)
    expect(screen.queryByRole('heading', { name: 'Still learning your taste' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Start over' }))
    expect(await shownHrefs()).toEqual(first)
  })

  it('"Not for me" still dismisses for good while skipping', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    await card('Fight Club')
    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Fight Club/ })).toBeNull())
    const [href, ...others] = await shownHrefs()
    const isDismissed = (_: string, el: Element) => el.getAttribute('href') === href
    const dismissed = screen.getByRole('link', { name: isDismissed }).closest('li') as HTMLElement
    await user.click(within(dismissed).getByRole('button', { name: 'Not for me' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: isDismissed })).toBeNull())
    // Start over brings back what was skipped, but never what was dismissed.
    await showOthersUntilEverything(user)
    await user.click(screen.getByRole('button', { name: 'Start over' }))
    await card('Fight Club')
    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Fight Club/ })).toBeNull())
    expect(await shownHrefs()).toEqual(others)
  })

  it('shows each film overview above "Because you loved …" in the card', async () => {
    setMockTaste(READY)
    renderTaste()
    const fightClub = await card('Fight Club')
    const overview = mockFilms.find((f) => f.title === 'Fight Club')?.overview ?? ''
    expect(overview.length).toBeGreaterThan(0)
    const overviewEl = within(fightClub).getByText(overview)
    const becauseEl = within(fightClub).getByText(/Because you loved/)
    expect(overviewEl.compareDocumentPosition(becauseEl) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('pages back and forth between sets and restores the current page when coming back from a film', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    const first = await shownHrefs()

    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    await waitFor(() => expect(screen.queryByRole('link', { name: /Fight Club/ })).toBeNull())
    const second = await shownHrefs()
    expect(screen.getByText('Page 2 of 2')).toBeTruthy()

    // Open a film on page 2, then press Back: page 2 is restored instead of jumping back to page 1.
    const secondLinks = within(screen.getByRole('list', { name: 'Recommended for you' })).getAllByRole('link')
    await user.click(secondLinks[0] as HTMLElement)
    expect(await screen.findByText('film page')).toBeTruthy()
    await user.click(screen.getByRole('button', { name: 'Back' }))
    expect(await screen.findByText('Page 2 of 2')).toBeTruthy()
    expect(await shownHrefs()).toEqual(second)

    // Paging back and forth between page 1 and page 2.
    await user.click(screen.getByRole('button', { name: 'Previous' }))
    expect(await screen.findByText('Page 1 of 2')).toBeTruthy()
    expect(await shownHrefs()).toEqual(first)
    expect((screen.getByRole('button', { name: 'Previous' }) as HTMLButtonElement).disabled).toBe(true)

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Page 2 of 2')).toBeTruthy()
    expect(await shownHrefs()).toEqual(second)
  })

  it('over the server\'s limit it offers Start over with the server\'s message', async () => {
    setMockTaste(READY)
    const user = userEvent.setup()
    renderTaste()
    await card('Fight Club')
    server.use(tooManyExcludedTasteRecommendations())
    await user.click(screen.getByRole('button', { name: 'Show me others' }))
    expect(await screen.findByText("You've skipped a lot of films. Start over to see the list again.")).toBeTruthy()
    server.resetHandlers()
    await user.click(screen.getByRole('button', { name: 'Start over' }))
    expect(await card('Fight Club')).toBeTruthy()
  })
})
