import { describe, expect, it } from 'vitest'
import type { Room, RoomDeckItem, RoomProgress } from '../types'
import {
  applyDeckSizeToProgress,
  applyDeckSizeToRoom,
  applyVoteCast,
  confirmedVoteCount,
  mergeDeckSlice,
  raiseOwnVotedCount,
} from './roomCache'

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

  it('raises your own count to the confirmed votes, never lowering it and never past deckSize', () => {
    const own = (p: RoomProgress | undefined) => p?.members.find((m) => m.memberId === 'm-host')?.votedCount
    expect(own(raiseOwnVotedCount(baseProgress, 'm-host', 4))).toBe(4)
    expect(own(raiseOwnVotedCount(baseProgress, 'm-host', 3))).toBe(3) // voteCast got there first: no double count
    expect(own(raiseOwnVotedCount(baseProgress, 'm-host', 1))).toBe(3)
    expect(own(raiseOwnVotedCount(baseProgress, 'm-host', 99))).toBe(12)
    expect(raiseOwnVotedCount(baseProgress, undefined, 4)).toBe(baseProgress)
  })

  it('counts only accepted votes in the deck, not the ones in flight', () => {
    const swiped = { direction: 'right', seenVerdict: null } as const
    const items = [makeDeckItem(0, swiped), makeDeckItem(1, swiped), makeDeckItem(2, swiped), makeDeckItem(3)]
    expect(confirmedVoteCount(items, new Set())).toBe(3)
    expect(confirmedVoteCount(items, new Set(['item-2']))).toBe(2)
    expect(confirmedVoteCount(undefined, new Set())).toBe(0)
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

  it('returns a result room and progress to swiping on deckExtended, never reopening closed rooms', () => {
    const host = { id: 'm-host', displayName: 'Lina', kind: 'user' as const, isHost: true, isReady: true, joinedAt: '2026-11-16T18:00:00Z' }
    const resultRoom: Room = {
      id: 'r-1',
      code: 'POP-428',
      name: 'Club',
      mode: 'justSwipe',
      status: 'result',
      startsAt: null,
      createdAt: '2026-11-16T18:00:00Z',
      deckSize: 15,
      maxMembers: 8,
      me: host,
      members: [host],
    }
    const extendedRoom = applyDeckSizeToRoom(resultRoom, 30)
    expect(extendedRoom?.status).toBe('swiping')
    expect(extendedRoom?.deckSize).toBe(30)
    expect(applyDeckSizeToRoom({ ...resultRoom, status: 'closed' }, 30)?.status).toBe('closed')

    const extendedProgress = applyDeckSizeToProgress({ ...baseProgress, status: 'result', deckSize: 15 }, 30)
    expect(extendedProgress?.status).toBe('swiping')
    expect(extendedProgress?.deckSize).toBe(30)
    expect(applyDeckSizeToProgress({ ...baseProgress, status: 'closed' }, 30)?.status).toBe('closed')
  })
})
