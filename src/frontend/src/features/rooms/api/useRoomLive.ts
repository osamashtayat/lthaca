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
  applyMemberJoined,
  applyMemberJoinedToProgress,
  applyMemberLeft,
  applyMemberLeftFromProgress,
  applyMemberReady,
  applyRoomStatus,
  applyVoteCast,
  mergeDeckSlice,
  type PatchResult,
} from './roomCache'

export const FALLBACK_DEBOUNCE_MS = 250

type FallbackTarget = 'room' | 'progress' | 'deck'

/**
 * Keeps a room screen live (docs/realtime.md → Client rules, ADR-0031): joins the room's hub group and patches
 * TanStack Query's cache directly from room-public event payloads (0 HTTP refetches on warm cache). Falls back to
 * a coalesced invalidation on cache miss, fetches only the new slice on `deckExtended`, and refetches all room
 * queries on sync/reconnect.
 */
export function useRoomLive(code: string, enabled: boolean) {
  const queryClient = useQueryClient()
  const key = normalizeRoomCode(code)
  const roomKey = queryKeys.rooms.detail(key)
  const progressKey = queryKeys.rooms.progress(key)
  const deckKey = queryKeys.rooms.deck(key)

  const timersRef = useRef<Partial<Record<FallbackTarget, ReturnType<typeof setTimeout>>>>({})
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

  const scheduleFallback = (target: FallbackTarget) => {
    if (unmountedRef.current || timersRef.current[target] !== undefined) return
    timersRef.current[target] = setTimeout(() => {
      delete timersRef.current[target]
      if (unmountedRef.current) return
      if (target === 'room') void queryClient.invalidateQueries({ queryKey: roomKey, exact: true })
      else if (target === 'progress') void queryClient.invalidateQueries({ queryKey: progressKey })
      else void queryClient.invalidateQueries({ queryKey: deckKey })
    }, FALLBACK_DEBOUNCE_MS)
  }

  const patchRoom = (updater: (room: Room | undefined) => PatchResult<Room>) => {
    let missed = false
    queryClient.setQueryData<Room>(roomKey, (prev) => {
      const res = updater(prev)
      missed = res.missed
      return res.next
    })
    if (missed) scheduleFallback('room')
  }

  const patchProgress = (updater: (progress: RoomProgress | undefined) => PatchResult<RoomProgress>) => {
    let missed = false
    queryClient.setQueryData<RoomProgress>(progressKey, (prev) => {
      const res = updater(prev)
      missed = res.missed
      return res.next
    })
    if (missed) scheduleFallback('progress')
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
        scheduleFallback('deck')
      })
      .finally(() => {
        if (inFlightFromRef.current === fromPosition) inFlightFromRef.current = null
      })
  }

  // After a (re)connect events may have been missed: everything for this room (no `exact`).
  const refetchAll = () => void queryClient.invalidateQueries({ queryKey: roomKey })

  const handlers: RoomEventHandlers = {
    memberJoined: (payload) => {
      patchRoom((prev) => applyMemberJoined(prev, payload))
      queryClient.setQueryData<RoomProgress>(progressKey, (prev) => applyMemberJoinedToProgress(prev, payload))
    },
    memberLeft: (payload) => {
      patchRoom((prev) => applyMemberLeft(prev, payload))
      queryClient.setQueryData<RoomProgress>(progressKey, (prev) => applyMemberLeftFromProgress(prev, payload))
    },
    memberReady: (payload) => {
      patchRoom((prev) => applyMemberReady(prev, payload))
    },
    roomStarted: (payload) => {
      patchRoom((prev) => applyRoomStatus(prev, 'swiping', payload.deckSize))
    },
    voteCast: (payload) => {
      patchProgress((prev) => applyVoteCast(prev, payload))
    },
    deckExtended: (payload) => {
      fetchDeckExtension(payload.fromPosition, payload.deckSize)
    },
    roomMatched: () => {
      patchRoom((prev) => applyRoomStatus(prev, 'result'))
    },
    roomClosed: () => {
      patchRoom((prev) => applyRoomStatus(prev, 'closed'))
    },
  }

  return useRoomHub({ enabled, room: key, handlers, onSynced: refetchAll })
}
