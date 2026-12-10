import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { Taste, TastePicksRequest } from '../types'

/** Solo picks (users): each film becomes a like in My Cinema; the answer is the updated taste, so `/taste` shows the board. */
export function useSubmitTastePicks() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (body: TastePicksRequest): Promise<Taste> => {
      const { data } = await api.POST('/api/taste/picks', { body })
      return requireData(data)
    },
    onSuccess: (taste) => {
      queryClient.setQueryData(queryKeys.taste.me, taste)
      void queryClient.invalidateQueries({ queryKey: queryKeys.taste.recommendationsAll })
      void queryClient.invalidateQueries({ queryKey: queryKeys.library.all })
    },
  })
}
