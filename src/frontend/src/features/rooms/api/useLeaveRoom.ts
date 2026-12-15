import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import { normalizeRoomCode } from '../roomCode'
import { roomMemory } from '../roomMemory'

/** Leaves the room: the cached room and preview are dropped, and the session is refetched (a guest's room ends with it). */
export function useLeaveRoom(code: string) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  return useMutation({
    mutationFn: async (): Promise<void> => {
      await api.POST('/api/rooms/{code}/leave', { params: { path: { code: key } } })
    },
    onSuccess: () => {
      roomMemory.forget(key) // a tap on Leave is not "away": coming back is a fresh join (ADR-0042)
      queryClient.removeQueries({ queryKey: queryKeys.rooms.detail(key) })
      void queryClient.invalidateQueries({ queryKey: queryKeys.rooms.preview(key) })
      void queryClient.invalidateQueries({ queryKey: queryKeys.auth.me })
    },
  })
}
