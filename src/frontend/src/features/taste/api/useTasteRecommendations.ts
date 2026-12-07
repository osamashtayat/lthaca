import { useQuery } from '@tanstack/react-query'
import { api, ApiError, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { TasteRecommendations } from '../types'

/** The contract's default page (api-contract §12: 1–50, default 20). */
export const RECOMMENDATIONS_LIMIT = 20

/**
 * The films nearest to the caller's taste, best first (`GET /api/taste/recommendations`). The server ranks and filters;
 * a 422 `taste.not_ready` means readiness changed since `useTaste` answered, so it is not retried.
 */
export function useTasteRecommendations(limit = RECOMMENDATIONS_LIMIT) {
  return useQuery({
    queryKey: queryKeys.taste.recommendations(limit),
    queryFn: async (): Promise<TasteRecommendations> => {
      const { data } = await api.GET('/api/taste/recommendations', { params: { query: { limit } } })
      return requireData(data)
    },
    retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 1,
  })
}
