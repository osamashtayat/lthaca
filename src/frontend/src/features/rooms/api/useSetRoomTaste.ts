import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import type { components } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import { normalizeRoomCode } from '../roomCode'
import type { RoomMember } from '../types'

type TastePicksRequest = components['schemas']['TastePicksRequest']

/**
 * A taste room member's picks (ADR-0029): a user's become likes, a guest's stay with this room. The answer is the
 * caller, now ready; the room is refetched so the lobby shows it (others hear `memberReady`).
 */
export function useSetRoomTaste(code: string) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  return useMutation({
    mutationFn: async (body: TastePicksRequest): Promise<RoomMember> => {
      const { data } = await api.PUT('/api/rooms/{code}/taste', { params: { path: { code: key } }, body })
      return requireData(data)
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.rooms.detail(key) })
      // A user's picks are likes: their own taste and library change too.
      void queryClient.invalidateQueries({ queryKey: queryKeys.taste.all })
      void queryClient.invalidateQueries({ queryKey: queryKeys.library.all })
    },
  })
}
