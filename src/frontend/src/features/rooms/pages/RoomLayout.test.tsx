// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { MOCK_USER } from '@/mocks/authStore'
import { createMockRoom, matchMockRoom, setMockRoomStatus } from '@/mocks/roomStore'

const hubCalls = vi.fn<(opts: { enabled?: boolean; room?: string }) => void>()
vi.mock('@/shared/realtime', () => ({
  useRoomHub: (opts: { enabled?: boolean; room?: string }) => {
    hubCalls(opts)
    return { status: opts.enabled ? 'connected' : 'disconnected' }
  },
}))

import { RoomLayout } from './RoomLayout'

afterEach(() => {
  cleanup()
  hubCalls.mockClear()
})

function NavButton({ to, label }: { to: string; label: string }) {
  const navigate = useNavigate()
  return (
    <button type="button" onClick={() => void navigate(to)}>
      {label}
    </button>
  )
}

describe('RoomLayout', () => {
  it('keeps one persistent hub connection across lobby, swipe and result, and disconnects when closed', async () => {
    const room = createMockRoom('Friday Club', 'justSwipe', MOCK_USER)
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

    render(
      <QueryClientProvider client={client}>
        <MemoryRouter initialEntries={[`/rooms/${room.code}`]}>
          <Routes>
            <Route path="/rooms/:code" element={<RoomLayout />}>
              <Route index element={<NavButton to={`/rooms/${room.code}/swipe`} label="Go swipe" />} />
              <Route path="swipe" element={<NavButton to={`/rooms/${room.code}/result`} label="Go result" />} />
              <Route path="result" element={<p>Result view</p>} />
            </Route>
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    )

    await waitFor(() => {
      expect(hubCalls).toHaveBeenLastCalledWith(expect.objectContaining({ enabled: true, room: room.code }))
    })

    // Transition Lobby → Swipe → Result: RoomLayout stays mounted and enabled stays true throughout.
    setMockRoomStatus(room.code, 'swiping')
    screen.getByRole('button', { name: 'Go swipe' }).click()
    await screen.findByRole('button', { name: 'Go result' })
    expect(hubCalls.mock.calls.at(-1)?.[0]).toMatchObject({ enabled: true, room: room.code })

    matchMockRoom(room.code, 550)
    screen.getByRole('button', { name: 'Go result' }).click()
    await screen.findByText('Result view')
    expect(hubCalls.mock.calls.at(-1)?.[0]).toMatchObject({ enabled: true, room: room.code })

    // Once the room closes, RoomLayout disables the hub connection.
    setMockRoomStatus(room.code, 'closed')
    await client.invalidateQueries()
    await waitFor(() => {
      expect(hubCalls.mock.calls.at(-1)?.[0]).toMatchObject({ enabled: false, room: room.code })
    })
  })
})
