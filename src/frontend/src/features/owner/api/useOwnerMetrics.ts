import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { OwnerMetrics } from '../types'

/**
 * The owner's daily metrics for the last `days` days (api-contract.md §17). Without a key nothing is requested. A wrong
 * key answers 404 `not_found`, like any unknown address; the page then shows Page Not Found. `no-store`: the numbers are
 * private and never come from a cache.
 */
export function useOwnerMetrics(key: string | null, days: number) {
  return useQuery({
    queryKey: queryKeys.owner.metrics(days),
    queryFn: async (): Promise<OwnerMetrics> => {
      const { data } = await api.GET('/api/owner/metrics/{days}', {
        params: { path: { days }, header: { 'X-Owner-Key': key ?? '' } },
        cache: 'no-store',
      })
      return requireData(data)
    },
    enabled: key !== null,
    placeholderData: keepPreviousData,
  })
}
