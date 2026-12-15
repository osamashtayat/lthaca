import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef } from 'react'
import { useCurrentUser } from '@/features/auth'
import { notify } from '@/shared/notify'
import { queryKeys } from '@/shared/query'
import { normalizeRoomCode } from '../roomCode'
import { isRoomNotMember, roomMemory } from '../roomMemory'
import { useJoinRoom } from './useJoinRoom'
import { useRoom } from './useRoom'

export const AWAY_REJOINED_MESSAGE = "You were away, so you left the room. You're back in."

/**
 * ADR-0042: the server makes a member who stays away leave the room (no sign-out), and a join brings back the same
 * membership, votes kept, without a name. When a room the caller was in (this browser saw them as a member,
 * `roomMemory`, or their guest session names it) answers `room.not_member`, this joins once on their behalf and says so. A failure (full, closed)
 * leaves the screen to show the usual preview and message; a first visit still gets the join form.
 */
export function useRejoinAfterAway(code: string) {
  const key = normalizeRoomCode(code)
  const queryClient = useQueryClient()
  const room = useRoom(key)
  const session = useCurrentUser()
  const join = useJoinRoom(key)
  const tried = useRef(false)

  const wasMember =
    roomMemory.has(key) || (session.data?.kind === 'guest' && normalizeRoomCode(session.data.roomCode ?? '') === key)
  const away = room.isError && isRoomNotMember(room.error) && wasMember
  const closed = room.data?.status === 'closed'

  useEffect(() => {
    if (closed) roomMemory.forget(key)
    else if (room.isSuccess) roomMemory.remember(key)
  }, [room.isSuccess, closed, key])

  useEffect(() => {
    if (!away || tried.current) return
    tried.current = true // one try: no loop if the room is full or closed
    join.mutate(null, {
      onSuccess: () => {
        tried.current = false // a later absence gets its own try
        notify.success(AWAY_REJOINED_MESSAGE)
        // The join answer is the fresh room; votes, progress and the result may have moved on while away.
        for (const queryKey of [queryKeys.rooms.deck(key), queryKeys.rooms.progress(key), queryKeys.rooms.result(key)]) {
          void queryClient.invalidateQueries({ queryKey })
        }
      },
    })
  }, [away, join, key, queryClient])

  return { rejoining: away && !join.isError }
}
