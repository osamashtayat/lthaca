import { Link } from 'react-router'
import { useUpdateUserFilm } from '@/features/library'
import { BookmarkIcon, MonoLabel, Poster, tmdbImageUrl } from '@/shared/ui'
import { useDismissRecommendation } from '../api/useDismissRecommendation'
import { useSaveRecommendation } from '../api/useSaveRecommendation'
import type { TasteRecommendation } from '../types'

const action =
  'inline-flex min-h-11 flex-1 items-center justify-center gap-1 rounded-full border-2 border-ink px-2 text-sm whitespace-nowrap font-extrabold tracking-tight disabled:opacity-50'

/**
 * One recommended film (ADR-0033): tap → the film page; Save toggles the watchlist, "Seen it" and "Not for me" tell the
 * server, which then leaves the film out of the list (the list refetches, so a fresh film fills the gap).
 */
export function RecommendationCard({ item }: { item: TasteRecommendation }) {
  const { film, match, because, onWatchlist: saved } = item
  const save = useSaveRecommendation()
  const update = useUpdateUserFilm(film.tmdbId)
  const dismiss = useDismissRecommendation()
  const leaving = update.isPending || update.isSuccess || dismiss.isPending

  function markSeen() {
    // Recommended films are never seen, liked or rated (api-contract §12), so the watchlist flag is the only one to keep.
    update.mutate({ liked: false, onWatchlist: saved, seen: true, rating: null })
  }

  return (
    <li className="flex flex-col gap-3 rounded-tile border-2 border-ink bg-cream p-3 shadow-hard" aria-busy={leaving}>
      <Link to={`/films/${film.tmdbId}`} className="flex flex-col gap-2.5 text-ink no-underline">
        <span className="flex gap-3">
          <Poster src={tmdbImageUrl(film.posterPath, 'w342')} alt={`${film.title} poster`} className="w-20 shrink-0" />
          <span className="flex min-w-0 flex-col gap-1.5">
            <span className="text-lg leading-tight font-extrabold tracking-tight">{film.title}</span>
            <MonoLabel>
              {film.releaseYear ?? '—'} · <span className="text-pink-text">{match}% match</span>
            </MonoLabel>
          </span>
        </span>
        {film.overview && <span className="line-clamp-3 text-sm text-ink">{film.overview}</span>}
        {because.length > 0 && (
          <span className="text-sm text-ink-muted">
            Because you loved {because.map((f) => f.title).join(', ')}
          </span>
        )}
      </Link>
      <div className="flex gap-2">
        <button type="button" aria-pressed={saved} onClick={() => save(film.tmdbId, !saved)} className={`${action} ${saved ? 'bg-ink text-cream' : 'bg-yellow text-ink'}`}>
          <BookmarkIcon size={16} filled={saved} />
          {saved ? 'Saved' : 'Save'}
        </button>
        <button type="button" disabled={leaving} onClick={markSeen} className={`${action} bg-cream text-ink`}>
          Seen it
        </button>
        <button type="button" disabled={leaving} onClick={() => dismiss.mutate(film.tmdbId)} className={`${action} bg-cream text-ink`}>
          Not for me
        </button>
      </div>
    </li>
  )
}
