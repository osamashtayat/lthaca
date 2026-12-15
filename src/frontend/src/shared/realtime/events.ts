import contract from '@contracts/realtime-events.json'
import type { components } from '@/shared/api'

/**
 * Room hub path and event names, read from contracts/realtime-events.json — the same file the backend's
 * RoomEvents.cs is tested against. Never type an event name as a string literal elsewhere.
 */
export const ROOM_HUB_PATH: string = contract.hubPath

export type RoomEvent = keyof typeof contract.serverToClient

export const ROOM_EVENTS = Object.keys(contract.serverToClient) as RoomEvent[]

/** Room-public server → client event payloads (ADR-0031, matching Ithaca.Application/Realtime/RoomEvents.cs). */
export type RoomEventPayloads = {
  memberJoined: { roomId: string; memberId: string; member: components['schemas']['RoomMemberDto'] }
  memberLeft: { roomId: string; memberId: string; newHostMemberId: string | null }
  memberReady: { roomId: string; memberId: string }
  roomStarted: { roomId: string; deckSize: number }
  voteCast: { roomId: string; deckItemId: string; memberId: string; votedCount: number; deckSize: number }
  deckExtended: { roomId: string; fromPosition: number; deckSize: number }
  roomMatched: { roomId: string; tmdbId: number | null }
  resultRejected: { roomId: string; rejectCount: number; memberCount: number }
  roomWatching: { roomId: string; tmdbId: number }
  roomRematched: { roomId: string; code: string }
  roomClosed: { roomId: string }
}

// Compile-time guard: every contract event must have a payload type above.
type _AssertAllEventsTyped = Record<RoomEvent, unknown> extends RoomEventPayloads ? never : RoomEventPayloads[RoomEvent]
export type RoomEventPayload<K extends RoomEvent = RoomEvent> = _AssertAllEventsTyped & RoomEventPayloads[K]
