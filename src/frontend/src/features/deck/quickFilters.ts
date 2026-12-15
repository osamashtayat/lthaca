import { RUNTIME_OPTIONS } from '@/features/films'
import type { components } from '@/shared/api'

export type QuickFilters = components['schemas']['QuickFiltersInput']
export type RuntimeLimit = components['schemas']['RuntimeLimit']

/** No limits: today's Just swipe deck. */
export const NO_QUICK_FILTERS: QuickFilters = { maxRuntime: 'any', decade: null, language: null, genre: null }


/** Newest first. The server accepts any decade from 1900 (api-contract §5); the catalog has little before the 1950s. */
export const DECADE_OPTIONS: readonly number[] = [2020, 2010, 2000, 1990, 1980, 1970, 1960, 1950]

const RUNTIMES = new Set<string>(RUNTIME_OPTIONS.map((o) => o.value))

/** The URL is the start screen's state: `/deck?runtime=upTo2h&decade=1990&language=ko&genre=Comedy`. Missing or unknown keys are "any". */
export function quickFiltersFromParams(params: URLSearchParams): QuickFilters {
  const runtime = params.get('runtime')
  const decade = Number(params.get('decade'))
  const language = params.get('language')?.trim().toLowerCase()
  return {
    maxRuntime: runtime && RUNTIMES.has(runtime) ? (runtime as RuntimeLimit) : 'any',
    decade: Number.isInteger(decade) && decade >= 1900 && decade % 10 === 0 ? decade : null,
    language: language && /^[a-z]{2}$/.test(language) ? language : null,
    genre: params.get('genre')?.trim() || null,
  }
}

export function quickFiltersToParams(filters: QuickFilters): URLSearchParams {
  const params = new URLSearchParams()
  if (filters.maxRuntime !== 'any') params.set('runtime', filters.maxRuntime)
  if (filters.decade !== null) params.set('decade', String(filters.decade))
  if (filters.language) params.set('language', filters.language)
  if (filters.genre) params.set('genre', filters.genre)
  return params
}

export function hasQuickFilters(filters: QuickFilters | null | undefined): filters is QuickFilters {
  return !!filters && (filters.maxRuntime !== 'any' || filters.decade !== null || !!filters.language || !!filters.genre)
}

/** Where a deck with these filters starts. */
export function deckStartPath(filters: QuickFilters | null | undefined): string {
  const query = hasQuickFilters(filters) ? quickFiltersToParams(filters).toString() : ''
  return query ? `/deck?${query}` : '/deck'
}

export const decadeLabel = (decade: number) => `${decade}s`
