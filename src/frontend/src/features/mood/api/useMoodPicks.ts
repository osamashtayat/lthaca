import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { MoodInput } from '../moodState'
import type { MoodPicks, RefineMoodRequest } from '../types'

/** Starts a mood-picks session (api-contract §15); the answer holds turn 1, so it goes straight into the cache. */
export function useCreateMoodPicks() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (mood: MoodInput): Promise<MoodPicks> => {
      const { data } = await api.POST('/api/moods', { body: mood })
      return requireData(data)
    },
    onSuccess: (picks) => queryClient.setQueryData(queryKeys.moods.detail(picks.id), picks),
  })
}

export function useMoodPicks(moodId: string) {
  return useQuery({
    queryKey: queryKeys.moods.detail(moodId),
    queryFn: async (): Promise<MoodPicks> => {
      const { data } = await api.GET('/api/moods/{moodId}', { params: { path: { moodId } } })
      return requireData(data)
    },
  })
}

/** "Not quite": one more turn; the whole session comes back and replaces the cached one. */
export function useRefineMood(moodId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (refine: RefineMoodRequest): Promise<MoodPicks> => {
      const { data } = await api.POST('/api/moods/{moodId}/refine', { params: { path: { moodId } }, body: refine })
      return requireData(data)
    },
    onSuccess: (picks) => queryClient.setQueryData(queryKeys.moods.detail(moodId), picks),
  })
}
