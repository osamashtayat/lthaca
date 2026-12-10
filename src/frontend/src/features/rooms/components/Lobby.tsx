import { useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router'
import { toUserMessage } from '@/shared/api'
import { notify } from '@/shared/notify'
import { Button, CheckIcon, MonoLabel, ShareIcon, shareOrCopy, TicketCard } from '@/shared/ui'
import { useLeaveRoom } from '../api/useLeaveRoom'
import { useStartRoom } from '../api/useStartRoom'
import { MODE_LABEL, notReadyNames, readyCount } from '../roomCode'
import type { Room } from '../types'

const COPIED_RESET_MS = 2000

/** "Group — lobby": the ticket with the code, who is here and ready, and the host's start button. The server enforces host-only actions. */
export function Lobby({
  room,
  textIgnored = false,
  onAddTaste,
}: {
  room: Room
  textIgnored?: boolean
  /** Taste rooms (ADR-0029): reopens the film picker for a member who isn't ready yet. */
  onAddTaste?: (() => void) | undefined
}) {
  const navigate = useNavigate()
  const missing = room.mode === 'taste' ? notReadyNames(room.members) : []
  const start = useStartRoom(room.code)
  const leave = useLeaveRoom(room.code)
  const host = room.members.find((m) => m.isHost)
  const [copied, setCopied] = useState(false)
  const copiedTimer = useRef<ReturnType<typeof setTimeout> | null>(null)

  useEffect(
    () => () => {
      if (copiedTimer.current) clearTimeout(copiedTimer.current)
    },
    [],
  )

  async function onInvite() {
    const url = `${window.location.origin}/rooms/${encodeURIComponent(room.code)}`
    // Pass only `title` and `url` (no `text`): OS share sheets concatenate `url + " " + text` on Copy, breaking the link.
    const outcome = await shareOrCopy({ title: room.name, url })
    if (outcome === 'copied') {
      notify.success('Link copied')
      setCopied(true)
      if (copiedTimer.current) clearTimeout(copiedTimer.current)
      copiedTimer.current = setTimeout(() => setCopied(false), COPIED_RESET_MS)
    } else if (outcome === 'failed') {
      notify.error("Couldn't copy the link. Share the room code instead.")
    }
  }

  return (
    <div className="mx-auto flex w-full max-w-md flex-col gap-6 pb-6">
      <TicketCard stubLabel="ROOM CODE" stubValue={room.code}>
        <div className="flex flex-col gap-2">
          <MonoLabel>{MODE_LABEL[room.mode]}</MonoLabel>
          <h1 className="text-3xl font-extrabold tracking-tight">{room.name}</h1>
          {room.deckSize > 0 && <p className="text-ink-muted">{room.deckSize} films to swipe</p>}
        </div>
      </TicketCard>

      {textIgnored && (
        // ADR-0022: a quiet note, never a toast, and it never repeats what the member typed.
        <p className="font-mono text-xs tracking-[0.12em] text-ink-muted">
          We went with your moods; we couldn&apos;t make sense of the text.
        </p>
      )}

      {onAddTaste && !room.me.isReady && (
        <div className="flex flex-col gap-3 rounded-tile border-2 border-ink bg-beige p-4">
          <p className="font-bold">Your taste isn&apos;t in the blend yet.</p>
          <p className="text-sm text-ink-muted">Pick a few films you love and the group&apos;s picks will count you in.</p>
          <Button variant="ink" onClick={onAddTaste} className="w-full">
            Pick films you love
          </Button>
        </div>
      )}

      <Button variant="yellow" onClick={() => void onInvite()} className="w-full">
        {copied ? (
          <>
            <CheckIcon /> Link copied
          </>
        ) : (
          <>
            <ShareIcon /> Invite friends
          </>
        )}
      </Button>

      <section aria-labelledby="members-heading" className="flex flex-col gap-3">
        <MonoLabel>
          <span id="members-heading">
            Here now · {room.members.length} of {room.maxMembers}
          </span>
        </MonoLabel>
        <ul className="flex flex-col gap-2">
          {room.members.map((member) => (
            <li
              key={member.id}
              className="flex min-h-12 items-center justify-between gap-3 rounded-control border-2 border-ink bg-cream px-4"
            >
              <span className="font-bold">
                {member.displayName}
                {member.id === room.me.id && <span className="font-normal text-ink-muted"> (you)</span>}
              </span>
              <span className="flex items-center gap-2">
                {member.isHost && <MonoLabel>Host</MonoLabel>}
                {member.kind === 'guest' && <MonoLabel>Guest</MonoLabel>}
                <span
                  className={`rounded-full border-2 border-ink px-2 py-0.5 font-mono text-xs uppercase ${member.isReady ? 'bg-yellow' : 'bg-beige'}`}
                >
                  {member.isReady ? 'Ready' : 'Waiting'}
                </span>
              </span>
            </li>
          ))}
        </ul>
      </section>

      {room.me.isHost && missing.length > 0 && (
        // ADR-0029: the host sees who the blend leaves out before starting; counted from `isReady` only.
        <p className="text-sm text-ink-muted">
          <span className="font-bold text-ink">Not in the blend yet:</span> {missing.join(', ')}. You can start without
          them, or wait while they pick films.
        </p>
      )}

      {start.isError && (
        <p role="alert" className="font-bold text-pink-text">
          {toUserMessage(start.error)}
        </p>
      )}

      {room.me.isHost ? (
        <Button size="lg" disabled={start.isPending} onClick={() => start.mutate()} className="w-full">
          {start.isPending ? 'Starting…' : `${room.mode === 'taste' ? 'Find our film' : 'Start swiping'} · ${readyCount(room.members)}`}
        </Button>
      ) : (
        <p className="text-center text-ink-muted">
          Waiting for {host?.displayName ?? 'the host'} to start · {readyCount(room.members)}
        </p>
      )}

      <Button
        variant="outline"
        disabled={leave.isPending}
        onClick={() => leave.mutate(undefined, { onSuccess: () => void navigate('/', { replace: true }), onError: notify.apiError })}
        className="w-full"
      >
        Leave room
      </Button>
    </div>
  )
}
