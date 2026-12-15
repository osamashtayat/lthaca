import { Link, Navigate, useNavigate, useParams } from 'react-router'
import { ApiError, toUserMessage } from '@/shared/api'
import { notify } from '@/shared/notify'
import { Button, ErrorState, LoadingState, MonoLabel, Poster, TicketCard, tmdbImageUrl } from '@/shared/ui'
import { useExtendRoom } from '../api/useExtendRoom'
import { useRoom } from '../api/useRoom'
import { useRoomResult } from '../api/useRoomResult'
import { ShareResult } from '../components/ShareResult'
import { normalizeRoomCode } from '../roomCode'
import { isNotInRoom } from '../roomMemory'
import type { RoomMember, RoomPick, RoomResult } from '../types'

const namesOf = (ids: readonly string[], members: readonly RoomMember[]) =>
  ids.map((id) => members.find((m) => m.id === id)?.displayName ?? 'Someone who left')

/** "Omar, Lina and Noor" */
const list = (names: string[]) => (names.length > 1 ? `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}` : (names[0] ?? ''))

function PickDetails({ pick, members }: { pick: RoomPick; members: readonly RoomMember[] }) {
  const yes = namesOf(pick.yes, members)
  const seen = namesOf(pick.seen, members)
  return (
    <ul className="flex flex-col gap-1 text-sm text-ink-muted">
      {yes.length > 0 && <li>{`${list(yes)} want${yes.length === 1 ? 's' : ''} to watch it`}</li>}
      {seen.map((name) => (
        <li key={name}>{`${name} passed: they've seen it`}</li>
      ))}
      {/* A7: only how many said no, never who. */}
      {pick.noCount > 0 && <li>{`${pick.noCount} said no`}</li>}
    </ul>
  )
}

/** A blend pick (ADR-0035): how close it is to the room's pooled taste and the pooled films behind it, never whose. No votes. */
function BlendDetails({ pick }: { pick: RoomPick }) {
  return (
    <>
      {pick.match != null && (
        <MonoLabel>
          <span className="text-pink-text">{pick.match}% group match</span>
        </MonoLabel>
      )}
      {pick.because.length > 0 && (
        <p className="text-sm text-ink-muted">Because the group loved {list(pick.because.map((f) => f.title))}</p>
      )}
    </>
  )
}

function ResultHeading({ kind }: { kind: RoomResult['kind'] }) {
  if (kind === 'match') {
    // The one "big moment": Shrikhand is allowed here.
    return <h1 className="font-display text-5xl leading-tight">It&apos;s a match!</h1>
  }
  return kind === 'blend' ? (
    <>
      <h1 className="text-4xl font-extrabold tracking-tight">Your group&apos;s picks</h1>
      <p className="text-ink-muted">Films for all of your favourites together.</p>
    </>
  ) : (
    <>
      <h1 className="text-4xl font-extrabold tracking-tight">Close call</h1>
      <p className="text-ink-muted">No film got everyone, so here are the best fits.</p>
    </>
  )
}

/**
 * "It's a match" (everyone said yes: one film, a big moment), "Close call" (the best compromise, up to three films
 * with who said yes or has seen it and only the number of noes) or a taste room's blend (up to three films with the
 * group match and "because", no votes; ADR-0035). The server decides which; this renders it.
 */
export function RoomResultPage() {
  const { code = '' } = useParams()
  const key = normalizeRoomCode(code)
  const navigate = useNavigate()
  const room = useRoom(key)
  const result = useRoomResult(key, room.data?.status === 'result')
  const extend = useExtendRoom(key)

  if (room.isPending) return <LoadingState label="Opening the room…" />
  if (room.isError && isNotInRoom(room.error)) {
    return <Navigate to={`/rooms/${encodeURIComponent(key)}`} replace /> // not in this room (yet): the join page
  }
  if (room.isError) return <ErrorState error={room.error} onRetry={() => void room.refetch()} />
  const base = `/rooms/${encodeURIComponent(room.data.code)}`
  if (room.data.status === 'lobby') return <Navigate to={base} replace />
  if (room.data.status === 'swiping') return <Navigate to={`${base}/swipe`} replace />
  if (room.data.status === 'closed') {
    return (
      <div role="alert" className="mx-auto flex w-full max-w-md flex-col gap-3">
        <p className="font-bold">{toUserMessage(new ApiError({ status: 409, code: 'room.closed' }))}</p>
        <Link to="/" className="font-bold text-pink-text underline">
          Back to Tonight
        </Link>
      </div>
    )
  }
  if (result.isPending) return <LoadingState label="Counting the votes…" />
  if (result.isError) return <ErrorState error={result.error} onRetry={() => void result.refetch()} />

  const { kind, picks, canExtend } = result.data
  const members = room.data.members

  return (
    <section className="mx-auto flex w-full max-w-md flex-col gap-6 pb-6 lg:max-w-3xl">
      <div className="flex flex-col gap-2">
        <MonoLabel>{room.data.name}</MonoLabel>
        <ResultHeading kind={kind} />
      </div>

      {picks.length === 0 ? (
        <p className="text-ink-muted">
          {kind === 'blend' ? "Nobody's films were in the blend, so there's nothing to pick from yet." : 'Nobody said yes to anything this time.'}
        </p>
      ) : (
        <ol className="flex flex-col gap-6 lg:grid lg:grid-cols-3">
          {picks.map((pick) => (
            <li key={pick.film.tmdbId} className={kind === 'match' ? 'lg:col-span-3' : ''}>
              <TicketCard stubLabel={kind === 'match' ? 'ADMIT ALL' : `PICK ${pick.rank}`} stubValue={String(pick.rank)}>
                <div className="flex gap-4">
                  <Poster src={tmdbImageUrl(pick.film.posterPath, 'w342')} alt={`${pick.film.title} poster`} className="w-24 shrink-0" />
                  <div className="flex flex-col gap-2">
                    <h2 className="text-2xl leading-tight font-extrabold tracking-tight">
                      <Link to={`/films/${pick.film.tmdbId}`} className="no-underline">
                        {pick.film.title}
                      </Link>
                    </h2>
                    <MonoLabel>{[pick.film.releaseYear, pick.film.runtimeMinutes ? `${pick.film.runtimeMinutes} min` : null].filter(Boolean).join(' · ')}</MonoLabel>
                    {kind === 'blend' ? (
                      <BlendDetails pick={pick} />
                    ) : pick.source === 'recommended' ? (
                      <>
                        <MonoLabel>
                          <span className="text-pink-text">Recommended for your group</span>
                        </MonoLabel>
                        {pick.reason && <p className="text-sm text-ink">{pick.reason}</p>}
                      </>
                    ) : (
                      <>
                        {pick.reason && <p className="text-sm text-ink">{pick.reason}</p>}
                        <PickDetails pick={pick} members={members} />
                      </>
                    )}
                  </div>
                </div>
              </TicketCard>
            </li>
          ))}
        </ol>
      )}

      {picks.length > 0 && (
        <div className="flex flex-col items-start">
          <ShareResult result={result.data} />
        </div>
      )}

      {canExtend && (
        <div className="flex flex-col items-start gap-2">
          {room.data.me.isHost ? (
            <Button
              disabled={extend.isPending}
              onClick={() => extend.mutate(undefined, { onSuccess: () => void navigate(`${base}/swipe`), onError: notify.apiError })}
            >
              Swipe 15 more
            </Button>
          ) : (
            <p className="text-sm text-ink-muted">The host can deal 15 more</p>
          )}
        </div>
      )}

      <Link to="/" className="inline-flex min-h-11 items-center font-bold text-pink-text">
        Back to Tonight
      </Link>
    </section>
  )
}
