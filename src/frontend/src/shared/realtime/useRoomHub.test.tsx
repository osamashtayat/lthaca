// @vitest-environment jsdom
import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

type State = 'Disconnected' | 'Connecting' | 'Connected' | 'Reconnecting'

/** A stand-in HubConnection whose start can be made to fail and whose drops are driven by the test. */
class FakeConnection {
  state: State = 'Disconnected'
  failStarts = 0
  starts = 0
  invoke = vi.fn<(method: string, ...args: unknown[]) => Promise<void>>().mockResolvedValue(undefined)
  private closed: () => void = () => undefined
  private reconnecting: () => void = () => undefined
  private reconnected: () => void = () => undefined
  on() {}
  onclose(cb: () => void) {
    this.closed = cb
  }
  onreconnecting(cb: () => void) {
    this.reconnecting = cb
  }
  onreconnected(cb: () => void) {
    this.reconnected = cb
  }
  start() {
    this.starts += 1
    this.state = 'Connecting'
    if (this.failStarts > 0) {
      this.failStarts -= 1
      this.state = 'Disconnected'
      return Promise.reject(new Error('offline'))
    }
    this.state = 'Connected'
    return Promise.resolve()
  }
  stop() {
    this.state = 'Disconnected'
    return Promise.resolve()
  }
  /** SignalR's quick retries succeeded. */
  dropAndRecover() {
    this.state = 'Reconnecting'
    this.reconnecting()
    this.state = 'Connected'
    this.reconnected()
  }
  /** SignalR's quick retries ran out: the connection is closed for good. */
  close() {
    this.state = 'Disconnected'
    this.closed()
  }
}

let connection: FakeConnection

vi.mock('@/shared/api/mode', () => ({ REALTIME_ENABLED: true, API_MOCKS_ENABLED: false }))
vi.mock('./roomHub', () => ({
  HUB_METHODS: { joinRoom: 'JoinRoom', leaveRoom: 'LeaveRoom' },
  RESTART_DELAYS_MS: [5_000, 15_000],
  statusOf: (c: FakeConnection) =>
    ({ Connected: 'connected', Connecting: 'connecting', Reconnecting: 'reconnecting', Disconnected: 'disconnected' })[c.state],
  createRoomHubConnection: () => connection,
}))

import { useRoomHub } from './useRoomHub'

let visibility: DocumentVisibilityState = 'visible'
const setVisibility = (value: DocumentVisibilityState) => {
  visibility = value
  document.dispatchEvent(new Event('visibilitychange'))
}

beforeEach(() => {
  connection = new FakeConnection()
  visibility = 'visible'
  vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => visibility)
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

const flush = () => act(async () => {
  await vi.advanceTimersByTimeAsync(0)
})

describe('useRoomHub with a room', () => {
  it('joins the room group once connected and again after a reconnect, passing isReconnect to onSynced', async () => {
    const onSynced = vi.fn<(isReconnect: boolean) => void>()
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428', onSynced }))
    await flush()
    expect(onSynced).toHaveBeenNthCalledWith(1, false)
    expect(connection.invoke).toHaveBeenCalledWith('JoinRoom', 'POP-428')
    expect(result.current.live).toBe(true)
    act(() => connection.dropAndRecover())
    await flush()
    expect(onSynced).toHaveBeenNthCalledWith(2, true)
    expect(connection.invoke).toHaveBeenCalledTimes(2)
  })

  it('starts again after the quick retries give up, then rejoins as a reconnect', async () => {
    const onSynced = vi.fn<(isReconnect: boolean) => void>()
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428', onSynced }))
    await flush()
    act(() => connection.close())
    expect(result.current.live).toBe(false)
    expect(result.current.status).toBe('disconnected')
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5_000)
    })
    expect(connection.starts).toBe(2)
    expect(result.current.live).toBe(true)
    expect(onSynced).toHaveBeenLastCalledWith(true)
  })

  it('retries a failed first start with growing delays and keeps the last delay', async () => {
    connection.failStarts = 3
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    expect(connection.starts).toBe(1)
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5_000)
    })
    expect(connection.starts).toBe(2)
    await act(async () => {
      await vi.advanceTimersByTimeAsync(14_999)
    })
    expect(connection.starts).toBe(2)
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1)
    })
    expect(connection.starts).toBe(3)
    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000)
    })
    expect(connection.starts).toBe(4)
    expect(result.current.live).toBe(true)
  })

  it('does not retry while the page is hidden and tries at once when it becomes visible', async () => {
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    visibility = 'hidden'
    act(() => connection.close())
    await act(async () => {
      await vi.advanceTimersByTimeAsync(120_000)
    })
    expect(connection.starts).toBe(1)
    act(() => setVisibility('visible'))
    await flush()
    expect(connection.starts).toBe(2)
    expect(result.current.live).toBe(true)
  })

  it('does not start from a timer that comes due while hidden', async () => {
    renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    act(() => connection.close())
    visibility = 'hidden'
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000)
    })
    expect(connection.starts).toBe(1)
  })

  it('tries at once when the browser comes back online', async () => {
    renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    act(() => connection.close())
    act(() => {
      window.dispatchEvent(new Event('online'))
    })
    await flush()
    expect(connection.starts).toBe(2)
  })

  it('joins again when the page comes back while connected but not in the group', async () => {
    connection.invoke.mockRejectedValueOnce(new Error('timeout'))
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    expect(result.current.live).toBe(false)
    act(() => setVisibility('visible'))
    await flush()
    expect(connection.invoke).toHaveBeenCalledTimes(2)
    expect(connection.starts).toBe(1)
    expect(result.current.live).toBe(true)
  })

  it('is not live when joining the room is refused', async () => {
    connection.invoke.mockRejectedValue(new Error('room.not_member'))
    const { result } = renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    expect(result.current.status).toBe('connected')
    expect(result.current.live).toBe(false)
  })

  it('stops trying once unmounted', async () => {
    connection.failStarts = 5
    const { unmount } = renderHook(() => useRoomHub({ room: 'POP-428' }))
    await flush()
    unmount()
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000)
    })
    expect(connection.starts).toBe(1)
  })
})
