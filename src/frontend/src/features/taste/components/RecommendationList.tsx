import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError, toUserMessage, type ProblemCode } from '@/shared/api'
import { Button, ButtonLink, ErrorState, LoadingState } from '@/shared/ui'
import { useStartOverRecommendations } from '../api/useStartOverRecommendations'
import { RECOMMENDATIONS_LIMIT, useTasteRecommendations } from '../api/useTasteRecommendations'
import { RecommendationCard } from './RecommendationCard'

const isCode = (error: unknown, code: ProblemCode) => error instanceof ApiError && error.code === code

/**
 * The server's picks for the caller, best first. `onNotReady`: readiness changed since the board was shown (422).
 * "Show me others" (ADR-0036) skips the films shown so far for this visit only: the ids live in this component's state
 * (a reload starts over) and go to the server as `exclude`; nothing is stored. "Not for me" stays the permanent action.
 */
export function RecommendationList({ onNotReady }: { onNotReady: () => void }) {
  const [skipped, setSkipped] = useState<readonly number[]>([])
  const list = useTasteRecommendations(RECOMMENDATIONS_LIMIT, skipped)
  const forgetPages = useStartOverRecommendations()
  const top = useRef<HTMLDivElement>(null)
  const notReady = list.isError && isCode(list.error, 'taste.not_ready')

  useEffect(() => {
    if (notReady) onNotReady()
  }, [notReady, onNotReady])

  const showOthers = (shown: readonly number[]) => {
    setSkipped([...new Set([...skipped, ...shown])])
    top.current?.scrollIntoView?.({ block: 'start' })
  }
  const startOver = () => {
    forgetPages()
    setSkipped([])
  }

  return (
    <div ref={top} className="flex scroll-mt-24 flex-col gap-4">
      {list.isPending ? (
        <LoadingState label="Finding films for you…" />
      ) : list.isError && isCode(list.error, 'taste.too_many_excluded') ? (
        <EverythingShown onStartOver={startOver} message={toUserMessage(list.error)} />
      ) : list.isError ? (
        <ErrorState error={list.error} onRetry={() => void list.refetch()} />
      ) : list.data.items.length === 0 && skipped.length > 0 ? (
        <EverythingShown onStartOver={startOver} />
      ) : list.data.items.length === 0 ? (
        <StillLearning />
      ) : (
        <>
          <ul className="flex flex-col gap-4" aria-label="Recommended for you">
            {list.data.items.map((item) => (
              <RecommendationCard key={item.film.tmdbId} item={item} />
            ))}
          </ul>
          <Button variant="outline" className="self-center" onClick={() => showOthers(list.data.items.map((i) => i.film.tmdbId))}>
            Show me others
          </Button>
        </>
      )}
    </div>
  )
}

const ALL_SHOWN = "We've shown you every film that fits your taste right now. Start over to see them again."

/** The end of "Show me others": nothing left after the exclusions, or (`message`) more than the server takes. */
function EverythingShown({ onStartOver, message = ALL_SHOWN }: { onStartOver: () => void; message?: string }) {
  return (
    <div className="flex flex-col items-start gap-3 rounded-card border-2 border-dashed border-ink p-6">
      <h2 className="text-2xl font-extrabold tracking-tight">That&apos;s everything for now</h2>
      <p className="text-ink-muted">{message}</p>
      <Button onClick={onStartOver}>Start over</Button>
    </div>
  )
}

function StillLearning() {
  return (
    <div className="flex flex-col items-start gap-3 rounded-card border-2 border-dashed border-ink p-6">
      <h2 className="text-2xl font-extrabold tracking-tight">Still learning your taste</h2>
      <p className="text-ink-muted">We can&apos;t match your films to the catalog yet. Import more of your history or like a few more films.</p>
      <ButtonLink to="/import">Import from Letterboxd</ButtonLink>
      <Link to="/browse" className="inline-flex min-h-11 items-center font-bold text-pink-text">
        Or browse films to like
      </Link>
    </div>
  )
}
