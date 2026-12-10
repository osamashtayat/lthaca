// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { MOCK_USER } from '@/mocks/authStore'
import {
  addMockRoomMember,
  createMockRoom,
  extendMockRoom,
  finishMockRoom,
  matchMockRoom,
  MOCK_DECK_SIZE,
  MOCK_ROOM_CODE,
  scriptMockVotes,
  setMockRoomStatus,
} from '@/mocks/roomStore'
import type { RoomEventHandlers } from '@/shared/realtime'

const captured: { handlers: RoomEventHandlers } = { handlers: {} }
vi.mock('@/shared/realtime', () => ({
  useRoomHub: ({ handlers }: { handlers: RoomEventHandlers }) => {
    captured.handlers = handlers
    return { status: 'connected' }
  },
}))
vi.mock('@/shared/notify', () => ({
  notify: { apiError: vi.fn<(e?: unknown) => void>(), error: vi.fn<(m: string) => void>(), success: vi.fn<(m: string) => void>(), info: vi.fn<(m: string) => void>() },
}))

import { RoomLayout, RoomResultPage, RoomSwipePage } from '@/features/rooms'

afterEach(() => {
  cleanup()
  captured.handlers = {}
})

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>
}

function renderRoomAt(path: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/rooms/:code" element={<RoomLayout />}>
            <Route index element={<p>lobby screen</p>} />
            <Route path="swipe" element={<RoomSwipePage />} />
            <Route path="result" element={<RoomResultPage />} />
          </Route>
          <Route path="/" element={<p>Tonight</p>} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return client
}

/** Votes all 15 cards in round 1 with no unanimous match (pick 1 has 1 yes, 1 no). */
function scriptCloseCallRound(code: string, hostId: string, friendId: string) {
  const hostVotes: Record<number, 'right' | 'left'> = { 1: 'right' }
  const friendVotes: Record<number, 'right' | 'left'> = { 1: 'left' }
  for (let pos = 2; pos <= MOCK_DECK_SIZE; pos++) {
    hostVotes[pos] = 'left'
    friendVotes[pos] = 'left'
  }
  scriptMockVotes(code, hostId, hostVotes)
  scriptMockVotes(code, friendId, friendVotes)
  finishMockRoom(code)
}

describe('Close call with recommendations and "Swipe 15 more" (ADR-0034)', () => {
  it('renders deck and recommended picks, lets the host extend to 30, and lands on swiping at "15 OF 30"', async () => {
    const room = createMockRoom('Friday Film Club', 'justSwipe', MOCK_USER)
    const omar = addMockRoomMember(room.code, 'Omar')
    setMockRoomStatus(room.code, 'swiping')
    scriptCloseCallRound(room.code, room.me.id, omar?.id ?? '')

    const user = userEvent.setup()
    renderRoomAt(`/rooms/${room.code}/result`)

    expect(await screen.findByRole('heading', { name: 'Close call' })).toBeTruthy()
    const [firstPick, ...recommendedPicks] = screen.getAllByRole('article')
    expect(firstPick).toBeTruthy()
    expect(recommendedPicks).toHaveLength(2)

    // Pick 1: deck pick with votes and AI reason, no "Recommended for your group" label.
    if (!firstPick) throw new Error('expected first pick')
    expect(within(firstPick).getByText('Lina wants to watch it')).toBeTruthy()
    expect(within(firstPick).getByText('1 said no')).toBeTruthy()
    expect(within(firstPick).queryByText('Recommended for your group')).toBeNull()

    // Picks 2–3: recommended picks labelled "Recommended for your group" with their reason and no vote lines.
    for (const rec of recommendedPicks) {
      expect(within(rec).getByText('Recommended for your group')).toBeTruthy()
      expect(within(rec).getByText(/is a strong fit for the group tonight\./)).toBeTruthy()
      expect(within(rec).queryByText(/want(s)? to watch it|said no|passed: they've seen it/)).toBeNull()
    }

    // Host clicks "Swipe 15 more" and lands on swiping at "15 OF 30" with card 16 ready.
    await user.click(screen.getByRole('button', { name: 'Swipe 15 more' }))
    expect(await screen.findByText(/LIVE · 2 SWIPING · 15 OF 30/)).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe(`/rooms/${room.code}/swipe`)
    expect(screen.getByRole('heading', { level: 2, name: 'Late Night Feature #16' })).toBeTruthy()

    // Finishing round 2 at 30 cards sets canExtend: false — no button anymore.
    await user.click(screen.getByRole('button', { name: 'Finish now' }))
    expect(await screen.findByRole('heading', { name: 'Close call' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Swipe 15 more' })).toBeNull()
  })

  it('shows the non-host note and follows to swiping when deckExtended arrives', async () => {
    const me = addMockRoomMember(MOCK_ROOM_CODE, 'Lina', { id: MOCK_USER.id })
    setMockRoomStatus(MOCK_ROOM_CODE, 'swiping')
    const hostId = '0190c4a2-0000-7000-8000-0000000000a1'
    scriptCloseCallRound(MOCK_ROOM_CODE, hostId, me?.id ?? '')

    renderRoomAt(`/rooms/${MOCK_ROOM_CODE}/result`)

    expect(await screen.findByRole('heading', { name: 'Close call' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Swipe 15 more' })).toBeNull()
    expect(screen.getByText('The host can deal 15 more')).toBeTruthy()

    // Host extends on the server; hub broadcasts deckExtended to everyone on the result screen.
    extendMockRoom(MOCK_ROOM_CODE)
    act(() => {
      captured.handlers.deckExtended?.({ roomId: '0190c4a2-0000-7000-8000-0000000000b1', fromPosition: 16, deckSize: 30 })
    })

    await waitFor(() => expect(screen.getByTestId('where').textContent).toBe(`/rooms/${MOCK_ROOM_CODE}/swipe`))
    expect(await screen.findByText(/15 OF 30/)).toBeTruthy()
  })

  it('shows no extend button or note after a match', async () => {
    const room = createMockRoom('Friday Film Club', 'justSwipe', MOCK_USER)
    addMockRoomMember(room.code, 'Omar')
    setMockRoomStatus(room.code, 'swiping')
    matchMockRoom(room.code, 550)

    renderRoomAt(`/rooms/${room.code}/result`)

    expect(await screen.findByRole('heading', { name: "It's a match!" })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Swipe 15 more' })).toBeNull()
    expect(screen.queryByText('The host can deal 15 more')).toBeNull()
  })
})
