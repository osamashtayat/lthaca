import { Outlet, useParams } from 'react-router'
import { LoadingState } from '@/shared/ui'
import { useRejoinAfterAway } from '../api/useRejoinAfterAway'
import { useRoom } from '../api/useRoom'
import { useRoomLive } from '../api/useRoomLive'
import { normalizeRoomCode } from '../roomCode'

/**
 * Owns one persistent RoomHub connection across `/rooms/:code`, `/swipe`, and `/result` so moving between room stages
 * never tears down the WebSocket or triggers a reconnect refetch. Disconnects automatically once the room is closed.
 * A member the server took out of the room while they were away is brought back in first (ADR-0042).
 */
export function RoomLayout() {
  const { code = '' } = useParams()
  const key = normalizeRoomCode(code)
  const room = useRoom(key)
  const { rejoining } = useRejoinAfterAway(key)
  useRoomLive(key, room.isSuccess && room.data.status !== 'closed')
  if (rejoining) return <LoadingState label="Getting you back in…" />
  return <Outlet />
}
