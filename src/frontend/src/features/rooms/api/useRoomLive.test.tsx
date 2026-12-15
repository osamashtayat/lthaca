// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, renderHook, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { spyRoomDeckSlice } from '@/mocks/overrides'
import { server } from '@/mocks/server'
import { queryKeys } from '@/shared/query'
import type { RoomEventHandlers } from '@/shared/realtime'
import type { Room, RoomDeckItem, RoomMember, RoomProgress } from '../types'

const captured: { handlers: RoomEventHandlers; onSynced: (isReconnect: boolean) => void; live: boolean; available: boolean } = {
  handlers: {},
  onSynced: () => undefined,
  live: true,
  available: true,
}
vi.mock('@/shared/realtime', () => ({
  useRoomHub: ({ handlers, onSynced }: { handlers: RoomEventHandlers; onSynced: (isReconnect: boolean) => void }) => {
    captured.handlers = handlers
    captured.onSynced = onSynced
    return { status: captured.live ? 'connected' : 'disconnected', live: captured.live, available: captured.available }
  },
}))

import { COALESCE_MS, OFFLINE_POLL_MS, RECONNECT_JITTER_MS, useRoomLive } from './useRoomLive'

afterEach(() => {
  cleanup()
  vi.useRealTimers()
  vi.restoreAllMocks()
  captured.live = true
  captured.available = true
})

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

const seededRoom: Room = {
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

const seededProgress: RoomProgress = {
  status: 'swiping',
  deckSize: 12,
  members: [
    { memberId: 'm-host', votedCount: 2 },
    { memberId: 'm-guest', votedCount: 4 },
  ],
}

function makeItem(position: number, swipe: RoomDeckItem['swipe'] = null): RoomDeckItem {
  return {
    id: `item-${position}`,
    position,
    swipe,
    onWatchlist: false,
    film: {
      tmdbId: 500 + position,
      title: `Film ${position}`,
      releaseYear: 2021,
      runtimeMinutes: 105,
      posterPath: null,
      backdropPath: null,
      voteAverage: 7.4,
      voteCount: 300,
      originalLanguage: 'en',
      overview: 'Overview',
      genres: ['Thriller'],
    },
  }
}

describe('useRoomLive', () => {
  it('patches progress in memory on voteCast with 0 invalidations when cache is warm', () => {
    const client = new QueryClient()
    client.setQueryData(queryKeys.rooms.progress('POP-428'), seededProgress)
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    captured.handlers.voteCast?.({ roomId: 'r-1', deckItemId: 'item-5', memberId: guest.id, votedCount: 5, deckSize: 12 })
    expect(client.getQueryData<RoomProgress>(queryKeys.rooms.progress('POP-428'))?.members.find((m) => m.memberId === guest.id)?.votedCount).toBe(5)
    expect(spy).not.toHaveBeenCalled()
  })

  it('fetches only fromPosition on deckExtended and merges without losing existing swipes', async () => {
    const requestedFrom: (string | null)[] = []
    server.use(spyRoomDeckSlice([makeItem(2), makeItem(3)], (from) => requestedFrom.push(from)))

    const client = new QueryClient()
    client.setQueryData(queryKeys.rooms.detail('POP-428'), { ...seededRoom, status: 'swiping', deckSize: 2 })
    client.setQueryData(queryKeys.rooms.progress('POP-428'), { ...seededProgress, deckSize: 2 })
    client.setQueryData(queryKeys.rooms.deck('POP-428'), [
      makeItem(0, { direction: 'right', seenVerdict: null }),
      makeItem(1, null),
    ])
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })
    captured.handlers.deckExtended?.({ roomId: 'r-1', fromPosition: 2, deckSize: 4 })

    await waitFor(() => {
      expect(client.getQueryData<RoomDeckItem[]>(queryKeys.rooms.deck('POP-428'))).toHaveLength(4)
    })
    expect(requestedFrom).toEqual(['2'])
    expect(client.getQueryData<RoomDeckItem[]>(queryKeys.rooms.deck('POP-428'))?.[0]?.swipe?.direction).toBe('right')
    expect(client.getQueryData<RoomProgress>(queryKeys.rooms.progress('POP-428'))?.deckSize).toBe(4)
    expect(spy).not.toHaveBeenCalled()
  })

  it('returns a result room to swiping, clears the cached result, and fetches the new slice on deckExtended', async () => {
    const requestedFrom: (string | null)[] = []
    server.use(spyRoomDeckSlice([makeItem(16), makeItem(17)], (from) => requestedFrom.push(from)))

    const client = new QueryClient()
    client.setQueryData(queryKeys.rooms.detail('POP-428'), { ...seededRoom, status: 'result', deckSize: 15 })
    client.setQueryData(queryKeys.rooms.progress('POP-428'), { ...seededProgress, status: 'result', deckSize: 15 })
    client.setQueryData(queryKeys.rooms.result('POP-428'), { kind: 'compromise', picks: [], memberCount: 2, decidedAt: '2026-12-08T18:00:00Z', canExtend: true, round: 1, rejectCount: 0, canRefresh: false, meRejected: false })
    client.setQueryData(queryKeys.rooms.deck('POP-428'), [makeItem(1, { direction: 'right', seenVerdict: null })])
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })
    captured.handlers.deckExtended?.({ roomId: 'r-1', fromPosition: 16, deckSize: 30 })

    await waitFor(() => {
      expect(client.getQueryData<RoomDeckItem[]>(queryKeys.rooms.deck('POP-428'))).toHaveLength(3)
    })
    expect(requestedFrom).toEqual(['16'])
    expect(client.getQueryData<Room>(queryKeys.rooms.detail('POP-428'))?.status).toBe('swiping')
    expect(client.getQueryData<Room>(queryKeys.rooms.detail('POP-428'))?.deckSize).toBe(30)
    expect(client.getQueryData<RoomProgress>(queryKeys.rooms.progress('POP-428'))?.status).toBe('swiping')
    expect(client.getQueryData(queryKeys.rooms.result('POP-428'))).toBeUndefined()
    expect(spy).not.toHaveBeenCalled()
  })

  it('coalesces lobby and lifecycle bursts into a single room invalidation', () => {
    vi.useFakeTimers()
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    captured.handlers.memberReady?.({ roomId: 'r-1', memberId: host.id })
    captured.handlers.memberReady?.({ roomId: 'r-1', memberId: guest.id })
    captured.handlers.roomStarted?.({ roomId: 'r-1', deckSize: 12 })

    expect(spy).not.toHaveBeenCalled()
    vi.advanceTimersByTime(COALESCE_MS)
    expect(spy).toHaveBeenCalledTimes(1)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.detail('POP-428'), exact: true })
  })

  it('invalidates both room and progress (coalesced) on memberLeft and memberJoined', () => {
    vi.useFakeTimers()
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    captured.handlers.memberJoined?.({ roomId: 'r-1', memberId: guest.id, member: guest })
    captured.handlers.memberLeft?.({ roomId: 'r-1', memberId: guest.id, newHostMemberId: host.id })

    expect(spy).not.toHaveBeenCalled()
    vi.advanceTimersByTime(COALESCE_MS)
    expect(spy).toHaveBeenCalledTimes(2)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.detail('POP-428'), exact: true })
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.progress('POP-428') })
  })

  it('coalesces repeated voteCast cache misses into a single progress invalidation', () => {
    vi.useFakeTimers()
    const client = new QueryClient()
    client.setQueryData(queryKeys.rooms.progress('POP-428'), seededProgress)
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>

    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    captured.handlers.voteCast?.({ roomId: 'r-1', deckItemId: 'i-1', memberId: 'm-unknown', votedCount: 1, deckSize: 12 })
    captured.handlers.voteCast?.({ roomId: 'r-1', deckItemId: 'i-2', memberId: 'm-unknown', votedCount: 2, deckSize: 12 })

    expect(spy).not.toHaveBeenCalled()
    vi.advanceTimersByTime(COALESCE_MS)
    expect(spy).toHaveBeenCalledTimes(1)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.progress('POP-428') })
  })

  it('does not double-fetch on initial connect, and refetches with jitter on reconnect', () => {
    vi.useFakeTimers()
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    captured.onSynced(false)
    vi.advanceTimersByTime(RECONNECT_JITTER_MS)
    expect(spy).not.toHaveBeenCalled()

    captured.onSynced(true)
    vi.advanceTimersByTime(RECONNECT_JITTER_MS)
    expect(spy).toHaveBeenCalledTimes(1)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.detail('POP-428') }) // no `exact`: deck, progress and result too
  })

  it('never polls while the hub is live', () => {
    vi.useFakeTimers()
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
    renderHook(() => useRoomLive('pop-428', true), { wrapper })
    vi.advanceTimersByTime(OFFLINE_POLL_MS * 3)
    document.dispatchEvent(new Event('visibilitychange'))
    vi.advanceTimersByTime(COALESCE_MS)
    expect(spy).not.toHaveBeenCalled()
  })

  it('polls room and progress while not live and visible, and stops once live again', () => {
    vi.useFakeTimers()
    captured.live = false
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
    const { rerender } = renderHook(() => useRoomLive('pop-428', true), { wrapper })

    vi.advanceTimersByTime(OFFLINE_POLL_MS + 1)
    expect(spy).toHaveBeenCalledTimes(2)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.detail('POP-428'), exact: true })
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.progress('POP-428') })

    captured.live = true
    rerender()
    vi.advanceTimersByTime(OFFLINE_POLL_MS * 3)
    expect(spy).toHaveBeenCalledTimes(2)
  })

  it('does not poll when realtime is off (mock API)', () => {
    vi.useFakeTimers()
    captured.live = false
    captured.available = false
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
    renderHook(() => useRoomLive('pop-428', true), { wrapper })
    vi.advanceTimersByTime(OFFLINE_POLL_MS * 3)
    expect(spy).not.toHaveBeenCalled()
  })

  it('skips polls while hidden and refetches room and progress when the page comes back', () => {
    vi.useFakeTimers()
    captured.live = false
    let visibility: DocumentVisibilityState = 'hidden'
    vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => visibility)
    const client = new QueryClient()
    const spy = vi.spyOn(client, 'invalidateQueries')
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>
    renderHook(() => useRoomLive('pop-428', true), { wrapper })

    vi.advanceTimersByTime(OFFLINE_POLL_MS * 3)
    expect(spy).not.toHaveBeenCalled()

    visibility = 'visible'
    document.dispatchEvent(new Event('visibilitychange'))
    vi.advanceTimersByTime(1)
    expect(spy).toHaveBeenCalledTimes(2)
    expect(spy).toHaveBeenCalledWith({ queryKey: queryKeys.rooms.detail('POP-428'), exact: true })
  })
})
