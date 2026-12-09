import { Link, useParams } from 'react-router'
import { ApiError, toUserMessage } from '@/shared/api'
import { ButtonLink, ErrorState, LoadingState, MonoLabel } from '@/shared/ui'
import { useMoodPicks, useRefineMood } from '../api/useMoodPicks'
import { MoodPickCard } from '../components/MoodPickCard'
import { RefineBar } from '../components/RefineBar'
import type { MoodPicks, MoodTurn } from '../types'

/** Quiet notes for what the server did with the words; never the words themselves (ADR-0022). */
function notesFor(picks: MoodPicks, turn: MoodTurn): string[] {
  const notes: string[] = []
  if (turn.index === 1 && picks.mood.textUnavailable) notes.push("We couldn't read your words just now, so we went with your moods.")
  else if (turn.index === 1 && picks.mood.textIgnored) notes.push("We went with your moods: we couldn't find a mood in the words.")
  if (turn.feedbackIgnored) notes.push(turn.nudge ? 'We went with your tap: we couldn\'t use the words.' : "We couldn't use those words, so here's something different.")
  if (turn.reasonsUnavailable) notes.push("Here are our best matches. We couldn't add the why this time.")
  return notes
}

/**
 * "By mood — your picks" (ADR-0038): the current turn's 3 films with the reason for each, earlier turns folded above,
 * and the refine bar until the server says no more turns (`canRefine`). What a nudge or the words change is the
 * server's business; this screen only sends them.
 */
export function MoodPicksPage() {
  const moodId = String(useParams().moodId)
  const picks = useMoodPicks(moodId)
  const refine = useRefineMood(moodId)

  if (picks.isPending) return <LoadingState label="Finding your picks…" />
  if (picks.isError) {
    const notFound = picks.error instanceof ApiError && picks.error.code === 'mood.not_found'
    return (
      <section className="mx-auto flex max-w-sm flex-col items-start gap-4">
        <ErrorState error={picks.error} onRetry={notFound ? undefined : () => void picks.refetch()} />
        {notFound && (
          <ButtonLink to="/mood" variant="yellow">
            Start a new mood
          </ButtonLink>
        )}
      </section>
    )
  }

  const data = picks.data
  // Always ≥ 1 turn per the contract; an empty one falls through to "out of films" below.
  const current: MoodTurn = data.turns.at(-1) ?? { index: 1, nudge: null, feedbackIgnored: false, reasonsUnavailable: false, picks: [] }
  const earlier = data.turns.slice(0, -1)
  const earlierCount = earlier.reduce((n, t) => n + t.picks.length, 0)
  const refineError = refine.isError ? toUserMessage(refine.error) : undefined
  const wordsError = refine.error instanceof ApiError && refine.error.code === 'validation'

  return (
    <section className="mx-auto flex w-full max-w-md flex-col gap-5 pb-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-3xl font-extrabold tracking-tight">{current.index === 1 ? 'Your picks' : 'How about these?'}</h1>
        <MonoLabel>
          round {current.index} of {data.maxTurns}
        </MonoLabel>
      </div>

      {earlier.length > 0 && (
        <details className="rounded-card border-2 border-ink bg-cream px-4 py-2">
          <summary className="min-h-11 cursor-pointer content-center font-bold">Earlier picks ({earlierCount})</summary>
          <ul className="flex flex-col gap-1 pb-2">
            {earlier.flatMap((t) =>
              t.picks.map(({ film }) => (
                <li key={film.tmdbId}>
                  <Link to={`/films/${film.tmdbId}`} className="inline-flex min-h-11 items-center font-bold text-ink">
                    {film.title}
                  </Link>
                </li>
              )),
            )}
          </ul>
        </details>
      )}

      {notesFor(data, current).map((note) => (
        <p key={note} className="text-sm text-ink-muted">
          {note}
        </p>
      ))}

      {current.picks.length === 0 ? (
        <p className="font-bold">We&apos;re out of films for this mood. Try a new one.</p>
      ) : (
        <ol aria-label="Picks" className="flex flex-col gap-5" aria-busy={refine.isPending}>
          {current.picks.map((pick, index) => (
            <li key={pick.film.tmdbId}>
              <MoodPickCard pick={pick} position={index + 1} />
            </li>
          ))}
        </ol>
      )}

      {data.canRefine && current.picks.length > 0 ? (
        <RefineBar
          key={current.index}
          pending={refine.isPending}
          fieldError={wordsError ? refineError : undefined}
          error={wordsError ? undefined : refineError}
          onRefine={(r) => refine.mutate(r)}
        />
      ) : (
        <div className="flex flex-col items-start gap-3">
          {current.picks.length > 0 && <p className="font-bold">That&apos;s every round for this mood.</p>}
          <ButtonLink to="/mood" variant="yellow">
            Start a new mood
          </ButtonLink>
        </div>
      )}
    </section>
  )
}
