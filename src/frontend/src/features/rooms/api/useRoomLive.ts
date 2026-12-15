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
export const RECONNECT_JITTER_MS = 400
/** How often a visible room screen refetches while the hub isn't live (no events reach it). */
export const OFFLINE_POLL_MS = 10_000

type InvalidateTarget = 'room' | 'progress' | 'deck' | 'all'

/**
 * Keeps a room screen live (docs/realtime.md → Client rules, ADR-0031):
 * - Hot path (`voteCast`, `deckExtended`): patches progress in memory (0 HTTP per vote) and fetches only the new
 *   deck slice (`?fromPosition=N`) so swiping never triggers an O(N^2) refetch storm.
 * - Cold path (lobby & lifecycle events): coalesced 200ms refetch so the server stays the single source of truth
 *   for membership, host handoff and status while bursts collapse into a single `GET /rooms/{code}`.
 * - Reconnect: refetches every room query after a small random jitter (0–400ms) in case events were missed while
 *   disconnected; initial connect does not double-fetch.
 * - Not live (hub down, or not in the room's group): while the page is visible, refetches the room and progress every
 *   `OFFLINE_POLL_MS`, and at once when the page comes back into view (a phone unlocked). Stops as soon as the hub is live
 *   again, so a connected screen never polls; never polls when realtime is off (mock API).
 */
export function useRoomLive(code: string, enabled: boolean) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  const roomKey = queryKeys.rooms.detail(key)
  const progressKey = queryKeys.rooms.progress(key)
  const deckKey = queryKeys.rooms.deck(key)
  const resultKey = queryKeys.rooms.result(key)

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

  const scheduleInvalidate = (target: InvalidateTarget, delayMs = COALESCE_MS) => {
    if (unmountedRef.current || timersRef.current[target] !== undefined) return
    timersRef.current[target] = setTimeout(() => {
      delete timersRef.current[target]
      if (unmountedRef.current) return
      if (target === 'all') void queryClient.invalidateQueries({ queryKey: roomKey })
      else if (target === 'room') void queryClient.invalidateQueries({ queryKey: roomKey, exact: true })
      else if (target === 'progress') void queryClient.invalidateQueries({ queryKey: progressKey })
      else void queryClient.invalidateQueries({ queryKey: deckKey })
    }, delayMs)
  }

  const fetchDeckExtension = (fromPosition: number, deckSize: number) => {
    queryClient.setQueryData<Room>(roomKey, (prev) => applyDeckSizeToRoom(prev, deckSize))
    queryClient.setQueryData<RoomProgress>(progressKey, (prev) => applyDeckSizeToProgress(prev, deckSize))
    // Extending a close call clears the stored result on the server (ADR-0034); drop any cached round-1 result.
    queryClient.removeQueries({ queryKey: resultKey })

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
  // Mid-swipe joins/leaves also change `progress.members` ("LIVE · N SWIPING"); in the lobby `progress` isn't active so it costs 0 HTTP calls.
  const refetchMembership = () => {
    scheduleInvalidate('room')
    scheduleInvalidate('progress')
  }
  // Only after a real reconnect (events may have been missed); jittered so a server restart doesn't thundering-herd.
  const handleSynced = (isReconnect: boolean) => {
    if (!isReconnect) return
    scheduleInvalidate('all', Math.floor(Math.random() * RECONNECT_JITTER_MS))
  }

  const handlers: RoomEventHandlers = {
    memberJoined: refetchMembership,
    memberLeft: refetchMembership,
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

  const hub = useRoomHub({ enabled, room: key, handlers, onSynced: handleSynced })

  const pollRef = useRef(scheduleInvalidate)
  useEffect(() => {
    pollRef.current = scheduleInvalidate
  })
  const polling = enabled && hub.available && !hub.live
  useEffect(() => {
    if (!polling) return
    const visible = () => document.visibilityState === 'visible'
    const id = setInterval(() => {
      if (!visible()) return
      pollRef.current('room', 0)
      pollRef.current('progress', 0)
    }, OFFLINE_POLL_MS)
    // A full refetch follows once the hub is back (`onSynced(true)`); until then room and progress are enough.
    const onVisible = () => {
      if (!visible()) return
      pollRef.current('room', 0)
      pollRef.current('progress', 0)
    }
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearInterval(id)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [polling])

  return hub
}
