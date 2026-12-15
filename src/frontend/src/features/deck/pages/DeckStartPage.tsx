import { useEffect, useMemo, useRef } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { ErrorState, LoadingState } from '@/shared/ui'
import { useCreateDeck } from '../api/useCreateDeck'
import { hasQuickFilters, quickFiltersFromParams } from '../quickFilters'

/**
 * `/deck`: starts a "Just swipe" deck and moves on to `/deck/:deckId`. Visiting it is the whole interaction. Quick filters
 * come from the URL (`?runtime=…&decade=…&language=…&genre=…`, FE-37), so a shared or reloaded link starts the same deck.
 */
export function DeckStartPage() {
  const create = useCreateDeck()
  const startedFor = useRef<object | null>(null)
  const query = useSearchParams()[0].toString()
  const request = useMemo(() => {
    const filters = quickFiltersFromParams(new URLSearchParams(query))
    return { source: 'justSwipe' as const, mood: null, filters: hasQuickFilters(filters) ? filters : null }
  }, [query])

  useEffect(() => {
    // Once per visit and per set of filters (StrictMode runs effects twice in dev; "Clear filters" below changes the URL
    // without leaving this page); "Try again" starts a fresh attempt.
    if (startedFor.current === request) return
    startedFor.current = request
    create.mutate(request)
  }, [create, request])

  if (create.isSuccess) return <Navigate to={`/deck/${create.data.id}`} replace />
  if (create.isError) {
    return (
      <div className="flex flex-col items-start gap-3">
        <ErrorState error={create.error} onRetry={() => create.mutate(request)} />
        {request.filters && (
          // A shared or edited link can carry a filter the catalog doesn't have (400): offer the plain deck.
          <Link to="/deck" className="inline-flex min-h-11 items-center font-bold text-pink-text">
            Clear filters
          </Link>
        )}
      </div>
    )
  }
  return <LoadingState label="Shuffling the deck…" />
}
