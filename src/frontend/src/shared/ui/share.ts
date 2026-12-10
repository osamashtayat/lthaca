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

/**
 * Shares a link via the OS share sheet when available, falling back to copying the URL to the clipboard
 * (Clipboard API first, then `execCommand('copy')` for non-HTTPS contexts). Dismissing the share sheet
 * returns `'cancelled'`; any other share error falls through to copy.
 */
export async function shareOrCopy(payload: SharePayload): Promise<ShareOutcome> {
  if (typeof navigator !== 'undefined' && typeof navigator.share === 'function') {
    try {
      await navigator.share(payload)
      return 'shared'
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') return 'cancelled'
      // Desktop / unsupported contexts can reject `navigator.share`: fall through to copying the URL.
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
