// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { MOCK_USER, setMockSession } from '@/mocks/authStore'
import { addMockRoomMember, createMockRoom, findMockRoom, markMockMemberAway } from '@/mocks/roomStore'
import { notify } from '@/shared/notify'

vi.mock('@/shared/realtime', () => ({ useRoomHub: () => ({ status: 'connected' }) }))

import { AWAY_REJOINED_MESSAGE } from './api/useRejoinAfterAway'
import { RoomLayout } from './pages/RoomLayout'
import { RoomPage } from './pages/RoomPage'

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

function renderRoom(code: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[`/rooms/${code}`]}>
        <Routes>
          <Route path="/rooms/:code" element={<RoomLayout />}>
            <Route index element={<RoomPage />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return client
}

/** A guest of a just-swipe room hosted by someone else; the session is the guest's. */
function guestRoom() {
  const room = createMockRoom('Friday Club', 'justSwipe', { id: '0190c4a2-0000-7000-8000-0000000000f1', displayName: 'Omar' })
  const guest = addMockRoomMember(room.code, 'Lina', { kind: 'guest' })
  if (!guest) throw new Error('no room')
  setMockSession({ kind: 'guest', id: guest.id, displayName: 'Lina', email: null, roomCode: room.code, emailVerified: false })
  return { room, guest }
}

describe('back into the room after being away (ADR-0042)', () => {
  it('rejoins a guest whose session names the room, once, with a toast', async () => {
    const success = vi.spyOn(notify, 'success')
    const { room, guest } = guestRoom()
    markMockMemberAway(room.code, guest.id)

    renderRoom(room.code)

    expect(await screen.findByText('Friday Club')).toBeTruthy()
    expect(screen.queryByRole('button', { name: /join as a guest/i })).toBeNull()
    expect(success).toHaveBeenCalledWith(AWAY_REJOINED_MESSAGE)
    expect(success).toHaveBeenCalledTimes(1)
    expect(findMockRoom(room.code)?.members.some((m) => m.id === guest.id)).toBe(true)
  })

  it('rejoins a member this tab saw in the room when they come back to it', async () => {
    const success = vi.spyOn(notify, 'success')
    setMockSession(MOCK_USER)
    const room = createMockRoom('Movie Night', 'justSwipe', { id: '0190c4a2-0000-7000-8000-0000000000f2', displayName: 'Omar' })
    const me = addMockRoomMember(room.code, MOCK_USER.displayName, { id: MOCK_USER.id })
    if (!me) throw new Error('no room')
    const client = renderRoom(room.code)
    await screen.findByText('Movie Night')

    markMockMemberAway(room.code, me.id)
    await client.invalidateQueries()

    await waitFor(() => expect(success).toHaveBeenCalledWith(AWAY_REJOINED_MESSAGE))
    expect(findMockRoom(room.code)?.members.some((m) => m.id === me.id)).toBe(true)
  })

  it('rejoins an account after a reload (a new tab, nothing cached)', async () => {
    const success = vi.spyOn(notify, 'success')
    setMockSession(MOCK_USER)
    const room = createMockRoom('Late Show', 'justSwipe', { id: '0190c4a2-0000-7000-8000-0000000000f4', displayName: 'Omar' })
    const me = addMockRoomMember(room.code, MOCK_USER.displayName, { id: MOCK_USER.id })
    if (!me) throw new Error('no room')
    renderRoom(room.code)
    await screen.findByText('Late Show')
    cleanup()

    markMockMemberAway(room.code, me.id)
    renderRoom(room.code) // a fresh render with a new QueryClient

    await waitFor(() => expect(success).toHaveBeenCalledWith(AWAY_REJOINED_MESSAGE))
    expect(await screen.findByText('Late Show')).toBeTruthy()
  })

  it('tries once: a full room shows the usual message, no loop', async () => {
    const success = vi.spyOn(notify, 'success')
    const { room, guest } = guestRoom()
    markMockMemberAway(room.code, guest.id)
    for (let i = 0; i < 7; i++) addMockRoomMember(room.code, `Friend ${i}`, { kind: 'guest' })

    renderRoom(room.code)

    expect(await screen.findByText(/full/i)).toBeTruthy()
    expect(success).not.toHaveBeenCalled()
  })

  it('a first visit still shows the join form', async () => {
    setMockSession(null)
    const room = createMockRoom('Open Room', 'justSwipe', { id: '0190c4a2-0000-7000-8000-0000000000f3', displayName: 'Omar' })

    renderRoom(room.code)

    expect(await screen.findByRole('button', { name: /join as a guest/i })).toBeTruthy()
  })
})
