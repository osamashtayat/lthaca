// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import { shareOrCopy } from './share'

const PAYLOAD = { title: 'Friday Film Club', url: 'https://ithaca.example/rooms/POP-428' }

const originalShare = navigator.share
const originalClipboard = navigator.clipboard
const originalExecCommand = document.execCommand
const originalMatchMedia = window.matchMedia

function setNavigatorProp<K extends 'share' | 'clipboard'>(key: K, value: Navigator[K] | undefined) {
  Object.defineProperty(navigator, key, { configurable: true, writable: true, value })
}

function setPointerCoarse(matches: boolean) {
  window.matchMedia = vi.fn<(query: string) => MediaQueryList>().mockImplementation(
    (query) => ({ matches: query === '(pointer: coarse)' ? matches : false }) as MediaQueryList,
  )
}

afterEach(() => {
  setNavigatorProp('share', originalShare)
  setNavigatorProp('clipboard', originalClipboard)
  document.execCommand = originalExecCommand
  window.matchMedia = originalMatchMedia
  vi.restoreAllMocks()
})

describe('shareOrCopy', () => {
  it('uses navigator.share on touch devices when available and succeeds', async () => {
    setPointerCoarse(true)
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)

    expect(await shareOrCopy(PAYLOAD)).toBe('shared')
    expect(share).toHaveBeenCalledWith(PAYLOAD)
  })

  it('copies directly on desktop even when navigator.share exists', async () => {
    setPointerCoarse(false)
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockResolvedValue(undefined)
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)
    setNavigatorProp('clipboard', { writeText } as unknown as Clipboard)

    expect(await shareOrCopy(PAYLOAD)).toBe('copied')
    expect(share).not.toHaveBeenCalled()
    expect(writeText).toHaveBeenCalledWith(PAYLOAD.url)
  })

  it('returns cancelled without copying when the user dismisses the share sheet', async () => {
    setPointerCoarse(true)
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockRejectedValue(new DOMException('Dismissed', 'AbortError'))
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)
    setNavigatorProp('clipboard', { writeText } as unknown as Clipboard)

    expect(await shareOrCopy(PAYLOAD)).toBe('cancelled')
    expect(writeText).not.toHaveBeenCalled()
  })

  it('falls back to clipboard when navigator.share rejects with a non-abort error', async () => {
    setPointerCoarse(true)
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockRejectedValue(new DOMException('Not allowed', 'NotAllowedError'))
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)
    setNavigatorProp('clipboard', { writeText } as unknown as Clipboard)

    expect(await shareOrCopy(PAYLOAD)).toBe('copied')
    expect(writeText).toHaveBeenCalledWith(PAYLOAD.url)
  })

  it('falls back to execCommand when navigator.clipboard is unavailable', async () => {
    setNavigatorProp('share', undefined)
    setNavigatorProp('clipboard', undefined)
    document.execCommand = vi.fn<(commandId: string) => boolean>().mockReturnValue(true)

    expect(await shareOrCopy(PAYLOAD)).toBe('copied')
    expect(document.execCommand).toHaveBeenCalledWith('copy')
  })

  it('returns failed when every share and copy mechanism fails', async () => {
    setNavigatorProp('share', undefined)
    setNavigatorProp('clipboard', { writeText: vi.fn<(text: string) => Promise<void>>().mockRejectedValue(new Error('denied')) } as unknown as Clipboard)
    document.execCommand = vi.fn<(commandId: string) => boolean>().mockReturnValue(false)

    expect(await shareOrCopy(PAYLOAD)).toBe('failed')
  })
})
