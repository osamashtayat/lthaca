import type { components } from '@/shared/api'

/** The taste summary and readiness (api-contract §12): the server decides `ready`, the screen only shows it. */
export type Taste = components['schemas']['TasteDto']
export type TasteGenre = components['schemas']['TasteGenreDto']

/** "By taste" recommends films instead of dealing a deck (ADR-0033, api-contract §12). Best first, ranked by the server. */
export type TasteRecommendations = components['schemas']['TasteRecommendationsDto']
export type TasteRecommendation = components['schemas']['TasteRecommendationDto']
