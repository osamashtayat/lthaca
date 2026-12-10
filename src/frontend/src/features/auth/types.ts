import type { components } from '@/shared/api'

export type CurrentUser = components['schemas']['CurrentUserDto']

/**
 * A `User` for the solo screens (decks, mood, taste, library, imports): a signed-in account or an anonymous user
 * (ADR-0039). A room guest (`kind: "guest"`) is not one.
 */
export function isUser(user: CurrentUser | null | undefined): user is CurrentUser {
  return user?.kind === 'user' || user?.kind === 'anonymous'
}

/** A signed-in account (email and password): what profile, hosting a room and "Sign out" need. Anonymous users aren't. */
export function isAccount(user: CurrentUser | null | undefined): user is CurrentUser {
  return user?.kind === 'user'
}

/** An anonymous user (ADR-0039): uses the solo screens, sees "Sign in" and the "create an account" nudges. */
export function isAnonymous(user: CurrentUser | null | undefined): user is CurrentUser {
  return user?.kind === 'anonymous'
}
