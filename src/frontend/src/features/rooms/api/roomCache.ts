import type { RoomEventPayloads } from '@/shared/realtime'
import type { Room, RoomDeckItem, RoomProgress } from '../types'

export type PatchResult<T> = {
  next: T | undefined
  missed: boolean
}

/**
 * Patches `progress` from a `voteCast` event using monotonic `Math.max` guards so out-of-order events can never
 * roll counts backwards. Flags `missed` when the cache is empty or the voter isn't known yet.
 */
export function applyVoteCast(
  progress: RoomProgress | undefined,
  payload: RoomEventPayloads['voteCast'],
): PatchResult<RoomProgress> {
  if (!progress) return { next: undefined, missed: true }
  if (!progress.members.some((m) => m.memberId === payload.memberId)) {
    return { next: progress, missed: true }
  }
  const deckSize = Math.max(progress.deckSize, payload.deckSize)
  const members = progress.members.map((m) =>
    m.memberId === payload.memberId ? { ...m, votedCount: Math.max(m.votedCount, payload.votedCount) } : m,
  )
  return { next: { ...progress, deckSize, members }, missed: false }
}

/** Bumps the caller's own `votedCount` locally after `POST …/votes` succeeds (capped at `deckSize`). */
export function applyLocalVoteToProgress(
  progress: RoomProgress | undefined,
  memberId: string | undefined,
): RoomProgress | undefined {
  if (!progress || !memberId) return progress
  return {
    ...progress,
    members: progress.members.map((m) =>
      m.memberId === memberId ? { ...m, votedCount: Math.min(progress.deckSize, m.votedCount + 1) } : m,
    ),
  }
}

/**
 * Applies `deckExtended` to the cached room: bumps `deckSize` monotonically and returns a `result` room to
 * `swiping` (ADR-0034), never reopening a closed room.
 */
export function applyDeckSizeToRoom(room: Room | undefined, deckSize: number): Room | undefined {
  if (!room) return undefined
  const status = room.status === 'closed' ? 'closed' : 'swiping'
  return { ...room, status, deckSize: Math.max(room.deckSize, deckSize) }
}

export function applyDeckSizeToProgress(
  progress: RoomProgress | undefined,
  deckSize: number,
): RoomProgress | undefined {
  if (!progress) return undefined
  const status = progress.status === 'closed' ? 'closed' : 'swiping'
  return { ...progress, status, deckSize: Math.max(progress.deckSize, deckSize) }
}

/**
 * Merges a newly fetched deck slice (`?fromPosition=N`) into the cached deck, preserving any existing items
 * (and their optimistic/recorded `swipe` state) and keeping items sorted by `position`.
 */
export function mergeDeckSlice(
  existing: RoomDeckItem[] | undefined,
  incoming: RoomDeckItem[],
): RoomDeckItem[] {
  const byId = new Map<string, RoomDeckItem>()
  for (const item of existing ?? []) {
    byId.set(item.id, item)
  }
  for (const item of incoming) {
    if (!byId.has(item.id)) {
      byId.set(item.id, item)
    }
  }
  return [...byId.values()].sort((a, b) => a.position - b.position)
}
