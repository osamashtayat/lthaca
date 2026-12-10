// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { getMockUserFilm } from '@/mocks/libraryStore'
import { getMockMoodPicks } from '@/mocks/moodStore'
import { rateLimitedMoodRefine, slowUnclearMoodCreate } from '@/mocks/overrides'
import { server } from '@/mocks/server'
import { MoodPage } from './pages/MoodPage'
import { MoodPicksPage } from './pages/MoodPicksPage'

vi.mock('@/shared/notify', () => ({
  notify: { apiError: vi.fn<(e?: unknown) => void>(), error: vi.fn<(m: string) => void>(), success: vi.fn<(m: string) => void>(), info: vi.fn<(m: string) => void>() },
}))

afterEach(cleanup)

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>
}

function renderMood(at = '/mood') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[at]}>
        <Routes>
          <Route path="/mood" element={<MoodPage />} />
          <Route path="/mood/:moodId" element={<MoodPicksPage />} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const chip = (name: string) => screen.getByRole('button', { name })
const textbox = () => screen.getByRole('textbox', { name: 'Describe it your way' }) as HTMLTextAreaElement
const find = () => screen.getByRole('button', { name: 'Find my film' })
const pickTitles = () => within(screen.getByRole('list', { name: 'Picks' })).getAllByRole('heading').map((h) => h.textContent)
const where = () => screen.getByTestId('where').textContent ?? ''

async function findPicks(text = '', moods = ['Cozy']) {
  const user = userEvent.setup()
  renderMood()
  for (const m of moods) await user.click(chip(m))
  if (text) await user.type(textbox(), text)
  await user.click(find())
  await screen.findByRole('heading', { name: /Your picks/ })
  return user
}

async function refine(user: ReturnType<typeof userEvent.setup>, nudge?: string, words?: string) {
  if (nudge) await user.click(chip(nudge))
  if (words) await user.type(screen.getByRole('textbox', { name: 'Or tell us more' }), words)
  await user.click(screen.getByRole('button', { name: 'Show me others' }))
}

describe('By mood', () => {
  it('lets you pick at most two moods', async () => {
    const user = userEvent.setup()
    renderMood()
    await user.click(chip('Cozy'))
    await user.click(chip('Make me laugh'))
    await user.click(chip('Surprise me'))
    expect(chip('Cozy').getAttribute('aria-pressed')).toBe('true')
    expect(chip('Make me laugh').getAttribute('aria-pressed')).toBe('true')
    expect(chip('Surprise me').getAttribute('aria-pressed')).toBe('false')
  })

  it('caps the text at 280 characters and counts them', async () => {
    const user = userEvent.setup()
    renderMood()
    expect(textbox().maxLength).toBe(280)
    await user.type(textbox(), 'abc')
    expect(screen.getByText('3 / 280')).toBeTruthy()
  })

  it('finds three picks with reasons and opens them', async () => {
    const user = userEvent.setup()
    renderMood()
    await user.click(chip('Cozy'))
    await user.click(screen.getByLabelText('Up to 2h'))
    await user.click(find())
    await waitFor(() => expect(where()).toMatch(/^\/mood\/.+/))
    const id = where().split('/').pop() ?? ''
    expect(getMockMoodPicks(id)?.mood).toMatchObject({ moods: ['cozy'], maxRuntime: 'upTo2h' })
    expect(await screen.findByRole('heading', { name: 'Your picks' })).toBeTruthy()
    expect(pickTitles()).toHaveLength(3)
    expect(screen.getAllByText(/slow night in|change of pace|matches the mood you asked for/)).toHaveLength(3)
    expect(screen.getByText('round 1 of 4')).toBeTruthy()
  })

  it('shows a loading state while it picks', async () => {
    server.use(slowUnclearMoodCreate(100))
    const user = userEvent.setup()
    renderMood()
    await user.click(find())
    expect(await screen.findByText('Thinking about your night…')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Picking…' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('mood.text_unavailable shows one message, without repeating the text', async () => {
    const user = userEvent.setup()
    renderMood()
    await user.type(textbox(), 'offline please')
    await user.click(find())
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toContain("Mood text isn't available right now")
    expect(alert.textContent).not.toContain('offline')
  })

  it('mood.unclear shows under the text field, keeps the text and focuses it', async () => {
    const user = userEvent.setup()
    renderMood()
    await user.type(textbox(), 'asdf asdf')
    await user.click(find())
    const message = await screen.findByText(/We couldn't find a mood in that/)
    expect(textbox().getAttribute('aria-describedby')).toBe(message.id)
    expect(message.textContent).not.toContain('asdf')
    expect(textbox().value).toBe('asdf asdf')
    await waitFor(() => expect(document.activeElement).toBe(textbox()))
  })

  it.each([
    ['asdf', "We went with your moods: we couldn't find a mood in the words."],
    ['offline', "We couldn't read your words just now, so we went with your moods."],
    ['noreasons', "Here are our best matches. We couldn't add the why this time."],
  ])('"%s" shows its note on the picks, never the words', async (text, note) => {
    await findPicks(text)
    expect(screen.getByText(note)).toBeTruthy()
    expect(document.body.textContent).not.toContain(text)
  })

  it('no note when the words were understood', async () => {
    await findPicks('funny')
    expect(screen.queryByText(/We went with your moods/)).toBeNull()
  })
})

describe('Mood picks: refine', () => {
  it('needs a nudge or words before asking for others', async () => {
    const user = await findPicks()
    const others = screen.getByRole('button', { name: 'Show me others' }) as HTMLButtonElement
    expect(others.disabled).toBe(true)
    await user.click(chip('Lighter'))
    expect(others.disabled).toBe(false)
  })

  it('a nudge brings three new films and folds the earlier ones', async () => {
    const user = await findPicks()
    const first = pickTitles()
    await refine(user, 'Lighter')
    expect(await screen.findByText('round 2 of 4')).toBeTruthy()
    expect(screen.getByRole('heading', { name: 'How about these?' })).toBeTruthy()
    expect(pickTitles().some((t) => first.includes(t))).toBe(false)
    expect(screen.getByText('Earlier picks (3)')).toBeTruthy()
  })

  it('words that are not a mood are ignored with a note and never shown back', async () => {
    const user = await findPicks()
    await refine(user, undefined, 'asdf qwerty')
    expect(await screen.findByText("We couldn't use those words, so here's something different.")).toBeTruthy()
    expect(document.body.textContent).not.toContain('qwerty')
  })

  it('"Seen these" marks the shown films seen', async () => {
    const user = await findPicks()
    const id = where().split('/').pop() ?? ''
    const shown = getMockMoodPicks(id)?.turns[0]?.picks.map((p) => p.film.tmdbId) ?? []
    await refine(user, 'Seen these')
    await screen.findByText('round 2 of 4')
    shown.forEach((tmdbId) => expect(getMockUserFilm(tmdbId)?.seen).toBe(true))
  })

  it('after the last round it offers a new mood instead of the refine bar', async () => {
    const user = await findPicks()
    for (const round of [2, 3, 4]) {
      await refine(user, 'Something different')
      await screen.findByText(`round ${round} of 4`)
    }
    expect(screen.getByText("That's every round for this mood.")).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Show me others' })).toBeNull()
    expect(screen.getByRole('link', { name: 'Start a new mood' }).getAttribute('href')).toBe('/mood')
  })

  it('a failed refine says why above the button and keeps the nudge and words', async () => {
    const user = await findPicks()
    server.use(rateLimitedMoodRefine())
    await refine(user, 'Darker', 'more rain')
    expect(await screen.findByRole('alert')).toBeTruthy()
    expect((screen.getByRole('textbox', { name: 'Or tell us more' }) as HTMLTextAreaElement).value).toBe('more rain')
    expect(chip('Darker').getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByText('round 1 of 4')).toBeTruthy()
  })

  it('an unknown session says so and offers a new mood', async () => {
    renderMood('/mood/00000000-0000-0000-0000-000000000000')
    expect(await screen.findByText("We couldn't find those picks. Start a new mood.")).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Start a new mood' })).toBeTruthy()
  })
})
