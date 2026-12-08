import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/shared/api'
import { notify } from '@/shared/notify'
import { queryKeys } from '@/shared/query'
import type { TasteRecommendations } from '../types'

const recommendationsPrefix = queryKeys.taste.recommendationsAll

/**
 * "Not for me" (`POST /api/taste/dismissals`, idempotent 204): the server never recommends the film again. The card
 * leaves the cached list at once and comes back if the call fails; afterwards the taste queries refetch, so the
 * receipt and a fresh film to fill the gap come from the server.
 */
export function useDismissRecommendation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (tmdbId: number): Promise<void> => {
      await api.POST('/api/taste/dismissals', { body: { tmdbId } })
    },
    onMutate: async (tmdbId) => {
      await queryClient.cancelQueries({ queryKey: recommendationsPrefix })
      const previous = queryClient.getQueriesData<TasteRecommendations>({ queryKey: recommendationsPrefix })
      queryClient.setQueriesData<TasteRecommendations>({ queryKey: recommendationsPrefix }, (list) =>
        list && { items: list.items.filter((i) => i.film.tmdbId !== tmdbId) },
      )
      return { previous }
    },
    onError: (error, _tmdbId, context) => {
      for (const [key, data] of context?.previous ?? []) queryClient.setQueryData(key, data)
      notify.apiError(error)
    },
    // A dismissal counts against the profile (§12), so the receipt is re-read too.
    onSettled: () => void queryClient.invalidateQueries({ queryKey: queryKeys.taste.all }),
  })
}
