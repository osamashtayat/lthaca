# ADR-0039: Anonymous accounts for solo use, moved to the account on sign-in

- **Status:** Accepted (owner, 2026-12-10)
- **Date:** 2026-12-10
- **Supersedes:** api-contract.md A3 and backlog P-05 ("solo needs an account"); ADR-0024 Q1 / A15 ("import needs an
  account")
- **Amends:** ADR-0012 and ADR-0023 (a third kind of principal in the same cookie scheme)
- **Built by:** BE-30a (contract and stubs), BE-30 (backend), FE-30 (screens)

## Context
Swipe, By mood, By taste, the Letterboxd import and My Cinema (like, save, seen, rate) are user-only. A visitor who
taps any of them on Tonight lands on `/sign-in` before seeing what Ithaca does. The owner wants people to try them
first, and when they register or sign in, to keep everything they did: likes, saves, seen, ratings, decks, mood picks,
taste picks and dismissals, and imports.

The obvious idea is to keep a visitor's data in `localStorage` and send it up on sign-in. It doesn't fit:
- **The import is server work.** It parses an upload of up to 25 MB, looks missing films up on TMDB and adds them to the
  catalog in a background job (ADR-0024). The browser has nowhere to keep that.
- **Decks, mood and taste are built from server state.** Dealing a deck skips the caller's seen films; mood candidates
  skip seen and dismissed films; the `TasteProfile` is read from `user_films` and `taste_dismissals`. A browser-held
  history would need a second input path on every endpoint, or the rules copied into the client (AGENTS.md §2 forbids
  business rules in components).
- **The merge would trust the client:** a bulk "these are my likes" upload. ADR-0012 already keeps identity out of
  browser storage.

Ithaca already has the shape of the alternative: every solo table is keyed by `user_id`, and `SignInCompletion` →
`GuestUpgrade` already moves a room guest's membership, votes and taste picks to the user on register, sign-in and
password reset. This is the "anonymous account, linked on sign-up" pattern (Firebase anonymous auth, Supabase anonymous
sign-ins).

## Decision
1. **Anonymous user.** A visitor who starts a solo action gets a real `User` row with `IsAnonymous = true`, no email
   and no password (`UserName` is already the user id). It is signed in with the normal `ithaca_session` cookie (30
   days, sliding, ADR-0023). `Actor` gains `IsAnonymous`; `IsUser` stays true, so the solo services work unchanged.
   It is not a `Guest`: a guest belongs to one room; an anonymous user has a library and solo history.
2. **Created lazily, by IP-limited call.** `POST /api/auth/anonymous` (antiforgery as every unsafe request,
   `[IssueXsrfToken]`) creates one when the caller has no session, and answers with the current session otherwise. It
   is rate-limited by IP, so every identity is still minted through an IP-limited call (api-contract.md §2) and
   dropping the cookie can't reset per-id limits. A room guest who calls it gets 409; they sign in or leave the room.
3. **Two policies.** `AuthPolicies.User` (decks, moods, taste, library, imports) admits anonymous users.
   A new `AuthPolicies.Account` admits real accounts only: profile and account deletion, creating a room,
   resend-verification. An anonymous user on an `Account` endpoint gets 401 `auth.unauthenticated`, so the SPA sends
   them to sign in.
4. **Rooms: join, not create.** An anonymous user who joins a room becomes a `RoomMember` with their user id and the
   display name they type; their session is not swapped for a guest cookie, so their solo data stays. Creating a room
   still needs an account.
5. **Moved on sign-in.** On register, sign-in and password reset, when the previous actor was anonymous and the new
   user is a different one, everything moves to the account in one save (room events after the commit):

   | Data | Rule |
   |---|---|
   | `user_films` | Moved where the account has no row for the film; otherwise `seen`, `liked` and `onWatchlist` are OR-ed and the rating copied only where the account has none ("never remove; the account wins", the `UserFilm.MergeImport` rule, one method in `UserFilm`) |
   | `taste_dismissals` | Union |
   | solo `decks`, `mood_queries` | Reassigned |
   | `import_jobs` | Reassigned; if both have an active job, the anonymous one is cancelled and the user is told to import again (keeps one active job per user) |
   | `room_members` | Moved as `GuestUpgrade` moves a guest's; if the account is already in that room, the anonymous membership ends |

   Register uses the same path (a new account, then the move), so there is one code path and one set of tests.
   The anonymous user is then marked merged into the account and deleted later by the purge, not inline: the import job
   re-reads its owner each batch (following the merge) so a batch already running can't write to a deleted user.
6. **Purge after 30 idle days.** A job deletes anonymous users not seen for 30 days (the cookie's own lifetime: after
   that nobody can reach the data) and merged ones after an hour; cascades remove their rows, catalog films stay
   (ADR-0019). "Seen" is a `LastSeenAt`, touched at most once a day.
7. **Tighter limits for anonymous users** (config in `RateLimitOptions`): `import-create` 1 per day, `ai` lower than a
   user's. The AI budget (L3) still caps spend for everyone.
8. **Nudges, not walls.** The SPA lets visitors into the solo screens and offers "Save your picks: create an account"
   at natural moments (top 3, My Cinema, a finished import). What moves on sign-in is decided by the server; the client
   sends nothing extra.

## Consequences
+ Anyone can try every solo feature in seconds, and nothing they did is lost when they sign up.
+ No new storage model: anonymous users reuse every table, service and test that users have.
+ The merge is server-side, from server data; the client can't claim history it doesn't have.
- More rows: one user per visitor who taps a solo action. The purge and the IP limit on creation bound it.
- One active import per user means a rare cancelled import on sign-in.
- The draft Terms ("Solo decks need an account") and Privacy texts change (L5), and the `users` table gets three
  columns (`is_anonymous`, `merged_into`, `last_seen_at`).
- Clearing cookies loses an anonymous user's data, as it would with browser storage.

## Alternatives rejected
- **`localStorage` and an upload on sign-in.** Can't hold an import; every solo endpoint would need a client-history
  path; the merge would trust the client (see Context).
- **Widen the room `Guest` to solo use.** A guest is tied to one room by design (ADR-0012, A1); giving it a library
  means a second owner column on every solo table.
- **Convert the anonymous user in place on register.** One code path less for register, but sign-in to an existing
  account still needs the merge; two paths to test for no gain.
- **Anonymous users may create rooms.** More spam risk on share links; joining is enough to try rooms.
