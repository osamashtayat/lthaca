import type { RoomEventPayloads } from '@/shared/realtime'
import type { Room, RoomDeckItem, RoomMember, RoomProgress } from '../types'

export type PatchResult<T> = {
  next: T | undefined
  missed: boolean
}

function sortMembers(members: RoomMember[]): RoomMember[] {
  return [...members].sort((a, b) => {
    if (a.isHost !== b.isHost) return a.isHost ? -1 : 1
    return a.joinedAt.localeCompare(b.joinedAt)
  })
}

export function applyMemberJoined(
  room: Room | undefined,
  payload: RoomEventPayloads['memberJoined'],
): PatchResult<Room> {
  if (!room) return { next: undefined, missed: true }
  const exists = room.members.some((m) => m.id === payload.member.id)
  const raw = exists
    ? room.members.map((m) => (m.id === payload.member.id ? payload.member : m))
    : [...room.members, payload.member]
  const members = sortMembers(raw)
  const me = room.me.id === payload.member.id ? payload.member : room.me
  return { next: { ...room, me, members }, missed: false }
}

export function applyMemberJoinedToProgress(
  progress: RoomProgress | undefined,
  payload: RoomEventPayloads['memberJoined'],
): RoomProgress | undefined {
  if (!progress) return undefined
  if (progress.members.some((m) => m.memberId === payload.memberId)) return progress
  return {
    ...progress,
    members: [...progress.members, { memberId: payload.memberId, votedCount: 0 }],
  }
}

export function applyMemberLeft(
  room: Room | undefined,
  payload: RoomEventPayloads['memberLeft'],
): PatchResult<Room> {
  if (!room) return { next: undefined, missed: true }
  const members = room.members
    .filter((m) => m.id !== payload.memberId)
    .map((m) => ({ ...m, isHost: m.id === payload.newHostMemberId }))
  const me = { ...room.me, isHost: room.me.id === payload.newHostMemberId }
  return { next: { ...room, me, members }, missed: false }
}

export function applyMemberLeftFromProgress(
  progress: RoomProgress | undefined,
  payload: RoomEventPayloads['memberLeft'],
): RoomProgress | undefined {
  if (!progress) return undefined
  return {
    ...progress,
    members: progress.members.filter((m) => m.memberId !== payload.memberId),
  }
}

export function applyMemberReady(
  room: Room | undefined,
  payload: RoomEventPayloads['memberReady'],
): PatchResult<Room> {
  if (!room) return { next: undefined, missed: true }
  if (!room.members.some((m) => m.id === payload.memberId)) return { next: room, missed: true }
  const members = room.members.map((m) => (m.id === payload.memberId ? { ...m, isReady: true } : m))
  const me = room.me.id === payload.memberId ? { ...room.me, isReady: true } : room.me
  return { next: { ...room, me, members }, missed: false }
}

export function applyRoomStatus(
  room: Room | undefined,
  status: Room['status'],
  deckSize?: number,
): PatchResult<Room> {
  if (!room) return { next: undefined, missed: true }
  return {
    next: {
      ...room,
      status,
      deckSize: deckSize !== undefined ? Math.max(room.deckSize, deckSize) : room.deckSize,
    },
    missed: false,
  }
}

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

export function applyDeckSizeToRoom(room: Room | undefined, deckSize: number): Room | undefined {
  if (!room) return undefined
  return { ...room, deckSize: Math.max(room.deckSize, deckSize) }
}

export function applyDeckSizeToProgress(
  progress: RoomProgress | undefined,
  deckSize: number,
): RoomProgress | undefined {
  if (!progress) return undefined
  return { ...progress, deckSize: Math.max(progress.deckSize, deckSize) }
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
