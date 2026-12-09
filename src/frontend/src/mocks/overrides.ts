import { http, HttpResponse } from 'msw'
import { apiPath, problem, type ResponseOf } from './http'

/** Ready-made overrides for `server.use(...)` in tests, so test files need no `msw` import (ADR-0020). */
export const failLibraryUpdate = () => http.put(apiPath('/api/library/{tmdbId}'), () => problem(500, 'server.error'))
export const failDeckSwipe = () => http.post(apiPath('/api/decks/{deckId}/swipes'), () => problem(500, 'server.error'))
export const slowUnavailableDeckCreate = (ms: number) =>
  http.post(apiPath('/api/decks'), async () => {
    await new Promise((resolve) => setTimeout(resolve, ms))
    return problem(503, 'ai.unavailable')
  })
export const notHostStart = () => http.post(apiPath('/api/rooms/{code}/start'), () => problem(403, 'room.not_host'))
export const failRoomVote = () => http.post(apiPath('/api/rooms/{code}/votes'), () => problem(500, 'server.error'))
export const spyRoomDeckSlice = (
  items: ResponseOf<'/api/rooms/{code}/deck', 'get', 200>,
  onRequest: (fromPosition: string | null) => void,
) =>
  http.get(apiPath('/api/rooms/{code}/deck'), ({ request }) => {
    onRequest(new URL(request.url).searchParams.get('fromPosition'))
    return HttpResponse.json<ResponseOf<'/api/rooms/{code}/deck', 'get', 200>>(items)
  })
/** The list call answers 422: `beforeAnswer` lets a test script what the taste refetch will say. */
export const notReadyTasteRecommendations = (beforeAnswer: () => void = () => {}) =>
  http.get(apiPath('/api/taste/recommendations'), () => {
    beforeAnswer()
    return problem(422, 'taste.not_ready')
  })
export const noTasteRecommendations = () =>
  http.get(apiPath('/api/taste/recommendations'), () =>
    HttpResponse.json<ResponseOf<'/api/taste/recommendations', 'get', 200>>({ items: [] }),
  )
/** "Show me others" past the contract's 200 ids (ADR-0036). */
export const tooManyExcludedTasteRecommendations = () =>
  http.get(apiPath('/api/taste/recommendations'), () => problem(400, 'taste.too_many_excluded'))
export const importAlreadyRunning = () => http.post(apiPath('/api/imports'), () => problem(409, 'import.already_running'))
export const roomResultWithoutReasons = (result: ResponseOf<'/api/rooms/{code}/result', 'get', 200>) =>
  http.get(apiPath('/api/rooms/{code}/result'), () =>
    HttpResponse.json<ResponseOf<'/api/rooms/{code}/result', 'get', 200>>({
      ...result,
      picks: result.picks.map((p) => ({ ...p, reason: null })),
    }),
  )
