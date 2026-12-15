/**
 * Central TanStack Query keys. Hooks build keys here only, so invalidation by prefix is predictable:
 * `queryKeys.films.all` invalidates every film query. Add a block per feature as it lands.
 */
/** Matches every cached query that isn't the session itself: what must be dropped or refetched when the principal changes. */
export const isNotSessionQuery = (query: { queryKey: readonly unknown[] }) => query.queryKey[0] !== 'auth'

export const queryKeys = {
  health: ['health'] as const,
  auth: {
    all: ['auth'] as const,
    me: ['auth', 'me'] as const,
  },
  films: {
    all: ['films'] as const,
    detail: (tmdbId: number) => ['films', 'detail', tmdbId] as const,
    genres: ['films', 'genres'] as const,
    trailer: (tmdbId: number) => ['films', 'trailer', tmdbId] as const,
    // The film picker's list (ADR-0029): popular films, or the title search.
    picker: (search: string) => ['films', 'picker', search] as const,
  },
  moods: {
    all: ['moods'] as const,
    detail: (moodId: string) => ['moods', 'detail', moodId] as const,
  },
  decks: {
    all: ['decks'] as const,
    detail: (deckId: string) => ['decks', 'detail', deckId] as const,
    top: (deckId: string) => ['decks', 'top', deckId] as const,
  },
  browse: {
    all: ['browse'] as const,
    list: (query: object) => ['browse', 'list', query] as const,
  },
  imports: {
    all: ['imports'] as const,
    latest: ['imports', 'latest'] as const,
    detail: (importId: string) => ['imports', 'detail', importId] as const,
    notFound: (importId: string) => ['imports', 'notFound', importId] as const,
  },
  profile: {
    all: ['profile'] as const,
    me: ['profile', 'me'] as const,
  },
  taste: {
    all: ['taste'] as const,
    me: ['taste', 'me'] as const,
    // Under `taste.all`: a like or rating (useUpdateUserFilm) changes the profile, so the list refetches with it.
    recommendationsAll: ['taste', 'recommendations'] as const,
    // `exclude` ("Show me others", ADR-0036): the films already shown this visit, so each page is its own entry.
    recommendations: (limit: number, exclude: readonly number[] = []) =>
      ['taste', 'recommendations', limit, exclude.join(',')] as const,
  },
  owner: {
    all: ['owner'] as const,
    // ADR-0046: the key isn't part of the key; "Forget key" removes the whole block.
    metrics: (days: number) => ['owner', 'metrics', days] as const,
  },
  rooms: {
    all: ['rooms'] as const,
    // deck / progress / result sit under `detail`, so invalidating `detail(code)` (no `exact`) refetches the whole room.
    detail: (code: string) => ['rooms', 'detail', code] as const,
    deck: (code: string) => ['rooms', 'detail', code, 'deck'] as const,
    progress: (code: string) => ['rooms', 'detail', code, 'progress'] as const,
    result: (code: string) => ['rooms', 'detail', code, 'result'] as const,
    preview: (code: string) => ['rooms', 'preview', code] as const,
  },
  library: {
    all: ['library'] as const,
    detail: (tmdbId: number) => ['library', 'detail', tmdbId] as const,
    list: (filters: { shelf: string; sort: string; genre: string | null }) => ['library', 'list', filters] as const,
    summary: ['library', 'summary'] as const,
  },
} as const
