export type ShareOutcome = 'shared' | 'copied' | 'cancelled' | 'failed'

export type SharePayload = {
  title: string
  text?: string
  url: string
}

function legacyCopy(text: string): boolean {
  if (typeof document === 'undefined' || !document.body) return false
  const area = document.createElement('textarea')
  area.value = text
  area.setAttribute('readonly', '')
  area.className = 'sr-only'
  document.body.appendChild(area)
  area.focus()
  area.select()
  area.setSelectionRange(0, text.length)
  try {
    return typeof document.execCommand === 'function' && document.execCommand('copy')
  } catch {
    return false
  } finally {
    area.remove()
  }
}

const isTouchDevice = () => typeof window !== 'undefined' && Boolean(window.matchMedia?.('(pointer: coarse)').matches)

/**
 * Shares a link via the OS share sheet on touch/mobile devices when available, and copies the URL directly to the
 * clipboard on desktop (where the OS share popover adds extra clicks and can mangle copied URLs). Falls back from
 * Clipboard API to `execCommand('copy')` for non-HTTPS contexts.
 */
export async function shareOrCopy(payload: SharePayload): Promise<ShareOutcome> {
  if (isTouchDevice() && typeof navigator !== 'undefined' && typeof navigator.share === 'function') {
    try {
      await navigator.share(payload)
      return 'shared'
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') return 'cancelled'
      // Unsupported contexts can reject `navigator.share`: fall through to copying the URL.
    }
  }

  if (typeof navigator !== 'undefined' && typeof navigator.clipboard?.writeText === 'function') {
    try {
      await navigator.clipboard.writeText(payload.url)
      return 'copied'
    } catch {
      // Clipboard API may be blocked or unfocused; try the legacy fallback below.
    }
  }

  return legacyCopy(payload.url) ? 'copied' : 'failed'
}

export type ShareFileOutcome = 'shared' | 'downloaded' | 'cancelled'

/** Saves a file through a temporary link: the fallback where the browser can't share files. */
function download(file: File) {
  const url = URL.createObjectURL(file)
  const link = document.createElement('a')
  link.href = url
  link.download = file.name
  link.className = 'sr-only'
  document.body.appendChild(link)
  link.click()
  link.remove()
  // Revoke after the click has started the download.
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/**
 * Shares a file (a result card image) via the OS share sheet where the browser can share files (most phones), so it
 * can go straight to WhatsApp or Instagram Stories; downloads it everywhere else (most desktops). ADR-0043.
 */
export async function shareFileOrDownload(file: File, payload: { title: string; text?: string }): Promise<ShareFileOutcome> {
  const data: ShareData = { files: [file], ...payload }
  if (typeof navigator !== 'undefined' && typeof navigator.share === 'function' && navigator.canShare?.(data)) {
    try {
      await navigator.share(data)
      return 'shared'
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') return 'cancelled'
      // A share sheet that refuses (e.g. not allowed in this context) falls through to the download.
    }
  }
  download(file)
  return 'downloaded'
}
