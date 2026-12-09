import type { components } from '@/shared/api'

/** Types for the mood feature: the picker's live in moodState.ts; the picks' come straight from the contract (§15). */
export type { Mood, MoodInput, RuntimeLimit } from './moodState'
export type MoodPicks = components['schemas']['MoodPicksDto']
export type MoodTurn = components['schemas']['MoodTurnDto']
export type MoodNudge = components['schemas']['MoodNudge']
export type RefineMoodRequest = components['schemas']['RefineMoodRequest']
