import { useQuery } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { TasteRecommendations } from '../types'

/** The page the board asks for (api-contract §12 allows 1–50, default 20): a phone screenful or two, so "Show me others" is near. */
export const RECOMMENDATIONS_LIMIT = 6

/**
 * The films nearest to the caller's taste, best first (`GET /api/taste/recommendations`). The server ranks and filters;
 * a 422 `taste.not_ready` means readiness changed since `useTaste` answered (the client default never retries a 4xx).
 * `exclude` ("Show me others", ADR-0036): TMDB ids to skip for this request only; nothing is stored. An empty list
 * after exclusions is a normal 200 with `items: []`; more than 200 distinct ids is 400 `taste.too_many_excluded`.
 */
export function useTasteRecommendations(limit = RECOMMENDATIONS_LIMIT, exclude: readonly number[] = []) {
  return useQuery({
    queryKey: queryKeys.taste.recommendations(limit, exclude),
    queryFn: async (): Promise<TasteRecommendations> => {
      const query = exclude.length > 0 ? { limit, exclude: exclude.join(',') } : { limit }
      const { data } = await api.GET('/api/taste/recommendations', { params: { query } })
      return requireData(data)
    },
  })
}
