import type { components } from '@/shared/api'
import { mockFilms } from './fixtures'
import { getMockUserFilm, isOnMockWatchlist, listMockUserFilms } from './libraryStore'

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
 * the last two fixtures, which are then never recommended.
 */
export function getMockRecommendations(limit: number): TasteRecommendationsDto {
  const touched = new Map(listMockUserFilms().map((i) => [i.film.tmdbId, i]))
  const loved = [...touched.values()].filter((i) => i.liked || (i.rating ?? 0) >= 3.5).map((i) => i.film)
  const because = loved.length > 0 ? loved.slice(0, 2) : mockFilms.slice(-2).flatMap((f) => getMockUserFilm(f.tmdbId)?.film ?? [])
  const becauseIds = new Set(because.map((f) => f.tmdbId))
  const items = mockFilms
    .filter((f) => !dismissed.has(f.tmdbId) && !becauseIds.has(f.tmdbId))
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

/** "Not for me" (idempotent). */
export function dismissMockRecommendation(tmdbId: number) {
  dismissed.add(tmdbId)
}

export function resetMockTaste() {
  override = null
  dismissed.clear()
}
