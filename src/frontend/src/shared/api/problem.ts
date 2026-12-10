import { ApiError, NETWORK_ERROR_CODE } from './apiError'

/**
 * User-facing text for every error `code` the API can return. The code list lives in
 * `Ithaca.Domain/Errors/ErrorCodes.cs`; a backend test fails if a code exists there without a message here.
 * Say what happened and what to do next.
 */
export const PROBLEM_MESSAGES = {
  validation: 'Some of that information is not valid. Check it and try again.',
  not_found: "We couldn't find that.",
  conflict: 'That changed in the meantime. Refresh and try again.',
  'server.error': 'Something went wrong on our side. Try again in a moment.',
  'server.not_implemented': "This part of Ithaca isn't ready yet. Check back soon.",
  'health.database_unavailable': "Ithaca can't reach its database right now. Try again in a moment.",
  'film.not_found': "This film isn't in our catalog yet.",
  'auth.antiforgery_failed': 'Your session needs a refresh. Reload the page and try again.',
  'auth.unauthenticated': 'Sign in to keep going.',
  'auth.invalid_credentials': "That email and password don't match. Try again.",
  'auth.forbidden': "You don't have access to that.",
  'auth.email_taken': 'That email already has an account. Sign in instead.',
  'auth.guest_session': "You're in a room as a guest. Sign in, or leave the room, to use Ithaca on your own.",
  'auth.invalid_reset_token': 'That reset link has expired or was already used. Ask for a new one.',
  'auth.invalid_verification_token': 'That verification link is not valid or has expired. Ask for a new one from your profile.',
  'deck.not_found': "We couldn't find that deck. Start a new one.",
  'deck.item_not_found': "That card isn't in this deck anymore. Refresh and keep swiping.",
  'deck.already_swiped': 'You already swiped this one.',
  'deck.no_yeses': 'Swipe right on a few films first, then see your top picks.',
  'request.too_large': 'That file is too big to upload.',
  'profile.wrong_password': "That password isn't right. Try again.",
  'import.not_found': "We couldn't find that import.",
  'import.invalid_file': "That doesn't look like a Letterboxd export. Upload the ZIP from Letterboxd, or one CSV from it.",
  'import.already_running': 'An import is already running. Wait for it to finish, then try again.',
  'import.file_too_large': 'That export is too big to import in one go.',
  'import.nothing_to_import': 'That export has no films in it yet. Log some on Letterboxd, then export again.',
  'import.too_many_films': 'That export has more films than we can import at once.',
  'taste.not_ready': 'We need a few films you love first. Like or rate some, or import your Letterboxd.',
  'taste.too_many_excluded': "You've skipped a lot of films. Start over to see the list again.",
  'room.not_found': "We couldn't find that room. Check the code or ask for a new link.",
  'room.not_member': 'Join this room first.',
  'room.not_host': 'Only the host can do that.',
  'room.already_voted': 'You already voted on this one.',
  'room.closed': 'This room is closed. Ask the host for a new one.',
  'room.full': 'This room is full.',
  'room.invalid_state': 'The room has moved on. Refresh to catch up.',
  'room.no_result': "There's no result yet. Keep swiping.",
  'room.deck_full': "This room has already dealt all its films.",
  'room.refresh_not_allowed': 'At least half the room needs to ask for other films first.',
  'room.no_more_films': "We're out of new films for this group. Pick one of these.",
  'mood.unclear': 'We couldn\'t find a mood in that. Try something like "funny and under 2 hours", or tap a mood above.',
  'mood.text_unavailable': "Mood text isn't available right now. Pick a few moods instead.",
  'mood.not_found': "We couldn't find those picks. Start a new mood.",
  'mood.refine_limit': "That's as far as these picks go. Start a new mood to keep looking.",
  'rate.limited': "You're going a bit fast. Wait a moment, then try again.",
  'ai.invalid_output': "We couldn't come up with picks this time. Try again.",
  'ai.unavailable': 'Our movie brain is taking a break. Try again in a minute.',
  'tmdb.unavailable': "We can't load film details right now. Try again in a moment.",
  'wikidata.unavailable': "Film facts aren't available right now. Try again later.",
  'ai.refused': "We can't help with that request. Try describing your mood differently.",
} as const satisfies Record<string, string>

export type ProblemCode = keyof typeof PROBLEM_MESSAGES

const NETWORK_MESSAGE = "Can't reach Ithaca. Check your connection and try again."
const GENERIC_MESSAGE = 'Something went wrong. Try again.'

function isKnownCode(code: string): code is ProblemCode {
  return Object.hasOwn(PROBLEM_MESSAGES, code)
}

/** The text to show a user for any thrown value. Mapped from `code`, with a status-based fallback. Never the server's `detail`. */
export function toUserMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return GENERIC_MESSAGE
  if (error.code === NETWORK_ERROR_CODE) return NETWORK_MESSAGE
  if (isKnownCode(error.code)) return PROBLEM_MESSAGES[error.code]
  if (error.status === 404) return PROBLEM_MESSAGES.not_found
  if (error.status >= 500) return PROBLEM_MESSAGES['server.error']
  return GENERIC_MESSAGE
}

/** The first server message for a form field from a 400 response, or undefined. */
export function serverFieldError(error: unknown, field: string): string | undefined {
  if (!(error instanceof ApiError)) return undefined
  const key = Object.keys(error.fieldErrors).find((name) => name === field || name.startsWith(`${field}.`))
  return key ? error.fieldErrors[key]?.[0] : undefined
}
