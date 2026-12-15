// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { MOCK_USER } from '@/mocks/authStore'
import { addMockRoomMember, createMockRoom, matchMockRoom, setMockRoomStatus } from '@/mocks/roomStore'
import { ShareResult } from './components/ShareResult'
import { resultCardContent, resultCardFileName, resultCardShareText } from './resultCard'
import type { RoomPick } from './types'

vi.mock('@/shared/realtime', () => ({ useRoomHub: () => ({ status: 'connected' }) }))
vi.mock('@/shared/notify', () => ({
  notify: { apiError: vi.fn<(e?: unknown) => void>(), error: vi.fn<(m: string) => void>(), success: vi.fn<(m: string) => void>(), info: vi.fn<(m: string) => void>() },
}))
// jsdom has no canvas: the drawing is replaced by a fixed PNG blob; what goes on the card is tested through resultCardContent.
const renderResultCard = vi.fn<(content: unknown, format: string) => Promise<Blob>>(() => Promise.resolve(new Blob(['png'], { type: 'image/png' })))
vi.mock('./resultCardImage', () => ({ renderResultCard: (content: unknown, format: string) => renderResultCard(content, format) }))

import { notify } from '@/shared/notify'
import { RoomLayout, RoomResultPage } from '@/features/rooms'

const pick = (rank: number, title: string, extra: Partial<RoomPick> = {}): RoomPick => ({
  rank,
  film: { tmdbId: rank, title, releaseYear: 2016, posterPath: `/${rank}.jpg`, runtimeMinutes: 116, genres: [], voteAverage: null },
  yesCount: 2,
  noCount: 1,
  yes: ['member-omar'],
  seen: ['member-lina'],
  reason: 'Omar and Lina both love slow sci-fi.',
  source: 'deck',
  match: null,
  because: [],
  ...extra,
})

function setShare(share: ((data: ShareData) => Promise<void>) | undefined, canShare = true) {
  Object.defineProperty(navigator, 'share', { configurable: true, writable: true, value: share })
  Object.defineProperty(navigator, 'canShare', { configurable: true, writable: true, value: share ? () => canShare : undefined })
}

// jsdom has no object URLs: stand-ins for these tests, put back afterwards.
const { createObjectURL, revokeObjectURL } = URL
beforeEach(() => {
  URL.createObjectURL = vi.fn<(o: Blob) => string>(() => 'blob:card')
  URL.revokeObjectURL = vi.fn<(u: string) => void>()
})

afterEach(() => {
  cleanup()
  setShare(undefined)
  vi.clearAllMocks()
  URL.createObjectURL = createObjectURL
  URL.revokeObjectURL = revokeObjectURL
})

describe('result card content (ADR-0043)', () => {
  it('shows only the matched film for a match', () => {
    const content = resultCardContent({ kind: 'match', picks: [pick(1, 'Arrival')] })
    expect(content).toEqual({ kind: 'match', headline: 'Our room matched on', films: [{ title: 'Arrival', year: 2016, posterPath: '/1.jpg' }] })
    expect(content && resultCardShareText(content)).toBe('Our room matched on Arrival. Pick yours on Ithaca.')
  })

  it('shows up to three films as the top picks for a close call or a blend', () => {
    const picks = [pick(1, 'Arrival'), pick(2, 'Heat'), pick(3, 'Paddington 2'), pick(4, 'Extra')]
    expect(resultCardContent({ kind: 'compromise', picks })?.headline).toBe("Our room's top 3")
    expect(resultCardContent({ kind: 'blend', picks })?.films.map((f) => f.title)).toEqual(['Arrival', 'Heat', 'Paddington 2'])
    expect(resultCardContent({ kind: 'compromise', picks: picks.slice(0, 1) })?.headline).toBe("Our room's pick")
    expect(resultCardContent({ kind: 'compromise', picks: [] })).toBeNull()
  })

  it('never carries member ids, vote counts or reasons', () => {
    const json = JSON.stringify(resultCardContent({ kind: 'compromise', picks: [pick(1, 'Arrival'), pick(2, 'Heat')] }))
    expect(json).not.toMatch(/member-|Omar|Lina|yesCount|noCount|reason/)
  })

  it('names the file after the first film and the size', () => {
    const content = resultCardContent({ kind: 'match', picks: [pick(1, 'Amélie: Le Fabuleux Destin!')] })
    expect(content && resultCardFileName(content, 'story')).toBe('ithaca-match-amelie-le-fabuleux-destin-story.png')
  })
})

function renderResult(code: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[`/rooms/${code}/result`]}>
        <Routes>
          <Route path="/rooms/:code" element={<RoomLayout />}>
            <Route path="result" element={<RoomResultPage />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

function matchedRoom() {
  const room = createMockRoom('Friday Film Club', 'justSwipe', MOCK_USER)
  addMockRoomMember(room.code, 'Omar')
  setMockRoomStatus(room.code, 'swiping')
  matchMockRoom(room.code, 550)
  return room.code
}

describe('Share result on the room result', () => {
  it('makes the picture when the sheet opens and shares it as a PNG file', async () => {
    const share = vi.fn<(data: ShareData) => Promise<void>>(() => Promise.resolve())
    setShare(share)
    const user = userEvent.setup()
    renderResult(matchedRoom())

    await user.click(await screen.findByRole('button', { name: 'Share result' }))
    expect(await screen.findByRole('img', { name: /^Card: Our room matched on/ })).toBeTruthy()
    expect(renderResultCard).toHaveBeenLastCalledWith(expect.objectContaining({ kind: 'match' }), 'story')

    await user.click(screen.getByRole('radio', { name: 'Chats' }))
    await waitFor(() => expect(renderResultCard).toHaveBeenLastCalledWith(expect.anything(), 'square'))

    await user.click(await screen.findByRole('button', { name: 'Share picture' }))
    expect(share).toHaveBeenCalledOnce()
    const file = share.mock.calls[0]?.[0].files?.[0]
    expect(file?.type).toBe('image/png')
    expect(file?.name).toMatch(/^ithaca-match-.+-square\.png$/)
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
  })

  it('downloads the picture where files cannot be shared', async () => {
    setShare(vi.fn<(data: ShareData) => Promise<void>>(), false)
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    const user = userEvent.setup()
    renderResult(matchedRoom())

    await user.click(await screen.findByRole('button', { name: 'Share result' }))
    await screen.findByRole('img', { name: /^Card:/ })
    await user.click(screen.getByRole('button', { name: 'Share picture' }))

    expect(click).toHaveBeenCalledOnce()
    expect(notify.success).toHaveBeenCalledWith('Picture saved')
  })

  it('keeps the sheet open when the share sheet is cancelled', async () => {
    setShare(() => Promise.reject(new DOMException('cancelled', 'AbortError')))
    const user = userEvent.setup()
    renderResult(matchedRoom())

    await user.click(await screen.findByRole('button', { name: 'Share result' }))
    await screen.findByRole('img', { name: /^Card:/ })
    await user.click(screen.getByRole('button', { name: 'Share picture' }))
    expect(screen.getByRole('dialog')).toBeTruthy()
  })

  it('offers a retry when the picture cannot be made', async () => {
    renderResultCard.mockRejectedValueOnce(new Error('tainted'))
    const user = userEvent.setup()
    renderResult(matchedRoom())

    await user.click(await screen.findByRole('button', { name: 'Share result' }))
    await user.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('img', { name: /^Card:/ })).toBeTruthy()
    expect(renderResultCard).toHaveBeenCalledTimes(2)
  })

  it('shows no button when there is nothing to share', () => {
    render(<ShareResult result={{ kind: 'compromise', picks: [] }} />)
    expect(screen.queryByRole('button', { name: 'Share result' })).toBeNull()
  })
})
