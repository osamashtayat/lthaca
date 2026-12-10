import type { components } from '@/shared/api'

type CurrentUserDto = components['schemas']['CurrentUserDto']

/** Mock accounts: sample content for dev and tests. The rules in handlers.ts (password 8–128, name 1–40, taken email) mirror api-contract §4. */
export const MOCK_USER: CurrentUserDto = {
  kind: 'user',
  id: '0190c4a2-0000-7000-8000-000000000001',
  displayName: 'Lina',
  email: 'lina@example.com',
  roomCode: null,
  emailVerified: true,
}
export const MOCK_PASSWORD = 'Password1!'
export const MOCK_GUEST: CurrentUserDto = {
  kind: 'guest',
  id: '0190c4a2-0000-7000-8000-000000000002',
  displayName: 'Guest',
  email: null,
  roomCode: 'ABCD',
  emailVerified: false,
}

/**
 * The anonymous user `POST /api/auth/anonymous` mints for a visitor (ADR-0039). The mock stores (library, decks, moods,
 * imports, taste) hold one set of data for whoever is signed in, so on sign-in or register this user's picks are the
 * account's, as the server's move makes them; only room memberships carry an id and are moved (handlers.ts).
 */
export const MOCK_ANONYMOUS: CurrentUserDto = {
  kind: 'anonymous',
  id: '0190c4a2-0000-7000-8000-000000000003',
  displayName: '',
  email: null,
  roomCode: null,
  emailVerified: false,
}

/** A user for the solo endpoints (api-contract §4 "user"): an account or an anonymous user. */
export function isMockUser(session: CurrentUserDto | null): session is CurrentUserDto {
  return session?.kind === 'user' || session?.kind === 'anonymous'
}

const SESSION_KEY = 'ithaca.mock.session'

type Account = { user: CurrentUserDto; password: string }
const initialAccounts = (): Map<string, Account> =>
  new Map([[MOCK_USER.email ?? '', { user: MOCK_USER, password: MOCK_PASSWORD }]])

let accounts = initialAccounts()
let session: CurrentUserDto | null = readSession()

function readSession(): CurrentUserDto | null {
  try {
    const raw = globalThis.sessionStorage?.getItem(SESSION_KEY)
    return raw === null || raw === undefined ? MOCK_USER : (JSON.parse(raw) as CurrentUserDto | null)
  } catch {
    return MOCK_USER
  }
}

function writeSession(value: CurrentUserDto | null) {
  session = value
  try {
    // Survives a page reload in the dev server (the mock worker restarts with the page).
    globalThis.sessionStorage?.setItem(SESSION_KEY, JSON.stringify(value))
  } catch {
    // No storage (private mode, node): the in-memory value is enough.
  }
}

/** Signed in as the mock user by default; tests switch it with `setMockSession(null | MOCK_GUEST | MOCK_ANONYMOUS | …)`. */
export function getMockSession(): CurrentUserDto | null {
  return session
}

export function setMockSession(value: CurrentUserDto | null) {
  writeSession(value)
}

export function findMockAccount(email: string, password: string): CurrentUserDto | undefined {
  const account = accounts.get(email.trim().toLowerCase())
  return account && account.password === password ? account.user : undefined
}

/** When the mock accounts "joined" (api-contract §14 `createdAt`). */
export const MOCK_CREATED_AT = '2026-11-01T09:00:00Z'

function sessionAccount(): Account | undefined {
  return session?.kind === 'user' ? accounts.get(session.email ?? '') : undefined
}

export function isMockPassword(password: string): boolean {
  return sessionAccount()?.password === password
}

export function setMockDisplayName(displayName: string): CurrentUserDto | undefined {
  const account = sessionAccount()
  if (!account) return undefined
  account.user = { ...account.user, displayName }
  writeSession(account.user)
  return account.user
}

export function setMockPassword(password: string) {
  const account = sessionAccount()
  if (account) account.password = password
}

/** Removes the signed-in account (its email can register again) and signs out. */
export function deleteMockAccount() {
  const account = sessionAccount()
  if (account) accounts.delete(account.user.email ?? '')
  writeSession(null)
}

export function isMockEmailTaken(email: string): boolean {
  return accounts.has(email.trim().toLowerCase())
}

export function addMockAccount(email: string, password: string, displayName: string): CurrentUserDto {
  const user: CurrentUserDto = {
    kind: 'user',
    id: `0190c4a2-0000-7000-8000-${String(accounts.size + 100).padStart(12, '0')}`,
    displayName,
    email: email.trim().toLowerCase(),
    roomCode: null,
    emailVerified: false,
  }
  accounts.set(user.email ?? '', { user, password })
  return user
}

/** The one reset link the mock accepts (the "emailed" token); any other token is expired or used (api-contract §4). */
export const MOCK_RESET_TOKEN = 'mock-reset-token'

/** The one verification link the mock accepts (api-contract §4). */
export const MOCK_VERIFICATION_TOKEN = 'mock-verify-token'

/** Marks the signed-in mock user (or default mock user) verified. */
export function verifyMockEmail() {
  const account = sessionAccount() ?? accounts.get(MOCK_USER.email ?? '')
  if (!account) return
  account.user = { ...account.user, emailVerified: true }
  if (session?.id === account.user.id) writeSession(account.user)
}

/** Sets that account's password and returns the user, or undefined when there is no such account. */
export function resetMockPassword(email: string, password: string): CurrentUserDto | undefined {
  const account = accounts.get(email.trim().toLowerCase())
  if (!account) return undefined
  account.password = password
  return account.user
}

/** Called from src/test/setup.ts after every test. */
export function resetMockAuth() {
  accounts = initialAccounts()
  try {
    globalThis.sessionStorage?.removeItem(SESSION_KEY)
  } catch {
    // ignore
  }
  session = MOCK_USER
}
