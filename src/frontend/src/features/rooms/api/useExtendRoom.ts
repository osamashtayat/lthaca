import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import { normalizeRoomCode } from '../roomCode'
import type { Room } from '../types'

/** Host only: extends a close-call result by 15 cards (up to 30) and moves the room back to `swiping` (ADR-0034). */
export function useExtendRoom(code: string) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  return useMutation({
    mutationFn: async (): Promise<Room> => {
      const { data } = await api.POST('/api/rooms/{code}/extend', { params: { path: { code: key } } })
      return requireData(data)
    },
    onSuccess: (room) => {
      queryClient.setQueryData(queryKeys.rooms.detail(key), room)
      // The server cleared the round-1 result; drop it so a later decision fetches fresh picks.
      queryClient.removeQueries({ queryKey: queryKeys.rooms.result(key) })
      void queryClient.invalidateQueries({ queryKey: queryKeys.rooms.deck(key) })
      void queryClient.invalidateQueries({ queryKey: queryKeys.rooms.progress(key) })
    },
    onError: () => void queryClient.invalidateQueries({ queryKey: queryKeys.rooms.detail(key), exact: true }),
  })
}
