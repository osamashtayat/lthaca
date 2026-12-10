import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { ApiError, api } from '@/shared/api'
import { getMockSession, MOCK_ANONYMOUS, MOCK_GUEST, MOCK_PASSWORD, MOCK_USER, setMockSession } from './authStore'
import { apiPath } from './http'
import { MOCK_ROOM_CODE, mockRoomFor } from './roomStore'
import { server } from './server'
import { setMockTaste } from './tasteStore'

const READY_TASTE = { ready: true, signalCount: 12, signalsNeeded: 10, loggedCount: 12, topGenres: [], notForYou: [] }
const recommendations = (exclude?: string) =>
  api.GET('/api/taste/recommendations', { params: { query: exclude === undefined ? { limit: 50 } : { limit: 50, exclude } } })
const recommendedIds = async (exclude?: string) => ((await recommendations(exclude)).data?.items ?? []).map((i) => i.film.tmdbId)

async function rejection(promise: Promise<unknown>): Promise<ApiError> {
  try {
    await promise
  } catch (error) {
    if (error instanceof ApiError) return error
    throw error
  }
  throw new Error('expected the call to fail')
}

describe('mock API', () => {
  it('answers /api/health', async () => {
    const { data } = await api.GET('/api/health')
    expect(data).toEqual({ status: 'ok' })
  })

  it('serves a seeded film', async () => {
    const { data } = await api.GET('/api/films/{tmdbId}', { params: { path: { tmdbId: 550 } } })
    expect(data?.title).toBe('Fight Club')
  })

  it('returns the contract error for an unknown film', async () => {
    const error = await rejection(api.GET('/api/films/{tmdbId}', { params: { path: { tmdbId: 1 } } }))
    expect(error).toMatchObject({ status: 404, code: 'film.not_found' })
  })

  it('lets a test override a handler for one case', async () => {
    server.use(http.get(apiPath('/api/health'), () => HttpResponse.json({ status: 'degraded' })))
    const { data } = await api.GET('/api/health')
    expect(data?.status).toBe('degraded')
  })

  it.each([3.25, 0, 5.5, 7])('rejects the rating %s with a 400 on `rating` (half steps 0.5 to 5 only)', async (rating) => {
    const error = await rejection(
      api.PUT('/api/library/{tmdbId}', { params: { path: { tmdbId: 550 } }, body: { liked: false, onWatchlist: false, seen: true, rating } }),
    )
    expect(error).toMatchObject({ status: 400, code: 'validation', fieldErrors: { rating: expect.any(Array) as string[] } })
  })

  it.each([0.5, 3.5, 5])('accepts the rating %s', async (rating) => {
    const { data } = await api.PUT('/api/library/{tmdbId}', {
      params: { path: { tmdbId: 550 } },
      body: { liked: false, onWatchlist: false, seen: true, rating },
    })
    expect(data?.rating).toBe(rating)
  })

  it('skips the `exclude` ids of a taste request without storing them', async () => {
    setMockTaste(READY_TASTE)
    const all = await recommendedIds()
    const [first, second, ...rest] = all
    expect(rest.length).toBeGreaterThan(0)
    expect(await recommendedIds(`${first},${second},${first}`)).toEqual(rest)
    expect(await recommendedIds()).toEqual(all)
    expect((await recommendations(all.join(','))).data).toEqual({ items: [] })
  })

  it('takes 200 distinct excluded ids (repeats count once) and answers 400 taste.too_many_excluded over that', async () => {
    setMockTaste(READY_TASTE)
    const ids = (n: number) => Array.from({ length: n }, (_, i) => i + 1)
    expect((await recommendations([...ids(200), 1, 2].join(','))).data).toBeDefined()
    const error = await rejection(recommendations(ids(201).join(',')))
    expect(error).toMatchObject({ status: 400, code: 'taste.too_many_excluded' })
  })

  it.each(['abc', '550,,27205', '0', '-3', '1.5'])('rejects the exclude list %j with a 400 on `exclude`', async (exclude) => {
    setMockTaste(READY_TASTE)
    const error = await rejection(recommendations(exclude))
    expect(error).toMatchObject({ status: 400, code: 'validation', fieldErrors: { exclude: expect.any(Array) as string[] } })
  })
})

describe('mock API: anonymous users (ADR-0039)', () => {
  it('mints an anonymous user for a visitor, returns the session to a user, and 409s a guest', async () => {
    setMockSession(null)
    expect((await api.POST('/api/auth/anonymous')).data?.kind).toBe('anonymous')
    expect((await api.POST('/api/auth/anonymous')).data).toEqual(MOCK_ANONYMOUS)
    setMockSession(MOCK_USER)
    expect((await api.POST('/api/auth/anonymous')).data).toEqual(MOCK_USER)
    setMockSession(MOCK_GUEST)
    expect(await rejection(api.POST('/api/auth/anonymous'))).toMatchObject({ status: 409, code: 'auth.guest_session' })
  })

  it('admits an anonymous user to solo endpoints but not to account ones', async () => {
    setMockSession(MOCK_ANONYMOUS)
    expect((await api.GET('/api/taste')).data).toBeTruthy()
    expect(await rejection(api.GET('/api/profile'))).toMatchObject({ status: 401, code: 'auth.unauthenticated' })
    const create = api.POST('/api/rooms', { body: { name: 'Mine', mode: 'justSwipe', startsAt: null } })
    expect(await rejection(create)).toMatchObject({ status: 401, code: 'auth.unauthenticated' })
  })

  it('joins a room keeping the session, shown as a guest, and moves the membership on sign-in', async () => {
    setMockSession(MOCK_ANONYMOUS)
    const joined = await api.POST('/api/rooms/{code}/join', { params: { path: { code: MOCK_ROOM_CODE } }, body: { displayName: 'Sam' } })
    expect(joined.data?.me).toMatchObject({ id: MOCK_ANONYMOUS.id, kind: 'guest', displayName: 'Sam' })
    expect(getMockSession()).toMatchObject({ kind: 'anonymous', displayName: 'Sam' })
    await api.POST('/api/auth/sign-in', { body: { email: MOCK_USER.email ?? '', password: MOCK_PASSWORD } })
    expect(mockRoomFor(MOCK_ROOM_CODE)?.me).toMatchObject({ id: MOCK_USER.id, kind: 'user', displayName: MOCK_USER.displayName })
  })
})
