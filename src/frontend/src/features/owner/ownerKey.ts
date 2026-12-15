/**
 * The owner's key on this device (ADR-0046 §4). It arrives once in the address fragment (`/owner#key=…`), which no
 * server, proxy or log ever sees, and is kept in local storage so later visits need only `/owner`. The server decides
 * whether it is right; this file only remembers it.
 */
const STORAGE_KEY = 'ithaca.owner.key'

/** The key in a location hash such as `#key=abc`, or null. */
export function keyFromHash(hash: string): string | null {
  const value = new URLSearchParams(hash.replace(/^#/, '')).get('key')?.trim()
  return value ? value : null
}

export const ownerKey = {
  read: (): string | null => {
    try {
      return globalThis.localStorage?.getItem(STORAGE_KEY) ?? null
    } catch {
      return null
    }
  },
  save: (key: string) => {
    try {
      globalThis.localStorage?.setItem(STORAGE_KEY, key)
    } catch {
      // No storage: the key lasts for this visit only.
    }
  },
  forget: () => {
    try {
      globalThis.localStorage?.removeItem(STORAGE_KEY)
    } catch {
      // Nothing stored.
    }
  },
}
