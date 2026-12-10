import { useEffect, useRef } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { ApiError, toUserMessage, type ProblemCode } from '@/shared/api'
import { Button, ButtonLink, ErrorState, LoadingState, MonoLabel } from '@/shared/ui'
import { useStartOverRecommendations } from '../api/useStartOverRecommendations'
import { RECOMMENDATIONS_LIMIT, useTasteRecommendations } from '../api/useTasteRecommendations'
import { RecommendationCard } from './RecommendationCard'

const isCode = (error: unknown, code: ProblemCode) => error instanceof ApiError && error.code === code

type PagerState = {
  readonly pages: readonly (readonly number[])[]
  readonly index: number
}

const INITIAL_PAGER: PagerState = { pages: [[]], index: 0 }

const isPositiveInt = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value) && value > 0

function readPager(state: unknown): PagerState {
  if (!state || typeof state !== 'object') return INITIAL_PAGER
  const { pages, index } = state as { pages?: unknown; index?: unknown }
  if (!Array.isArray(pages) || pages.length === 0) return INITIAL_PAGER
  if (!pages.every((p) => Array.isArray(p) && p.every(isPositiveInt))) return INITIAL_PAGER
  if (typeof index !== 'number' || !Number.isInteger(index) || index < 0 || index >= pages.length) return INITIAL_PAGER
  return { pages: pages as readonly (readonly number[])[], index }
}

/**
 * The server's picks for the caller, best first. `onNotReady`: readiness changed since the board was shown (422).
 * "Show me others" (ADR-0036) skips the films shown so far for this visit only: each page's exclusion list lives in
 * this route's history state (so Back from a film restores the current page, while a fresh visit starts at page 1) and
 * goes to the server as `exclude`; nothing is stored. "Not for me" stays the permanent action.
 */
export function RecommendationList({ onNotReady }: { onNotReady: () => void }) {
  const location = useLocation()
  const navigate = useNavigate()
  const pager = readPager(location.state)
  const skipped = pager.pages[pager.index] ?? []
  const pageCount = pager.pages.length
  const isFirst = pager.index === 0
  const isLast = pager.index === pageCount - 1
  const list = useTasteRecommendations(RECOMMENDATIONS_LIMIT, skipped)
  const forgetPages = useStartOverRecommendations()
  const top = useRef<HTMLDivElement>(null)
  const notReady = list.isError && isCode(list.error, 'taste.not_ready')

  useEffect(() => {
    if (notReady) onNotReady()
  }, [notReady, onNotReady])

  const setPager = (next: PagerState | null) => {
    void navigate('.', { replace: true, state: next })
    top.current?.scrollIntoView?.({ block: 'start' })
  }
  const showOthers = (shown: readonly number[]) => {
    const pages = [...pager.pages, [...new Set([...skipped, ...shown])]]
    setPager({ pages, index: pages.length - 1 })
  }
  const goTo = (index: number) => setPager({ pages: pager.pages, index })
  const backFromEnd = () => setPager({ pages: pager.pages.slice(0, pager.index), index: pager.index - 1 })
  const startOver = () => {
    forgetPages()
    setPager(null)
  }

  return (
    <div ref={top} className="flex scroll-mt-24 flex-col gap-4">
      {list.isPending ? (
        <LoadingState label="Finding films for you…" />
      ) : list.isError && isCode(list.error, 'taste.too_many_excluded') ? (
        <EverythingShown onStartOver={startOver} onPrevious={!isFirst ? backFromEnd : undefined} message={toUserMessage(list.error)} />
      ) : list.isError ? (
        <ErrorState error={list.error} onRetry={() => void list.refetch()} />
      ) : list.data.items.length === 0 && skipped.length > 0 ? (
        <EverythingShown onStartOver={startOver} onPrevious={!isFirst ? backFromEnd : undefined} />
      ) : list.data.items.length === 0 ? (
        <StillLearning />
      ) : (
        <>
          <ul className="flex flex-col gap-4" aria-label="Recommended for you">
            {list.data.items.map((item) => (
              <RecommendationCard key={item.film.tmdbId} item={item} />
            ))}
          </ul>
          {pageCount === 1 ? (
            <Button variant="outline" className="self-center" onClick={() => showOthers(list.data.items.map((i) => i.film.tmdbId))}>
              Show me others
            </Button>
          ) : (
            <nav aria-label="Recommendation pages" className="flex flex-col items-center gap-2">
              <MonoLabel>
                Page {pager.index + 1} of {pageCount}
              </MonoLabel>
              <div className="flex w-full gap-2">
                <Button variant="outline" className="flex-1" disabled={isFirst} onClick={() => goTo(pager.index - 1)}>
                  Previous
                </Button>
                {isLast ? (
                  <Button variant="outline" className="flex-1" onClick={() => showOthers(list.data.items.map((i) => i.film.tmdbId))}>
                    Show me others
                  </Button>
                ) : (
                  <Button variant="outline" className="flex-1" onClick={() => goTo(pager.index + 1)}>
                    Next
                  </Button>
                )}
              </div>
            </nav>
          )}
        </>
      )}
    </div>
  )
}

const ALL_SHOWN = "We've shown you every film that fits your taste right now. Start over to see them again."

/** The end of "Show me others": nothing left after the exclusions, or (`message`) more than the server takes. */
function EverythingShown({
  onStartOver,
  onPrevious,
  message = ALL_SHOWN,
}: {
  onStartOver: () => void
  onPrevious?: () => void
  message?: string
}) {
  return (
    <div className="flex flex-col items-start gap-3 rounded-card border-2 border-dashed border-ink p-6">
      <h2 className="text-2xl font-extrabold tracking-tight">That&apos;s everything for now</h2>
      <p className="text-ink-muted">{message}</p>
      <div className="flex flex-wrap gap-2">
        {onPrevious && (
          <Button variant="outline" onClick={onPrevious}>
            Previous
          </Button>
        )}
        <Button onClick={onStartOver}>Start over</Button>
      </div>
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
