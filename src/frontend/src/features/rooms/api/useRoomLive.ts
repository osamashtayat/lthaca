import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef } from 'react'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import { useRoomHub, type RoomEventHandlers } from '@/shared/realtime'
import { normalizeRoomCode } from '../roomCode'
import type { Room, RoomDeckItem, RoomProgress } from '../types'
import {
  applyDeckSizeToProgress,
  applyDeckSizeToRoom,
  applyVoteCast,
  mergeDeckSlice,
} from './roomCache'

export const COALESCE_MS = 200

type InvalidateTarget = 'room' | 'progress' | 'deck'

/**
 * Keeps a room screen live (docs/realtime.md → Client rules, ADR-0031):
 * - Hot path (`voteCast`, `deckExtended`): patches progress in memory (0 HTTP per vote) and fetches only the new
 *   deck slice (`?fromPosition=N`) so swiping never triggers an O(N^2) refetch storm.
 * - Cold path (lobby & lifecycle events): coalesced 200ms refetch so the server stays the single source of truth
 *   for membership, host handoff and status while bursts collapse into a single `GET /rooms/{code}`.
 * - Sync/reconnect: refetches every room query in case events were missed.
 */
export function useRoomLive(code: string, enabled: boolean) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  const roomKey = queryKeys.rooms.detail(key)
  const progressKey = queryKeys.rooms.progress(key)
  const deckKey = queryKeys.rooms.deck(key)

  const timersRef = useRef<Partial<Record<InvalidateTarget, ReturnType<typeof setTimeout>>>>({})
  const inFlightFromRef = useRef<number | null>(null)
  const unmountedRef = useRef(false)

  useEffect(() => {
    unmountedRef.current = false
    const timers = timersRef.current
    return () => {
      unmountedRef.current = true
      for (const id of Object.values(timers)) {
        if (id !== undefined) clearTimeout(id)
      }
      timersRef.current = {}
    }
  }, [])

  const scheduleInvalidate = (target: InvalidateTarget) => {
    if (unmountedRef.current || timersRef.current[target] !== undefined) return
    timersRef.current[target] = setTimeout(() => {
      delete timersRef.current[target]
      if (unmountedRef.current) return
      if (target === 'room') void queryClient.invalidateQueries({ queryKey: roomKey, exact: true })
      else if (target === 'progress') void queryClient.invalidateQueries({ queryKey: progressKey })
      else void queryClient.invalidateQueries({ queryKey: deckKey })
    }, COALESCE_MS)
  }

  const fetchDeckExtension = (fromPosition: number, deckSize: number) => {
    queryClient.setQueryData<Room>(roomKey, (prev) => applyDeckSizeToRoom(prev, deckSize))
    queryClient.setQueryData<RoomProgress>(progressKey, (prev) => applyDeckSizeToProgress(prev, deckSize))

    const cached = queryClient.getQueryData<RoomDeckItem[]>(deckKey)
    if (!cached || cached.length >= deckSize) return
    if (inFlightFromRef.current !== null && inFlightFromRef.current <= fromPosition) return

    inFlightFromRef.current = fromPosition
    void api
      .GET('/api/rooms/{code}/deck', { params: { path: { code: key }, query: { fromPosition } } })
      .then(({ data }) => {
        if (unmountedRef.current) return
        const incoming = requireData(data)
        queryClient.setQueryData<RoomDeckItem[]>(deckKey, (prev) => mergeDeckSlice(prev, incoming))
      })
      .catch(() => {
        scheduleInvalidate('deck')
      })
      .finally(() => {
        if (inFlightFromRef.current === fromPosition) inFlightFromRef.current = null
      })
  }

  const refetchRoom = () => scheduleInvalidate('room')
  // After a (re)connect events may have been missed: everything for this room (no `exact`).
  const refetchAll = () => void queryClient.invalidateQueries({ queryKey: roomKey })

  const handlers: RoomEventHandlers = {
    memberJoined: refetchRoom,
    memberLeft: refetchRoom,
    memberReady: refetchRoom,
    roomStarted: refetchRoom,
    voteCast: (payload) => {
      let missed = false
      queryClient.setQueryData<RoomProgress>(progressKey, (prev) => {
        const res = applyVoteCast(prev, payload)
        missed = res.missed
        return res.next
      })
      if (missed) scheduleInvalidate('progress')
    },
    deckExtended: (payload) => {
      fetchDeckExtension(payload.fromPosition, payload.deckSize)
    },
    roomMatched: refetchRoom,
    roomClosed: refetchRoom,
  }

  return useRoomHub({ enabled, room: key, handlers, onSynced: refetchAll })
}
