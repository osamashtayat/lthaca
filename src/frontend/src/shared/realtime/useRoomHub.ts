import { useEffect, useRef, useState } from 'react'
import { REALTIME_ENABLED } from '@/shared/api/mode'
import { ROOM_EVENTS, type RoomEvent, type RoomEventPayloads } from './events'
import { createRoomHubConnection, HUB_METHODS, RESTART_DELAYS_MS, statusOf, type RoomHubStatus } from './roomHub'

export type RoomEventHandlers = {
  [K in RoomEvent]?: (payload: RoomEventPayloads[K]) => void
}

const pageHidden = () => document.visibilityState === 'hidden'

/**
 * The ONE way to talk to RoomHub: opens a connection while mounted and reports its status.
 * `handlers` maps contract event names to callbacks (typically query invalidations from a feature api/ hook);
 * the latest handlers are always used, without reconnecting. Never connects when `REALTIME_ENABLED` is false.
 * With `room` (a room code) the hook also invokes `JoinRoom(code)` once connected and again after every reconnect (the
 * server drops group membership with the connection), then calls `onSynced(isReconnect)` (`false` on the first connect,
 * `true` after any later one so the screen can catch up on missed events).
 *
 * It never gives up while mounted: after SignalR's quick retries end, or when a start fails, it starts again after
 * `RESTART_DELAYS_MS`; no tries while the page is hidden, and one at once when the page becomes visible or the browser
 * goes online (a phone unlocked). `live` is true only while connected and, with `room`, joined to its group: when it is
 * false the screen gets no events and should refetch on its own (`useRoomLive` polls). `available` is false when realtime
 * is off (`REALTIME_ENABLED`, e.g. the mock API) or not wanted, so there is no hub to wait for.
 */
export function useRoomHub({
  enabled: wanted = true,
  handlers = {},
  room,
  onSynced,
}: { enabled?: boolean; handlers?: RoomEventHandlers; room?: string; onSynced?: (isReconnect: boolean) => void } = {}) {
  const enabled = wanted && REALTIME_ENABLED
  const [status, setStatus] = useState<RoomHubStatus>(enabled ? 'connecting' : 'disconnected')
  const [live, setLive] = useState(false)
  const handlersRef = useRef(handlers)
  const onSyncedRef = useRef(onSynced)

  useEffect(() => {
    handlersRef.current = handlers
    onSyncedRef.current = onSynced
  })

  useEffect(() => {
    if (!enabled) return
    const connection = createRoomHubConnection()
    let stopped = false
    let starting = false
    let started = false
    let failures = 0
    let joined = false
    let restartTimer: ReturnType<typeof setTimeout> | undefined
    for (const event of ROOM_EVENTS) {
      connection.on(event, (payload: unknown) => {
        const handler = handlersRef.current[event] as ((p: unknown) => void) | undefined
        handler?.(payload)
      })
    }
    const sync = () => {
      if (!stopped) setStatus(statusOf(connection))
    }
    const lost = () => {
      joined = false
      sync()
      if (!stopped) setLive(false)
    }
    // Joins the room's group; a failure (not a member, hub down) leaves `live` false so the screen keeps polling.
    const joinRoom = async (isReconnect: boolean) => {
      sync()
      if (stopped) return
      if (!room) {
        joined = true
        setLive(true)
        return
      }
      try {
        await connection.invoke(HUB_METHODS.joinRoom, room)
        if (stopped) return
        joined = true
        setLive(true)
        onSyncedRef.current?.(isReconnect)
      } catch {
        // Not fatal: the room screen polls while not live, and the server's answer to that decides what happens next.
      }
    }
    const scheduleRestart = () => {
      if (stopped || restartTimer !== undefined || pageHidden()) return
      const delay = RESTART_DELAYS_MS[Math.min(failures, RESTART_DELAYS_MS.length - 1)]
      failures += 1
      restartTimer = setTimeout(() => {
        restartTimer = undefined
        // Timers still run (throttled) on a locked phone; `wake` starts it once the page is back.
        if (!pageHidden()) start()
      }, delay)
    }
    const start = () => {
      if (stopped || starting || statusOf(connection) !== 'disconnected') return
      clearTimeout(restartTimer)
      restartTimer = undefined
      starting = true
      const isReconnect = started
      started = true
      const attempt = connection.start()
      sync()
      attempt.then(
        () => {
          starting = false
          failures = 0
          void joinRoom(isReconnect)
        },
        () => {
          starting = false
          lost()
          scheduleRestart()
        },
      )
    }
    // Back on screen or back online: try now instead of waiting out the delay. Connected but not in the group (a join that
    // failed, e.g. timed out right after an unlock): try joining again.
    const wake = () => {
      if (pageHidden() || stopped) return
      failures = 0
      if (statusOf(connection) === 'connected' && !joined) void joinRoom(true)
      else start()
    }
    connection.onreconnecting(lost)
    connection.onreconnected(() => void joinRoom(true))
    connection.onclose(() => {
      lost()
      scheduleRestart()
    })
    document.addEventListener('visibilitychange', wake)
    window.addEventListener('online', wake)
    start()
    return () => {
      stopped = true
      clearTimeout(restartTimer)
      document.removeEventListener('visibilitychange', wake)
      window.removeEventListener('online', wake)
      setLive(false)
      void connection.stop()
    }
  }, [enabled, room])

  return { status, live: enabled && live, available: enabled }
}
