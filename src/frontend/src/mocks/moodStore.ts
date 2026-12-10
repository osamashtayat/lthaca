import type { components } from '@/shared/api'
import { mockFilms } from './fixtures'
import { getMockUserFilm, putMockUserFilm } from './libraryStore'

type MoodInput = components['schemas']['MoodInput']
type MoodPicksDto = components['schemas']['MoodPicksDto']
type MoodTurnDto = components['schemas']['MoodTurnDto']
type MoodNudge = components['schemas']['MoodNudge']

// Limits mirror api-contract §15; mocks can't import them from the feature.
const MAX_TURNS = 4
const PICKS = 3
// Like the real picks (api-contract.md §15): short, never the title or the plot.
const REASONS = [
  'Warm and easy, a good fit for a slow night in.',
  'Something with more bite, if you want a change of pace.',
  'A crowd favourite that matches the mood you asked for.',
] as const
const RUNTIME_MINUTES = { under90: 89, upTo2h: 120, any: null } as const

const KEY = 'ithaca.mock.moods'

function load(): Map<string, MoodPicksDto> {
  try {
    const raw = globalThis.sessionStorage?.getItem(KEY)
    return new Map(raw ? (JSON.parse(raw) as [string, MoodPicksDto][]) : [])
  } catch {
    return new Map()
  }
}

function persist() {
  try {
    globalThis.sessionStorage?.setItem(KEY, JSON.stringify([...sessions]))
  } catch {
    // No storage: in-memory is enough.
  }
}

const sessions = load()

/** Called from src/test/setup.ts after every test. */
export function resetMockMoods() {
  sessions.clear()
  try {
    globalThis.sessionStorage?.removeItem(KEY)
  } catch {
    // ignore
  }
}

export type MockMoodPicksOutcome =
  | { kind: 'ok'; picks: MoodPicksDto }
  | { kind: 'error'; status: 400 | 404 | 409 | 422; code: 'validation' | 'mood.unclear' | 'mood.text_unavailable' | 'mood.not_found' | 'mood.refine_limit' }

const has = (text: string | null | undefined, word: string) => (text ?? '').toLowerCase().includes(word)

/** The next 3 mock films nobody has been shown in this session, in catalog order (12 films = exactly 4 turns). */
function nextTurn(shown: number[], index: number, nudge: MoodNudge | null, feedbackIgnored: boolean, noReasons: boolean): MoodTurnDto {
  const films = mockFilms.filter((f) => !shown.includes(f.tmdbId)).slice(0, PICKS)
  return {
    index,
    nudge,
    feedbackIgnored,
    reasonsUnavailable: noReasons,
    picks: films.map((film, index) => ({ film, reason: noReasons ? null : (REASONS[index % REASONS.length] ?? null) })),
  }
}

/**
 * Stands in for mood picks (ADR-0038) with scripted words, so every state of the screens can be reached by typing:
 * "asdf" → not a mood (422 mood.unclear without chips; with chips `textIgnored`), "offline" → the AI can't read it
 * (422 mood.text_unavailable without chips; with chips `textIgnored` + `textUnavailable`), "noreasons" → picks without
 * reasons. On refine, "asdf" or "offline" sets `feedbackIgnored`.
 */
export function createMockMoodPicks(input: MoodInput): MockMoodPicksOutcome {
  const text = input.text?.trim() ?? ''
  if (input.moods.length > 2 || text.length > 280) return { kind: 'error', status: 400, code: 'validation' }
  const unclear = has(text, 'asdf')
  const unavailable = has(text, 'offline')
  if (input.moods.length === 0 && unclear) return { kind: 'error', status: 422, code: 'mood.unclear' }
  if (input.moods.length === 0 && unavailable) return { kind: 'error', status: 422, code: 'mood.text_unavailable' }
  const id = crypto.randomUUID()
  const picks: MoodPicksDto = {
    id,
    mood: {
      id,
      ...input,
      text: text === '' ? null : text,
      filters: { includeGenres: [], excludeGenres: [], maxRuntimeMinutes: RUNTIME_MINUTES[input.maxRuntime], minReleaseYear: null, maxReleaseYear: null, keywords: [] },
      textIgnored: unclear || unavailable,
      textUnavailable: unavailable,
    },
    turns: [nextTurn([], 1, null, false, has(text, 'noreasons'))],
    maxTurns: MAX_TURNS,
    canRefine: true,
  }
  sessions.set(id, picks)
  persist()
  return { kind: 'ok', picks }
}

export function getMockMoodPicks(id: string): MoodPicksDto | undefined {
  return sessions.get(id)
}

export function refineMockMood(id: string, nudge: MoodNudge | null, text: string | null): MockMoodPicksOutcome {
  if (nudge === null && !text?.trim()) return { kind: 'error', status: 400, code: 'validation' }
  const session = sessions.get(id)
  if (!session) return { kind: 'error', status: 404, code: 'mood.not_found' }
  if (session.turns.length >= MAX_TURNS) return { kind: 'error', status: 409, code: 'mood.refine_limit' }
  const current = session.turns[session.turns.length - 1]
  if (nudge === 'seenThese') current?.picks.forEach(({ film }) => markSeen(film.tmdbId))
  const shown = session.turns.flatMap((t) => t.picks.map((p) => p.film.tmdbId))
  const ignored = has(text, 'asdf') || has(text, 'offline')
  const turns = [...session.turns, nextTurn(shown, session.turns.length + 1, nudge, ignored, has(text, 'noreasons'))]
  const updated: MoodPicksDto = { ...session, turns, canRefine: turns.length < MAX_TURNS }
  sessions.set(id, updated)
  persist()
  return { kind: 'ok', picks: updated }
}

/** "Seen these": the library effect of an "up" swipe without "loved" (api-contract §5, §15). */
function markSeen(tmdbId: number) {
  const prior = getMockUserFilm(tmdbId)
  putMockUserFilm(tmdbId, { liked: prior?.liked ?? false, onWatchlist: prior?.onWatchlist ?? false, seen: true, rating: prior?.rating ?? null })
}
