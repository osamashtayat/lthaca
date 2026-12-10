import { useState } from 'react'
import { Link, Navigate, useParams } from 'react-router'
import { isAccount, useCurrentUser } from '@/features/auth'
import { ApiError, toUserMessage } from '@/shared/api'
import { ErrorState, LoadingState } from '@/shared/ui'
import { useRoom } from '../api/useRoom'
import { JoinRoom } from '../components/JoinRoom'
import { Lobby } from '../components/Lobby'
import { MoodStep } from '../components/MoodStep'
import { TasteStep } from '../components/TasteStep'
import { normalizeRoomCode } from '../roomCode'

/** The caller is simply not in this room (yet): no session, or a session that belongs to someone else's room. */
const isNotMember = (error: unknown) => error instanceof ApiError && (error.status === 401 || error.code === 'room.not_member')

/**
 * `/rooms/:code` — the way in and the lobby. A member sees the lobby (live), anyone else the preview with a join form.
 * Once the host starts, the screen hands over to the swipe route (FE-11), or straight to the result in a taste room
 * (ADR-0035: `status: result`, from the start answer or `roomMatched`); a closed room ends here.
 */
export function RoomPage() {
  const { code = '' } = useParams()
  const key = normalizeRoomCode(code)
  const session = useCurrentUser()
  const room = useRoom(key)
  // Kept here only: the server tells the member once (api-contract §6), so a reload deliberately forgets the note.
  const [textIgnored, setTextIgnored] = useState(false)
  const [skipped, setSkipped] = useState(false)

  if (room.isPending || session.isPending) return <LoadingState label="Opening the room…" />
  if (room.isError && isNotMember(room.error)) return <JoinRoom code={key} isAccount={isAccount(session.data)} />
  if (room.isError) return <ErrorState error={room.error} onRetry={() => void room.refetch()} />

  const { status } = room.data
  if (status === 'swiping') return <Navigate to={`/rooms/${encodeURIComponent(room.data.code)}/swipe`} replace />
  if (status === 'result') return <Navigate to={`/rooms/${encodeURIComponent(room.data.code)}/result`} replace />
  if (status === 'closed') {
    return (
      <div role="alert" className="mx-auto flex w-full max-w-md flex-col gap-3">
        <p className="font-bold">{toUserMessage(new ApiError({ status: 409, code: 'room.closed' }))}</p>
        <Link to="/" className="font-bold text-pink-text underline">
          Back to Tonight
        </Link>
      </div>
    )
  }
  // Mood rooms ask each member for their vibe first (FE-10); once ready, or when a host skips ahead, the lobby shows.
  if (room.data.mode === 'mood' && !room.data.me.isReady && !skipped) {
    return <MoodStep room={room.data} onReady={setTextIgnored} onSkip={room.data.me.isHost ? () => setSkipped(true) : undefined} />
  }
  // Taste rooms (ADR-0029): a member the server has too little taste for picks films first; anyone may skip to the lobby
  // (the host can start without them) and come back to the picker from there.
  if (room.data.mode === 'taste' && !room.data.me.isReady && !skipped) {
    return <TasteStep room={room.data} onSkip={() => setSkipped(true)} />
  }
  return (
    <Lobby
      room={room.data}
      textIgnored={textIgnored}
      onAddTaste={room.data.mode === 'taste' ? () => setSkipped(false) : undefined}
    />
  )
}
