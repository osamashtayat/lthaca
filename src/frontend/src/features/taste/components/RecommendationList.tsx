import { useEffect } from 'react'
import { Link } from 'react-router'
import { ApiError } from '@/shared/api'
import { ButtonLink, ErrorState, LoadingState } from '@/shared/ui'
import { useTasteRecommendations } from '../api/useTasteRecommendations'
import { RecommendationCard } from './RecommendationCard'

const isNotReady = (error: unknown) => error instanceof ApiError && error.code === 'taste.not_ready'

/** The server's picks for the caller, best first. `onNotReady`: readiness changed since the board was shown (422). */
export function RecommendationList({ onNotReady }: { onNotReady: () => void }) {
  const list = useTasteRecommendations()
  const notReady = list.isError && isNotReady(list.error)

  useEffect(() => {
    if (notReady) onNotReady()
  }, [notReady, onNotReady])

  if (list.isPending) return <LoadingState label="Finding films for you…" />
  if (list.isError) return <ErrorState error={list.error} onRetry={() => void list.refetch()} />

  if (list.data.items.length === 0) {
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

  return (
    <ul className="flex flex-col gap-4" aria-label="Recommended for you">
      {list.data.items.map((item) => (
        <RecommendationCard key={item.film.tmdbId} item={item} />
      ))}
    </ul>
  )
}
