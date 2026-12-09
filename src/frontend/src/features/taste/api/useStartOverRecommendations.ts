import { useQueryClient } from '@tanstack/react-query'
import { queryKeys } from '@/shared/query'

/**
 * "Start over" after "Show me others" (ADR-0036): forgets every cached page, so the first list is read again from the
 * server rather than shown from the cache. The caller clears its own exclusions.
 */
export function useStartOverRecommendations() {
  const queryClient = useQueryClient()
  return () => queryClient.removeQueries({ queryKey: queryKeys.taste.recommendationsAll })
}
