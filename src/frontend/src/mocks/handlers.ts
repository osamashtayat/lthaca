import { http, HttpResponse } from 'msw'
import { addMockAccount, deleteMockAccount, findMockAccount, getMockSession, isMockEmailTaken, isMockUser, MOCK_ANONYMOUS, isMockPassword, MOCK_CREATED_AT, MOCK_RESET_TOKEN, MOCK_USER, MOCK_VERIFICATION_TOKEN, resetMockPassword, setMockDisplayName, setMockPassword, setMockSession, verifyMockEmail } from './authStore'
import { findMockFilm, mockFilms, mockTrailers } from './fixtures'
import { createMockDeck, mockDeckDto, parseMockMood, mockDeckTop, nextMockBatch, recordMockSwipe } from './deckStore'
import { createMockImport, hasActiveMockImport, listMockImports, mockImportOutcome, mockNotFound, readMockImport } from './importStore'
import { checkMockPicks, dismissMockRecommendation, getMockRecommendations, getMockTaste, likeMockPicks, MOCK_MAX_EXCLUDED, MOCK_PICKS_INVALID, parseMockExclude } from './tasteStore'
import { moveMockRoomMembers, blendMockRoom, castMockVote, extendMockRoom, finishMockRoom, mockRoomDeck, mockRoomProgress, mockRoomResult, setMockMemberReady, addMockRoomMember, createMockRoom, findMockRoom, mockRoomFor, removeMockRoomMember, returnMockMember, setMockRoomStatus, MOCK_MAX_MEMBERS } from './roomStore'
import { getMockUserFilm, listMockUserFilms, putMockUserFilm, setMockWatchlist } from './libraryStore'
import { createMockMoodPicks, getMockMoodPicks, refineMockMood } from './moodStore'
import { apiPath, problem, type RequestOf, type ResponseOf } from './http'

/**
 * Mock API (ADR-0020): one block per contract area, shared by the dev server (browser.ts) and Vitest (server.ts).
 * How to add one: docs/frontend-conventions.md → Mock API.
 */

const healthHandlers = [
  http.get(apiPath('/api/health'), () => HttpResponse.json<ResponseOf<'/api/health', 'get', 200>>({ status: 'ok' })),
]

const filmHandlers = [
  // Before `/api/films/{tmdbId}`, or "genres" would be taken for an id.
  http.get(apiPath('/api/films/genres'), () =>
    HttpResponse.json<ResponseOf<'/api/films/genres', 'get', 200>>([...new Set(mockFilms.flatMap((f) => f.genres))].sort()),
  ),
  http.get(apiPath('/api/films'), ({ request }) => {
    const q = new URL(request.url).searchParams
    const page = Number(q.get('page') ?? 1)
    const pageSize = Number(q.get('pageSize') ?? 20)
    const sort = q.get('sort') ?? 'popular'
    const search = q.get('search')?.toLowerCase() ?? ''
    if (page < 1 || pageSize < 1 || pageSize > 100 || search.length > 100 || !['popular', 'newest', 'rating'].includes(sort)) {
      return problem(400, 'validation', { query: ['Check search, sort, page and pageSize.'] })
    }
    const limit = { under90: 90, upTo2h: 120 }[q.get('maxRuntime') ?? ''] ?? Infinity
    const genre = q.get('genre')
    // Catalog order stands in for TMDB popularity. "Hide seen" needs a user, like the real API.
    const seen =
      q.get('hideSeen') === 'true' && getMockSession()
        ? new Set(listMockUserFilms().filter((i) => i.seen).map((i) => i.film.tmdbId))
        : new Set<number>()
    const matches = mockFilms.filter(
      (f) =>
        f.title.toLowerCase().includes(search) &&
        (!genre || f.genres.includes(genre)) &&
        (f.runtimeMinutes ?? 0) <= limit &&
        (f.voteAverage ?? 0) >= Number(q.get('minVoteAverage') ?? 0) &&
        !seen.has(f.tmdbId),
    )
    if (sort === 'newest') matches.sort((a, b) => (b.releaseYear ?? 0) - (a.releaseYear ?? 0))
    if (sort === 'rating') matches.sort((a, b) => (b.voteAverage ?? 0) - (a.voteAverage ?? 0))
    const items = matches
      .slice((page - 1) * pageSize, page * pageSize)
      .map(({ tmdbId, title, releaseYear, posterPath, runtimeMinutes, genres, voteAverage }) => ({
        tmdbId, title, releaseYear, posterPath, runtimeMinutes, genres, voteAverage,
      }))
    return HttpResponse.json<ResponseOf<'/api/films', 'get', 200>>({ items, page, pageSize, totalCount: matches.length })
  }),
  http.get(apiPath('/api/films/{tmdbId}'), ({ params }) => {
    const film = findMockFilm(Number(params.tmdbId))
    return film ? HttpResponse.json<ResponseOf<'/api/films/{tmdbId}', 'get', 200>>(film) : problem(404, 'film.not_found')
  }),
  http.get(apiPath('/api/films/{tmdbId}/trailer'), ({ params }) => {
    const tmdbId = Number(params.tmdbId)
    if (!findMockFilm(tmdbId)) return problem(404, 'film.not_found')
    return HttpResponse.json<ResponseOf<'/api/films/{tmdbId}/trailer', 'get', 200>>({ trailer: mockTrailers[tmdbId] ?? null })
  }),
]

type CurrentUser = ResponseOf<'/api/auth/me', 'get', 200>

/** The few rules the screens need to be exercised: field validation, one taken email, one wrong-password path. */
function passwordViolations(password: string): string[] {
  const errors: string[] = []
  if (password.length < 8 || password.length > 128) errors.push('Use 8 to 128 characters.')
  if (!/[A-Z]/.test(password)) errors.push('Include at least one uppercase letter.')
  if (!/[a-z]/.test(password)) errors.push('Include at least one lowercase letter.')
  if (!/[0-9]/.test(password)) errors.push('Include at least one number.')
  if (!/[^a-zA-Z0-9]/.test(password)) errors.push('Include at least one special character.')
  return errors
}

function credentialErrors(email: string, password: string): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  if (!email.includes('@')) errors.email = ['Enter a valid email address.']
  const passwordErrors = passwordViolations(password)
  if (passwordErrors.length > 0) errors.password = passwordErrors
  return errors
}

/**
 * Signs `user` in. When the previous session was anonymous, its data becomes the account's (ADR-0039): the mock stores
 * are single-owner, so only room memberships need moving (authStore.ts → MOCK_ANONYMOUS).
 */
function signInMock(user: CurrentUser) {
  const previous = getMockSession()
  if (previous?.kind === 'anonymous' && previous.id !== user.id) moveMockRoomMembers(previous.id, user)
  setMockSession(user)
}

const authHandlers = [
  http.get(apiPath('/api/auth/me'), () => {
    const session = getMockSession()
    return session ? HttpResponse.json<CurrentUser>(session) : problem(401, 'auth.unauthenticated')
  }),
  http.post(apiPath('/api/auth/register'), async ({ request }) => {
    const body = (await request.json()) as RequestOf<'/api/auth/register', 'post'>
    const errors = credentialErrors(body.email, body.password)
    const name = body.displayName.trim()
    if (name.length < 1 || name.length > 40) errors.displayName = ['Use 1 to 40 characters.']
    if (Object.keys(errors).length > 0) return problem(400, 'validation', errors)
    if (isMockEmailTaken(body.email)) return problem(409, 'auth.email_taken')
    const user = addMockAccount(body.email, body.password, name)
    signInMock(user)
    return HttpResponse.json<ResponseOf<'/api/auth/register', 'post', 201>>(user, { status: 201 })
  }),
  http.post(apiPath('/api/auth/sign-in'), async ({ request }) => {
    const body = (await request.json()) as RequestOf<'/api/auth/sign-in', 'post'>
    const errors: Record<string, string[]> = {}
    if (!body.email || body.email.length > 256) errors.email = ['Enter your email address.']
    if (!body.password || body.password.length > 128) errors.password = ['Enter your password.']
    if (Object.keys(errors).length > 0) return problem(400, 'validation', errors)
    const user = findMockAccount(body.email.trim(), body.password)
    if (!user) return problem(401, 'auth.invalid_credentials')
    signInMock(user)
    return HttpResponse.json<ResponseOf<'/api/auth/sign-in', 'post', 200>>(user)
  }),
  // Always 204 for a well-formed email, account or not (api-contract §4). Dev: the "email" is `MOCK_RESET_TOKEN` at /reset-password?token=…
  http.post(apiPath('/api/auth/forgot-password'), async ({ request }) => {
    const body = (await request.json()) as RequestOf<'/api/auth/forgot-password', 'post'>
    if (!body.email.includes('@') || body.email.length > 256) return problem(400, 'validation', { email: ['Enter a valid email address.'] })
    return new HttpResponse(null, { status: 204 })
  }),
  http.post(apiPath('/api/auth/reset-password'), async ({ request }) => {
    const body = (await request.json()) as RequestOf<'/api/auth/reset-password', 'post'>
    const passwordErrors = passwordViolations(body.newPassword)
    if (passwordErrors.length > 0) return problem(400, 'validation', { newPassword: passwordErrors })
    if (body.token !== MOCK_RESET_TOKEN) return problem(400, 'auth.invalid_reset_token')
    // The mock is single-account: its one valid token resets the default mock user, whatever email was asked for.
    const user = resetMockPassword(MOCK_USER.email ?? '', body.newPassword)
    if (!user) return problem(400, 'auth.invalid_reset_token')
    signInMock(user)
    return HttpResponse.json<ResponseOf<'/api/auth/reset-password', 'post', 200>>(user)
  }),
  http.post(apiPath('/api/auth/verify-email'), async ({ request }) => {
    const body = (await request.json()) as RequestOf<'/api/auth/verify-email', 'post'>
    if (!body.token) return problem(400, 'validation', { token: ['Enter a verification token.'] })
    if (body.token !== MOCK_VERIFICATION_TOKEN) return problem(400, 'auth.invalid_verification_token')
    verifyMockEmail()
    return new HttpResponse(null, { status: 204 })
  }),
  http.post(apiPath('/api/auth/resend-verification'), () => {
    if (getMockSession()?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    return new HttpResponse(null, { status: 204 })
  }),
  // ADR-0039: a visitor gets an anonymous user; a user or anonymous user gets their own session; a room guest 409.
  http.post(apiPath('/api/auth/anonymous'), () => {
    const session = getMockSession()
    if (session?.kind === 'guest') return problem(409, 'auth.guest_session')
    if (session) return HttpResponse.json<ResponseOf<'/api/auth/anonymous', 'post', 200>>(session)
    setMockSession(MOCK_ANONYMOUS)
    return HttpResponse.json<ResponseOf<'/api/auth/anonymous', 'post', 200>>(MOCK_ANONYMOUS)
  }),
  http.post(apiPath('/api/auth/sign-out'), () => {
    setMockSession(null)
    return new HttpResponse(null, { status: 204 })
  }),
]

/** Profile (api-contract §14): the few rules the screen needs, name 1–40, new password 8–128, the current password checked. */
const profileHandlers = [
  http.get(apiPath('/api/profile'), () => {
    const session = getMockSession()
    if (session?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    return HttpResponse.json<ResponseOf<'/api/profile', 'get', 200>>({
      id: session.id,
      displayName: session.displayName,
      email: session.email ?? '',
      createdAt: MOCK_CREATED_AT,
      emailVerified: session.emailVerified,
    })
  }),
  http.put(apiPath('/api/profile'), async ({ request }) => {
    if (getMockSession()?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/profile', 'put'>
    const name = body.displayName.trim()
    if (name.length < 1 || name.length > 40) return problem(400, 'validation', { displayName: ['Use 1 to 40 characters.'] })
    const user = setMockDisplayName(name)
    return HttpResponse.json<ResponseOf<'/api/profile', 'put', 200>>({
      id: user?.id ?? '',
      displayName: name,
      email: user?.email ?? '',
      createdAt: MOCK_CREATED_AT,
      emailVerified: user?.emailVerified ?? false,
    })
  }),
  http.put(apiPath('/api/profile/password'), async ({ request }) => {
    if (getMockSession()?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/profile/password', 'put'>
    const passwordErrors = passwordViolations(body.newPassword)
    if (passwordErrors.length > 0) return problem(400, 'validation', { newPassword: passwordErrors })
    if (!isMockPassword(body.currentPassword)) return problem(400, 'profile.wrong_password')
    setMockPassword(body.newPassword)
    return new HttpResponse(null, { status: 204 })
  }),
  http.delete(apiPath('/api/profile'), async ({ request }) => {
    if (getMockSession()?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/profile', 'delete'>
    if (!isMockPassword(body.password)) return problem(400, 'profile.wrong_password')
    deleteMockAccount()
    return new HttpResponse(null, { status: 204 })
  }),
]

const libraryHandlers = [
  http.get(apiPath('/api/library'), ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const q = new URL(request.url).searchParams
    const shelf = (q.get('shelf') ?? 'liked') as 'liked' | 'watchlist' | 'seen'
    const sort = q.get('sort') ?? 'recent'
    const genre = q.get('genre')
    const page = Number(q.get('page') ?? 1)
    const pageSize = Number(q.get('pageSize') ?? 20)
    if (!['liked', 'watchlist', 'seen'].includes(shelf) || !['recent', 'title', 'rating'].includes(sort) || page < 1 || pageSize < 1 || pageSize > 100) {
      return problem(400, 'validation', { query: ['Check shelf, sort, page and pageSize.'] })
    }
    const onShelf = { liked: (i: { liked: boolean }) => i.liked, watchlist: (i: { onWatchlist: boolean }) => i.onWatchlist, seen: (i: { seen: boolean }) => i.seen }[shelf]
    const items = listMockUserFilms()
      .filter((i) => onShelf(i) && (!genre || i.film.genres.includes(genre)))
    if (sort === 'title') items.sort((a, b) => a.film.title.localeCompare(b.film.title))
    if (sort === 'rating') items.sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0))
    return HttpResponse.json<ResponseOf<'/api/library', 'get', 200>>({
      items: items.slice((page - 1) * pageSize, page * pageSize),
      page,
      pageSize,
      totalCount: items.length,
    })
  }),
  http.get(apiPath('/api/library/summary'), () => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const all = listMockUserFilms()
    return HttpResponse.json<ResponseOf<'/api/library/summary', 'get', 200>>({
      liked: all.filter((i) => i.liked).length,
      watchlist: all.filter((i) => i.onWatchlist).length,
      seen: all.filter((i) => i.seen).length,
    })
  }),
  http.get(apiPath('/api/library/{tmdbId}'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const item = getMockUserFilm(Number(params.tmdbId))
    return item ? HttpResponse.json<ResponseOf<'/api/library/{tmdbId}', 'get', 200>>(item) : problem(404, 'film.not_found')
  }),
  http.put(apiPath('/api/library/{tmdbId}'), async ({ params, request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/library/{tmdbId}', 'put'>
    // §7 Half stars: 0.5, 1, 1.5 … 5 or null; anything else (0, 5.5, 3.25) is a 400 on `rating`.
    if (body.rating !== null && !(body.rating >= 0.5 && body.rating <= 5 && Number.isInteger(body.rating * 2))) {
      return problem(400, 'validation', { rating: ['Use half steps from 0.5 to 5.'] })
    }
    const item = putMockUserFilm(Number(params.tmdbId), body)
    return item ? HttpResponse.json<ResponseOf<'/api/library/{tmdbId}', 'put', 200>>(item) : problem(404, 'film.not_found')
  }),
]

const watchlistHandlers = [
  http.put(apiPath('/api/library/{tmdbId}/watchlist'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    if (!findMockFilm(Number(params.tmdbId))) return problem(404, 'film.not_found')
    setMockWatchlist(Number(params.tmdbId), true)
    return new HttpResponse(null, { status: 204 })
  }),
  http.delete(apiPath('/api/library/{tmdbId}/watchlist'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    if (!findMockFilm(Number(params.tmdbId))) return problem(404, 'film.not_found')
    setMockWatchlist(Number(params.tmdbId), false)
    return new HttpResponse(null, { status: 204 })
  }),
]

/** Solo decks (api-contract §5): "Just swipe" and "By mood" (scripted mood-parse outcomes, see parseMockMood). State in deckStore.ts. */
const deckHandlers = [
  http.post(apiPath('/api/decks'), async ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/decks', 'post'>
    if ((body.source === 'mood') !== (body.mood !== null)) return problem(400, 'validation', { mood: ['Required with source "mood" only.'] })
    let mood = null
    if (body.mood) {
      const outcome = parseMockMood(body.mood)
      if (outcome.kind === 'error') {
        return problem(outcome.status, outcome.code, outcome.code === 'validation' ? { mood: ['Check the moods and text.'] } : undefined)
      }
      mood = outcome.mood
    }
    // Quick filters (BE-34): Just swipe only, a catalog genre; filters that limit nothing are none.
    const filters = body.filters ?? null
    if (filters && body.source !== 'justSwipe') return problem(400, 'validation', { filters: ['Quick filters only go with a Just swipe deck.'] })
    if (filters?.genre && !mockFilms.some((f) => f.genres.includes(filters.genre ?? ''))) {
      return problem(400, 'validation', { filters: ["That genre isn't in our catalog."] })
    }
    const stored = filters && { ...filters, language: filters.language?.toLowerCase() || null, genre: filters.genre || null }
    const limits = stored && (stored.maxRuntime !== 'any' || stored.decade !== null || stored.language || stored.genre) ? stored : null
    // Validation (400) comes before readiness (422), api-contract §12.
    if (body.source === 'taste' && !getMockTaste().ready) return problem(422, 'taste.not_ready')
    const deck = createMockDeck(mood, limits)
    return HttpResponse.json<ResponseOf<'/api/decks', 'post', 201>>(deck, {
      status: 201,
      headers: { Location: `/api/decks/${deck.id}` },
    })
  }),
  http.get(apiPath('/api/decks/{deckId}'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const deck = mockDeckDto(String(params.deckId))
    return deck ? HttpResponse.json<ResponseOf<'/api/decks/{deckId}', 'get', 200>>(deck) : problem(404, 'deck.not_found')
  }),
  http.post(apiPath('/api/decks/{deckId}/items'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const items = nextMockBatch(String(params.deckId))
    return items ? HttpResponse.json<ResponseOf<'/api/decks/{deckId}/items', 'post', 200>>(items) : problem(404, 'deck.not_found')
  }),
  http.post(apiPath('/api/decks/{deckId}/swipes'), async ({ params, request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/decks/{deckId}/swipes', 'post'>
    if (body.seenVerdict !== null && body.direction !== 'up') {
      return problem(400, 'validation', { seenVerdict: ['Only with an up swipe.'] })
    }
    const outcome = recordMockSwipe(String(params.deckId), body)
    if (outcome === 'deck_not_found') return problem(404, 'deck.not_found')
    if (outcome === 'item_not_found') return problem(404, 'deck.item_not_found')
    if (outcome === 'already_swiped') return problem(409, 'deck.already_swiped')
    return new HttpResponse(null, { status: 204 })
  }),
  http.get(apiPath('/api/decks/{deckId}/top'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const top = mockDeckTop(String(params.deckId))
    if (top === undefined) return problem(404, 'deck.not_found')
    if (top === null) return problem(422, 'deck.no_yeses')
    return HttpResponse.json<ResponseOf<'/api/decks/{deckId}/top', 'get', 200>>(top)
  }),
]

/** Mood picks (api-contract §15, ADR-0038): scripted words, see createMockMoodPicks. State in moodStore.ts. */
const moodHandlers = [
  http.post(apiPath('/api/moods'), async ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const outcome = createMockMoodPicks((await request.json()) as RequestOf<'/api/moods', 'post'>)
    if (outcome.kind === 'error') return problem(outcome.status, outcome.code, outcome.code === 'validation' ? { text: ['Check the moods and text.'] } : undefined)
    return HttpResponse.json<ResponseOf<'/api/moods', 'post', 201>>(outcome.picks, {
      status: 201,
      headers: { Location: `/api/moods/${outcome.picks.id}` },
    })
  }),
  http.get(apiPath('/api/moods/{moodId}'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const picks = getMockMoodPicks(String(params.moodId))
    return picks ? HttpResponse.json<ResponseOf<'/api/moods/{moodId}', 'get', 200>>(picks) : problem(404, 'mood.not_found')
  }),
  http.post(apiPath('/api/moods/{moodId}/refine'), async ({ params, request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/moods/{moodId}/refine', 'post'>
    const outcome = refineMockMood(String(params.moodId), body.nudge, body.text)
    if (outcome.kind === 'error') return problem(outcome.status, outcome.code, outcome.code === 'validation' ? { nudge: ['Pick a nudge or write a few words.'] } : undefined)
    return HttpResponse.json<ResponseOf<'/api/moods/{moodId}/refine', 'post', 200>>(outcome.picks)
  }),
]

/** Letterboxd import (api-contract §13). File names script the error codes, see importStore.ts. */
const importHandlers = [
  http.post(apiPath('/api/imports'), async ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    // The mock reads the raw multipart text for the file part's name (request.formData() needs a Node-compatible File,
    // which jsdom tests don't have). Mocks never look at the file's contents.
    const fileName = /name="file"; filename="([^"]*)"/.exec(await request.text())?.[1]
    if (fileName === undefined) return problem(400, 'validation', { file: ['Choose a file.'] })
    const outcome = mockImportOutcome(fileName)
    if (outcome) return problem(outcome.status, outcome.code)
    if (hasActiveMockImport()) return problem(409, 'import.already_running')
    const job = createMockImport()
    return HttpResponse.json<ResponseOf<'/api/imports', 'post', 201>>(job, { status: 201, headers: { Location: `/api/imports/${job.id}` } })
  }),
  http.get(apiPath('/api/imports'), ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const q = new URL(request.url).searchParams
    const page = Number(q.get('page') ?? 1)
    const pageSize = Number(q.get('pageSize') ?? 20)
    if (page < 1 || pageSize < 1 || pageSize > 100) return problem(400, 'validation', { query: ['Check page and pageSize.'] })
    const all = listMockImports()
    return HttpResponse.json<ResponseOf<'/api/imports', 'get', 200>>({
      items: all.slice((page - 1) * pageSize, page * pageSize),
      page,
      pageSize,
      totalCount: all.length,
    })
  }),
  http.get(apiPath('/api/imports/{importId}/not-found'), ({ params, request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const all = mockNotFound(String(params.importId))
    if (!all) return problem(404, 'import.not_found')
    const q = new URL(request.url).searchParams
    const page = Number(q.get('page') ?? 1)
    const pageSize = Number(q.get('pageSize') ?? 20)
    if (page < 1 || pageSize < 1 || pageSize > 100) return problem(400, 'validation', { query: ['Check page and pageSize.'] })
    return HttpResponse.json<ResponseOf<'/api/imports/{importId}/not-found', 'get', 200>>({
      items: all.slice((page - 1) * pageSize, page * pageSize),
      page,
      pageSize,
      totalCount: all.length,
    })
  }),
  http.get(apiPath('/api/imports/{importId}'), ({ params }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const job = readMockImport(String(params.importId))
    return job ? HttpResponse.json<ResponseOf<'/api/imports/{importId}', 'get', 200>>(job) : problem(404, 'import.not_found')
  }),
]

const tasteHandlers = [
  http.get(apiPath('/api/taste'), () => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    return HttpResponse.json<ResponseOf<'/api/taste', 'get', 200>>(getMockTaste())
  }),
  http.get(apiPath('/api/taste/recommendations'), ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const search = new URL(request.url).searchParams
    const raw = search.get('limit')
    const limit = raw === null ? 20 : Number(raw)
    if (!Number.isInteger(limit) || limit < 1 || limit > 50) return problem(400, 'validation', { limit: ['Use 1 to 50.'] })
    const exclude = parseMockExclude(search.get('exclude'))
    if (!exclude) return problem(400, 'validation', { exclude: ['Use film ids separated by commas.'] })
    if (exclude.size > MOCK_MAX_EXCLUDED) return problem(400, 'taste.too_many_excluded')
    if (!getMockTaste().ready) return problem(422, 'taste.not_ready')
    return HttpResponse.json<ResponseOf<'/api/taste/recommendations', 'get', 200>>(getMockRecommendations(limit, exclude))
  }),
  http.post(apiPath('/api/taste/dismissals'), async ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/taste/dismissals', 'post'>
    if (!findMockFilm(body.tmdbId)) return problem(404, 'film.not_found')
    dismissMockRecommendation(body.tmdbId)
    return new HttpResponse(null, { status: 204 })
  }),
  http.post(apiPath('/api/taste/picks'), async ({ request }) => {
    if (!isMockUser(getMockSession())) return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/taste/picks', 'post'>
    const check = checkMockPicks(body.tmdbIds)
    if (check === 'invalid') return problem(400, 'validation', MOCK_PICKS_INVALID)
    if (check === 'not_found') return problem(404, 'film.not_found')
    likeMockPicks(body.tmdbIds)
    return HttpResponse.json<ResponseOf<'/api/taste/picks', 'post', 200>>(getMockTaste())
  }),
]

const roomHandlers = [
  http.post(apiPath('/api/rooms'), async ({ request }) => {
    const session = getMockSession()
    if (session?.kind !== 'user') return problem(401, 'auth.unauthenticated')
    const body = (await request.json()) as RequestOf<'/api/rooms', 'post'>
    const name = body.name.trim()
    if (name.length < 1 || name.length > 40) return problem(400, 'validation', { name: ['Use 1 to 40 characters.'] })
    if (body.mode === 'taste' && !getMockTaste().ready) return problem(422, 'taste.not_ready')
    const room = createMockRoom(name, body.mode, session)
    return HttpResponse.json<ResponseOf<'/api/rooms', 'post', 201>>(room, {
      status: 201,
      headers: { Location: `/api/rooms/${room.code}` },
    })
  }),
  http.get(apiPath('/api/rooms/{code}/preview'), ({ params }) => {
    const room = findMockRoom(String(params.code))
    if (!room) return problem(404, 'room.not_found')
    const host = room.members.find((m) => m.isHost)
    return HttpResponse.json<ResponseOf<'/api/rooms/{code}/preview', 'get', 200>>({
      code: room.code,
      name: room.name,
      hostDisplayName: host?.displayName ?? '',
      mode: room.mode,
      status: room.status,
      memberCount: room.members.length,
      maxMembers: room.maxMembers,
    })
  }),
  http.post(apiPath('/api/rooms/{code}/join'), async ({ request, params }) => {
    const room = findMockRoom(String(params.code))
    if (!room) return problem(404, 'room.not_found')
    const body = (await request.json()) as RequestOf<'/api/rooms/{code}/join', 'post'>
    const session = getMockSession()
    const existing = mockRoomFor(room.code)
    if (existing) return HttpResponse.json<ResponseOf<'/api/rooms/{code}/join', 'post', 200>>(existing)
    if (room.status === 'closed') return problem(409, 'room.closed')
    if (room.members.length >= MOCK_MAX_MEMBERS) return problem(409, 'room.full')
    // Back after being away (ADR-0042): the same member, no name needed, also once the room has its result.
    if (session && room.away?.some((m) => m.id === session.id)) {
      returnMockMember(room.code, session.id)
      const back = mockRoomFor(room.code)
      return back ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/join', 'post', 200>>(back) : problem(500, 'server.error')
    }
    if (room.status === 'result') return problem(409, 'room.closed')
    const name = body.displayName?.trim() ?? ''
    const isAccount = session?.kind === 'user'
    const isAnonymous = session?.kind === 'anonymous'
    if ((!session || isAnonymous) && (name.length < 1 || name.length > 30)) {
      return problem(400, 'validation', { displayName: ['Use 1 to 30 characters.'] })
    }
    // An account joins under its own name and id; an anonymous user (ADR-0039) under its id and the typed name, shown
    // as a guest, keeping its session; a visitor becomes a guest (cookie → session).
    const member = addMockRoomMember(room.code, isAccount ? session.displayName : name, {
      kind: isAccount ? 'user' : 'guest',
      ...(isAccount || isAnonymous ? { id: session.id } : {}),
      // Taste rooms (ADR-0029): a user who meets A16 is ready on joining; a guest after picking films.
      ...(room.mode === 'taste' ? { isReady: (isAccount || isAnonymous) && getMockTaste().ready } : {}),
    })
    if (member && isAnonymous) setMockSession({ ...session, displayName: name })
    if (member && !isAccount && !isAnonymous) {
      setMockSession({ kind: 'guest', id: member.id, displayName: member.displayName, email: null, roomCode: room.code, emailVerified: false })
    }
    const joined = mockRoomFor(room.code)
    return joined ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/join', 'post', 200>>(joined) : problem(500, 'server.error')
  }),
  http.get(apiPath('/api/rooms/{code}'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    if (!getMockSession()) return problem(401, 'auth.unauthenticated')
    const room = mockRoomFor(String(params.code))
    return room ? HttpResponse.json<ResponseOf<'/api/rooms/{code}', 'get', 200>>(room) : problem(403, 'room.not_member')
  }),
  http.put(apiPath('/api/rooms/{code}/mood'), async ({ request, params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (room.mode !== 'mood' || room.status !== 'lobby') return problem(409, 'room.invalid_state')
    const body = (await request.json()) as RequestOf<'/api/rooms/{code}/mood', 'put'>
    // Hard nos stay private (never stored on the room DTO); the mood rules are the same as for a solo deck (ADR-0022).
    const outcome = parseMockMood({ moods: body.moods, maxRuntime: body.maxRuntime, language: null, text: body.text })
    if (outcome.kind === 'error') {
      return problem(outcome.status, outcome.code, outcome.code === 'validation' ? { text: ['Check the moods and text.'] } : undefined)
    }
    setMockMemberReady(room.code, room.me.id, true)
    const ready = mockRoomFor(room.code)
    return ready
      ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/mood', 'put', 200>>({ member: ready.me, textIgnored: outcome.mood.textIgnored, textUnavailable: outcome.mood.textUnavailable })
      : problem(500, 'server.error')
  }),
  http.put(apiPath('/api/rooms/{code}/taste'), async ({ request, params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const session = getMockSession()
    if (!session) return problem(401, 'auth.unauthenticated')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    const body = (await request.json()) as RequestOf<'/api/rooms/{code}/taste', 'put'>
    const check = checkMockPicks(body.tmdbIds)
    if (check === 'invalid') return problem(400, 'validation', MOCK_PICKS_INVALID)
    if (room.mode !== 'taste') return problem(409, 'room.invalid_state')
    if (room.status !== 'lobby' && room.status !== 'swiping') return problem(409, 'room.closed')
    if (check === 'not_found') return problem(404, 'film.not_found')
    // A user's picks become likes; a guest's stay with the membership (the mock keeps only "ready"). No `memberReady` here.
    if (session.kind === 'user') likeMockPicks(body.tmdbIds)
    setMockMemberReady(room.code, room.me.id, true)
    const ready = mockRoomFor(room.code)
    return ready ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/taste', 'put', 200>>(ready.me) : problem(500, 'server.error')
  }),
  http.post(apiPath('/api/rooms/{code}/start'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (!room.me.isHost) return problem(403, 'room.not_host')
    if (room.status !== 'lobby') return problem(409, 'room.invalid_state')
    // ADR-0035: a taste room decides at once (status `result`); the others start swiping.
    if (room.mode === 'taste') blendMockRoom(room.code)
    else setMockRoomStatus(room.code, 'swiping')
    const started = mockRoomFor(room.code)
    return started ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/start', 'post', 200>>(started) : problem(500, 'server.error')
  }),
  http.get(apiPath('/api/rooms/{code}/deck'), ({ request, params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (room.status === 'lobby') return problem(409, 'room.invalid_state')
    const from = Number(new URL(request.url).searchParams.get('fromPosition') ?? 0)
    return HttpResponse.json<ResponseOf<'/api/rooms/{code}/deck', 'get', 200>>(mockRoomDeck(room.code, from) ?? [])
  }),
  http.post(apiPath('/api/rooms/{code}/votes'), async ({ request, params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (room.status === 'closed') return problem(409, 'room.closed')
    if (room.status !== 'swiping') return problem(409, 'room.invalid_state')
    const body = (await request.json()) as RequestOf<'/api/rooms/{code}/votes', 'post'>
    const outcome = castMockVote(room.code, room.me.id, body)
    if (outcome === 'item_not_found') return problem(404, 'deck.item_not_found')
    if (outcome === 'already_voted') return problem(409, 'room.already_voted')
    return new HttpResponse(null, { status: 204 })
  }),
  http.get(apiPath('/api/rooms/{code}/progress'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    if (!mockRoomFor(String(params.code))) return problem(403, 'room.not_member')
    const progress = mockRoomProgress(String(params.code))
    return progress ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/progress', 'get', 200>>(progress) : problem(404, 'room.not_found')
  }),
  http.post(apiPath('/api/rooms/{code}/finish'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (!room.me.isHost) return problem(403, 'room.not_host')
    if (room.status !== 'swiping' && room.status !== 'result') return problem(409, 'room.invalid_state')
    const result = finishMockRoom(room.code)
    return result ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/finish', 'post', 200>>(result) : problem(404, 'room.not_found')
  }),
  http.post(apiPath('/api/rooms/{code}/extend'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    if (!getMockSession()) return problem(401, 'auth.unauthenticated')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    if (!room.me.isHost) return problem(403, 'room.not_host')
    const outcome = extendMockRoom(room.code)
    if (outcome === 'closed') return problem(409, 'room.closed')
    if (outcome === 'deck_full') return problem(409, 'room.deck_full')
    if (outcome === 'invalid_state') return problem(409, 'room.invalid_state')
    const extended = mockRoomFor(room.code)
    return extended ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/extend', 'post', 200>>(extended) : problem(500, 'server.error')
  }),
  http.get(apiPath('/api/rooms/{code}/result'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    if (!mockRoomFor(String(params.code))) return problem(403, 'room.not_member')
    const result = mockRoomResult(String(params.code))
    return result ? HttpResponse.json<ResponseOf<'/api/rooms/{code}/result', 'get', 200>>(result) : problem(409, 'room.no_result')
  }),
  http.post(apiPath('/api/rooms/{code}/leave'), ({ params }) => {
    if (!findMockRoom(String(params.code))) return problem(404, 'room.not_found')
    const room = mockRoomFor(String(params.code))
    if (!room) return problem(403, 'room.not_member')
    removeMockRoomMember(room.code, room.me.id)
    return new HttpResponse(null, { status: 204 })
  }),
]

/**
 * The owner's metrics (ADR-0046). Only `MOCK_OWNER_KEY` answers (open `/owner#key=mock-owner-key` on the dev server);
 * any other key, or none, gets the 404 of an unknown address. Stateless: the numbers are made up from the day.
 */
export const MOCK_OWNER_KEY = 'mock-owner-key'

type OwnerCounts = ResponseOf<'/api/owner/metrics/{days}', 'get', 200>['total']

function mockOwnerCounts(seed: number): OwnerCounts {
  const n = (factor: number) => Math.round(((seed * 37) % 11) * factor)
  return {
    newUsers: n(3), accounts: n(1), soloDecks: n(2), swipes: n(40), moodQueries: n(1), rooms: n(0.5), roomsTwoPlus: n(0.3),
    votes: n(12), results: n(0.4), matches: n(0.2), guests: n(0.6), imports: n(0.1),
  }
}

const ownerHandlers = [
  http.get(apiPath('/api/owner/metrics/{days}'), ({ params, request }) => {
    const days = Number(params.days)
    if (request.headers.get('X-Owner-Key') !== MOCK_OWNER_KEY || !Number.isInteger(days) || days < 1 || days > 90) {
      return problem(404, 'not_found')
    }
    const today = new Date()
    const rows = Array.from({ length: days }, (_, back) => {
      const day = new Date(Date.UTC(today.getFullYear(), today.getMonth(), today.getDate() - back))
      return { day: day.toISOString().slice(0, 10), counts: mockOwnerCounts(day.getUTCDate() + 1) }
    })
    const total = Object.fromEntries(
      Object.keys(mockOwnerCounts(0)).map((k) => [k, rows.reduce((sum, r) => sum + r.counts[k as keyof OwnerCounts], 0)]),
    ) as OwnerCounts
    return HttpResponse.json<ResponseOf<'/api/owner/metrics/{days}', 'get', 200>>({ timeZone: 'Asia/Amman', days: rows, total })
  }),
]

export const handlers = [...healthHandlers, ...authHandlers, ...profileHandlers, ...filmHandlers, ...libraryHandlers, ...watchlistHandlers, ...deckHandlers, ...moodHandlers, ...tasteHandlers, ...importHandlers, ...roomHandlers, ...ownerHandlers]
