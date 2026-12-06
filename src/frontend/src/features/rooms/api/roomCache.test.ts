import { describe, expect, it } from 'vitest'
import type { Room, RoomDeckItem, RoomMember, RoomProgress } from '../types'
import {
  applyLocalVoteToProgress,
  applyMemberJoined,
  applyMemberJoinedToProgress,
  applyMemberLeft,
  applyMemberLeftFromProgress,
  applyMemberReady,
  applyRoomStatus,
  applyVoteCast,
  mergeDeckSlice,
} from './roomCache'

const host: RoomMember = {
  id: 'm-host',
  displayName: 'Lina',
  kind: 'user',
  isHost: true,
  isReady: false,
  joinedAt: '2026-11-16T18:00:00Z',
}

const guest: RoomMember = {
  id: 'm-guest',
  displayName: 'Omar',
  kind: 'guest',
  isHost: false,
  isReady: false,
  joinedAt: '2026-11-16T18:01:00Z',
}

const baseRoom: Room = {
  id: 'r-1',
  code: 'POP-428',
  name: 'Friday Club',
  mode: 'mood',
  status: 'lobby',
  startsAt: null,
  createdAt: '2026-11-16T18:00:00Z',
  deckSize: 0,
  maxMembers: 8,
  me: host,
  members: [host],
}

const baseProgress: RoomProgress = {
  status: 'swiping',
  deckSize: 12,
  members: [
    { memberId: 'm-host', votedCount: 3 },
    { memberId: 'm-guest', votedCount: 5 },
  ],
}

function makeDeckItem(position: number, swipe: RoomDeckItem['swipe'] = null): RoomDeckItem {
  return {
    id: `item-${position}`,
    position,
    swipe,
    onWatchlist: false,
    film: {
      tmdbId: 100 + position,
      title: `Film ${position}`,
      releaseYear: 2020,
      runtimeMinutes: 110,
      posterPath: null,
      backdropPath: null,
      voteAverage: 7.5,
      voteCount: 500,
      originalLanguage: 'en',
      overview: 'A story.',
      genres: ['Drama'],
    },
  }
}

describe('roomCache', () => {
  it('applies memberJoined to room and progress without duplicating', () => {
    const { next, missed } = applyMemberJoined(baseRoom, { roomId: 'r-1', memberId: guest.id, member: guest })
    expect(missed).toBe(false)
    expect(next?.members.map((m) => m.id)).toEqual(['m-host', 'm-guest'])

    const progress = applyMemberJoinedToProgress(baseProgress, { roomId: 'r-1', memberId: 'm-new', member: { ...guest, id: 'm-new' } })
    expect(progress?.members).toHaveLength(3)
    expect(progress?.members[2]).toEqual({ memberId: 'm-new', votedCount: 0 })
  })

  it('applies memberLeft and transfers host to newHostMemberId', () => {
    const roomWithGuest: Room = { ...baseRoom, me: guest, members: [host, guest] }
    const { next, missed } = applyMemberLeft(roomWithGuest, {
      roomId: 'r-1',
      memberId: 'm-host',
      newHostMemberId: 'm-guest',
    })
    expect(missed).toBe(false)
    expect(next?.members).toHaveLength(1)
    expect(next?.members[0]?.isHost).toBe(true)
    expect(next?.me.isHost).toBe(true)

    const progress = applyMemberLeftFromProgress(baseProgress, {
      roomId: 'r-1',
      memberId: 'm-host',
      newHostMemberId: 'm-guest',
    })
    expect(progress?.members.map((m) => m.memberId)).toEqual(['m-guest'])
  })

  it('applies memberReady and flags a miss when the member is unknown', () => {
    const ok = applyMemberReady(baseRoom, { roomId: 'r-1', memberId: 'm-host' })
    expect(ok.missed).toBe(false)
    expect(ok.next?.me.isReady).toBe(true)
    expect(ok.next?.members[0]?.isReady).toBe(true)

    const unknown = applyMemberReady(baseRoom, { roomId: 'r-1', memberId: 'm-unknown' })
    expect(unknown.missed).toBe(true)
  })

  it('applies room status and monotonic deckSize', () => {
    const started = applyRoomStatus(baseRoom, 'swiping', 12)
    expect(started.missed).toBe(false)
    expect(started.next?.status).toBe('swiping')
    expect(started.next?.deckSize).toBe(12)

    const staleSize = applyRoomStatus(started.next, 'swiping', 6)
    expect(staleSize.next?.deckSize).toBe(12)
  })

  it('applies voteCast monotonically and flags a miss for an unknown voter', () => {
    const newer = applyVoteCast(baseProgress, {
      roomId: 'r-1',
      deckItemId: 'item-6',
      memberId: 'm-guest',
      votedCount: 6,
      deckSize: 24,
    })
    expect(newer.missed).toBe(false)
    expect(newer.next?.deckSize).toBe(24)
    expect(newer.next?.members.find((m) => m.memberId === 'm-guest')?.votedCount).toBe(6)

    // Out-of-order older event must never roll counts backwards.
    const older = applyVoteCast(newer.next, {
      roomId: 'r-1',
      deckItemId: 'item-4',
      memberId: 'm-guest',
      votedCount: 4,
      deckSize: 12,
    })
    expect(older.missed).toBe(false)
    expect(older.next?.deckSize).toBe(24)
    expect(older.next?.members.find((m) => m.memberId === 'm-guest')?.votedCount).toBe(6)

    const unknown = applyVoteCast(baseProgress, {
      roomId: 'r-1',
      deckItemId: 'item-1',
      memberId: 'm-stranger',
      votedCount: 1,
      deckSize: 12,
    })
    expect(unknown.missed).toBe(true)
  })

  it('increments local vote count capped at deckSize', () => {
    const next = applyLocalVoteToProgress(baseProgress, 'm-host')
    expect(next?.members.find((m) => m.memberId === 'm-host')?.votedCount).toBe(4)
  })

  it('merges a deck slice sorted by position without clobbering existing swipes', () => {
    const existing = [
      makeDeckItem(0, { direction: 'right', seenVerdict: null }),
      makeDeckItem(1, null),
    ]
    const incoming = [
      makeDeckItem(1, null), // overlap: existing entry preserved
      makeDeckItem(3, null),
      makeDeckItem(2, null),
    ]
    const merged = mergeDeckSlice(existing, incoming)
    expect(merged.map((i) => i.position)).toEqual([0, 1, 2, 3])
    expect(merged[0]?.swipe?.direction).toBe('right')
  })
})
