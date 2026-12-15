import { ApiError } from '@/shared/api'

/**
 * Rooms this browser has been a member of (ADR-0042), so coming back to one after being away, even after a reload or a
 * closed tab, rejoins instead of showing the join form. Only room codes: the server still decides who is a member.
 */
const KEY = 'ithaca.rooms.memberOf'
const MAX = 20

function read(): string[] {
  try {
    const raw = globalThis.localStorage?.getItem(KEY)
    const parsed: unknown = raw ? JSON.parse(raw) : []
    return Array.isArray(parsed) ? parsed.filter((c): c is string => typeof c === 'string') : []
  } catch {
    return []
  }
}

function write(codes: string[]) {
  try {
    globalThis.localStorage?.setItem(KEY, JSON.stringify(codes.slice(-MAX)))
  } catch {
    // No storage: the guest-session check still covers guests.
  }
}

export const roomMemory = {
  has: (code: string) => read().includes(code),
  remember: (code: string) => {
    const codes = read()
    if (!codes.includes(code)) write([...codes, code])
  },
  forget: (code: string) => write(read().filter((c) => c !== code)),
  clear: () => write([]),
}

/** The caller is signed in (or a guest) but not a present member of this room. */
export const isRoomNotMember = (error: unknown) => error instanceof ApiError && error.code === 'room.not_member'

/** The caller simply isn't in this room (yet): no session, or a session that belongs to someone else's room. */
export const isNotInRoom = (error: unknown) => error instanceof ApiError && (error.status === 401 || isRoomNotMember(error))
