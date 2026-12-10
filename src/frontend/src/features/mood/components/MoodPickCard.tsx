import { Link } from 'react-router'
import { filmFacts } from '@/features/films'
import { Poster, TicketCard, tmdbImageUrl } from '@/shared/ui'
import type { MoodTurn } from '../types'

type Pick = MoodTurn['picks'][number]

/** One pick: poster, title (opens the film), year · runtime, and the server's reason when there is one. */
export function MoodPickCard({ pick, position }: { pick: Pick; position: number }) {
  const { film, reason } = pick
  return (
    <TicketCard stubLabel={`PICK ${position}`} stubValue={String(position)}>
      <div className="flex gap-4">
        <Poster src={tmdbImageUrl(film.posterPath, 'w342')} alt={`${film.title} poster`} className="w-24 shrink-0" />
        <div className="flex min-w-0 flex-col gap-1">
          <h3 className="text-xl leading-tight font-extrabold tracking-tight">
            <Link to={`/films/${film.tmdbId}`} className="text-ink no-underline">
              {film.title}
            </Link>
          </h3>
          <p className="font-mono text-xs text-ink-muted">{filmFacts(film, { genres: 0, score: false })}</p>
          {reason && <p className="text-sm">{reason}</p>}
        </div>
      </div>
    </TicketCard>
  )
}
