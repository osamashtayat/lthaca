import type { ReactNode } from 'react'
import { isUser, useCurrentUser, useEnsureSession } from '@/features/auth'
import { useUpdateUserFilm, useUserFilm, type UserFilmState } from '@/features/library'
import { notify } from '@/shared/notify'
import { BookmarkIcon, CheckIcon, HeartIcon, MonoLabel, PlayIcon, StubRating, ToggleChip } from '@/shared/ui'

const UNTOUCHED: UserFilmState = { liked: false, onWatchlist: false, seen: false, rating: null }

/**
 * Like / Saved / Seen it / Trailer and "Your rating". Users (anonymous ones included) change their library state
 * (optimistic PUT). A visitor gets an anonymous session first (ADR-0039) and the change goes through; a room guest gets
 * the server's 409 `auth.guest_session` as a toast.
 */
export function FilmActions({ tmdbId, onTrailer }: { tmdbId: number; onTrailer: () => void }) {
  const session = useCurrentUser()
  const signedIn = isUser(session.data)
  const state = useUserFilm(tmdbId, signedIn)
  const update = useUpdateUserFilm(tmdbId)
  const ensure = useEnsureSession()

  const current = state.data ?? UNTOUCHED
  // Until the saved state is known (or while it failed to load) a write would overwrite it blindly. A visitor acts only
  // once the session check answered "none", so the new anonymous user's library is known to be empty.
  const ready = signedIn ? state.isSuccess : session.isSuccess && !ensure.isPending

  /** Runs `change` for a user; anyone else gets a session first. A new anonymous user starts with an empty library. */
  const act = (change: (s: UserFilmState) => UserFilmState) => {
    if (signedIn) {
      update.mutate(change(current))
      return
    }
    ensure.mutate(undefined, {
      onSuccess: () => update.mutate(change(UNTOUCHED)),
      onError: (error) => notify.apiError(error),
    })
  }

  const toggles: { label: string; icon: ReactNode; on: boolean; change: (s: UserFilmState) => UserFilmState }[] = [
    { label: 'Like', icon: <HeartIcon filled={current.liked} />, on: current.liked, change: (s) => ({ ...s, liked: !s.liked }) },
    { label: 'Saved', icon: <BookmarkIcon filled={current.onWatchlist} />, on: current.onWatchlist, change: (s) => ({ ...s, onWatchlist: !s.onWatchlist }) },
    {
      label: 'Seen it',
      icon: <CheckIcon />,
      on: current.seen,
      // A rating implies seen (api-contract §7), so un-seeing a film also clears its rating.
      change: (s) => ({ ...s, seen: !s.seen, rating: s.seen ? null : s.rating }),
    },
  ]

  return (
    <>
      <div className="flex flex-wrap gap-2">
        {toggles.map((t) => (
          <ToggleChip key={t.label} selected={t.on} disabled={!ready} onClick={() => act(t.change)} className="gap-1.5 disabled:opacity-50">
            {t.icon}
            {t.label}
          </ToggleChip>
        ))}
        <button
          type="button"
          onClick={onTrailer}
          className="inline-flex min-h-11 items-center gap-1.5 rounded-full border-2 border-ink bg-yellow px-3.5 text-sm font-bold text-ink"
        >
          <PlayIcon />
          Trailer
        </button>
      </div>

      <section className="flex flex-col gap-2">
        <MonoLabel>Your rating</MonoLabel>
        <StubRating
          label="Your rating"
          value={current.rating}
          disabled={!ready}
          onChange={(rating) => act((s) => ({ ...s, seen: true, rating }))}
        />
      </section>
    </>
  )
}
