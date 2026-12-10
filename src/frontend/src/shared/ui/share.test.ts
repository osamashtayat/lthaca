// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import { shareOrCopy } from './share'

const PAYLOAD = { title: 'Friday Film Club', text: 'Join "Friday Film Club" on Ithaca', url: 'https://ithaca.example/rooms/POP-428' }

const originalShare = navigator.share
const originalClipboard = navigator.clipboard
const originalExecCommand = document.execCommand

function setNavigatorProp<K extends 'share' | 'clipboard'>(key: K, value: Navigator[K] | undefined) {
  Object.defineProperty(navigator, key, { configurable: true, writable: true, value })
}

afterEach(() => {
  setNavigatorProp('share', originalShare)
  setNavigatorProp('clipboard', originalClipboard)
  document.execCommand = originalExecCommand
  vi.restoreAllMocks()
})

describe('shareOrCopy', () => {
  it('uses navigator.share when available and succeeds', async () => {
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)

    expect(await shareOrCopy(PAYLOAD)).toBe('shared')
    expect(share).toHaveBeenCalledWith(PAYLOAD)
  })

  it('returns cancelled without copying when the user dismisses the share sheet', async () => {
    const share = vi.fn<(data?: ShareData) => Promise<void>>().mockRejectedValue(new DOMException('Dismissed', 'AbortError'))
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue(undefined)
    setNavigatorProp('share', share)
    setNavigatorProp('clipboard', { writeText } as unknown as Clipboard)

    expect(await shareOrCopy(PAYLOAD)).toBe('cancelled')
    expect(writeText).not.toHaveBeenCalled()
  })

  it('falls back to clipboard when navigator.share rejects with a non-abort error', async () => {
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
