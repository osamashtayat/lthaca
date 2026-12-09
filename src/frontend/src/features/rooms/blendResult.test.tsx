// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { MOCK_USER } from '@/mocks/authStore'
import { addMockRoomMember, blendMockRoom, createMockRoom, MOCK_TASTE_ROOM_CODE, setMockMemberReady } from '@/mocks/roomStore'
import { queryKeys } from '@/shared/query'
import { RoomPage, RoomResultPage } from '@/features/rooms'

vi.mock('@/shared/notify', () => ({
  notify: { apiError: vi.fn<(e?: unknown) => void>(), error: vi.fn<(m: string) => void>(), success: vi.fn<(m: string) => void>(), info: vi.fn<(m: string) => void>() },
}))

afterEach(cleanup)

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>
}

function renderAt(path: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/" element={<p>Tonight</p>} />
          <Route path="/rooms/:code" element={<RoomPage />} />
          <Route path="/rooms/:code/swipe" element={<p>swipe screen</p>} />
          <Route path="/rooms/:code/result" element={<RoomResultPage />} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return client
}

/** The blend picks carry a match and "because", and nothing from voting: no counts, no names, no AI reason. */
function expectBlendPicks() {
  const picks = within(screen.getByRole('list')).getAllByRole('listitem')
  expect(picks).toHaveLength(3)
  expect(screen.getByText('96% group match')).toBeTruthy()
  expect(screen.getByText('91% group match')).toBeTruthy()
  expect(screen.getAllByText(/^Because the group loved /).length).toBe(3)
  expect(screen.queryByText(/want(s)? to watch it|said no|passed: they've seen it|strong fit for the group/)).toBeNull()
  expect(screen.queryByRole('heading', { name: 'Close call' })).toBeNull()
}

describe('Taste room blend result (ADR-0035)', () => {
  it('the host starts with "Find our film" and lands on the blend', async () => {
    const room = createMockRoom('Blend', 'taste', MOCK_USER)
    setMockMemberReady(room.code, room.me.id, true)
    const user = userEvent.setup()
    renderAt(`/rooms/${room.code}`)
    await user.click(await screen.findByRole('button', { name: 'Find our film · 1 OF 1 READY' }))
    expect(await screen.findByRole('heading', { name: "Your group's picks" })).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe(`/rooms/${room.code}/result`)
    expectBlendPicks()
  })

  it('a member waiting in the lobby lands on the blend after roomMatched', async () => {
    addMockRoomMember(MOCK_TASTE_ROOM_CODE, 'Lina', { id: MOCK_USER.id })
    setMockMemberReady(MOCK_TASTE_ROOM_CODE, MOCK_USER.id, true)
    const client = renderAt(`/rooms/${MOCK_TASTE_ROOM_CODE}`)
    expect(await screen.findByText(/Waiting for Omar to start/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Find our film/ })).toBeNull() // host-only control
    blendMockRoom(MOCK_TASTE_ROOM_CODE) // the host started; roomMatched makes the client re-read the room
    await client.invalidateQueries({ queryKey: queryKeys.rooms.detail(MOCK_TASTE_ROOM_CODE), exact: true })
    expect(await screen.findByRole('heading', { name: "Your group's picks" })).toBeTruthy()
    await waitFor(() => expect(screen.getByTestId('where').textContent).toBe(`/rooms/${MOCK_TASTE_ROOM_CODE}/result`))
    expectBlendPicks()
  })
})
