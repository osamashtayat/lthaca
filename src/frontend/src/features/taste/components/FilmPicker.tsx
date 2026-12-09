import { useDeferredValue, useState } from 'react'
import type { ReactNode } from 'react'
import { toUserMessage } from '@/shared/api'
import { Button, CheckIcon, ErrorState, LoadingState, MonoLabel, Poster, TextField, tmdbImageUrl } from '@/shared/ui'
import { usePickerFilms } from '../api/usePickerFilms'
import { canSubmitPicks, PICKS_MAX, PICKS_MIN, pickCounter } from '../pickLimits'
import type { PickerFilm } from '../types'

type FilmPickerProps = {
  /** Shown above the search: the screen's heading and why it asks. */
  intro: ReactNode
  submitLabel: string
  onSubmit: (tmdbIds: number[]) => void
  isPending: boolean
  /** The last submit's error (a 400/404/409 from the server), shown above the button. */
  error: unknown
  /** A way out under the submit button ("Skip for now", "Back"). */
  footer?: ReactNode
}

/**
 * "Pick 10–20 films you love" (ADR-0029): search or browse our catalog, tap posters to pick, submit at 10–20. Used solo
 * (`/taste/pick`) and in a taste room's lobby; the caller decides where the picks go. Picks stay listed while searching.
 */
export function FilmPicker({ intro, submitLabel, onSubmit, isPending, error, footer }: FilmPickerProps) {
  const [search, setSearch] = useState('')
  const [picked, setPicked] = useState<PickerFilm[]>([])
  const films = usePickerFilms(useDeferredValue(search))
  const full = picked.length >= PICKS_MAX
  const isPicked = (tmdbId: number) => picked.some((f) => f.tmdbId === tmdbId)

  function toggle(film: PickerFilm) {
    setPicked((current) =>
      current.some((f) => f.tmdbId === film.tmdbId)
        ? current.filter((f) => f.tmdbId !== film.tmdbId)
        : current.length >= PICKS_MAX
          ? current
          : [...current, film],
    )
  }

  const tile = (film: PickerFilm) => {
    const selected = isPicked(film.tmdbId)
    return (
      <li key={film.tmdbId}>
        <button
          type="button"
          aria-pressed={selected}
          aria-label={`${film.title}${film.releaseYear ? ` (${film.releaseYear})` : ''}`}
          disabled={isPending || (full && !selected)}
          onClick={() => toggle(film)}
          className="relative flex w-full flex-col gap-1 text-left disabled:opacity-50"
        >
          <Poster
            src={tmdbImageUrl(film.posterPath, 'w342')}
            alt=""
            className={selected ? 'shadow-hard-yellow outline-4 outline-offset-[-4px] outline-yellow' : ''}
          />
          {selected && (
            <span className="absolute top-1.5 right-1.5 flex size-7 items-center justify-center rounded-full border-2 border-ink bg-yellow text-ink">
              <CheckIcon size={16} />
            </span>
          )}
          <span className="line-clamp-2 text-sm leading-tight font-bold">{film.title}</span>
        </button>
      </li>
    )
  }

  const notPicked = films.data?.filter((f) => !isPicked(f.tmdbId)) ?? []

  return (
    <section className="mx-auto flex w-full max-w-md flex-col gap-6 pb-6">
      {intro}

      <TextField
        label="Search films"
        type="search"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        placeholder="Title"
        maxLength={100}
        autoComplete="off"
      />

      {picked.length > 0 && (
        <div className="flex flex-col gap-2">
          <MonoLabel id="picked-heading">Your picks</MonoLabel>
          <ul aria-labelledby="picked-heading" className="grid grid-cols-3 gap-3">
            {picked.map(tile)}
          </ul>
        </div>
      )}

      <div className="flex flex-col gap-2">
        <MonoLabel id="films-heading">{search.trim() ? 'Matching films' : 'Popular films'}</MonoLabel>
        {films.isPending ? (
          <LoadingState label="Finding films…" />
        ) : films.isError ? (
          <ErrorState error={films.error} onRetry={() => void films.refetch()} />
        ) : notPicked.length === 0 ? (
          <p className="text-ink-muted">{search.trim() ? 'No films match that title.' : 'Nothing more to show.'}</p>
        ) : (
          <ul aria-labelledby="films-heading" className="grid grid-cols-3 gap-3">
            {notPicked.map(tile)}
          </ul>
        )}
      </div>

      {footer}

      {/* Sticky, not fixed: it rides along while picking and lets go at the section's end, so the footer stays reachable. */}
      <div className="sticky bottom-0 z-10 border-t-2 border-ink bg-cream pt-3 pb-[max(0.75rem,env(safe-area-inset-bottom))]">
        <div className="flex w-full flex-col gap-2">
          {error != null && (
            <p role="alert" className="text-sm font-bold text-pink-text">
              {toUserMessage(error)}
            </p>
          )}
          <div className="flex items-center gap-3">
            <p aria-live="polite" className="font-mono text-sm font-bold uppercase tracking-[0.12em]">
              <span className="sr-only">Picked </span>
              {pickCounter(picked.length)}
            </p>
            <Button
              size="lg"
              className="flex-1"
              disabled={isPending || !canSubmitPicks(picked.length)}
              onClick={() => onSubmit(picked.map((f) => f.tmdbId))}
            >
              {isPending ? 'Saving…' : submitLabel}
            </Button>
          </div>
          {picked.length < PICKS_MIN && (
            <p className="text-xs text-ink-muted">Pick at least {PICKS_MIN} films, up to {PICKS_MAX}.</p>
          )}
        </div>
      </div>
    </section>
  )
}
