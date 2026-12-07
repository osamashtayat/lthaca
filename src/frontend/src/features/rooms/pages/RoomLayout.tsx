import { Outlet, useParams } from 'react-router'
import { useRoom } from '../api/useRoom'
import { useRoomLive } from '../api/useRoomLive'
import { normalizeRoomCode } from '../roomCode'

/**
 * Owns one persistent RoomHub connection across `/rooms/:code`, `/swipe`, and `/result` so moving between room stages
 * never tears down the WebSocket or triggers a reconnect refetch. Disconnects automatically once the room is closed.
 */
export function RoomLayout() {
  const { code = '' } = useParams()
  const key = normalizeRoomCode(code)
  const room = useRoom(key)
  useRoomLive(key, room.isSuccess && room.data.status !== 'closed')
  return <Outlet />
}
