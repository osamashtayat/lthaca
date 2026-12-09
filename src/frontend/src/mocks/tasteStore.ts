import type { components } from '@/shared/api'
import { findMockFilm, mockFilms } from './fixtures'
import { getMockUserFilm, isOnMockWatchlist, listMockUserFilms, putMockUserFilm } from './libraryStore'

type TasteDto = components['schemas']['TasteDto']
type TasteRecommendationsDto = components['schemas']['TasteRecommendationsDto']

/** A positive signal is a liked film, a rating of 3.5 or more, or a seen film (A16). The server's number is `signalsNeeded`. */
export const MOCK_SIGNALS_NEEDED = 10

let override: TasteDto | null = null
const dismissed = new Set<number>()

/** Scripts the answer for a test; reset after every test. Without it the mock derives it from the mock library. */
export function setMockTaste(taste: TasteDto | null) {
  override = taste
}

/** Mocks stay dumb (docs/frontend-conventions.md): counts only, no real ranking. */
export function getMockTaste(): TasteDto {
  if (override) return override
  const items = listMockUserFilms()
  const positive = items.filter((i) => i.liked || (i.rating ?? 0) >= 3.5)
  const shares = new Map<string, number>()
  for (const i of positive) for (const g of i.film.genres) shares.set(g, (shares.get(g) ?? 0) + 1)
  const total = [...shares.values()].reduce((a, b) => a + b, 0)
  const ready = positive.length >= MOCK_SIGNALS_NEEDED
  return {
    ready,
    signalCount: positive.length,
    signalsNeeded: MOCK_SIGNALS_NEEDED,
    loggedCount: items.filter((i) => i.seen || i.rating !== null).length,
    topGenres: ready
      ? [...shares]
          .sort((a, b) => b[1] - a[1])
          .slice(0, 3)
          .map(([genre, n]) => ({ genre, percent: Math.max(1, Math.round((n / total) * 100)) }))
      : [],
    notForYou: [],
  }
}

/**
 * ADR-0033 recommendations, kept dumb: the catalog in fixture order minus films the user has seen, liked, rated or
 * dismissed, with a falling `match`. `because` is the user's latest loved films; a scripted taste (no library) borrows
 * the last two fixtures, which are then never recommended. `exclude` ("Show me others", ADR-0036) skips films for this
 * request only; nothing is stored.
 */
export function getMockRecommendations(limit: number, exclude: ReadonlySet<number> = new Set()): TasteRecommendationsDto {
  const touched = new Map(listMockUserFilms().map((i) => [i.film.tmdbId, i]))
  const loved = [...touched.values()].filter((i) => i.liked || (i.rating ?? 0) >= 3.5).map((i) => i.film)
  const because = loved.length > 0 ? loved.slice(0, 2) : mockFilms.slice(-2).flatMap((f) => getMockUserFilm(f.tmdbId)?.film ?? [])
  const becauseIds = new Set(because.map((f) => f.tmdbId))
  const items = mockFilms
    .filter((f) => !dismissed.has(f.tmdbId) && !becauseIds.has(f.tmdbId) && !exclude.has(f.tmdbId))
    .filter((f) => {
      const state = touched.get(f.tmdbId)
      return !state || !(state.liked || state.seen || state.rating !== null)
    })
    .slice(0, limit)
    .flatMap((f, index) => {
      const film = getMockUserFilm(f.tmdbId)?.film
      if (!film) return []
      return [{ film, match: Math.max(1, 97 - index * 4), because: because.slice(0, 1 + (index % 2)), onWatchlist: isOnMockWatchlist(f.tmdbId) }]
    })
  return { items }
}

/** The contract's cap on distinct `exclude` ids (api-contract §12). */
export const MOCK_MAX_EXCLUDED = 200

/** Parses `exclude` like the server: positive whole numbers, comma-separated; `null` when malformed. Repeats count once. */
export function parseMockExclude(raw: string | null): Set<number> | null {
  if (raw === null || raw.trim() === '') return new Set()
  const ids = raw.split(',').map((part) => part.trim())
  if (ids.some((id) => !/^\d+$/.test(id) || Number(id) < 1)) return null
  return new Set(ids.map(Number))
}

/** The picker's limits (api-contract §12, ADR-0029); keep in step with `features/taste/pickLimits.ts` and the server. */
export const MOCK_PICKS_MIN = 10
export const MOCK_PICKS_MAX = 20
export const MOCK_PICKS_INVALID = { tmdbIds: ['Pick 10 to 20 different films.'] }

/** Checks a `TastePicksRequest` like the server: 10–20 distinct ids (else `invalid`), every one in the catalog. */
export function checkMockPicks(tmdbIds: unknown): 'ok' | 'invalid' | 'not_found' {
  if (!Array.isArray(tmdbIds) || tmdbIds.length < MOCK_PICKS_MIN || tmdbIds.length > MOCK_PICKS_MAX) return 'invalid'
  if (new Set(tmdbIds).size !== tmdbIds.length || tmdbIds.some((id) => !Number.isInteger(id))) return 'invalid'
  return tmdbIds.every((id: number) => findMockFilm(id)) ? 'ok' : 'not_found'
}

/** A user's picks become likes in the mock library; it only adds (other flags and the rating stay). */
export function likeMockPicks(tmdbIds: readonly number[]) {
  for (const tmdbId of tmdbIds) {
    const current = getMockUserFilm(tmdbId)
    if (current && !current.liked) {
      putMockUserFilm(tmdbId, { liked: true, onWatchlist: current.onWatchlist, seen: current.seen, rating: current.rating })
    }
  }
}

/** "Not for me" (idempotent). */
export function dismissMockRecommendation(tmdbId: number) {
  dismissed.add(tmdbId)
}

export function resetMockTaste() {
  override = null
  dismissed.clear()
}
