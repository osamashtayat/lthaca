import type { RoomResult } from './types'

export type ResultCardFormat = 'story' | 'square'

export type ResultCardFilm = { title: string; year: number | null; posterPath: string | null }

/**
 * What a shareable result card shows (ADR-0043): a headline and up to three films. Built only from the films, so no
 * member names, vote counts or room name can ever reach the picture.
 */
export type ResultCardContent = { kind: 'match' | 'top'; headline: string; films: ResultCardFilm[] }

export function resultCardContent(result: Pick<RoomResult, 'kind' | 'picks'>): ResultCardContent | null {
  const films = result.picks.slice(0, 3).map(({ film }) => ({ title: film.title, year: film.releaseYear, posterPath: film.posterPath }))
  const first = films[0]
  if (!first) return null
  if (result.kind === 'match') return { kind: 'match', headline: 'Our room matched on', films: [first] }
  return { kind: 'top', headline: films.length === 1 ? "Our room's pick" : `Our room's top ${films.length}`, films }
}

/** The picture's alt text: the headline plus the film for a match. */
export function resultCardAlt(content: ResultCardContent): string {
  return content.kind === 'match' ? `Card: ${content.headline} ${content.films[0]?.title ?? ''}` : `Card: ${content.headline}`
}

/** The text that travels with the image in the share sheet. */
export function resultCardShareText(content: ResultCardContent): string {
  const first = content.films[0]?.title ?? ''
  return content.kind === 'match' ? `Our room matched on ${first}. Pick yours on Ithaca.` : `Our room's picks, led by ${first}. Pick yours on Ithaca.`
}

/** "ithaca-match-arrival-story.png" */
export function resultCardFileName(content: ResultCardContent, format: ResultCardFormat): string {
  const slug = (content.films[0]?.title ?? 'result')
    .toLowerCase()
    .normalize('NFKD')
    .replace(/\p{M}/gu, '')
    .replace(/[^\p{L}\p{N}]+/gu, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40)
  return `ithaca-${content.kind === 'match' ? 'match' : 'picks'}-${slug || 'result'}-${format}.png`
}
