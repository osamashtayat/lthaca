// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, renderHook, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import { alreadyVotedRoomVote, failRoomVote, gatedRoomVote } from '@/mocks/overrides'
import { server } from '@/mocks/server'
import { queryKeys } from '@/shared/query'
import type { Room, RoomDeckItem, RoomMember, RoomProgress } from '../types'
import { applyVoteCast } from './roomCache'
import { useCastVote } from './useCastVote'

afterEach(() => cleanup())

const CODE = 'POP-428'
const me: RoomMember = {
  id: 'm-host',
  displayName: 'Lina',
  kind: 'user',
  isHost: true,
  isReady: false,
  joinedAt: '2026-11-16T18:00:00Z',
}
const room: Room = {
  id: 'r-1',
  code: CODE,
  name: 'Friday Club',
  mode: 'mood',
  status: 'swiping',
  startsAt: null,
  createdAt: '2026-11-16T18:00:00Z',
  deckSize: 6,
  maxMembers: 8,
  me,
  members: [me],
}

function item(position: number, voted: boolean): RoomDeckItem {
  return {
    id: `item-${position}`,
    position,
    swipe: voted ? { direction: 'right', seenVerdict: null } : null,
    onWatchlist: false,
    film: {
      tmdbId: 700 + position,
      title: `Film ${position}`,
      releaseYear: 2022,
      runtimeMinutes: 100,
      posterPath: null,
      backdropPath: null,
      voteAverage: 7,
      voteCount: 200,
      originalLanguage: 'en',
      overview: 'Overview',
      genres: ['Comedy'],
    },
  }
}

/** Two cards already voted, four to go; your progress says 2 of 6. */
function setup() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity }, mutations: { retry: false } } })
  client.setQueryData(queryKeys.rooms.detail(CODE), room)
  client.setQueryData(queryKeys.rooms.deck(CODE), [0, 1, 2, 3, 4, 5].map((p) => item(p, p < 2)))
  client.setQueryData<RoomProgress>(queryKeys.rooms.progress(CODE), {
    status: 'swiping',
    deckSize: 6,
    members: [{ memberId: me.id, votedCount: 2 }],
  })
  const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
  const { result } = renderHook(() => useCastVote(CODE), { wrapper })
  const ownCount = () => client.getQueryData<RoomProgress>(queryKeys.rooms.progress(CODE))?.members[0]?.votedCount
  /** What `voteCast` does for your own vote (useRoomLive → applyVoteCast). */
  const voteCastArrives = (votedCount: number) =>
    client.setQueryData<RoomProgress>(
      queryKeys.rooms.progress(CODE),
      (p) => applyVoteCast(p, { roomId: room.id, deckItemId: 'item-x', memberId: me.id, votedCount, deckSize: 6 }).next,
    )
  return { client, vote: result.current.vote, ownCount, voteCastArrives }
}

/** Holds each vote's answer until the test releases it. */
function gates() {
  const waiting = new Map<string, () => void>()
  const arrived = new Set<string>()
  server.use(
    gatedRoomVote(
      (id) =>
        new Promise<void>((resolve) => {
          arrived.add(id)
          waiting.set(id, resolve)
        }),
    ),
  )
  return {
    arrived: (id: string) => waitFor(() => expect(arrived.has(id)).toBe(true)),
    release: (id: string) => waiting.get(id)?.(),
  }
}

describe('useCastVote', () => {
  it('counts your vote once when voteCast arrives before the answer', async () => {
    const gate = gates()
    const { vote, ownCount, voteCastArrives } = setup()
    vote('item-2', 'right')
    await gate.arrived('item-2')
    voteCastArrives(3)
    gate.release('item-2')
    await waitFor(() => expect(ownCount()).toBe(3))
    await new Promise((r) => setTimeout(r, 20))
    expect(ownCount()).toBe(3)
  })

  it('counts your vote once when the answer comes before voteCast (or no event comes)', async () => {
    const gate = gates()
    const { vote, ownCount, voteCastArrives } = setup()
    vote('item-2', 'left')
    await gate.arrived('item-2')
    gate.release('item-2')
    await waitFor(() => expect(ownCount()).toBe(3))
    voteCastArrives(3)
    expect(ownCount()).toBe(3)
  })

  it('counts an already recorded vote once and keeps the card gone', async () => {
    server.use(alreadyVotedRoomVote())
    const { client, vote, ownCount } = setup()
    vote('item-2', 'right')
    await waitFor(() => expect(client.getMutationCache().getAll()[0]?.state.status).toBe('error'))
    expect(client.getQueryData<RoomDeckItem[]>(queryKeys.rooms.deck(CODE))?.find((i) => i.id === 'item-2')?.swipe).not.toBeNull()
    expect(ownCount()).toBe(3)
  })

  it('does not count a vote that is still in flight', async () => {
    const gate = gates()
    const { vote, ownCount, voteCastArrives } = setup()
    vote('item-2', 'right')
    vote('item-3', 'right')
    await gate.arrived('item-2')
    await gate.arrived('item-3')
    gate.release('item-2')
    await waitFor(() => expect(ownCount()).toBe(3))
    voteCastArrives(4)
    gate.release('item-3')
    await new Promise((r) => setTimeout(r, 20))
    expect(ownCount()).toBe(4)
  })

  it('leaves your count alone and puts the card back when the vote fails', async () => {
    server.use(failRoomVote())
    const { client, vote, ownCount } = setup()
    vote('item-2', 'right')
    await waitFor(() => expect(client.getMutationCache().getAll()[0]?.state.status).toBe('error'))
    expect(client.getQueryData<RoomDeckItem[]>(queryKeys.rooms.deck(CODE))?.find((i) => i.id === 'item-2')?.swipe).toBeNull()
    expect(ownCount()).toBe(2)
  })
})
