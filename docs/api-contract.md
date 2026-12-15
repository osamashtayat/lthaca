# API contract (first wave)

**What this is:** the *design* contract between backend and frontend for the first-wave features: auth, solo deck and
swipes (incl. mood), rooms and votes, library (My Cinema), film details, browse. Once backlog task **BE-01** lands, the
*executable* contract is `contracts/openapi.json` (generated from the code) and the frontend types come from it
(`npm run api:types`). The two must agree; §10 says how to change either. Decision: ADR-0021 (contract-first).

Not repeated here: the error pipeline (docs/backend-conventions.md → Result and errors), real-time events
(`contracts/realtime-events.json` + docs/realtime.md), domain names (docs/glossary.md), AI rules (docs/ai.md).
Second-wave features (taste, import, profile, Tonight) get their contract sections in their own backlog task: §12 Taste
(BE-14a); §13 Import was designed with its decision (OPS-12, ADR-0024) and BE-15a makes it executable; §14
Profile (BE-16a).

Places where the docs, ADRs or design leave a gap are marked **⚠ Open** with the assumption this contract makes.
They are collected in §11 and in the backlog's open questions; the owner confirms or changes them.

---

## 1. Conventions

- JSON camelCase; enums as **strings** (`JsonSetup`: integers are rejected); numbers strict; ids are UUID strings except
  films, whose public id is the TMDB id (`tmdbId`, integer); timestamps ISO-8601 UTC (`2026-11-12T21:04:00Z`).
- Everything under `/api`, same origin (Vite proxy / nginx), cookies only, no tokens in JS (ADR-0012).
- Inputs are `…Request` records, outputs `…Dto` records (AGENTS.md §3). Create → `201` + `Location`; command without a
  body → `204`.
- **Paging** (lists): query `page` (1–10 000, default 1) and `pageSize` (1–100, default 20) from `PageRequest`; out of
  range → 400 `validation`. Response:
  ```ts
  type PagedResult<T> = { items: T[]; page: number; pageSize: number; totalCount: number }
  ```
- **Idempotent writes:** swipes and votes carry a client-generated UUID (`swipeId`, `voteId`). Re-sending the same id is a
  no-op success; mutations never auto-retry on the client (docs/frontend-conventions.md → Data).
- **Access** column values: **anon** (no session needed), **user** (signed-in `User`), **member** (a `RoomMember` of that
  room: a user member or a guest whose cookie is scoped to that room), **host** (the member who created the room).
- **Health** (anon, no body, reveal nothing else; ADR-0028): `GET /api/health` = liveness, always 200 `HealthDto`
  (`{ status: "ok" }`) while the process answers. `GET /api/health/ready` = readiness, 200 `HealthDto` when the database
  answers too (within 5 s), else 503 `health.database_unavailable`. The Docker healthcheck and the uptime monitor use
  ready; the frontend uses neither in production (the dev status page reads liveness). — BE-21

## 2. Errors

ProblemDetails exactly as built (`type`, `title`, `status`, `detail`, `code`, `traceId`; 400 adds `errors: { field:
[messages] }` with camelCase field paths). The frontend shows `toUserMessage(code)`, never `detail`.

Every code below must exist in `Ithaca.Domain/Errors/ErrorCodes.cs`, `Ithaca.Api/Errors/ErrorStatusCodes.cs` and
`src/frontend/src/shared/api/problem.ts` **before** an endpoint can return it (`ErrorStatusCodesTests` fails otherwise).
BE-01 adds all of them at once, so mocks and screens can use them from day one.

| Status | `code` | Meaning |
|---|---|---|
| 400 | `validation` | DataAnnotations or business validation (`errors.{field}`) — exists |
| 400 | `auth.antiforgery_failed` | unsafe request without a valid `X-XSRF-TOKEN` header |
| 401 | `auth.unauthenticated` | no session, expired session, a guest calling a user endpoint, or an anonymous user calling an account endpoint (ADR-0039) |
| 401 | `auth.invalid_credentials` | wrong email/password, also while locked out (never reveals which) |
| 403 | `auth.forbidden` | signed in but not allowed (generic) |
| 403 | `room.not_member` | caller isn't a member of this room |
| 403 | `room.not_host` | host-only action |
| 404 | `not_found`, `film.not_found` | exist |
| 404 | `deck.not_found` | no such deck **for this user** (another user's deck is also 404) |
| 404 | `deck.item_not_found` | the deck item isn't in this deck / room |
| 404 | `room.not_found` | no open or recent room with that code |
| 409 | `auth.email_taken` | register with an email that has an account |
| 409 | `auth.guest_session` | a room guest asked for an anonymous session; they sign in or leave the room first (§4, ADR-0039) — BE-30a |
| 400 | `auth.invalid_reset_token` | password reset with a token that is malformed, unknown, expired or already used, never saying which (§4) — BE-18a |
| 400 | `auth.invalid_verification_token` | email verification with a token that is malformed, unknown, expired or mismatched, never saying which (§4) |
| 409 | `deck.already_swiped` | a different `swipeId` for an item already swiped |
| 409 | `room.already_voted` | a different `voteId` for an item this member already voted on |
| 409 | `room.closed` | the room is closed (or finished) and takes no joins, votes or changes |
| 409 | `room.full` | the room already has 8 members |
| 409 | `room.invalid_state` | action not allowed in the room's current `status` (e.g. vote in the lobby, start twice) |
| 409 | `room.no_result` | result requested before there is one; "None of these" or a refresh on a room whose result isn't a taste blend (ADR-0036) |
| 409 | `room.refresh_not_allowed` | the host asked for other films before at least half the present members said "None of these" (ADR-0036) — BE-28a |
| 409 | `room.no_more_films` | a taste room's refresh found no film the room hasn't been shown (ADR-0036) — BE-28a |
| 400 | `taste.too_many_excluded` | "Show me others" sent more than 200 distinct film ids in `exclude` (§12, ADR-0036) — BE-28a |
| 413 | `request.too_large` | the request body is over the server's limit for that endpoint (the pipeline refuses it before any service runs; mapped in `ProblemDetailsExceptionHandler`) — BE-15a |
| 400 | `profile.wrong_password` | password change or account deletion with a wrong current password, also while locked out (§14) — BE-16a |
| 404 | `import.not_found` | no such import **for this user** (another user's import is also 404) — BE-15a |
| 400 | `import.invalid_file` | not a Letterboxd export: wrong type, unreadable, no recognised file or header, or a ZIP over the entry-count / ratio limits (§13) — BE-15a |
| 409 | `import.already_running` | the user already has a `queued` or `running` import — BE-15a |
| 413 | `import.file_too_large` | the files read from the upload unpack to more than the limit (§13) — BE-15a |
| 422 | `import.nothing_to_import` | a valid export with no rows in the files we read — BE-15a |
| 422 | `import.too_many_films` | more distinct films than the per-import cap (§13) — BE-15a |
| 422 | `deck.no_yeses` | top 3 requested before any right swipe |
| 422 | `taste.not_ready` | a deck (or, for its host, a room) by taste without enough history (§12) — BE-14a |
| 422 | `mood.unclear` | mood text isn't a mood (unclear or off-topic) and no chips were tapped; nothing created (ADR-0022) |
| 404 | `mood.not_found` | no mood-picks session with that id belongs to the caller (§15) — BE-29a |
| 409 | `mood.refine_limit` | the mood-picks session already has its last turn (§15, ADR-0038) — BE-29a |
| 422 | `mood.text_unavailable` | we couldn't read the mood text right now (the AI failed or the daily AI budget is spent) and no chips were tapped; nothing created. The screens say "mood text isn't available right now, pick a few moods instead" — BE-19 |
| 429 | `rate.limited` | too many requests of this kind from one person (or, without a session, one IP address); the response has a `Retry-After` header in whole seconds — BE-19 (§2 as built below) |
| 422 / 502 / 503 | `ai.refused` / `ai.invalid_output` / `ai.unavailable` | an AI call failed — exist (docs/ai.md); since BE-19 no endpoint returns them (mood text falls back, picks lose their reasons), only the catalog sync |
| 503 | `tmdb.unavailable` | trailer lookup failed and nothing is cached — exists |
| 503 | `health.database_unavailable` | readiness only (`GET /api/health/ready`, §1): the database can't be reached — BE-21 |

**As built (BE-19): rate limits.** Over a limit the request is refused before any service runs: 429 `rate.limited`,
ProblemDetails as usual plus `Retry-After: <seconds>` (time left in the window, at least 1). `auth` and `room-join` count
by client IP always (a guest cookie is cheap to drop or renew, so it buys no new count); the other policies count per
signed-in user, anonymous user or guest (their session's id), or by IP without a session. Since accounts, anonymous users
and guests are only made through those IP-limited calls, both per-person and per-IP limits hold. `X-Forwarded-For` is read only from a trusted
proxy (`RateLimits:TrustedProxyNetworks`, private ranges by default); in production, behind Cloudflare, only from our
Worker, which proves itself with a shared secret (`RateLimits:EdgeProxyKey`, BE-24). A window opens with a person's first request and holds the
limit until it ends; refused requests don't count, every other answer does (also a 4xx). Defaults (`RateLimits` in
`appsettings.json`):

| Policy | Endpoints | Default |
|---|---|---|
| `auth` | `POST /api/auth/register`, `sign-in`, `forgot-password`, `reset-password`, `PUT /api/profile/password`, `DELETE /api/profile` | 20 per 15 min |
| `room-join` | `POST /api/rooms/{code}/join` | 20 per 10 min |
| `anonymous` | `POST /api/auth/anonymous` (by client IP always, like `auth`; ADR-0039) | 10 per hour |
| `deck-create` | `POST /api/decks` (any source; its mood AI call included) | 30 per hour |
| `import-create` | `POST /api/imports` (ADR-0024) | 5 per day |
| `ai` | `PUT /api/rooms/{code}/mood`, `GET /api/decks/{deckId}/top`, `GET /api/rooms/{code}/result`, `POST /api/moods`, `POST /api/moods/{moodId}/refine` (§15) | 60 per 10 min |

Anonymous users (ADR-0039) get tighter limits on the costly policies: `import-create` **1 per day** and `ai` **20 per
10 min** (`RateLimits:Anonymous…` in `appsettings.json`), counted **per IP** across all anonymous users there (a new
anonymous user is one call away, so a per-user count could be reset); every other policy counts them like users. The AI budget (L3)
still caps spend for everyone.

**As built (BE-17):** every endpoint is live, so the stub code (501 `server.not_implemented`), `ContractStub` and
`[ContractStub]` are deleted. A later contract-first task that needs stubs again (ADR-0021) re-adds them with its first
stub and lists the code here.

**As built (BE-25a, BE-25):** BE-25a brought the stubs back for `GET /api/taste/recommendations` and
`POST /api/taste/dismissals` (§12); BE-25 built both and deleted the plumbing again as BE-17 did, so no endpoint answers
501. A later contract-first task that needs stubs re-adds them.

**As built (BE-28a):** the stub plumbing is back for the refresh (ADR-0036): `PUT` / `DELETE …/result/rejection`,
`POST …/result/refresh` (§6) and `GET /api/taste/recommendations` with a non-empty `exclude` (§12) answer 501
`server.not_implemented`.

**As built (BE-28):** all three rows and `exclude` are live. BE-14b's film picker rows (§12) were the last stubs; **BE-14c** built them and deleted the 501 stub plumbing again, so no endpoint answers 501.

**As built (BE-29a):** the stub plumbing is back for mood picks (ADR-0038): `POST /api/moods`, `GET /api/moods/{moodId}`
and `POST /api/moods/{moodId}/refine` (§15) answer 501 `server.not_implemented`; the refine body is validated already.

**As built (BE-29):** all three rows are live and the stub plumbing is deleted again, so no endpoint answers 501.

**As built (BE-30a):** the stub plumbing is back for anonymous accounts (ADR-0039): `POST /api/auth/anonymous` (§4)
answers 501 `server.not_implemented` until BE-30 builds it and deletes the plumbing again.

**As built (BE-30):** the row is live and the stub plumbing is deleted again, so no endpoint answers 501.

## 3. Shared shapes

```ts
type SwipeDirection = "right" | "left" | "up"        // I'd watch it · not for me · seen it (glossary: Vote)
type SeenVerdict    = "loved" | "notForMe"           // only with "up"; null = "skip rating"
type Mood           = "cozy" | "laugh" | "keepGuessing" | "makeMeFeel" | "takeMeAway" | "surprise"
type RuntimeLimit   = "under90" | "upTo2h" | "any"
type HardNo         = "horror" | "subtitles" | "gore" | "musicals" | "sadEndings"

// Existing (GET /api/films/{tmdbId}); BE-06 adds the fields marked +, additively.
type FilmDto = {
  tmdbId: number; title: string; releaseYear: number | null; overview: string | null; posterPath: string | null;
  runtimeMinutes: number | null; genres: string[];
  backdropPath: string | null;        // + hero image on details A
  voteAverage: number | null;         // + TMDB score, e.g. 8.0 ("★ 8.0" on cards and details)
  voteCount: number | null;           // + "12k ratings"
  originalLanguage: string | null;    // + ISO 639-1, for the mood "Language" filter and "subtitles" hard no
}
// Lists (browse, library, results): no overview.
type FilmSummaryDto = Omit<FilmDto, "overview" | "backdropPath" | "voteCount" | "originalLanguage">

type SwipeDto    = { direction: SwipeDirection; seenVerdict: SeenVerdict | null }
type DeckItemDto = {
  id: string; position: number; film: FilmDto;
  swipe: SwipeDto | null;   // the caller's own swipe or vote
  onWatchlist: boolean;     // the caller's watchlist state, for the card's watchlist button (A2); false for guests
}
```
Posters/backdrops are TMDB image paths; the frontend builds the URL (TMDB image CDN) and always shows the footer
attribution (ADR-0017). Mood/hard-no **labels** are UI copy (the canvas wording) and live in the frontend; the server owns
the meaning.

## 4. Auth (ADR-0012)

Cookie session (ASP.NET Core Identity, HttpOnly, SameSite=Lax, Secure in Production). Unauthenticated API calls get
**401 JSON, never a redirect**. Antiforgery copies FlowOps: the server sets a JS-readable `XSRF-TOKEN` cookie; the client
(`shared/api/client.ts`, BE-02/FE-03) echoes it in `X-XSRF-TOKEN` on every POST/PUT/PATCH/DELETE. No endpoint is exempt:
`GET /api/auth/me` issues the cookie even when it answers 401, and every call that changes the principal (register,
sign-in, sign-out, room join, and a guest's room leave) re-issues it.

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/auth/me` | anon | — | 200 `CurrentUserDto` (user, anonymous user or guest) | 401 `auth.unauthenticated` |
| `POST /api/auth/anonymous` | anon | — | 200 `CurrentUserDto` (`kind: "anonymous"`, or the caller's own when already a user or anonymous user), new `XSRF-TOKEN` | 409 `auth.guest_session`, 429 `rate.limited` |
| `POST /api/auth/register` | anon | `RegisterRequest` | 201 `CurrentUserDto`, signed in | 400, 409 `auth.email_taken` |
| `POST /api/auth/sign-in` | anon | `SignInRequest` | 200 `CurrentUserDto` | 400, 401 `auth.invalid_credentials` |
| `POST /api/auth/sign-out` | user or guest | — | 204 (cookie cleared) | — |
| `POST /api/auth/forgot-password` | anon | `ForgotPasswordRequest` | 204, always | 400 `validation` |
| `POST /api/auth/reset-password` | anon | `ResetPasswordRequest` | 200 `CurrentUserDto`, signed in, new `XSRF-TOKEN` | 400 `validation` / `auth.invalid_reset_token` |
| `POST /api/auth/verify-email` | anon | `VerifyEmailRequest` | 204 (email marked verified; idempotent) | 400 `validation` / `auth.invalid_verification_token` |
| `POST /api/auth/resend-verification` | account | — | 204 (sends link if unverified; idempotent) | 401 `auth.unauthenticated` |

```ts
type RegisterRequest = { email: string; password: string; displayName: string }  // password: 8–128, upper, lower, digit, special (ADR-0037); name 1–40
type SignInRequest   = { email: string; password: string }
type ForgotPasswordRequest = { email: string }                     // a valid email, ≤ 256
type ResetPasswordRequest  = { token: string; newPassword: string } // token ≤ 1024, opaque; new password: 8–128, upper, lower, digit, special (ADR-0037)
type CurrentUserDto  = {
  kind: "user" | "anonymous" | "guest"; id: string;
  displayName: string;       // anonymous users: "" until they join a room with a name (§6)
  email: string | null;      // accounts only
  emailVerified: boolean;    // accounts only; false for guests and anonymous users
  roomCode: string | null;   // guests only: the one room this principal is valid for
}
```
- Lockout after 5 failed sign-ins for 15 minutes; a locked account answers exactly like a wrong password.
- **Guest upgrade (ADR-0012):** register or sign-in while holding a guest cookie moves that guest's `RoomMember` (and its
  votes) to the user; the guest cookie is replaced by the user cookie.
- Google/Apple sign-in ("Continue with Google" on the Welcome board) is later (proposed task P-02).

**Anonymous users (ADR-0039).** A visitor can use every solo feature without signing in:
- **Access words.** In this contract **user** means a signed-in user **or an anonymous user**; **account** means a
  signed-in user only (profile §14, `POST /api/rooms`, resend-verification). An anonymous user calling an account
  endpoint gets 401 `auth.unauthenticated`, like a guest calling a user endpoint.
- **Getting one.** The client calls `POST /api/auth/anonymous` before its first solo call when `GET /api/auth/me` says
  401. It makes a `User` with no email or password (`kind: "anonymous"`, `email: null`, `emailVerified: false`,
  `displayName: ""`), signs it in with the normal session cookie (30 days, sliding) and re-issues `XSRF-TOKEN`. A caller
  who is already a user or an anonymous user gets 200 with their own `CurrentUserDto` and nothing is created. A room
  guest gets 409 `auth.guest_session` (sign in, or leave the room, first). Limited by IP (`anonymous`, §2).
- **Kept for 30 days.** An anonymous user not seen for 30 days is deleted with everything it owns (the cookie's own
  lifetime); catalog films stay (ADR-0019). One that was moved to an account (below) is deleted an hour later.
- **Its name.** `displayName` is the name typed when joining a room (§6); joining another room with a different name
  replaces it.
- **Anonymous upgrade.** Register, sign-in or password reset while holding an anonymous session moves everything it
  owns to the account, in one save, and replaces the cookie:
  - `UserFilm`s: moved where the account has none for that film; otherwise `seen`, `liked` and `onWatchlist` become true
    where either says so and the rating is copied only where the account has none (never remove; the account wins,
    as §13's job rule 3).
  - `TasteDismissal`s: added to the account's (a film dismissed by both stays one dismissal).
  - Solo decks (§5), mood picks (§15) and imports (§13) move as they are. If both have a `queued` or `running` import,
    the anonymous one ends as `failed` (counts as far as it got) and the account's carries on (one active import per
    user); the import screen shows it as any failed import, with "Import again".
  - Room memberships (§6) move like a guest's; if the account is already a member of that room, the anonymous
    membership ends instead.
  The client sends nothing extra: after register or sign-in it refetches, as it already does.

**As built (BE-30):**
- An anonymous user is an Identity user with `is_anonymous`, no email or password (a check keeps every account's email
  required); its principal carries `ithaca:kind=anonymous`, added by the claims factory so the per-request stamp check
  keeps it. Deleting it (the purge) ends its session at the next request, like a deleted account.
- `LastSeenAt` is written at most once a day per anonymous user, by a middleware right after authentication.
- The move runs after the guest upgrade, in one save for library, dismissals, decks, mood picks and imports; room
  memberships then move one by one with the guest upgrade's rule (a left membership moves only when the account has no
  row in that room). The anonymous user is marked merged; the purge (hourly) sweeps it into the account once more, then
  deletes it, so rows an import batch wrote meanwhile still arrive.
- Rate limits: `RateLimits:Anonymous` (by IP), `RateLimits:AnonymousImportCreate`, `RateLimits:AnonymousAi`.
- ⚠ Open (A1): a guest who opens a second room's link gets a new guest identity for that room and loses the first
  (one room per guest principal). Assumed acceptable.

**As built (BE-02, ADR-0023):**
- Cookies: `ithaca_session` (HttpOnly, Lax, persistent 30 days sliding, Secure in Production), `ithaca_af` (antiforgery,
  HttpOnly) and `XSRF-TOKEN` (readable; send its value, URL-decoded, as `X-XSRF-TOKEN`).
- Every POST/PUT/PATCH/DELETE without a valid header answers **400 `auth.antiforgery_failed`**, sign-in included; every
  unsafe endpoint declares that 400 in `contracts/openapi.json`. A token is bound to the caller: after register,
  sign-in or sign-out, use the new `XSRF-TOKEN` from that response.
- `POST /api/auth/sign-out` without a session is still 204 (idempotent).
- User-only endpoints (Access **user** in §5–§7: decks, library) answer 401 `auth.unauthenticated` to callers without a
  session **and to guests**. Member and host rules arrive with the room tasks. Since ADR-0039 (BE-30) the client first
  gets an anonymous user for a session-less visitor; account endpoints (Access **account**: profile, `POST /api/rooms`,
  resend-verification) refuse anonymous users with the same 401.
- Emails are matched case-insensitively and trimmed; display names are trimmed.

### Password reset (BE-18a)

"Forgot password?" on `/sign-in` and the emailed link's page `/reset-password?token=…` (FE-16). BE-18a adds the DTOs, the
code and 501 stubs; BE-18 the logic (`PasswordResetService` in `Application/Users`) and the email (Resend, L4).

**Rules** (owner, 2026-11-16; BE-18 built them; until then both answered 501, a code BE-17 removed, §2):
- **Forgot password:** always 204 for a well-formed email, whether or not it has an account, and for any caller (visitor,
  guest or user), so the answer never reveals an account. When it has one, the server emails a link to
  `<site>/reset-password?token=<token>`. Asking again sends a new link; earlier links stay valid until they expire or one
  is used. How often a caller may ask is BE-19's (rate limits).
- **The token** is opaque to the client: send it back exactly as it came in the link (URL-decoded). It is valid for
  **1 hour** and **one use**. Any password change (a reset, or §14's change) also invalidates every outstanding link.
- **Reset:** input validation first (400 `validation`), then the token; a bad token is 400 `auth.invalid_reset_token`
  with nothing changed. On success the new password is set (complexity rules as at registration, ADR-0037), a sign-in
  **lockout is lifted** and the failure count cleared, every other session of the user ends (security stamp, ADR-0027),
  and the caller is **signed in** as that user: 200 `CurrentUserDto`, a session cookie and a new `XSRF-TOKEN`, as after
  sign-in. A guest caller is upgraded exactly as at sign-in (ADR-0012).

**As built (BE-18a, BE-18):** like every unsafe endpoint both need `X-XSRF-TOKEN` (no exemption, ADR-0023). Reset
re-issues `XSRF-TOKEN` on every answer it gives; forgot-password changes nobody and doesn't.
- **The token** is about 200 URL-safe characters (base64url, well under the 1,024 limit): the user id, the issue time and the account's security
  stamp, encrypted and signed with ASP.NET Data Protection. Any password change changes the stamp, which is what makes a
  link single-use and kills the others. The link URL-encodes it; send it back decoded, as it was.
- **The email** (Resend, L4): from `Email:From` (`Ithaca <no-reply@mail.ithacamovies.com>`), subject "Reset your Ithaca
  password", plain text + HTML from `Application/Email/Templates/password-reset.*`; the link is
  `Email:SiteUrl` + `/reset-password?token=…` (`http://localhost:5273` by default, `:8080` in Docker).
- **Same answer, every case:** 204 for an unknown email, and also 204 when the provider refuses or is down (logged, with
  no address or token; the user asks again). Response *timing* may differ (a real address waits for the send), which we
  accept: registration already answers 409 `auth.email_taken` for a known email. Logs never carry addresses or tokens.
- `Email:Provider=Fake` (tests, local development, the default) sends nothing; in Development it logs the email text so
  the link can be opened by hand. Production sets `Resend` and `Email__ApiKey` (a sending-only key).

## 5. Solo deck and swipes (incl. by mood)

A solo deck belongs to one user. "Just swipe" starts with a varied **sampler** and adapts; a deck by mood starts from a
`MoodQuery`. **Since ADR-0038 the solo By mood screen uses §15 (3 picks) instead**; `source: "mood"` stays for existing
links and is removed in a later task. Cards are `DeckItem`s at increasing positions; the client asks for more as it nears the end.

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/decks` | user | `CreateDeckRequest` | 201 `DeckDto` (first batch), `Location: /api/decks/{id}` | 400, 401, mood: 422 `mood.unclear` / `mood.text_unavailable`, 429 `rate.limited` |
| `GET /api/decks/{deckId}` | user | — | 200 `DeckDto` | 401, 404 `deck.not_found` |
| `POST /api/decks/{deckId}/items` | user | — | 200 `DeckItemDto[]` (next batch; `[]` = nothing left) | 401, 404 |
| `POST /api/decks/{deckId}/swipes` | user | `SwipeRequest` | 204 | 400, 401, 404 `deck.not_found` / `deck.item_not_found`, 409 `deck.already_swiped` |
| `GET /api/decks/{deckId}/top` | user | — | 200 `DeckTopDto` | 401, 404, 422 `deck.no_yeses`, 429 `rate.limited` |

```ts
type DeckSource = "justSwipe" | "mood" | "taste"   // "taste": §12 (BE-14a), built by BE-14
type MoodInput  = {
  moods: Mood[];                 // 0–2 tapped chips
  maxRuntime: RuntimeLimit;
  language: string | null;       // ISO 639-1, null = any
  text: string | null;           // "Describe it your way", ≤ 280 chars — user text goes to the LLM, nothing else (docs/ai.md)
}
type CreateDeckRequest = {
  source: DeckSource; mood: MoodInput | null;   // mood required iff source = "mood" (400 errors.mood)
  filters?: QuickFiltersInput | null;           // + BE-34: only with "justSwipe" (400 errors.filters)
}
type QuickFiltersInput = {        // + BE-34, glossary: Quick filters; null / "any" = no limit
  maxRuntime: RuntimeLimit;
  decade: number | null;          // the decade's first year, e.g. 1990 = the 1990s (1900 to the current decade)
  language: string | null;        // ISO 639-1, the film's original language
  genre: string | null;           // one of GET /api/films/genres
}
type QuickFiltersDto = QuickFiltersInput   // as stored: language lowercase
type MoodQueryDto = MoodInput & {
  id: string; filters: MoodFiltersDto;
  textIgnored: boolean;   // true: the text wasn't used, so only the chips were (ADR-0022)
  textUnavailable: boolean; // + BE-19: true when that's because we couldn't read the text right now (AI failure or the
                            //   daily AI budget), not because it wasn't a mood; implies textIgnored
}
type MoodFiltersDto = {           // the validated output of mood-parse (MoodParseOutput), after our own checks
  includeGenres: string[]; excludeGenres: string[]; maxRuntimeMinutes: number | null;
  minReleaseYear: number | null; maxReleaseYear: number | null; keywords: string[];
}
type DeckDto = {
  id: string; source: DeckSource; createdAt: string;
  mood: MoodQueryDto | null;
  filters: QuickFiltersDto | null;   // + BE-34: a Just swipe deck's quick filters; null when none
  items: DeckItemDto[];           // every item so far, in position order; unswiped ones have swipe = null
  swipeCount: number; yesCount: number;   // "14 swipes · 5 yeses"
}
type SwipeRequest = { swipeId: string; deckItemId: string; direction: SwipeDirection; seenVerdict: SeenVerdict | null }
type DeckTopDto = { swipeCount: number; yesCount: number; picks: TopPickDto[] }   // 1–3 picks, best first
type TopPickDto = { film: FilmDto; reason: string | null }                          // reason: the AI's one-liner (BE-13), null when none
```
Rules (server-side; the UI never decides them):
- `seenVerdict` only with `up` (else 400 `errors.seenVerdict`).
- **Library effects** of a swipe: `up` → `seen = true`; `up` + `loved` → also `liked = true`. `right` and `left` don't
  touch the library: a right swipe is a deck "yes", not a watchlist add (A2, decided). Saving to the watchlist is a
  separate button on the card (`PUT`/`DELETE /api/library/{tmdbId}/watchlist`, §7).
- The top 3 is chosen from the deck's right swipes only. Our own order (genre fit with the mood/swipes, then TMDB
  popularity) comes first; the AI then ranks the best of them from Wikidata facts and our own data and adds a reason
  (BE-13, as built below). No reason is ever an error: `reason` is simply `null`.
- Mood chips map to our genres/filters on the server; free `text` goes through `mood-parse.v2`. `language` and
  `maxRuntime` are plain filters, not LLM input.
- **Unclear, off-topic or injected text (ADR-0022):** empty text makes no LLM call. Text the model labels `unclear` or
  `offTopic` → with chips: the deck is built from the chips and `mood.textIgnored = true`; without chips: 422
  `mood.unclear`, nothing created. No response or log ever repeats the user's text.
- **The AI can't read the text (BE-19, owner 2026-11-16):** provider down or no answer within 15 s, refusal, invalid reply,
  or the daily AI budget spent → with chips: the deck is built from the chips, `textIgnored = true` and
  `textUnavailable = true`; without chips: 422 `mood.text_unavailable`, nothing created. Never an `ai.*` code or a 5xx.
- Solo decks belong to a user or an anonymous user (ADR-0039; A3 superseded); a visitor gets an anonymous user first (§4).
- Routes (A4, decided): `/mood` (picker), `/deck/:deckId` (swipe), `/deck/:deckId/top` (top 3; it belongs to a deck,
  "from 14 swipes").
- As built (BE-08, `justSwipe`):
  - Batches of 10 cards (`Deck.BatchSize`), positions from 1; a deck stops at 300 cards (`Deck.MaxItems`), then
    `POST …/items` returns `[]`. Also `[]` once no eligible film is left.
  - Eligible: available films (not A14) not yet in this deck and not `seen` in the caller's library at dealing time. A
    film is never twice in one deck (unique in the database). Candidates are the 500 most popular eligible films.
  - The first batch is the **sampler**: one film per main genre in turn, decades in turn within a genre, most popular
    first (±10% noise, so two decks differ). Later batches: 70% by fit with this deck's swipes and the caller's 200 most
    recent library rows (genres, runtime, embeddings of the same model when present, a little popularity), 30% still from
    the sampler. Weights: right +1, left −1, seen + loved +1.5, seen + not for me −1, seen alone +0.3; library liked +1,
    watchlist +0.5, high rating +1, low rating −1, all × 0.6.
  - `justSwipe` with a `mood` → 400 `errors.mood`. `seenVerdict` without `up` → 400 `errors.seenVerdict`.
  - Swipe retries: the same `swipeId` on the same card → 204, nothing changes; a `swipeId` already used for another card,
    or a new one for a swiped card → 409 `deck.already_swiped`.
  - Top 3: right swipes ordered by genre fit with the deck's swipes and the library, then TMDB popularity, then deck order.
- As built (BE-34, quick filters on `justSwipe`):
  - `filters` with any other source → 400 `errors.filters`, nothing created. Also 400 `errors.filters`: a `decade` that
    isn't the first year of a decade from 1900 to now, a `language` that isn't two letters, a `genre` that isn't in
    `GET /api/films/genres`.
  - Filters that limit nothing (`maxRuntime: "any"` and the rest null or blank) are no filters: `DeckDto.filters` is null.
  - Saved on the deck; every batch deals only films that pass all of them (a film missing the needed value doesn't pass),
    the sampler and adaptation otherwise unchanged. Runtime as in mood decks (`under90` → < 90 min, `upTo2h` → ≤ 120);
    `decade` 1990 → released 1990–1999; `language` the film's original language; `genre` one of the film's genres.
  - Nothing passes → the deck is created with `items: []` and `POST …/items` returns `[]`.
  - A deck's filters never change; new filters start a new deck.
- As built (BE-09, `mood`; the full flow is in docs/ai.md → Mood flow):
  - `source: "mood"` without `mood` → 400 `errors.mood`. Chips are de-duplicated; `language` is stored lowercase.
  - Chips map to genres by a server-side table; `maxRuntime` (`under90` → < 90 min, `upTo2h` → ≤ 120) and `language`
    (the film's original language) are filters, never LLM input. Empty or whitespace `text` makes no LLM call and comes
    back as `text: null`.
  - Each ADR-0022 row is a slice test. With a mood in the text, its filters join the chips'; a chip's genre is never
    excluded by the text, and the stricter runtime wins. Genres the model returns that our catalog doesn't have are dropped.
  - `mood.filters` is what every batch is limited to (a film missing the needed value doesn't pass); its genres also
    weigh in adaptation and the top 3. `keywords` are stored but don't filter yet (BE-13).
  - If no film passes the filters, the deck is created with `items: []` and `POST …/items` returns `[]`.
  - `mood.text` is the caller's own text in their own deck; no error or log ever contains it.

## 6. Rooms and votes (ADR-0012, ADR-0015, docs/realtime.md)

A host (signed-in user, not an anonymous one) creates a room; friends open the link (`/rooms/{code}`), see a preview, and join as guests,
anonymous users or users. An anonymous user (ADR-0039) joins with the display name they type, as a guest does, but keeps
their session (no guest cookie), so their solo data stays; the name is kept as their `displayName`. Mood rooms have a mood step in the lobby. The host starts; everyone swipes the shared deck; the server decides
match or best compromise. A taste room doesn't swipe: its start decides at once (`kind: "blend"`, ADR-0035, §12). Codes look like `POP-428` (3 letters, dash, 3 digits), case-insensitive.

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/rooms` | account | `CreateRoomRequest` | 201 `RoomDto`, `Location: /api/rooms/{code}` | 400, 401 |
| `GET /api/rooms/{code}/preview` | anon | — | 200 `RoomPreviewDto` | 404 `room.not_found` |
| `POST /api/rooms/{code}/join` | anon | `JoinRoomRequest` | 200 `RoomDto` (+ guest cookie when there is no session) | 400, 404, 409 `room.closed` / `room.full`, 429 `rate.limited` |
| `GET /api/rooms/{code}` | member | — | 200 `RoomDto` | 401, 403 `room.not_member`, 404 |
| `PUT /api/rooms/{code}/mood` | member | `SetRoomMoodRequest` | 200 `RoomMoodDto` (now ready) | 400, 401, 403, 404, 409 `room.invalid_state`, 422 `mood.unclear` / `mood.text_unavailable`, 429 `rate.limited` |
| `POST /api/rooms/{code}/start` | host | — | 200 `RoomDto` (`status: "swiping"`; a taste room: `"result"`) | 401, 403 `room.not_host`, 404, 409 `room.invalid_state` |
| `GET /api/rooms/{code}/deck?fromPosition=0` | member | — | 200 `DeckItemDto[]` (`swipe` = my vote) | 401, 403, 404, 409 `room.invalid_state` (lobby) |
| `POST /api/rooms/{code}/votes` | member | `CastVoteRequest` | 204 | 400, 401, 403, 404 / `deck.item_not_found`, 409 `room.already_voted` / `room.invalid_state` / `room.closed` |
| `GET /api/rooms/{code}/progress` | member | — | 200 `RoomProgressDto` | 401, 403, 404 |
| `POST /api/rooms/{code}/finish` | host | — | 200 `RoomResultDto` (compromise if no match yet) | 401, 403 `room.not_host`, 404, 409 `room.invalid_state` |
| `POST /api/rooms/{code}/extend` | host | — | 200 `RoomDto` (`status: "swiping"`, 15 more cards; ADR-0034) | 401, 403 `room.not_host`, 404, 409 `room.invalid_state` / `room.deck_full` / `room.closed` |
| `GET /api/rooms/{code}/result` | member | — | 200 `RoomResultDto` | 401, 403, 404, 409 `room.no_result`, 429 `rate.limited` |
| `PUT /api/rooms/{code}/result/rejection` | member | — | 204 ("None of these", idempotent; ADR-0036) | 401, 403, 404, 409 `room.closed` / `room.no_result` |
| `DELETE /api/rooms/{code}/result/rejection` | member | — | 204 (taken back, idempotent) | 401, 403, 404, 409 `room.closed` / `room.no_result` |
| `POST /api/rooms/{code}/result/refresh` | host | — | 200 `RoomResultDto` (the new round) | 401, 403 `room.not_host`, 404, 409 `room.closed` / `room.no_result` / `room.refresh_not_allowed` / `room.no_more_films` |
| `POST /api/rooms/{code}/leave` | member | — | 204 | 401, 403, 404 |
| `POST /api/rooms/{code}/close` | host | — | 204 | 401, 403 `room.not_host`, 404 |

```ts
type RoomMode   = "justSwipe" | "mood" | "taste"   // "taste" (group taste): §12 (BE-14a), built by BE-14
type RoomStatus = "lobby" | "swiping" | "result" | "closed"
type CreateRoomRequest = { name: string; mode: RoomMode; startsAt: string | null }   // name 1–40 ("Friday Film Club")
type JoinRoomRequest   = { displayName: string | null }   // required (1–30) without a session and for anonymous users; ignored for users
type SetRoomMoodRequest = { moods: Mood[]; maxRuntime: RuntimeLimit; hardNos: HardNo[]; text: string | null }
type RoomMoodDto = { member: RoomMemberDto; textIgnored: boolean; textUnavailable: boolean }   // only ever sent to that member (ADR-0022); textUnavailable: + BE-19, as in §5
type CastVoteRequest   = { voteId: string; deckItemId: string; direction: SwipeDirection; seenVerdict: SeenVerdict | null }

type RoomMemberDto = { id: string; displayName: string; kind: "user" | "guest"; isHost: boolean; isReady: boolean; joinedAt: string }  // an anonymous user's membership shows as "guest"
type RoomDto = {
  id: string; code: string; name: string; mode: RoomMode; status: RoomStatus; startsAt: string | null; createdAt: string;
  deckSize: number;                 // "15 films to swipe"; 30 after the host extends (ADR-0034)
  maxMembers: number;               // 8 ("ADMIT 2–8")
  me: RoomMemberDto; members: RoomMemberDto[];
}
type RoomPreviewDto = { code: string; name: string; hostDisplayName: string; mode: RoomMode; status: RoomStatus; memberCount: number; maxMembers: number }
type RoomProgressDto = { status: RoomStatus; deckSize: number; members: { memberId: string; votedCount: number }[] }
type RoomResultDto = {
  kind: "match" | "compromise" | "blend";
  picks: RoomPickDto[];             // match: exactly 1; compromise: up to 3 deck picks, or the best one + up to 2 recommended;
                                    // blend (a taste room, ADR-0035): up to 3 recommended
  memberCount: number; decidedAt: string;
  canExtend: boolean;               // the host may deal 15 more (a compromise, not closed, deck under 30; ADR-0034); blend: false
  // Refresh (ADR-0036), blend only; every other kind: round 1, rejectCount 0, canRefresh false, meRejected false.
  round: number;                    // 1, plus one per host refresh
  rejectCount: number;              // present members who said "None of these" this round (never who)
  canRefresh: boolean;              // the host may ask for other films now (rejectCount * 2 >= present members, not closed)
  meRejected: boolean;              // the caller said "None of these" this round
}
type RoomPickDto = {
  rank: number; film: FilmSummaryDto;
  yesCount: number; noCount: number;
  yes: string[];    // memberIds who swiped right
  seen: string[];   // memberIds who swiped up ("Omar passed — he's seen it")
  reason: string | null;   // the AI's one-liner about this pick (BE-13), null when none; never names who said no
  source: "deck" | "recommended";   // recommended: outside the deck, like the films said yes to; no votes (0, [], []) (ADR-0034)
  match: number | null;      // blend only: 1–99, closeness to the room's pooled taste (as solo §12); else null
  because: FilmSummaryDto[]; // blend only: 1–2 pooled films nearest to it ("Because the group loved …"), never whose; else []
}                   // who said no is never revealed, only how many (A7)
```
Rules (all in services; see docs/realtime.md for when each event is published):
- **Join** is idempotent (already a member → 200). Late arrivals may join while `swiping` ("Late arrivals can still hop in").
  Joining publishes `memberJoined`; leave publishes `memberLeft`; close publishes `roomClosed`.
  `PUT …/mood` publishes `memberReady`; `POST …/start` publishes `roomStarted` (both land with BE-11); in a taste room
  it publishes `roomMatched` instead (BE-26).
- **Ready:** in `mood` rooms a member is ready after `PUT …/mood`; in `justSwipe` rooms every member is ready. The host
  may start with members not ready ("2 OF 3 READY"). In `taste` rooms: §12 (ADR-0029).
- **Hard nos** are private to the member ("the group never sees these") and a film matching any member's hard no never
  enters the shared deck nor the result (glossary: Hard no).
- **Votes** follow ADR-0015: unique per (`DeckItem`, `RoomMember`), `voteId` makes retries idempotent, `voteCast` carries
  no values. Votes can't be changed. `seenVerdict` on a vote doesn't touch the member's library. ⚠ Open (A5): confirm.
- **Match:** every current member voted `right` on the same item → `status: "result"`, `kind: "match"`, `roomMatched`.
- **Best compromise:** when every member has voted on every item without a match, or the host calls `finish`: rank by
  `right` votes (ties: fewer `left`, then TMDB popularity) → `kind: "compromise"`, `roomMatched` with the #1 film.
- **Deck extension** (ADR-0034, BE-27): a round is 15 cards dealt at start; after a close call the host may extend
  once to 30 (`POST …/extend`, `deckExtended`). "Tiebreak" (A6) is still not built.
- **Refresh** (ADR-0036, BE-28): taste rooms only, below.
- **Result visibility (A7, decided):** for the picked films only, the result names who said yes
  and who has seen it, and gives just the **number** of noes, never who said no. Hard nos and mood answers are never
  shown. Nobody's "no" can be singled out, while the reason a film lost ("one of you has seen it") stays visible.
- **Hub:** `JoinRoom(code)` / `LeaveRoom(code)` on `/hubs/rooms`, membership checked by a service (ADR-0012); clients
  then refetch through the endpoints above. Events: `contracts/realtime-events.json`.

**As built (BE-10):** create, preview, join, get, leave and close are live (finish and result: BE-12 below).
- **Codes** are drawn at random (`AAA-100`…`ZZZ-999`), unique, stored upper case; any case and surrounding spaces are
  accepted. A malformed code is `room.not_found`. Closed rooms keep their code and stay previewable (`status: "closed"`).
- **Check order** for member and host endpoints: `room.not_found` (404), then `auth.unauthenticated` (401), then
  `room.not_member` / `room.not_host` (403). A guest is a member only of the room their cookie names; their cookie gets
  403 `room.not_member` anywhere else.
- **Host** (owner's rule): the member present longest. The creator hosts while in the room; when the host leaves, hosting
  passes to the next longest-present member, guest or user. The last member to leave closes the room (`roomClosed`;
  also when the last two leave at the same moment, issue #39, BE-32).
- **Away** (ADR-0042, BE-32): a present member of a `lobby` or `swiping` room with no live hub connection for 3 minutes
  (`Rooms:AwayAfter`) leaves with the rules of Leave (`memberLeft`, hosting passes on, the room may now be decided, the
  last one out closes it), but is not signed out. A member who never connected to the hub is never away; after a
  restart, everyone already in a room gets the full 3 minutes to reconnect. A decided room keeps its members.
- **Join:** a present member gets 200 and no event (idempotent, even once closed). Someone with an earlier membership
  of this room (a user or anonymous user, or the guest whose session names this room, e.g. after being away) comes back
  as the same member, votes and mood answer kept, no longer host, without `displayName`, and may do so also once the
  room is `result` (to read it; ADR-0042). Otherwise `room.closed` once the room is `result` or `closed`, then
  `room.full` with 8 present members. A user joins under their account name (`displayName` ignored). Anyone else,
  including a guest of another room (A1), needs `displayName` (400 `validation` on `displayName`) and becomes a new
  guest with a session for this room only. Join answers with a fresh `XSRF-TOKEN`.
- **Leave** (owner's rule): a guest's session ends with it (cookie cleared, fresh `XSRF-TOKEN`; `GET /api/auth/me` →
  401); coming back means joining as a new guest. A user stays signed in.
- **Close** is host-only and idempotent (204 again); members still `GET` the room (`status: "closed"`), nobody joins.
- **Guest upgrade:** `register` or `sign-in` with a guest cookie moves that guest's membership (same member id, so its
  votes follow) to the user. If the user is already present in that room, the user's membership stays and the guest's ends.
- `deckSize` is 0 until the deck is dealt at start (BE-11); `isReady` is true for everyone in `justSwipe` rooms and, in
  `mood` rooms, true once the member answered the mood step (BE-11).
- **Hub:** `JoinRoom(code)` fails with a `HubException` whose message is the error code (`room.not_found`,
  `auth.unauthenticated`, `room.not_member`). The connection's identity is the one it connected with: a client that just
  joined (or upgraded) over HTTP reconnects before `JoinRoom`. `LeaveRoom(code)` only stops that connection's events.

**As built (BE-11):** mood step, start, deck, votes and progress are live (owner's decisions of 2026-11-14 below).
- **Mood step** (`PUT …/mood`): `mood` rooms in the `lobby` only, else 409 `room.invalid_state`. Same rules as a solo mood
  (ADR-0022: `mood.unclear` without chips, `textIgnored` with chips; when the AI can't read the text, BE-19:
  `mood.text_unavailable` without chips, `textIgnored` + `textUnavailable` with chips; nothing changes on an error).
  A second answer replaces the first. `memberReady` only when the member first becomes ready. Hard nos are stored on the
  membership and appear in no response.
- **Hard nos** (owner: "wide nets"; `HardNoRules`): `horror` = TMDB Horror; `gore` = TMDB Horror or a Wikidata genre
  containing splatter / slasher / body horror / zombie / gore; `musicals` = TMDB Music or Wikidata "musical";
  `sadEndings` = TMDB War or Wikidata "tragedy"; `subtitles` = a recorded original language other than `en` (films with
  none pass). Every present member's hard nos apply to every batch.
- **Start** (host, `lobby` only; a second or concurrent start is 409 `room.invalid_state`): one shared deck per room,
  its whole first round of 15 (BE-27; was a first batch of 10). Moods combine (owner: "union, strictest runtime"): any genre a ready member asked for, minus genres a
  member ruled out unless another asked for them; the shortest runtime limit; years/language only when every mood set
  one. Members who skipped the mood step don't count; no moods → the sampler. When the moods leave too few films the
  batch is topped up by the sampler, hard nos still excluded. Members need not be ready.
- **Deck** (`GET …/deck`): positions `>= fromPosition` (0 = all); 409 `room.invalid_state` in the `lobby`, readable
  after. `swipe` is the caller's vote; `onWatchlist` is the caller's (always false for guests).
- **Votes:** check order after membership: 400 `seenVerdict` (a verdict only with `up`), then a known `voteId` (same
  member and card → 204 even after swiping ended; otherwise 409 `room.already_voted`), then 409 `room.closed` /
  `room.invalid_state` unless `swiping`, then 404 `deck.item_not_found`, then 409 `room.already_voted`. A vote never
  touches the library (A5: no).
- **Extension:** superseded by BE-27 (below): votes no longer deal cards.
- **Progress:** present members, host first, with how many cards each voted on; `deckSize` 0 in the lobby.
- **Races:** rooms carry an optimistic concurrency token (Postgres `xmin`), so a start racing a close or the last member
  leaving can't reopen the room: the close wins and the start answers 409 `room.invalid_state`. Taste rooms: §12 (BE-26).
- **Mood retention** (owner, issue #51): a room mood keeps no free text (only chips, runtime and the filters derived
  from it, plus `textIgnored`) and belongs to its member: deleting the member, guest or room deletes it.

**As built (BE-12):** finish and result are live (owner's decisions of 2026-11-15 below; rules in `RoomResultRules`).
- **Who counts:** only present members. A match needs every present member's `right` on one card (several at once: the
  earliest in the deck). Votes of members who left count nowhere; `memberCount` and each pick's `yes` / `seen` /
  `noCount` are frozen at the members present when the room was decided, so the result doesn't change when people leave.
- **When:** after every vote (match, or every present member voted on every card: compromise) and after a member leaves
  (the rest may now agree or be done), each checked after that request's own commit so simultaneous last votes can't miss
  the match; the room's concurrency token makes the result unique (exactly one `roomMatched`; ADR-0026). The result
  counts only the votes the decision saw. A retried vote (known `voteId`) checks again. The room becomes
  `result`; votes then answer 409 `room.invalid_state` (a retried `voteId` still 204).
- **Compromise:** only cards at least one present member swiped right on, ranked by `right`, then fewer `left`, then
  TMDB popularity (unknown last), then deck position; the top 3. `up` (seen it) is neither yes nor no. When nobody said
  yes to anything, `picks` is empty and `roomMatched` carries `tmdbId: null`.
- **Finish** (host): while `swiping` decides now (the match if there is one, else the compromise); on a decided room it
  returns the same result again (200); in the `lobby` or once `closed` 409 `room.invalid_state`.
- **Result** (member): the stored result, also after the room was closed; 409 `room.no_result` before it is decided.
- `yes` lists members in the order they voted. Hard nos can't reach the result because they never reach the deck (they
  are set in the lobby, before the deck is dealt), so the result doesn't filter them again.

**As built (BE-27, ADR-0034):** rounds of 15, recommendations on a close call, extend to 30.
- **Round:** `start` deals all 15 cards (`roomStarted` carries 15); votes never deal more, so `deckSize` is fixed per round.
- **Close call:** when the compromise has at least one pick, the server looks for films **outside the deck** nearest to
  the yes-weighted centroid of the cards said yes to (stored Voyage vectors of the model most of them use; pgvector
  cosine). Same limits as the deck (moods, runtime, every present member's hard nos), never a film a present user has
  seen. With any found, the result is the best compromise card (`source: "deck"`, rank 1) then up to 2 of them
  (`source: "recommended"`, ranks 2–3, `yesCount`/`noCount` 0, `yes`/`seen` empty); with none, the compromise as before.
  Nobody said yes → no picks. A match never gets recommendations. Stored on the room with the result.
- **Extend** (host): only a `result` room whose result is a compromise; it goes back to `swiping`, the result (and its
  reasons) cleared, and 15 more cards are dealt (positions 16–30; same limits); `deckExtended { fromPosition: 16,
  deckSize: 30 }`. Earlier votes still count; the room is decided again by the same rules (a second `roomMatched`).
  Check order after the host check: 409 `room.closed`, then `room.deck_full` (a compromise with 30 cards), then
  `room.invalid_state` (swiping, lobby or a match). `GET …/result` is 409 `room.no_result` until decided again.
- `RoomResultDto.canExtend` is the server's answer (a compromise, the room not closed, fewer than 30 cards); the client
  shows the button to the host only (`me.isHost`).

**As built (BE-26, ADR-0035):** taste rooms start straight to a blend result.
- **Start** (host, `lobby` only, else 409 `room.invalid_state`): no deck is dealt and there is no `roomStarted`. The
  room becomes `result` with `kind: "blend"` and `roomMatched` (the #1 film, `tmdbId: null` when there are no picks) is
  published after the commit, exactly once (the room's concurrency token: a racing start or close → 409
  `room.invalid_state`). The 200 answers the `RoomDto` (`status: "result"`, `deckSize: 0`).
- **Picks:** up to 3, best first, all `source: "recommended"` with `yesCount`/`noCount` 0, `yes`/`seen` empty, `reason`
  null (no AI call), `match` and `because` set (§12 as built: BE-26). `memberCount` and the members are frozen at the
  start. Nobody's taste counts (no ready user present, or their films have no vectors yet) → no picks. A film gone from
  the catalog is skipped on read (ADR-0019), never a 500.
- `finish` on a blend room returns the stored result again (200); `extend` answers 409 `room.invalid_state`
  (`canExtend` is false); `deck` answers `[]`; `votes` answer 409 `room.invalid_state`.
- Mood and Just swipe rooms, other picks: `match: null`, `because: []`.

**Contract (BE-28a, ADR-0036; built by BE-28):** "None of these" and the host's refresh, taste rooms only.
- **Who counts:** the members present now (not the frozen `memberCount`), guests included; a member who leaves stops
  counting, both as a rejecter and in the room's size. The client shows "N of M" with `rejectCount` and the room's
  present members (`RoomDto.members`).
- **Rejection** (`PUT` / `DELETE …/result/rejection`, any member): adds or takes back the caller's "None of these" for
  the current round; both idempotent (204 again). Check order after membership: 409 `room.closed` once closed, then
  409 `room.no_result` unless the result is `kind: "blend"` (also a mood or Just swipe room's result). A change publishes
  `resultRejected { roomId, rejectCount, memberCount }` after its commit; a repeat publishes nothing. A member who had
  said it and leaves publishes it too (after `memberLeft`).
- **Threshold:** `canRefresh` is true when the result is a blend, the room isn't closed and `rejectCount * 2 >=
  present members` (one home: `RoomResultRules.CanRefresh`). The server enforces it; the button only mirrors it, for
  the host only (`me.isHost`).
- **Refresh** (`POST …/result/refresh`, host): 3 new films from the same pooled taste (as start, §12 as built: BE-26),
  never a film the room has been shown in any round. The result is replaced: `round` + 1, rejections cleared,
  `memberCount` and `decidedAt` taken anew; `roomMatched` (the new #1) after the commit. Check order after the host
  check: 409 `room.closed`, `room.no_result` (not a blend), `room.refresh_not_allowed` (below the threshold),
  `room.no_more_films` (nothing left; the result stays). Answers the new `RoomResultDto`.
- Just swipe and mood rooms don't refresh: a close call has extend (ADR-0034).

**As built (BE-28):** a rejection is a `room_result_rejections` row (room, member, round), deleted with the member or
the room, removed when the member leaves and when a refresh starts the next round. `rooms.result_round` and
`rooms.result_shown_films` (every blend film of every round) hold the rest. The refresh is BE-26's blend again with the
shown films excluded; it carries the room's concurrency token, so a refresh racing another refresh or a close answers
409 with what the winner left (`room.refresh_not_allowed` or `room.closed`). Known gap (ADR-0036): a rejection sent as
the host refreshes counts towards the new round.

**As built (BE-13):** AI reasons on picks (owner's decisions of 2026-11-16; docs/ai.md → AI picks).
- **Solo top 3:** our own order of the right swipes as before; the best 20 that have Wikidata facts go to
  `rank-candidates.v2` with the user's own signals (the deck's mood genres, keywords and runtime; Wikidata genres of films
  they loved or swiped away). Its top 3 come first with their reasons; ids we didn't send and repeats are dropped; the
  rest fill up in our order with `reason: null`. Ranked on every `GET …/top` (nothing stored), so a new swipe can change it.
- **Room result:** the picks and their order stay exactly as §6 decides (votes, then popularity); the AI only adds
  `reason` (`explain-pick.v3` since BE-27, given each pick's source, Wikidata facts and its yes / no / seen **counts**, never who voted what,
  anyone's mood or hard nos). Written on the first read of `GET …/result` and stored on the room, so every member sees
  the same reasons; `finish` returns the stored reasons, or `null` before that first read; picks without facts get `null`.
- **Failures:** provider down, refusal, invalid reply or a 20 s timeout → the same picks with `reason: null` and a 200,
  never an error. A room then stores nothing, so a later read tries again.

## 7. Library — My Cinema (UserFilm, ADR-0019)

One `UserFilm` per user and film, with independent flags (the Details A board toggles Like, Saved, Seen it) and a rating
of 0.5–5 in steps of 0.5, shown as ticket stubs (half stars, ADR-0024; until BE-20 lands the API takes whole 1–5). There is no "Watching" state (A9, decided: dropped).

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/library?shelf=liked&sort=recent&genre=&page&pageSize` | user | — | 200 `PagedResult<UserFilmDto>` | 400, 401 |
| `GET /api/library/summary` | user | — | 200 `LibrarySummaryDto` | 401 |
| `GET /api/library/{tmdbId}` | user | — | 200 `UserFilmDto` (all false/null when untouched) | 401, 404 `film.not_found` |
| `PUT /api/library/{tmdbId}` | user | `UpdateUserFilmRequest` | 200 `UserFilmDto` | 400, 401, 404 `film.not_found` |
| `PUT /api/library/{tmdbId}/watchlist` | user | — | 204 (idempotent add; other flags untouched) | 401, 404 `film.not_found` |
| `DELETE /api/library/{tmdbId}/watchlist` | user | — | 204 (idempotent remove) | 401, 404 `film.not_found` |

```ts
type LibraryShelf = "liked" | "watchlist" | "seen"
type LibrarySort  = "recent" | "title" | "rating"
type UpdateUserFilmRequest = { liked: boolean; onWatchlist: boolean; seen: boolean; rating: number | null }  // rating 0.5–5, steps of 0.5
type UserFilmDto = UpdateUserFilmRequest & { film: FilmSummaryDto; updatedAt: string }
type LibrarySummaryDto = { liked: number; watchlist: number; seen: number }
```
- `PUT` replaces the whole state (last write wins); all false + `rating: null` deletes the row. The `/watchlist`
  pair changes only that flag, for the deck card's watchlist button, where the client doesn't hold the full state.
- A rating implies `seen = true` (server rule; A8, decided). `liked` stays a separate flag; the Liked shelf shows the
  rating when there is one (e.g. "3.5/5").
- **Half stars (ADR-0024, BE-20):** `rating` is 0.5, 1, 1.5 … 5 or `null`. Anything else (0, 5.5, 3.25, 7) → 400
  `validation` with `errors.rating`. Stored as an integer count of half stars (1–10); the API never shows that number.
  `sort=rating` is unchanged (highest first, unrated last). Imports write ratings through the same rules (§13).
  As built (BE-20): `rating` is a JSON number (`decimal?`; OpenAPI `number`); whole numbers stay valid and come back as
  whole numbers (`4`, not `4.0`). Stored as `user_films.rating_half_stars smallint` (check 1–10); the migration doubled
  existing ratings. `UserFilm.IsValidRating` is the one rule (request attribute `[HalfStarRating]` and the domain guard).
- ADR-0019 lands here: referenced films are refreshed by the sync, never purged; FKs to `films` are `ON DELETE RESTRICT`.
- As built (BE-05): `shelf` defaults to `liked`, `sort` to `recent` (last change first); `title` is A→Z; `rating` is
  highest first, unrated last; every order ends on `tmdbId`. `genre` matches one of the film's genres exactly. An
  untouched film's `updatedAt` is the current time (the field isn't nullable). The `/watchlist` pair removing the last
  flag deletes the row, like `PUT`.
- A14 (as built): a film TMDB no longer knows keeps its row with `overview`/`posterPath` cleared and is flagged
  unavailable server-side (`films.is_available`); no screen needs the flag yet, so `FilmDto` doesn't carry it.

## 8. Film details

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/films/{tmdbId}` | anon | — | 200 `FilmDto` | 404 `film.not_found` — exists |
| `GET /api/films/{tmdbId}/trailer` | anon | — | 200 `FilmTrailerDto` | 404 `film.not_found`, 503 `tmdb.unavailable` |

```ts
type FilmTrailerDto = { trailer: { site: "YouTube"; key: string; name: string } | null }
```
- The trailer comes from TMDB on first request and is cached (ADR-0003), at most 180 days (ADR-0017). Never on the swipe path.
- As built (BE-07): the first trailer TMDB lists on YouTube (`site` "YouTube", case-insensitive), `null` when there is none;
  both answers are cached per film (`film_trailers`). A cached answer is served without calling TMDB for 30 days, then
  refreshed; if TMDB fails, a cached answer up to 180 days old is served, and `503 tmdb.unavailable` only when there is
  none. The nightly sync deletes cached trailers older than 180 days. A film TMDB no longer knows (A14) answers
  `{ trailer: null }` without calling TMDB.
- The caller's state on the details page comes from `GET /api/library/{tmdbId}` (signed in only).
- Out of scope: the personal "WHY" note (needs taste + Wikidata: P-03), certification ("PG-13"), and where to watch
  ("Watch on Mubi / Rent on Apple TV / Open in Letterboxd": proposed task P-01, needs the owner's approval).

## 9. Browse

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/films?search=&genre=&maxRuntime=&minVoteAverage=&hideSeen=&sort=popular&page&pageSize` | anon | — | 200 `PagedResult<FilmSummaryDto>` | 400 |
| `GET /api/films/genres` | anon | — | 200 `string[]` (genres present in our catalog, alphabetical) | — |

- `search`: case-insensitive title substring, ≤ 100 chars. `maxRuntime`: `RuntimeLimit`. `minVoteAverage`: 0–10.
  `sort`: `popular` (TMDB popularity at last sync — "Trending this week") | `newest` | `rating`.
- `hideSeen` needs a user; for anonymous callers it is ignored.
- Out of scope: "On my services" and "New on Netflix, Mubi & Prime" (where-to-watch data, P-01).
- As built (BE-06): every filter that is set narrows the result (they combine). `search` and `genre` are trimmed; `genre`
  is an exact match against the values of `GET /api/films/genres`. `maxRuntime`: `under90` = under 90 min, `upTo2h` = at
  most 120 min, `any` = no filter; a film with no runtime never passes `under90`/`upTo2h`. `minVoteAverage` keeps films
  at or above it (films without a score never pass). Every sort puts films missing the sorted value last and ends on
  TMDB id, so pages are stable. Films TMDB no longer knows (`is_available = false`, A14) are not listed.

## 10. Changing this contract

Mirrors FlowOps (ADR-0021):
1. **Backend owns the contract.** A change the frontend waits for is its own merged task (contract + 501 stubs, e.g.
   BE-14a); otherwise it may ride in the backend task that needs it. Either way: update this file, the
   DTOs/controllers, `./scripts/export-openapi.sh`, `cd src/frontend && npm run api:types`, the type-only mock fixes the
   new types need (AGENTS.md §4.3), and list it under **Contract change** in the PR. CI fails if `contracts/openapi.json` or `schema.d.ts` drift from the code.
2. **The frontend agent never edits** this file, `contracts/` or `schema.d.ts` by hand. Missing field or endpoint → open an
   issue (`contract` label, AGENTS.md §4) and mock nothing that isn't in the contract.
3. **Breaking changes** (rename, remove, retype, new required input) go additive first: add, migrate consumers, remove in a
   later task. Adding an enum value (e.g. `taste`) is additive but must be handled by the frontend in the same release.
4. A stub (`501 server.not_implemented`) is part of the contract: its shapes are final, only the behaviour is missing.
   BE-17 removed the stub plumbing once nothing was stubbed (§2); a task that stubs again re-adds it.

### As built (BE-01)
The stubs follow this file exactly. Names the shapes above leave implicit, now fixed in `contracts/openapi.json`:
- `"user" | "guest"` (`CurrentUserDto.kind`, `RoomMemberDto.kind`) is the enum `PrincipalKind`; `RoomResultDto.kind` is
  `RoomResultKind`; `RoomProgressDto.members[]` is `MemberProgressDto`; `FilmTrailerDto.trailer` is `TrailerDto` with
  `site: TrailerSite` (`"YouTube"`, TMDB's spelling kept).
- `MoodInput` keeps its name (it is part of `CreateDeckRequest`, not a request of its own).
- Browse and library sorts are the enums `FilmSort` and `LibrarySort`; query parameters are camelCase like JSON.
- Stubbed actions also declared `501` (`[ContractStub]`); feature tasks removed the attribute, BE-17 the attribute itself.

## 11. Open questions

| Id | Question | Assumption in this contract |
|---|---|---|
| A1 | Guest in two rooms at once? | One room per guest identity; opening another room replaces it |
| A2 | Do solo right swipes add to the watchlist? | **Decided: no.** A separate watchlist button on the card (bottom or left; FE-05 picks the spot) |
| A3 | Can anonymous visitors use solo "Just swipe"? | ~~Decided: no.~~ **Superseded (ADR-0039, 2026-12-10): yes**, as anonymous users, for every solo feature (§4) |
| A4 | Routes for deck and top 3 | **Decided:** `/deck/:deckId` and `/deck/:deckId/top`; `/mood` is the picker |
| A5 | Can a room vote be changed? Does `seenVerdict` in a room update the library? | No and no |
| A6 | "Swipe 6 more" / "Tiebreak" on the close-call board | "Swipe 15 more": built as the host's extend (ADR-0034, BE-27); tiebreak not first wave |
| A7 | Reveal each member's votes on the result screen? | **Decided:** name yes and seen, count noes only; picks only |
| A8 | Rating implies seen? Liked vs rating? | **Decided:** rating ⇒ seen; liked is a separate flag |
| A9 | "Watching" shelf and "Keep watching · 42 min left" | **Decided: dropped.** No Watching state, shelf or Tonight row |
| A10 | Room codes `POP-428` vs the board's share link `ithaca.app/r/pop-428` | Links use the existing route `/rooms/POP-428`; a `/r/:code` short link is optional later |
| A11 | Group taste ("Blend your histories") with guests who have no history | **Decided (ADR-0029):** the host must be ready; a member is ready with enough history or after picking 10–20 films (guests: kept in the room); the host may start without them. BE-14 built the earlier assumption (members without history add no taste); BE-14c builds the decision |
| A12 | The glossary has no names for a solo deck's parent record or a solo swipe (`Vote` is a room member's) | **Decided (owner, 2026-11-16):** `Deck` (table `decks`) and `Swipe` (table `swipes`), as BE-08 proposed; in the glossary and AGENTS.md §3 |
| A13 | Room mood has no `language` (solo mood does); is it stored as a `MoodQuery`? | No language in rooms; stored per member as a `MoodQuery` |
| A14 | ADR-0019's "unavailable" films (TMDB 404) have no flag in `FilmDto` | Add `isAvailable` additively in BE-05 if screens need it |
| A15 | Can guests import (ADR-0024 Q1)? Guests have no library (ADR-0012) | Room guests: no. Visitors: **yes since ADR-0039**, as anonymous users (§4, §13) |
| A16 | How much history makes By taste "ready" without an import (ADR-0024 Q2)? | **Decided:** ≥ 10 films liked, rated ≥ 3.5 or "loved it"; the server decides and §12 (BE-14a) exposes it |
| A17 | Does a re-import update a rating that came from an earlier import (ADR-0024 Q5)? | **Decided: no.** Any existing rating wins, imported or not; ratings carry no source |
| A18 | A single uploaded CSV has the same columns whether it is watched, watchlist or likes | Identified by its export file name; anything else is `import.invalid_file` |

## 12. Taste (BE-14a)

"By taste" (solo) and group taste build on the caller's `TasteProfile`: a vector in the film-embedding space made from
the films they like (BE-14, docs/ai.md). Imported likes and ratings count like any other (ADR-0024 decision 9). The
server decides readiness; the "Solo — by taste" screen only shows it (FE-13: not ready → the "Import your Letterboxd"
screen; ready → the board). People without enough history can also **pick 10–20 films they love** (ADR-0029).

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/taste` | user | — | 200 `TasteDto` | 401 |
| `POST /api/decks` with `source: "taste"` (§5) | user | `CreateDeckRequest`, `mood: null` | 201 `DeckDto` | 400, 401, 422 `taste.not_ready` |
| `POST /api/rooms` with `mode: "taste"` (§6) | user (the host) | `CreateRoomRequest` | 201 `RoomDto` | 400, 401, 422 `taste.not_ready` |
| `POST /api/taste/picks` | user | `TastePicksRequest` | 200 `TasteDto` (updated) | 400, 401, 404 `film.not_found` |
| `GET /api/taste/recommendations?limit=20&exclude=550,680` | user | — | 200 `TasteRecommendationsDto` | 400 `validation` / `taste.too_many_excluded`, 401, 422 `taste.not_ready` |
| `POST /api/taste/dismissals` | user | `DismissRecommendationRequest` | 204 (idempotent) | 400, 401, 404 `film.not_found` |
| `PUT /api/rooms/{code}/taste` | member | `TastePicksRequest` | 200 `RoomMemberDto` (the caller, now ready) | 400, 401, 403 `room.not_member`, 404 `room.not_found` / `film.not_found`, 409 `room.invalid_state` / `room.closed` |

```ts
type TasteDto = {
  ready: boolean;              // signalCount >= signalsNeeded
  signalCount: number;         // films in My Cinema liked, rated >= 3.5, or "loved it" (A16)
  signalsNeeded: number;       // 10: a config value BE-14 may tune; the screen shows "3 of 10"-style progress from it
  loggedCount: number;         // films marked seen or rated ("From 214 films you've logged")
  topGenres: TasteGenreDto[];  // the taste receipt: up to 3, biggest share first; [] when not ready
  notForYou: string[];         // up to 3 genres turned down ("NOT FOR YOU: HORROR, HEISTS"); [] when not ready
}
type TasteGenreDto = { genre: string; percent: number }   // a catalog genre (as in FilmDto.genres); 1–100
type TastePicksRequest = { tmdbIds: number[] }   // 10–20 distinct films from our catalog (ADR-0029)

// ADR-0033: By taste recommends instead of dealing a deck.
type TasteRecommendationsDto = { items: TasteRecommendationDto[] }   // best first; [] when no loved film has a vector yet
type TasteRecommendationDto = {
  film: FilmDto;
  match: number;              // 1–99: closeness to the caller's taste, scaled across the films considered
  because: FilmSummaryDto[];  // 1–2 films the caller loved or rated high nearest to this one ("Because you loved …")
  onWatchlist: boolean;       // for the card's watchlist button
}
type DismissRecommendationRequest = { tmdbId: number }   // "Not for me"
```
Rules (BE-14 built the first three rows; until then they answered 501, a code BE-17 removed, §2. The picker rows and
the taste-room readiness below are ADR-0029: BE-14b adds the two rows as 501 stubs, BE-14c builds them):
- **Ready** (A16, ADR-0024 Q2): at least `signalsNeeded` films with a positive signal. Guests have no taste (no
  library, ADR-0012): `GET /api/taste` is for users and anonymous users (§4) only.
- **Receipt:** `percent` is a genre's share among the positive-signal films' genres, rounded; `notForYou` comes from
  disliked or low-rated films and left swipes. Genres are display data (catalog genres), never sent to AI as TMDB text
  (ADR-0017).
- **Deck by taste:** like "Just swipe" (§5: batches, swipes, top 3) but ranked by similarity to the profile; skips films
  the user has seen. Not ready → 422 `taste.not_ready`, nothing created. `mood` must be null (400 `errors.mood`).
- **Group taste** ("Blend your histories", ADR-0029): the host must be ready (else 422 `taste.not_ready`, no room). In
  a taste room `RoomMemberDto.isReady` means "the server has enough taste for this member": a user who meets A16, or a
  guest who picked films in this room. The host may start with members not ready; their taste isn't in the blend.
  Taste rooms don't swipe (ADR-0035, below).
- **Film picker** (ADR-0029): the screen searches and browses our catalog with `GET /api/films?search=…` (§9, open to
  guests) and submits 10–20 `tmdbIds`.
  - `POST /api/taste/picks` (solo, users): marks each film `liked` in My Cinema, creating the row if needed; it only
    adds (other flags and ratings untouched; already liked is fine). Answers the updated `TasteDto`.
  - `PUT /api/rooms/{code}/taste` (taste rooms, any member, while `lobby` or `swiping`): a user's picks become likes as
    above; a guest's picks are stored on their membership for this room only, replacing earlier picks, and deleted with
    the room. A non-taste room → 409 `room.invalid_state`; a finished or closed room → 409 `room.closed`. A member who
    becomes ready this way publishes `memberReady` (docs/realtime.md; BE-14c also widens that event's description).
  - Fewer than 10, more than 20 or repeated ids → 400 `validation` (`errors.tmdbIds`); an id not in our catalog → 404
    `film.not_found`, nothing saved.
  - **Guest upgrade:** a guest's picks become likes in the user's library when they register or sign in (§4).
- **Recommendations** (ADR-0033): the `limit` (1–50, default 20; else 400 `errors.limit`) films nearest to the caller's
  `TasteProfile`, best first, never one they have seen, liked, rated or dismissed. `because` is 1–2 of the films behind
  the profile with a positive weight, nearest to the recommended film. Only stored film vectors are compared: no AI call,
  no rate limit beyond the global one. Not ready → 422 `taste.not_ready`. Actions on a card: watchlist and seen / loved
  through §7, "Not for me" through `POST /api/taste/dismissals`.
- **Show me others** (ADR-0036): `exclude` is optional, TMDB ids separated by commas, skipped for **this request only**
  (nothing stored, the profile untouched). At most 200 distinct ids (repeats count once), else 400
  `taste.too_many_excluded`; anything but positive whole numbers → 400 `validation` (`errors.exclude`). The screen keeps
  the ids it showed during the visit. When the exclusions leave nothing: 200 with `items: []`. "Not for me" (below) stays
  the permanent action. As built (BE-28): the ids are an extra filter on the films the finder searches (the same nearest-200
pool and ranking), so the next films simply move up.
- **Dismissals:** the film is never recommended again and counts as a mild "less like this" in the profile; repeating it
  is a 204; an id not in our catalog → 404 `film.not_found`. Deleted with the account.
- **The solo taste deck** (`POST /api/decks` with `source: "taste"`) is **deprecated** (ADR-0033): it still works, the UI
  no longer starts it; a later task removes it once nothing uses it (§10.3).
- **Taste rooms** (ADR-0035) go straight to a result when the host starts: every present ready member's films pooled
  into one taste and recommended like solo, the top 3 as a `kind: "blend"` result (§6) with `match` and `because`;
  never a film a present user has seen, liked, rated or dismissed, nor one any present member's hard nos rule out;
  `because` never says whose film it is.
- Check order once built: input validation (400: `mood` with a taste deck, a blank room name) before readiness (422).
- The board's "Because you loved …" lines under the first cards are not in this contract (no field yet); the first
  cards are simply the deck's first items.

**As built (BE-25):** both recommendation rows are live (BE-25a added them as stubs). The pool is the 200 nearest
available films of the profile's model with at least `Taste:MinVoteCount` TMDB votes (default 200), minus the exclusions
above; they are ranked by closeness plus a small rating prior, then diversified (MMR) so the list isn't one franchise.
`match` scales that score across the 200 (the best is 99); `items` is `[]` when no film behind the profile has a vector.
A dismissal is one `taste_dismissals` row per user and film (a repeat, even at the same moment, is a 204), weighs −0.5
in the profile (a 5-star rating or a like weighs +1, docs/ai.md) and is deleted with the account.

**As built (BE-14c, ADR-0029):** both film-picker rows are live and the 501 stub plumbing is removed.
- `POST /api/taste/picks` (user-only): validates 10–20 distinct positive catalog `tmdbIds` (else 400 `errors.tmdbIds`; any unknown id → 404 `film.not_found`, nothing saved), marks each film `liked` in My Cinema without touching `seen`, `onWatchlist` or ratings, and returns the updated `TasteDto`.
- `PUT /api/rooms/{code}/taste` (any present member of a taste room while `lobby` or `swiping`; non-taste → 409 `room.invalid_state`, finished/closed → 409 `room.closed`): same validation and catalog check; routes a user's picks to My Cinema likes and stores a guest's on `room_members.taste_pick_film_ids` (replacing earlier picks); publishes `memberReady` once when the member transitions from not ready to ready; returns the caller's updated `RoomMemberDto`.
- **Taste-room readiness:** `RoomMemberDto.isReady` in taste rooms is `true` for users meeting A16 and for guests with picks in that room.
- **Guest picks in blend & upgrade:** `RoomDealer.BlendAsync` pools present guests' picks (+1 each, same weight as liked films) into `TasteProfileReader.PooledTasteAsync` and excludes guest-picked films from the blend candidates. `GuestUpgrade` turns a guest's picks into My Cinema likes in both branches (transferred or ended membership) and clears them from the membership row.

**As built (BE-14):** the first three rows are live (the picker rows are BE-14b and BE-14c).
- **Signals and counts:** `signalCount` = library rows liked (a seen + "loved it" swipe sets liked) or rated ≥ 3.5;
  `loggedCount` = rows seen or rated. `signalsNeeded` is `Taste:SignalsNeeded` (default 10).
- **`TasteProfile`** (computed per request, not stored): the user's 200 most recently changed liked or rated films with
  a vector, weighted on the half-star scale (ADR-0024): liked +1, plus (rating − 3) / 2 clamped to ±1 (5 → +1, 3 → 0,
  1 → −1); the weighted sum of their film vectors (one model: the one most of them share), scaled to unit length. Only
  film vectors are used (Wikidata-based, ADR-0017); no text is embedded, so taste makes no AI call.
- **Receipt:** `topGenres` share = a genre's mentions among the positive-signal films' genres ÷ all their genre mentions
  (a film with two genres counts once for each), rounded, 1–100, biggest first then by name. `notForYou`: genres in at least
  2 turned-down films (rated ≤ 2 and not liked, or a solo left swipe or "seen — not for me", latest 500 swipes) whose share
  of the turned-down films is larger than of the positive ones, never a top genre; biggest difference first.
- **Deck by taste:** as "Just swipe" (§5 as built: batches of 10, the 500 most popular eligible films, 70% fit / 30%
  sampler, seen films skipped, swipes and top 3 unchanged) except that every batch, the first included, adds each
  candidate's closeness to the profile (cosine, scaled 0–1 across the candidates; ×1.5) to its fit. Films without a vector
  of the profile's model get no closeness. A ready user whose films have no vectors yet gets a plain "Just swipe" order.
- **Group taste:** everyone is ready in the lobby (as in `justSwipe` rooms; BE-14c changes this to the readiness above).
  The host's readiness is checked only at creation. The taste-room deck BE-14 built is gone (BE-26 below).

**As built (BE-26, ADR-0035):** a taste room's start (§6 as built: BE-26).
- **Pool:** the present members who are users and meet A16 (`TasteProfileReader.IsReady`); guests and users not ready
  add nothing until BE-14c stores guests' picks. Each user's films are read as solo (BE-25 as built: liked and rated
  library rows, at most 200, plus dismissals, same weights); all of them build **one** `TasteProfile` as if one user's, a film
  two members share counting with both weights. One model: the one most of the pooled films use.
- **Films:** the solo path (BE-25 as built: the 200 nearest available films with ≥ `Taste:MinVoteCount` votes, rating
  prior, MMR), restricted by every present member's hard nos and minus every film a present user has seen, liked,
  rated or dismissed; the best 3. `match` is scaled across that pool as solo; `because` is 1–2 pooled films with a
  positive weight nearest to the pick.
- No ready user, or no pooled film with a vector → `picks: []` (still a result, `roomMatched` with `tmdbId: null`).

## 13. Import (Letterboxd)

Design of ADR-0024 (written by OPS-12; BE-15a adds the DTOs, codes and 501 stubs, BE-15 the logic). The user uploads
their Letterboxd export; a background `ImportJob` merges it into their library and reports what it couldn't match.

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/imports` | user | `multipart/form-data`: `CreateImportRequest` | 201 `ImportJobDto` (`queued`), `Location: /api/imports/{id}` | 400 `validation` (no file) / `import.invalid_file`, 401, 409 `import.already_running`, 413 `request.too_large` / `import.file_too_large`, 422 `import.nothing_to_import` / `import.too_many_films`, 429 `rate.limited` (once BE-19 adds it) |
| `GET /api/imports?page&pageSize` | user | — | 200 `PagedResult<ImportJobDto>`, newest first | 400, 401 |
| `GET /api/imports/{id}` | user | — | 200 `ImportJobDto` | 401, 404 `import.not_found` |
| `GET /api/imports/{id}/not-found?page&pageSize` | user | — | 200 `PagedResult<ImportNotFoundDto>` | 400, 401, 404 `import.not_found` |

```ts
type CreateImportRequest = { file: Blob }   // form field "file": the Letterboxd ZIP, or one CSV from it
type ImportStatus = "queued" | "running" | "completed" | "failed"
type ImportJobDto = {
  id: string; status: ImportStatus; createdAt: string; finishedAt: string | null;
  filmCount: number;            // distinct films in the file (after merging the four files)
  processedCount: number;       // 0…filmCount: progress
  matchedCount: number;         // found in our catalog or on TMDB
  addedToCatalogCount: number;  // of matchedCount: films the job added from TMDB
  notFoundCount: number;        // films not found, kept even after the list itself is emptied (job rule 6)
  notFoundListKept: boolean;    // false for older imports: their not-found list returns an empty page
  changes: ImportChangesDto;    // what it changed in My Cinema; grows while running
}
type ImportChangesDto = {
  newFilms: number;     // UserFilm rows created
  seen: number; rated: number; liked: number; watchlist: number;   // flags/ratings newly set
  ratingsKept: number;  // films whose Ithaca rating was kept over the file's (job rule 3)
}
type ImportNotFoundReason = "noMatch" | "lookupFailed"
type ImportNotFoundDto = { title: string; year: number | null; letterboxdUri: string | null; reason: ImportNotFoundReason }
```

**Upload** (`POST`, all checks before anything is stored; the file itself is never stored, ADR-0024):
- Type by content: a ZIP (local-file signature) or a UTF-8 CSV whose header row is a Letterboxd export header. Extension
  and `Content-Type` are ignored. Anything else → 400 `import.invalid_file`.
- From a ZIP only `watched.csv`, `ratings.csv`, `watchlist.csv` and `likes/films.csv` are read; every other entry
  (`profile.csv`, `reviews.csv`, `diary.csv`, `comments.csv`, `lists/`, `deleted/`, nested archives…) is skipped
  unopened. None of the four present → 400 `import.invalid_file`. Columns used: `Name`, `Year`, `Letterboxd URI`, and
  `Rating` in `ratings.csv`; others are ignored; a missing `Name` column → `import.invalid_file`.
- A single CSV is identified by its file name (`watched.csv`, `ratings.csv`, `watchlist.csv`, or `films.csv` = likes);
  any other name → `import.invalid_file` (A18).
- Limits: upload ≤ **25 MB**, a constant (`ImportLimits.MaxUploadBytes`, since `[RequestSizeLimit]` needs one) → else 413
  `request.too_large` from the request pipeline. The rest in `ImportOptions`, these defaults: ZIP ≤ **2,000 entries** and compression
  ratio ≤ **100:1** per entry → else 400 `import.invalid_file`; the four files ≤ **50 MB** uncompressed in total, counted
  while reading (headers aren't trusted) → else 413; ≤ **20,000** distinct films → else 422 `import.too_many_films`.
- An empty `Year` is allowed (title-only matching, job rule 2). Rows with an empty `Name`, a present but non-numeric
  `Year` or a `Rating` outside 0.5–5 / not a half step are skipped and not
  counted; the file is still accepted. No usable rows at all → 422 `import.nothing_to_import`.
- One `queued` or `running` import per user → else 409 `import.already_running`. Creating imports is rate-limited per
  user (BE-19).
- Success: 201 with `status: "queued"`, `filmCount` known, all other counts 0.

**The job** (background, ADR-0008; never on a request path, ADR-0003):
1. A film is identified by its Letterboxd URI, else by title + year; the four files are merged per film first.
2. **Matching:** a URI matched before (by any user) reuses its TMDB id. Otherwise our catalog by normalised title
   (case, accents, punctuation) and exact year; else TMDB `search/movie` with the year: the result whose normalised
   title or original title equals the row's and whose release year equals it (else ±1); several → the most popular;
   none → `noMatch`; a row without a year matches only when exactly one result has the same normalised title. A
   URI → TMDB-id match is stored as a `LetterboxdFilmLink` (ids only). A found film not in our catalog is added by the
   same add-a-film step the catalog sync uses. TMDB failures are
   retried with back-off; still failing after the job's retry budget → `lookupFailed` and the job goes on.
3. **Merge, per matched film (ADR-0024: never remove, Ithaca wins):** `seen` ← existing or watched or rated; `liked` ←
   existing or liked; `onWatchlist` ← existing or on the watchlist; `rating` ← the file's rating **only if** the
   `UserFilm` has none (else counted in `ratingsKept`). Nothing is ever set to false and no row is deleted. A rating
   implies seen (A8). Changed rows get `updatedAt` = the time they were written; untouched rows keep theirs.
4. **Re-import:** the same rules on the existing rows; no duplicates (one `UserFilm` per user and film). A rating
   imported earlier counts as existing (A17).
5. Progress (`processedCount`, counts) is saved in batches; a job interrupted by a restart resumes. `completed` when
   every film is processed (even with not-found rows); `failed` only on an unexpected error, with nothing already
   written rolled back (a re-import is safe). No real-time event: the client polls `GET /api/imports/{id}` while the
   job is `queued` or `running`.
6. **Not-found list:** kept for the user's **latest** import only (an older import's list is emptied, its counts
   stay, `notFoundListKept: false`, and its not-found endpoint returns 200 with an empty page); sorted by title, then
   year. Deleting the account deletes imports and lists (FK cascade; §14).
7. Imported likes and ratings are plain `UserFilm` data and feed the `TasteProfile` like any other (§12, ADR-0017).
   Titles and rows are never logged.

**Who:** users and anonymous users (ADR-0039, §4). A room guest gets 401 `auth.unauthenticated` like every user endpoint
(ADR-0023). An anonymous user's imports move to their account when they register or sign in (§4); anonymous users may
start one import per day (§2).

**Upload types (layering, AGENTS.md §2):** `CreateImportRequest` is the one request type that lives in the Api
(next to `ImportsController` in `Ithaca.Api/Controllers/`), because it carries an `IFormFile`, an ASP.NET Core type Application can't reference. The
action converts it with one Api helper (`request.ToImportUpload()`, no other logic) and calls
`ImportService.CreateAsync(ImportUpload upload, …)`; `ImportUpload(Stream Content, string FileName, long Length)` lives
in `Application/Imports`.

**As built (BE-15a):** all four actions exist with the shapes above; guests and visitors get 401 `auth.unauthenticated`. The upload is `multipart/form-data` with the field `file`
(binary); a request without it is 400 `validation` with `errors.file` (the generated schema doesn't mark the field
required, so the TypeScript type shows it optional: always send it). The upload is antiforgery-checked like every
unsafe request (`X-XSRF-TOKEN`). `[RequestSizeLimit(ImportLimits.MaxUploadBytes)]` (25 MB) makes the server refuse a
larger body; `[ReadFormFirst]` reads the form before model binding (which would otherwise report it as a 400) so
`ProblemDetailsExceptionHandler` answers 413 `request.too_large` (tested on real Kestrel). A client that sends the whole
body before reading the answer may see the connection close instead; browsers read the early 413. List queries use the shared
paging (`page` 1–10 000, `pageSize` 1–100). `ImportStatus` and `ImportNotFoundReason` are in `Domain/Imports`.

**As built (BE-15):** the rules above, with these details the design left open:
- **Upload:** the file is read in memory (`[RequestFormLimits]` keeps the whole form in memory, never a temp file) and
  dropped before the response; only the parsed films are stored (`import_items`). A recognised header has the columns
  `Name` and `Letterboxd URI` (plus `Rating` in `ratings.csv`); column names are exact, file names of a single CSV are
  matched case-insensitively, ZIP entries by exact path (a file inside an extra folder isn't read). The ratio limit is
  checked on the four files read, counting the bytes actually decompressed. Besides the skips listed above, a row is
  skipped when its name has a control character (a line break included) or is longer than a film title (300); a
  `ratings.csv` row with an empty `Rating` is skipped; a Letterboxd URI over 300 characters is dropped (the film is then
  identified by title + year). One active import per user is enforced by the partial unique index
  `ux_import_jobs_user_active`, so racing uploads get exactly one 201.
- **Matching:** the catalog step needs a year (a year-less row goes straight to TMDB). When the year-filtered TMDB
  search has no result within the year rule, a second search without the filter is made (a film TMDB files under the
  neighbouring year). URI → TMDB-id matches are kept in `letterboxd_film_links` (no foreign key: the film may be purged
  later and is then added again by id).
- **Counts:** `ratingsKept` counts films where the file's rating **differs** from the kept one (a re-import of the same
  ratings reports 0). A film added from TMDB counts in `addedToCatalogCount` once, even if two rows matched it.
- **Job:** `ImportJobRunner` polls every `Imports:PollInterval` (2 s) and processes batches of `Imports:BatchSize` (50)
  back to back, oldest import first. TMDB calls are paced (`TmdbRequestDelay`, 100 ms) and tried `TmdbAttempts` (3)
  times with doubling back-off from `TmdbRetryDelay` (1 s). An older import's not-found list is emptied when the newer
  job **starts** (not at upload). Imports run one at a time, oldest first across users (single instance, ADR-0016), so
  a large import delays the next. A write conflict (the user or the sync wrote the same row meanwhile) saves nothing and
  the batch is retried, up to `ImportJob.MaxConflictRetries` (5) times in a row, then the job fails; any other error fails the job: earlier batches stay, its pending items are dropped, its
  not-found rows so far stay as its list.

## 14. Profile (BE-16a)

The "Profile & settings" board (`/profile`, FE-15): the user's name, email and join date, editing the display name,
changing the password, and deleting the account. BE-16a adds the DTOs, the code and 501 stubs; BE-16 the logic
(`ProfileService` in `Application/Users`).

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/profile` | account | — | 200 `ProfileDto` | 401 |
| `PUT /api/profile` | account | `UpdateProfileRequest` | 200 `ProfileDto` | 400, 401 |
| `PUT /api/profile/password` | account | `ChangePasswordRequest` | 204, new `XSRF-TOKEN` | 400 `validation` / `profile.wrong_password`, 401 |
| `DELETE /api/profile` | account | `DeleteAccountRequest` | 204, signed out, new `XSRF-TOKEN` | 400 `validation` / `profile.wrong_password`, 401 |

```ts
type ProfileDto           = { id: string; displayName: string; email: string; createdAt: string }  // "since Nov 2026"
type UpdateProfileRequest = { displayName: string }                           // trimmed, 1–40, as at registration
type ChangePasswordRequest = { currentPassword: string; newPassword: string } // new: 8–128, upper, lower, digit, special (ADR-0037)
type DeleteAccountRequest  = { password: string }                             // the current password
```

**Rules** (BE-16):
- **Who:** accounts only; a guest, an anonymous user (ADR-0039) or a visitor gets 401 `auth.unauthenticated` (ADR-0023).
  Guests and anonymous users have no profile.
- **Display name:** trimmed; blank after trimming → 400 `errors.displayName`. `GET /api/auth/me` returns the new name
  at once (the client refetches it). A user `RoomMember`'s name is the account's, so rooms show the new name too
  (owner, 2026-11-15: as BE-10 built it; a guest's name is the one they joined with).
- **Re-authentication (owner, 2026-11-14):** password change and deletion both need the current password, so a stolen
  session alone can't lock the owner out or erase the account. Wrong → 400 `profile.wrong_password`, nothing changed.
  A wrong password counts toward the sign-in lockout (5 failures, 15 minutes, §4), and while locked out the answer is
  the same `profile.wrong_password` (it never reveals the lockout). Check order: input validation (400 `validation`)
  first, then the password.
- **Password change:** the new password may equal the old one (must meet complexity rules, ADR-0037). The security stamp changes:
  the caller's session stays signed in (re-issued cookie), every other session of that user ends. Use the new
  `XSRF-TOKEN` from the response.
- **Account deletion (owner, 2026-11-14)** removes, in one use case:
  - the account (Identity rows) and everything that belongs to it, by FK cascade from `users`: My Cinema (`UserFilm`),
    decks and their swipes, mood queries, the `TasteProfile`, and imports with their not-found lists (ADR-0024, §13);
  - the user's room memberships and their votes. Before that, every open room (`lobby` or `swiping`) the user hosts is
    closed (`roomClosed`, docs/realtime.md); in other open rooms they leave (`memberLeft`). Events are published after
    the commit. Finished rooms keep their result; that member's votes are gone from it.
  - **Not** removed: `Film`s (catalog, ADR-0019) and `LetterboxdFilmLink`s (ids only, shared by all users, §13).
  Then the caller is signed out (session cookie cleared, a new anonymous `XSRF-TOKEN` issued, as after sign-out). The
  email can register again at once.
- The board's other rows are not in this contract: taste chips come from `GET /api/taste` (§12); "Film history" from the
  latest import (`GET /api/imports?pageSize=1`, §13); "Sign out" is §4; streaming services (P-01), notifications
  (ADR-0014), appearance (a client setting), privacy and group history have no API yet.

**As built (BE-16):** all four actions are live. The security stamp is checked on every user request
(`SecurityStampValidatorOptions.ValidationInterval = 0`, AuthSetup, ADR-0027), so a password change ends the user's other sessions
at once and a deleted account's sessions answer 401 at once. A wrong password on password change or deletion counts toward
the sign-in lockout and is saved before anything else happens. Deletion closes the open rooms the user hosts and removes
the account in one commit (room memberships, votes and everything else by FK cascade), then signs out and publishes
`roomClosed` / `memberLeft`.

**As built (BE-16a):** the four actions existed with the shapes above and answered 501 (removed in BE-17, §2) until
BE-16; guests and visitors get 401 `auth.unauthenticated`. `DELETE /api/profile` takes a JSON body (`openapi-fetch`
sends it; keep the `Content-Type: application/json`). Password change and deletion re-issue `XSRF-TOKEN` like the §4 actions
(checked on the stub answer). A body missing a required property is a 400 `validation` on `$` (deserialisation),
an empty one a 400 on the field. `profile.wrong_password` is in all three code lists with its user text.

## 15. Mood picks (BE-29a, ADR-0038)

Solo By mood ends in **3 picks with a reason each**, not a deck. The person steers with a nudge or a few words; each
answer is a **turn**. A session is a `MoodQuery` with its `MoodTurn`s. Rooms keep the mood step of §6.

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/moods` | user | `MoodInput` (§5) | 201 `MoodPicksDto` (turn 1), `Location: /api/moods/{id}` | 400, 401, 422 `mood.unclear` / `mood.text_unavailable`, 429 `rate.limited` |
| `GET /api/moods/{moodId}` | user | — | 200 `MoodPicksDto` | 401, 404 `mood.not_found` |
| `POST /api/moods/{moodId}/refine` | user | `RefineMoodRequest` | 200 `MoodPicksDto` (one more turn) | 400 `errors.nudge`, 401, 404 `mood.not_found`, 409 `mood.refine_limit` or `conflict` (two refines at once: the later one loses — BE-29), 429 `rate.limited` |

```ts
type MoodNudge = "lighter" | "darker" | "shorter" | "older" | "newer" | "different" | "seenThese"
type RefineMoodRequest = { nudge: MoodNudge | null; text: string | null }   // at least one (400 errors.nudge); text ≤ 280
type MoodPickDto = { film: FilmDto; reason: string | null }                 // reason: one warm line, null when we have none
type MoodTurnDto = {
  index: number;                 // 1 = the first picks, then one per refine
  nudge: MoodNudge | null;       // what steered this turn (null on turn 1)
  feedbackIgnored: boolean;      // the refine text wasn't used (not a mood, or we couldn't read it); never echoed back
  reasonsUnavailable: boolean;   // picks in our own order without reasons (AI down or budget spent)
  picks: MoodPickDto[];          // 3, fewer only when the catalog runs out; [] = nothing left for this mood
}
type MoodPicksDto = {
  id: string; mood: MoodQueryDto;   // §5, incl. textIgnored / textUnavailable for the first text
  turns: MoodTurnDto[];             // oldest first; the last is current
  maxTurns: number;                 // 4
  canRefine: boolean;               // false once turns.length = maxTurns
}
```
Rules (server-side; the UI never decides them):
- **Turn 1:** the mood text goes through `mood-parse.v2` exactly as §5 (ADR-0022 rows, BE-19 fallback, the same 422s).
  We retrieve about 40 candidates from our catalog: the hard filters (excluded genres, runtime, years, language), nearest
  first to the embedded mood text (blended with the caller's taste when they have one), topped up by popularity. Films
  the caller has `seen` are never picked. The AI picks 3 from those candidates only and writes a reason from Wikidata
  facts (ADR-0017); every id is checked. AI down or budget spent → our top 3 by retrieval order, `reasonsUnavailable`.
- **Refine:** `text` goes through the same guard; a mood in it narrows the filters (the stricter runtime and years win),
  anything else sets `feedbackIgnored` and the turn uses the nudge alone (or, with no nudge, just "different"). Never a
  422 on refine. Every film shown in an earlier turn is excluded. `seenThese` also marks the current turn's 3 films
  `seen` in the caller's library (§7 effects). `different` asks for a clear change of direction.
- At most 4 turns (`maxTurns`); a fifth → 409 `mood.refine_limit`. Someone else's or an unknown id → 404 `mood.not_found`.
- The user's text (mood or refine) is never logged or sent back, except `mood.text` in their own session as in §5.
- Routes: `/mood` (picker), `/mood/:moodId` (picks).
- As built (BE-29; the full flow is in docs/ai.md → Mood picks):
  - Turns are `mood_turns` rows under the `MoodQuery` (deleted with it). A deck's `MoodQuery` has no turns: its id is
    404 `mood.not_found` here.
  - Nudges: `shorter` lowers the runtime limit by 20 minutes (from 120 without one, never under 80); `older` / `newer`
    move the years 5 away from the middle year of the films just shown (`newer` never past last year); `lighter` /
    `darker` steer the search; `different` asks the AI for a change of direction. Narrowing can leave an inverted year
    range, which is dropped (as in §5).
  - A turn has fewer than 3 picks only when fewer candidates are left; `[]` when none are.

## 16. Search engines (BE-31, ADR-0040)

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/seo/sitemap.xml` | anon | — | 200 `application/xml` (sitemaps.org `urlset`), `Cache-Control: public, max-age=3600` | — |

- Lists the public static pages (`/`, `/browse`, `/rooms`, `/terms`, `/privacy`, no `lastmod`) and `/films/{tmdbId}` for
  every available film (`is_available`, A14), ordered by TMDB id, `lastmod` = the date of the film's last sync (UTC).
  URLs use `Seo:SiteUrl` (an absolute https origin, checked at startup). Private screens are never listed.
- Not for the SPA: the Worker serves it at `https://ithacamovies.com/sitemap.xml` (OPS-23), and `robots.txt` names it.

## 17. Owner metrics (BE-35, ADR-0046)

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/owner/metrics/{days}` | header `X-Owner-Key` | — | 200 `OwnerMetricsDto` | 404 `not_found` |

- `days`: 1–90, how many days back, today included. Any other value doesn't match the route: 404 `not_found`.
- The key is `Owner:MetricsKey` on the server. A missing or wrong key, or no key configured, answers the same 404
  `not_found` problem as an unknown address, so the endpoint can't be told apart from one that doesn't exist.
- `OwnerMetricsDto`: `{ timeZone: "Asia/Amman", days: [{ day: "2026-12-15", counts }], total: counts }`, newest day
  first, days cut in `timeZone`. `counts` (`OwnerMetricsCountsDto`): `newUsers`, `accounts`, `soloDecks`, `swipes`,
  `moodQueries`, `rooms`, `roomsTwoPlus`, `votes`, `results`, `matches`, `guests`, `imports`, the same counts as the
  OPS-24 metrics script (PR #153): new users include anonymous starts (deleted after 30 idle days, so older days
  undercount); solo decks = Just swipe decks; accounts = of those, accounts now; swipes are
  solo, votes are room swipes; rooms two plus = rooms someone besides the host joined; results = rooms decided that day,
  matches = of those, a real match; guests = guests who joined a room; imports = Letterboxd imports started.
