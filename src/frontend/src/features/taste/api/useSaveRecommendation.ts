import { useQueryClient } from '@tanstack/react-query'
import { useWatchlist } from '@/features/library'
import { queryKeys } from '@/shared/query'
import type { TasteRecommendations } from '../types'

/**
 * Save on a recommendation card: the watchlist `PUT`/`DELETE` (§7) through the library hook, with the card's
 * `onWatchlist` patched in the cached lists at once and put back if the call fails (the toast is `useWatchlist`'s).
 */
export function useSaveRecommendation() {
  const queryClient = useQueryClient()
  const watchlist = useWatchlist()

  const patch = (tmdbId: number, onWatchlist: boolean) =>
    queryClient.setQueriesData<TasteRecommendations>({ queryKey: queryKeys.taste.recommendationsAll }, (list) =>
      list && { items: list.items.map((i) => (i.film.tmdbId === tmdbId ? { ...i, onWatchlist } : i)) },
    )

  return (tmdbId: number, on: boolean) => {
    patch(tmdbId, on)
    watchlist.mutate({ tmdbId, on }, { onError: () => patch(tmdbId, !on) })
  }
}
