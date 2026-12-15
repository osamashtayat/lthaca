# Backlog — Ithaca

**Purpose:** the ordered, dependency-aware backlog for the backend and frontend agents working in parallel (ADR-0021).
Each task is sized for one focused session and one PR.
**How to use:** pick the lowest-numbered task in your lane whose dependencies are **Done** and that nobody has claimed;
run `/do-task <ID>` (other agents: follow AGENTS.md §4 by hand); update its status line here in the same PR. The claim is
a draft PR titled `[<ID>] …`, opened right after your first push (AGENTS.md §4.1).

Status values: `Todo` · `In progress` · `Done` · `Blocked (reason)`.

Every task inherits the **Definition of Done**: AGENTS.md §2 rules, §4 process (CI green, squash-merged), the §5 report,
and the docs it changes updated in the same PR. "Tests" lists the minimum; add more when behaviour warrants. Contract
sections (`§n`) are in [api-contract.md](api-contract.md); every FE task adds MSW handlers for what it consumes
([frontend conventions → Mock API](frontend-conventions.md#mock-api)).

---

## Lanes and order

```mermaid
flowchart LR
  BE00[BE-00 skeleton ✔] --> OPS01[OPS-01 backlog+contract+mocks] --> BE01[BE-01 contract stubs]
  FE00[FE-00 skeleton ✔] --> OPS01
  BE01 --> BE02[BE-02 auth] --> BE03[BE-03 Wikidata] --> BE04[BE-04 Voyage]
  BE02 --> BE05[BE-05 library] --> BE08[BE-08 solo deck] --> BE09[BE-09 mood]
  BE01 --> BE09a[BE-09a mood-guard contract] --> BE09
  BE09a --> FE06
  BE01 --> BE06[BE-06 catalog fields + browse]
  BE01 --> BE07[BE-07 trailer]
  BE02 --> BE10[BE-10 rooms core] --> BE11[BE-11 room swiping] --> BE12[BE-12 room result]
  BE08 --> BE11
  BE09 --> BE11
  BE03 & BE08 --> BE13[BE-13 AI picks]
  BE04 --> BE14a[BE-14a taste contract] --> BE14[BE-14 taste]
  BE14 & BE17 --> BE14b[BE-14b picker contract] --> BE14c[BE-14c picker + taste readiness]
  BE14 --> BE25a[BE-25a recommendations contract] --> BE25[BE-25 recommendations]
  BE25 --> BE26[BE-26 taste rooms pooled films]
  BE26 --> BE28a[BE-28a refresh contract] --> BE28[BE-28 refresh]
  BE09 --> BE29a[BE-29a mood picks contract] --> BE29[BE-29 mood picks]
  BE29a --> FE29[FE-29 mood picks screens]
  OPS21[OPS-21 anonymous accounts decision] --> BE30a[BE-30a anonymous contract] --> BE30[BE-30 anonymous accounts]
  BE30a --> FE30[FE-30 try without signing in]
  OPS22[OPS-22 search decision] --> BE31[BE-31 sitemap] & FE31[FE-31 page tags + lighter load]
  BE31 & FE31 --> OPS23[OPS-23 edge tags + noindex]
  OPS12[OPS-12 import + half-star decision] --> BE15a[BE-15a import contract] --> BE15[BE-15 import]
  BE05 --> OPS12
  BE05 --> BE20[BE-20 half-star ratings] --> BE15
  BE02 --> BE16a[BE-16a profile contract] --> BE16[BE-16 profile]
  BE12 --> BE17[BE-17 remove stub plumbing]
  BE12 & BE13 --> BE27[BE-27 room deck 15 + extend]

  FE00 --> FE01[FE-01 TMDB logo] & FE02[FE-02 UI kit]
  BE01 --> FE03[FE-03 auth] & FE08[FE-08 browse]
  FE02 --> FE03 & FE04[FE-04 details A] & FE05[FE-05 solo deck] & FE07[FE-07 My Cinema] & FE08
  FE03 --> FE04 & FE05 & FE07 & FE09[FE-09 rooms lobby]
  FE05 --> FE06[FE-06 by mood] & FE11[FE-11 group swipe+result]
  FE09 --> FE10[FE-10 room mood] & FE11
  FE06 --> FE10
  FE05 & FE07 & FE09 --> FE12[FE-12 Tonight]
  BE14a --> FE13[FE-13 taste]
  BE14b & FE13 & FE09 --> FE23[FE-23 film picker]
  BE25a & FE13 --> FE24[FE-24 taste recommendations]
  BE26 & FE23 --> FE25[FE-25 taste room blend]
  BE27 & FE11 --> FE26[FE-26 close call + extend]
  BE28a & FE24 --> FE27[FE-27 show me others]
  BE28a & FE25 --> FE28[FE-28 none of these + refresh]
  BE15a --> FE14[FE-14 import]
  FE03 --> FE14
  OPS12 --> FE20[FE-20 half-stub rating]
  FE02 & FE04 & FE07 --> FE20
  BE16a --> FE15[FE-15 profile]
  BE15a --> FE15
```

**Parallel lanes once BE-01 is Done:** Backend (BE-02…BE-17) ‖ Frontend (FE-02…FE-15) against MSW mocks typed from
`contracts/openapi.json` (ADR-0020). Frontend tasks need only the *contract* (BE-01, or BE-14a / BE-15a / BE-16a for the
second wave), never the backend logic. When the matching BE task is Done, the frontend checks the screen against the real
API (`VITE_API_MOCKS=off`) and fixes any gap in its next task or a follow-up issue. FE-01 and FE-02 need nothing from the
backend and can start at once (FE-01 after the owner approves the asset). Ops: OPS-02 any time; OPS-03 after BE-08 + FE-05. Launch tasks (OPS-06…OPS-11, BE-18a/18/19, FE-16…19) follow the product lanes; their order is in the Launch section.

| Lane | Order | Notes |
|---|---|---|
| Backend | BE-01 → BE-09a → BE-02 → BE-03 → BE-04 → BE-05 → BE-06 → **BE-20** → BE-07 → BE-08 → BE-09 → BE-10 → BE-11 → BE-12 → BE-13 → BE-14a → BE-14 → BE-15a → BE-15 → BE-16a → BE-16 → BE-17 → BE-14b → BE-14c → BE-25a → BE-25 → BE-26 → BE-28a → BE-28 → BE-30a → BE-30 | BE-09a is a tiny contract task done early so FE-06 isn't blocked; BE-20 (half stars) goes next because it changes merged work; BE-15a needs only OPS-12 and may be pulled earlier; BE-06/BE-07 need only BE-01; the `a` contract tasks are small and may be pulled earlier so FE-13–15 can start |
| Frontend | FE-01 (when approved) · FE-02 → FE-03 → FE-04 → FE-05 → FE-06 → FE-07 → FE-08 → FE-09 → **FE-20** → FE-10 → FE-11 → FE-12 → FE-13 → FE-14 → FE-15 → FE-23 → FE-24 → FE-25 → FE-27 → FE-28 → FE-30 → FE-33 | all on mocks; FE-27 needs only BE-28a and FE-24, so it may go before FE-25 |

With a second agent per side, tasks with no path between them can also run in parallel (BE-05 ‖ BE-06, FE-07 ‖ FE-08).
Two backend tasks that add EF migrations merge one at a time: the later one deletes its migration, updates from `main`,
re-adds it (AGENTS.md §4.2).

**Changes vs. the suggested order:**
- **Library (BE-05) moves ahead of the solo deck (BE-08).** An "up" swipe writes `UserFilm`, and ADR-0019's refresh-not-purge rule must exist before anything references films.
- **Rooms come after the solo deck**, because the shared deck reuses the deck builder.
- **Wikidata and Voyage (BE-03, BE-04) stay right after auth, as requested**, although only BE-13 (AI picks) and BE-14 (taste) need them. If they stall, the backend agent may take BE-05…BE-12 first and says so in its report.
- **Second-wave contracts (taste, import, profile) are separate small `a` tasks**, so their FE tasks don't wait for the logic.

---

## Foundation

### BE-00 — Backend skeleton, real clients, decisions · `Done` (PRs #1, #2 and earlier)
Four-layer solution (Domain ← Application ← Infrastructure ← Api), Result/Error + ProblemDetails, `IAppDbContext`,
options via `IConfigSection`, architecture tests, pgvector `films` table, reference slice `GET /api/films/{tmdbId}`,
`GET /api/health`, `RoomHub` (connect only), `AnthropicLlmClient`, `TmdbHttpClient`, `CatalogSyncService`
(`--sync-catalog`), prompts + evals, Docker stack, CI with OpenAPI/migration drift checks, ADRs 0001–0019.
Verified: build, 43 tests, evals, Docker smoke.

### FE-00 — Frontend skeleton, tokens, shell · `Done` (same PRs)
Vite + React 19 + TS strict, Tailwind v4 tokens (default palette off) + token lint, TanStack Query, openapi-fetch with
generated types, `ApiError` + `problem.ts`, `notify` (sonner), `useRoomHub`, app shell (header + ☰ `MenuSheet`, TMDB
attribution footer), `PlaceholderPage` for every route, `/dev/status`, `FilmPage` reference slice. Verified: typecheck,
lint, test, build.

### OPS-01 — Backlog, API contract, MSW mocks, parallel-agent workflow · `Done` (PR #3)
- **Objective:** let a backend and a frontend agent work in parallel without blocking or overwriting each other.
- **Deps:** BE-00, FE-00. **Modules:** `docs/`, `AGENTS.md`, `CLAUDE.md`, `.claude/commands/`, `src/frontend/src/mocks`,
  `src/frontend/src/test`, `src/frontend` tooling.
- **Contract:** writes docs/api-contract.md (design only).
- **Scope:** in: this backlog, the contract, MSW (dev toggle, Vitest, production exclusion), ADR-0020/0021, AGENTS.md §4,
  `/do-task`, design reference. Out: any endpoint, entity or screen.
- **Acceptance:** mocks answer `/api/health` and `/api/films/{tmdbId}` in dev and Vitest; unhandled requests fail tests;
  the production build has no mock code; all AGENTS.md §1 checks green.
- **Tests:** `src/mocks/handlers.test.ts`.

### BE-01 — Contract stubs for every first-wave endpoint · `Done` (PR #4)
- **Objective:** make api-contract.md §4–§9 executable: every DTO, enum and action exists with its final route and
  `[ProducesResponseType]`s, and returns 501 until its feature task lands, so `contracts/openapi.json` and `schema.d.ts`
  exist before any logic.
- **Deps:** OPS-01. **Modules:** `Ithaca.Application/<Feature>/` (DTOs, `<Feature>Errors`, stub services),
  `Ithaca.Api/Controllers/`, `ErrorCodes.cs`, `ErrorStatusCodes.cs`, `src/frontend/src/shared/api/problem.ts`,
  `contracts/openapi.json`, `schema.d.ts`.
- **Contract:** §2 (all codes, incl. `server.not_implemented` → 501), §3–§9 shapes.
- **Scope:** in: one sealed service per feature with final signatures returning `server.not_implemented`; thin controllers;
  `FilmDto` gains its new nullable fields (null until BE-06); `export-openapi.sh`; `npm run api:types`. Out: auth
  enforcement, entities, migrations, logic.
- **Acceptance:** every §4–§9 endpoint is in `openapi.json` with the documented request, response and statuses; each
  answers 501 ProblemDetails `server.not_implemented` (health/films unchanged); enums are strings; the frontend and its
  mocks compile against the new types.
- **Tests:** one parameterised slice test (each stub → 501 + code); `ErrorStatusCodesTests`; OpenAPI drift.
- **Docs:** api-contract.md (deviations found), backend-conventions.md (a line on stubs).

### FE-01 — TMDB logo in the footer · `Done` (owner approved the asset 2026-11-13)
- **Objective:** meet TMDB's attribution terms (ADR-0017): logo next to the existing notice, less prominent than the
  Ithaca wordmark.
- **Deps:** FE-00, owner approval. **Modules:** `src/frontend/src/app/layout/AppFooter.tsx`, the asset under
  `src/frontend/src/shared/ui/` (or `public/`).
- **Contract:** none.
- **Scope:** in: the official logo from TMDB's branding page, alt text, sizing. Out: any other TMDB branding.
- **Acceptance:** logo on every page, visibly smaller than the wordmark; token lint passes (colours stay in the asset).
- **Tests:** build only. **Docs:** a follow-up note under ADR-0017's Outcome that the logo is done.

### FE-02 — UI kit from the design canvas · `Done`
- **Objective:** the shared building blocks every screen uses, in the canvas' visual language (frontend-conventions.md →
  Design reference).
- **Deps:** FE-00. **Modules:** `src/frontend/src/shared/ui/`, `src/frontend/src/app/dev/`, test setup.
- **Contract:** none.
- **Scope:** in: pill `Button` (ink / yellow / pink / outline), `IconButton` (44px, aria-label required), `TicketCard`
  (dashed tear line, notches, "ADMIT 1" stub), `Chip`/`ToggleChip`, `SegmentedControl`, `Poster` (TMDB image URL +
  placeholder), `StubRating` (1–5 stubs, radio group), `Sheet` (native `<dialog>`), `MonoLabel`; a `/dev/ui` gallery (dev
  builds only); Testing Library + jsdom (ADR-0010 "when needed": now). Out: screens.
- **Acceptance:** tokens only, keyboard and screen-reader usable, ≥ 44px targets; gallery shows each piece at 375px.
- **Tests:** StubRating keyboard, Sheet focus, Button variants.
- **Docs:** frontend-conventions.md (shared UI list).

## Auth

### BE-02 — Users, guests, session and antiforgery (ADR-0012) · `Done` (PR #6)
- **Objective:** cookie auth for users, the guest principal plumbing, `/api/auth/*`, antiforgery (FlowOps' XSRF pattern).
- **Deps:** BE-01. **Modules:** `Infrastructure/Identity` (or `Persistence`), `Application/Users`,
  `Api/Controllers/AuthController.cs`, `Program.cs`, migration.
- **Contract:** §4, §2 auth codes.
- **Scope:** in: Identity on `AppDbContext` (email + password, lockout 5/15 min); cookie scheme (HttpOnly, Lax, Secure in
  Production, 401/403 JSON, no redirects); `Guest` entity and a guest principal in the same scheme (guest id + room id),
  issued later by BE-10; an Application `ICurrentActor` so services never touch `HttpContext`; `XSRF-TOKEN` cookie +
  `X-XSRF-TOKEN` header on unsafe methods, re-issued on principal change, failure → 400 `auth.antiforgery_failed`.
  Out: Google/Apple (P-02), profile (BE-16), guest upgrade (BE-10).
- **Acceptance:** register → 201 signed in → `me`; wrong password and locked account answer identically; sign-out clears
  the cookie; unsafe request without the header → 400; unauthenticated → 401 JSON; tests stay offline.
- **Tests:** register/sign-in/sign-out/me, duplicate email, lockout, antiforgery missing/invalid, 401 shape, cookie flags.
- **Docs:** api-contract.md §4 as built; backend-conventions.md (getting the actor); an ADR for any deviation from FlowOps.

### FE-03 — Sign-in screen and session · `Done`
- **Objective:** the Welcome board at `/sign-in`, session hooks, antiforgery header, user-only routes.
- **Deps:** BE-01, FE-02. **Modules:** `src/features/auth/`, `src/shared/api/client.ts`, `src/app/routes.tsx`,
  `src/app/layout/MenuSheet.tsx`, `src/shared/query/queryKeys.ts`, `src/mocks/`.
- **Contract:** §4.
- **Scope:** in: email sign-in, create account, "Have a room code?" → join; `useCurrentUser`/`useSignIn`/`useRegister`/
  `useSignOut`; send `X-XSRF-TOKEN` from the `XSRF-TOKEN` cookie on unsafe methods; `RequireUser` wrapper →
  `/sign-in?next=…`; sign-in/out in the menu; mock auth store (signed in by default, switchable in tests). Out: "Continue
  with Google" (hidden until P-02), profile.
- **Acceptance:** with mocks: sign in, reload keeps the session, sign out; `auth.invalid_credentials` message; 400 field
  errors under the fields; a guest (`kind: "guest"`) counts as signed out for user-only routes.
- **Tests:** XSRF header (Vitest + MSW), hooks, `RequireUser` redirect.
- **Docs:** frontend-conventions.md (session and guard pattern).

### BE-30a — Anonymous accounts: contract and stubs (ADR-0039) · `Done` (PR #147)
- **Objective:** unblock FE-30 before the anonymous-account logic exists.
- **Deps:** OPS-21. **Modules:** `Application/Auth` (DTOs, `AuthErrors`, stub), `AuthController`, the 501 plumbing
  (`ContractStub`, `[ContractStub]`, `server.not_implemented`), `ErrorCodes`, `ErrorStatusCodes`, `problem.ts`,
  `contracts/openapi.json`, `schema.d.ts`, `docs/api-contract.md` §2/§4/§5/§6/§7/§11/§12/§13/§15.
- **Contract:** §4: `POST /api/auth/anonymous` → 200 `MeDto` (creates one only when there is no session); `MeDto.kind`
  gains `"anonymous"`; 409 for a room guest (code named in the contract); the `Account` policy and which endpoints use
  it (profile, account deletion, `POST /api/rooms`, resend-verification); the upgrade rules of ADR-0039 decision 5.
  §5/§7/§12/§13/§15: "user-only" becomes "users and anonymous users". §6: an anonymous user joins as a member with a
  display name, keeps their session. §2: the rate limits of decision 2 and 7. §11: A3 and A15 superseded.
- **Scope:** in: the shapes, codes and doc changes above; the new endpoint answers 501. Out: logic (BE-30), screens
  (FE-30).
- **Acceptance:** the row in `openapi.json`, answering 501 `server.not_implemented`; every new code mapped in all three
  places. **Tests:** stub slice test; `ErrorStatusCodesTests`.

### BE-30 — Anonymous accounts and the move on sign-in (ADR-0039) · `Done`
- **Objective:** a visitor can use every solo feature without signing in, and everything moves to their account when
  they register or sign in.
- **Deps:** BE-30a. **Modules:** `Domain/Users` or Identity user (`IsAnonymous`, `MergedInto`, `LastSeenAt`), migration,
  `Application/Auth` (`Actor`, `AnonymousService`, `AnonymousUpgrade` called from `SignInCompletion`), `Domain/Library`
  (`UserFilm`: one merge method shared with `MergeImport`), `Api/Auth` (`AuthSetup` policies, `HttpCurrentActor`,
  `GuestAwareAuthorizationResultHandler`), `IdentitySessionManager`, `RoomService` (join), `ImportService` /
  `ImportJobRunner` (owner re-read per batch), a purge `BackgroundService` + service, `RateLimitOptions` /
  `RateLimitSetup`, docs/backend-conventions.md if a pattern changes.
- **Contract:** as written by BE-30a.
- **Scope:** in: ADR-0039 decisions 1–7; delete the stub plumbing. Out: screens (FE-30); the embedding budget gap
  (separate issue).
- **Notes from BE-30a:** keep `Actor.Kind = User` with an `IsAnonymous` flag (or widen `IsUser`): `IsUser` is
  `Kind == User` today, so an `Actor` built with `PrincipalKind.Anonymous` would be refused by every solo service.
  `CurrentUserDto.kind` is `"anonymous"`. An anonymous member must show as `RoomMemberKind.Guest` (`RoomReader` maps
  any member with a user id to `User` today). Add `[EnableRateLimiting(RateLimitPolicies.Anonymous)]` to
  `AuthController.Anonymous`.
- **Acceptance:** an anonymous user can do everything a user can on §5/§7/§12/§13/§15, gets 401 on `Account`
  endpoints, and after register or sign-in owns nothing: all of it belongs to the account. **Tests:** anonymous user
  swipes, likes, dismisses, imports, then registers → every row belongs to the new user; sign-in to an account with
  overlapping `user_films` → OR rule, the account's rating wins; both have an active import; anonymous member of a room
  signs in; purge deletes users idle > 30 days and merged ones, keeps active ones; `Account` endpoint → 401; the create
  endpoint is limited by IP; a room guest → 409.

### FE-30 — Try without signing in (ADR-0039) · `Done`
- **Objective:** visitors go straight into swipe, By mood, By taste, the import and My Cinema; signing in keeps it all.
- **Deps:** BE-30a. **Modules:** `src/features/auth/` (`RequireUser` → a session guard, `useEnsureSession`, `isAccount`),
  `src/app/routes.tsx`, `src/features/films/components/FilmActions.tsx`, `src/features/tonight/`, `src/features/rooms/`
  (join keeps the session; create stays account-only), nudges in deck top 3 / My Cinema / import, `src/mocks/`,
  docs/frontend-conventions.md (session and guards).
- **Contract:** §4 and the sections BE-30a changes.
- **Scope:** in: solo routes mint an anonymous session instead of redirecting (`/profile` stays account-only); Like,
  Saved, Seen and rating work for visitors; Tonight links go straight to the features; "Save your picks: create an
  account" nudges (tokens, `notify`); the menu shows "Sign in" for anonymous users; mocks: the new endpoint,
  `MOCK_ANONYMOUS`, sign-in/register moving the mock library and decks. Out: any client-side merge (the server does it).
- **Acceptance:** at 375px with mocks, signed out: swipe, like, mood picks, import; register → My Cinema shows the
  likes; against the real API once BE-30 is Done. **Tests:** the guard mints a session and doesn't redirect; `/profile`
  still redirects; sign-in refetches the library; anonymous user on an `Account` 401 → sign-in.

### FE-33 — Shareable result card (ADR-0043) · `Done` (PR #158)
- **Objective:** after a room result, people share a picture of it to WhatsApp or Instagram Stories in two taps.
- **Deps:** FE-11, FE-25. **Modules:** `src/features/rooms/` (a share button and sheet on `RoomResultPage`, the card
  drawing), `src/shared/ui/share.ts` (sharing a file), docs/decisions/0043.
- **Contract:** none. **Scope:** in: a "Share result" button on every result with picks; a sheet with a 9:16 (Stories)
  or 1:1 (chats) preview; the card is drawn in the browser on a canvas with tokens and fonts: a match shows its poster,
  title and year and "Our room matched on …"; a close call or blend shows up to 3 posters as "Our room's top 3"; the
  wordmark and ithacamovies.com; never member names, votes or the room name. Shares the PNG with the OS share sheet
  (Web Share with files) and downloads it where that isn't supported. Out: server-made images, mood picks and the solo
  top 3 (can reuse the card later), any other change to the result page.
- **Acceptance:** at 375px with mocks, a match and a close call each make a card in both sizes; share opens the sheet
  on a phone and downloads on desktop. **Tests:** the button shows only with picks; share passes a PNG file; the fallback
  downloads; the card text has no member names.

## Catalog & AI

### BE-03 — Wikidata enricher (ADR-0017) · `Done` (PR #12)
- **Objective:** AI-safe film facts from Wikidata (CC0), and the embedding text built only from them.
- **Deps:** BE-02 (order only). **Modules:** `Application/Catalog`, `Infrastructure/Wikidata` (typed `HttpClient`),
  `Domain/Films`, migration, `CatalogSyncService`.
- **Contract:** none (internal).
- **Scope:** in: `IWikidataClient` over the SPARQL endpoint; link films by Wikidata's TMDB movie id property (no title
  matching); store genres, main subjects, directors, cast, countries, languages, year, runtime, awards; a deterministic
  embedding-text builder from those fields only; run in the sync in resumable batches; descriptive User-Agent with a
  project contact (no personal email); the 180-day TMDB rule untouched. Out: embeddings (BE-04), Wikipedia text.
- **Acceptance:** matched films get facts and an embedding text; unmatched films are logged and skipped; a test proves the
  text never contains TMDB-derived fields; no live calls in tests.
- **Tests:** stub `HttpMessageHandler` with recorded SPARQL replies; builder unit tests; "no TMDB text" test.
- **Docs:** docs/ai.md (data sources, enricher).

### BE-04 — Voyage embedding client (ADR-0013) · `Done` (PR #15)
- **Objective:** real embeddings of the Wikidata text with Voyage (the key `Ai:EmbeddingApiKey` is in user-secrets).
- **Deps:** BE-03. **Modules:** `Infrastructure/Ai/VoyageEmbeddingClient.cs`, `Application/Ai/IEmbeddingClient.cs`,
  `Infrastructure/DependencyInjection.cs` (`AddExternalClients` + startup validation), `CatalogSyncService`,
  `CatalogSyncOptions`, `appsettings.json`.
- **Contract:** none (internal).
- **Scope:** in: typed `HttpClient` (no official .NET SDK) over `POST https://api.voyageai.com/v1/embeddings`, model
  `voyage-4`, `output_dimension` 1024, `input_type` `document` for films and `query` for mood/taste text (extend
  `IEmbeddingClient` with a batch method and the input type); up to 1,000 texts per request; back off on 429 honouring
  `Retry-After` (no payment method yet, so limits are low; 200M free tokens per model); `Voyage` in the provider switch,
  key required at startup; the sync embeds the Wikidata text in batches and **replaces** `CatalogSync:EmbedOverviews`
  (TMDB text), which is removed. Out: taste vectors (BE-14).
- **Acceptance:** `Ai:EmbeddingProvider=Voyage` without a key fails startup clearly; the sync re-embeds only changed films
  and records `embedding_model`; `EmbedOverviews` is gone; no network calls in tests.
- **Tests:** stub handler: request shape, batching, 429 back-off, dimension check, failure → Result; sync with the Fake.
- **Docs:** docs/ai.md (embeddings, keys, provider table).

### BE-13 — AI picks: ranking and reasons from Wikidata · `Done` (PR #60)
- **Objective:** better top 3 / compromise order and a one-line reason per pick, without any TMDB text reaching the LLM.
- **Deps:** BE-03, BE-08 (BE-12 for rooms). **Modules:** `Application/Decks`, `Application/Rooms`, `Application/Ai`,
  `prompts/`, `evals/cases/`.
- **Contract:** §5 `TopPickDto.reason`; adds a `reason` to `RoomPickDto` (additive contract change in this task).
- **Scope:** in: `rank-candidates` / `explain-pick` over Wikidata facts + our own user data only; every returned `tmdbId`
  validated against the candidates; the existing `Ai:ModelOverrides` set for these prompts. Out: the personal "WHY" note
  on details (P-03).
- **Acceptance:** a test proves no TMDB text in any prompt; invalid ids dropped; AI failure → picks without reasons, not
  an error.
- **Tests:** prompt-variable test; eval cases incl. a "must not" case.
- **Docs:** docs/ai.md, prompts/README.md.

## Deck

### BE-08 — Solo deck: Just swipe · `Done` (PR #33)
- **Objective:** a user's solo deck with a sampler that adapts as they swipe.
- **Deps:** BE-02, BE-05. **Modules:** `Domain/Decks`, `Application/Decks`, `Api/Controllers/DecksController.cs`,
  configurations, migration.
- **Contract:** §5 (`source: "justSwipe"`).
- **Scope:** in: deck + `DeckItem` entities; sampler (varied genres/decades by popularity); next batches adapted from the
  user's swipes and library (genres, runtime; embeddings when present); idempotent swipes (`swipeId`); library effects of
  `up`; top 3 from our own data (`reason: null`); glossary names for the solo deck's parent and a solo swipe (A12). Out:
  mood (BE-09), AI ranking (BE-13), taste (BE-14).
- **Acceptance:** §5 for `justSwipe`; no film twice in a deck; seen films excluded; a retried swipe is a no-op.
- **Tests:** slice tests per endpoint/error; sampler variety; adaptation units; idempotency.
- **Docs:** api-contract.md §5 as built; glossary.

### FE-05 — Solo deck, swipe and top 3 · `Done` (PR #13)
- **Objective:** the "Solo — the deck" and "Solo — your top 3" boards.
- **Deps:** BE-01, FE-02, FE-03. **Modules:** `src/features/deck/`, `src/app/routes.tsx`, `queryKeys.ts`, `src/mocks/`.
- **Contract:** §5.
- **Scope:** in: `/deck` starts Just swipe → `/deck/:deckId`; card stack with drag right/left/up plus buttons and keyboard;
  up → Loved it / Not for me / Skip sheet; prefetch the next batch near the end; top 3 at `/deck/:deckId/top`; a reusable
  `SwipeCard` + `useSwipeGesture` for FE-11; a watchlist button on the card, separate from the swipe, at the bottom or
  left of the card (A2; `PUT`/`DELETE /api/library/{tmdbId}/watchlist`); `prefers-reduced-motion`. Out: "learning" chips (P-06), where-to-watch lines.
- **Acceptance:** with mocks: a full batch by touch, mouse and keyboard; one request per swipe with a stable `swipeId`; a
  failed swipe toasts and the card returns; top 3 shows 1–3 picks and the `deck.no_yeses` state.
- **Tests:** gesture → direction (pure), swipe idempotency, flow with MSW.
- **Docs:** none (routes decided, A4).

### FE-22 — The story on the swipe card · `Done` (PR #73)
- **Objective:** people decide from the story, so the swipe card shows it, as the "Solo — the deck" board does (poster,
  tear line, facts, title, synopsis). Owner request, 2026-11-16.
- **Deps:** FE-05, FE-11. **Modules:** `src/features/deck/` (`SwipeCard`, a film-story sheet), `src/mocks/` if a fixture
  lacks an overview.
- **Contract:** none: `DeckItemDto.film.overview` (§3) already carries TMDB's overview (display only, ADR-0017).
- **Scope:** in: the card's lower panel (facts line incl. "★ score", title, overview clamped to a few lines); a "More"
  button (≥ 44px, never starts a drag) that opens a `Sheet` with the full overview and the facts, without leaving the
  deck; solo and group decks (both use `SwipeCard`); no text when a film has no overview. Out: overviews in list DTOs,
  AI-shortened text (ADR-0017), taglines.
- **Acceptance:** at 375px with mocks and against the real API: every card shows the start of the story, "More" shows
  all of it, swipes by touch, mouse and keyboard still work, the card's height doesn't jump with the text length.
- **Tests:** card renders the overview and none when null; "More" opens and closes the sheet; a press on "More" doesn't
  swipe.

### BE-34 — Quick filters on Just swipe: contract and dealing · `Done` (PR #161)
- **Objective:** roadmap I3 (owner approved the plan 2026-12-15): a Just swipe deck can be limited by runtime, decade,
  original language and one genre, so people swipe only what fits tonight.
- **Deps:** BE-08, BE-09. **Modules:** `Domain/Decks` (filters on `Deck`), `Application/Decks` (`DeckFilter`,
  `DeckService`, DTOs), configuration + migration, `docs/api-contract.md` §5.
- **Contract:** §5: optional `CreateDeckRequest.filters` (`QuickFilters`: `maxRuntime`, `decade`, `language`, `genre`),
  only with `source: "justSwipe"` (else 400 `errors.filters`); `DeckDto.filters` echoes them (null when none).
- **Scope:** in: validation (known genre, ISO 639-1 language), filters saved on the deck and applied to every batch with
  the existing `DeckFilter` (plain SQL, no AI, ADR-0017 untouched); an empty deck when nothing matches; types regenerated;
  mocks compile. Out: screens (FE-37), several genres, "On my services" (needs P-01), filters on taste decks or rooms.
- **Acceptance:** each filter limits the first and later batches; no filter = today's deck; filters with `mood` or
  `taste` → 400; unknown genre or bad language → 400.
- **Tests:** slice tests per filter, the empty deck and each 400; `DeckFilter` mapping units; OpenAPI drift.

### FE-37 — Quick filters on Just swipe: chips on the deck · `Done` (PR #163)
- **Objective:** the screen for BE-34: a chip row above the swipe card (Runtime, Decade, Language, Genre).
- **Deps:** BE-34. **Modules:** `src/features/deck/`, `src/mocks/`.
- **Contract:** §5 `filters`.
- **Scope:** in: chip row and single-choice pickers (genres from `GET /api/films/genres`, the mood picker's languages);
  applying starts a fresh deck with those filters; filters in the URL (`/deck?runtime=…&decade=…&language=…&genre=…`);
  active filters shown on the deck; "No films match these filters" state with Clear filters; touch targets ≥ 44px.
  Out: Tonight changes, several genres, "On my services".
- **Acceptance:** with mocks and against the real API at 375px: each chip limits the deck, clear restores it, Back and a
  shared URL keep the filters, the empty state shows when nothing matches.
- **Tests:** URL ↔ filters (pure), chip → new deck request with MSW, empty state.

## Mood

### BE-09a — Mood-guard contract and stubs (ADR-0022) · `Done` (PR #9)
- **Objective:** put ADR-0022's contract into code so FE-06 and FE-10 can mock it.
- **Deps:** BE-01. **Modules:** `ErrorCodes.cs`, `ErrorStatusCodes.cs`, `src/frontend/src/shared/api/problem.ts`,
  `Application/Moods` (`MoodQueryDto`), `Application/Rooms` (`RoomMoodDto`), `RoomsController`, `contracts/openapi.json`,
  `schema.d.ts`.
- **Contract:** §2 `mood.unclear` (422); §5 `MoodQueryDto.textIgnored`; §6 `PUT /api/rooms/{code}/mood` → `RoomMoodDto`.
- **Scope:** in: the code in the three lists, with the ADR-0022 message text in `problem.ts`; the two DTO changes; stubs
  still 501; `export-openapi.sh`; `npm run api:types`. Out: logic (BE-09, BE-11).
- **Acceptance:** `openapi.json` and `schema.d.ts` show the new shapes; `ErrorStatusCodesTests` green.
- **Tests:** existing stub and mapping tests.

### BE-09 — Decks by mood · `Done` (PR #36)
- **Objective:** start a deck from tapped moods and free text.
- **Deps:** BE-08, BE-09a. **Modules:** `Domain/Moods`, `Application/Moods`, `Application/Decks`, `Application/Ai`,
  `prompts/`, `evals/`, migration.
- **Contract:** §5 (`source: "mood"`, `MoodQuery`, `mood.unclear`, `textIgnored`).
- **Scope:** in: `MoodQuery` entity; chips → genres/filters by a server-side table (no LLM); free text →
  `mood-parse.v2` (adds `intent`, ADR-0022) → `MoodParseOutput`, genres validated against ours; runtime and language
  filters; the ADR-0022 rules (chips win, `mood.unclear`, no LLM call for empty text, never echo the text); the eval
  suite: runner `kind`, `intentIs`, `mustNotContain`, and ~20 mood-parse cases (representative / edge / adversarial).
  Out: room moods (BE-11 reuses this).
- **Acceptance:** §5 for `mood`; every row of ADR-0022's table behaves as written; AI failures map to `ai.*`; mood text
  never logged; replay evals green, live evals run once with Anthropic and their result is in the PR.
- **Tests:** mapping table; Fake LLM → filters; each ADR-0022 row as a slice test; invalid genres dropped; evals green.
- **Docs:** docs/ai.md (mood flow), api-contract.md §5.

### FE-06 — By mood picker · `Done` (PR #16)
- **Objective:** the "Solo — by mood" board.
- **Deps:** FE-05, BE-09a. **Modules:** `src/features/mood/`, `src/features/deck/`, `src/mocks/`.
- **Contract:** §5 (incl. `mood.unclear`, `textIgnored`).
- **Scope:** in: mood chips (max 2), "How long have you got?", language, "Describe it your way", "Deal my deck" → deck
  (`source: "mood"`) → `/deck/:deckId`; a `MoodPicker` reused by FE-10; ADR-0022 copy: `mood.unclear` under the text
  field (text kept and focused), `textIgnored` as a small line on the deck that goes after the first swipe (no toast).
  Out: "More filters".
- **Acceptance:** with mocks: max 2 moods, ≤ 280 chars, loading while the LLM works, each `ai.*` error and
  `mood.unclear` shows its message; `textIgnored` shows the note; the user's text is never shown back in a message.
- **Tests:** picker state; error mapping; `mood.unclear` keeps the text; `textIgnored` note.

### BE-29a — Mood picks: contract and stubs (ADR-0038) · `Done` (PR #134)
- **Objective:** unblock FE-29 before the mood-picks logic exists.
- **Deps:** BE-09. **Modules:** `Application/Moods` (`MoodPickDtos`, `MoodErrors`, stub `MoodPickService`),
  `Domain/Moods` (`MoodNudge`), `MoodsController`, the 501 plumbing (`ContractStub`, `[ContractStub]`,
  `server.not_implemented`), `ErrorCodes`, `ErrorStatusCodes`, `problem.ts`, `contracts/openapi.json`, `schema.d.ts`,
  `docs/api-contract.md` §2/§5/§15, glossary (`MoodTurn`), ADR-0038.
- **Contract:** §15: `POST /api/moods`, `GET /api/moods/{moodId}`, `POST /api/moods/{moodId}/refine`; `MoodPicksDto`,
  `MoodTurnDto`, `MoodPickDto`, `RefineMoodRequest`, `MoodNudge`; 404 `mood.not_found`, 409 `mood.refine_limit`.
- **Scope:** in: the shapes and codes above; the three rows answer 501; refine without nudge or text → 400
  `errors.nudge`. Out: logic (BE-29), screens (FE-29).
- **Acceptance:** the rows in `openapi.json`, answering 501 `server.not_implemented`. **Tests:** stub slice tests; only
  the stub code maps to 501.

### BE-29 — Mood picks: retrieve, pick, refine (ADR-0038) · `Done` (PR #135)
- **Objective:** By mood answers with 3 films Claude picks from candidates we retrieve by the person's words, and
  refines them on a nudge or a few words.
- **Deps:** BE-29a. **Modules:** `Domain/Moods` (`MoodTurn`), `Application/Moods` (`MoodCandidateFinder`,
  `MoodPickService`), `Application/Ai` (`MoodPickOutput`, prompt id), `Application/Decks` (share the mood filter predicate
  with `DeckDealer`, don't copy it), `prompts/mood-pick.v1.md` + schema, `appsettings.json` model overrides, migration,
  `evals/`, docs/ai.md (mood flow).
- **Contract:** §15 as written.
- **Scope:** in: `mood_turns` (max 4 per `MoodQuery`); ~40 candidates: hard filters, nearest to the embedded mood text
  (`EmbeddingInputType.Query`) blended 3:1 with the `TasteProfile`, topped up by popularity, excluding seen and already
  shown films; `mood-pick.v1` on Sonnet via `AiBudget` (ids validated, deduped, padded from retrieval order,
  `reasonsUnavailable` on failure); refine text through `mood-parse.v2` (stricter filters win, otherwise
  `feedbackIgnored`); `seenThese` marks the current picks `seen`; `mood-parse` model override to Haiku; delete the stub
  plumbing. Out: removing deck `source: "mood"` (a later cleanup), rooms.
- **Acceptance:** §15 rules hold; mood text never logged; replay evals green; live evals run once with their result in
  the PR. **Tests:** create → 3 picks; refine excludes earlier picks; fifth turn → 409; another user's id → 404; LLM
  failure → picks without reasons; an id the LLM made up is dropped; `seenThese` updates the library; mood-pick eval
  cases (exclusions honoured, runtime honoured, injection in refine text, no title in reasons).

### FE-29 — Mood picks screens (ADR-0038) · `Done` (PR #136)
- **Objective:** By mood ends on 3 picks the person can open or steer, instead of a deck.
- **Deps:** BE-29a. **Modules:** `src/features/mood/`, `src/shared/query/queryKeys.ts`, `src/app/routes.tsx`, `src/mocks/`.
- **Contract:** §15.
- **Scope:** in: `/mood` keeps `MoodPicker`, its button "Find my film" → `POST /api/moods` → `/mood/:moodId`; picks page:
  3 cards (poster, title, year, runtime, reason), tap → `/films/:tmdbId`; refine bar (nudge chips + one text field,
  ≤ 280) → `POST …/refine`; earlier turns collapsed above; notes for `textIgnored`, `textUnavailable`,
  `feedbackIgnored`, `reasonsUnavailable`; the `canRefine = false` end state ("Start a new mood"); mocks with a
  `moodStore` reset in `src/test/setup.ts`. Out: room mood step (unchanged), the deck-by-mood screens.
- **Acceptance:** at 375px with mocks: create, refine up to the limit, each error's message, the user's text never shown
  back in a message; touch targets ≥ 44px. **Tests:** picks render; refine sends the nudge/text and shows the new turn;
  `mood.unclear` keeps the text on `/mood`; limit state; each note.

## Taste

### BE-14a — Taste contract and stubs · `Done` (PR #41)
- **Objective:** unblock FE-13 before the taste logic exists.
- **Deps:** BE-04. **Modules:** `docs/api-contract.md` (new §12), DTOs, stubs, `openapi.json`, `schema.d.ts`.
- **Contract:** writes §12: `GET /api/taste`, `source: "taste"` for decks, `mode: "taste"` for rooms (additive enum values).
  `GET /api/taste` must say whether the caller has **enough history** for By taste (e.g. `ready`, `signalCount`,
  `signalsNeeded`; threshold decided in api-contract A16 / ADR-0024 Q2: 10), so FE-13 can show the import screen without
  deciding anything itself. Creating a taste deck without enough history → a 422 code of its own (§12).
- **Scope:** in: as BE-01, for §12. Out: logic.
- **Acceptance:** §12 endpoints in `openapi.json`, answering 501. **Tests:** stub slice test.

### BE-14 — Taste profile and decks by taste · `Done` (PR #61)
- **Objective:** a `TasteProfile` from what the user liked and rated, and decks/rooms built on it.
- **Deps:** BE-14a, BE-05, BE-08. **Modules:** `Domain/Taste`, `Application/Taste`, `Application/Decks`, `Application/Rooms`.
- **Contract:** §12.
- **Scope:** in: profile vector from embeddings of liked/rated films (`input_type` `query` for text), readiness threshold,
  taste decks, group taste skipping films any member has seen (A11 for guests). Ratings are 0.5–5 (ADR-0024): weight
  them on that scale; imported `UserFilm`s count like any other (ADR-0024 decision 9). Out: import (BE-15).
- **Acceptance:** per §12. **Tests:** slice tests; deterministic vector test with the Fake embedding client.

### BE-14b — Film picker contract and stubs (ADR-0029) · `Done` (PR #125)
- **Objective:** unblock FE-23 before the picker logic exists.
- **Deps:** BE-14, BE-17. **Modules:** `Application/Taste` (`TastePicksRequest`), `TasteController`, `RoomsController`,
  `contracts/openapi.json`, `schema.d.ts`, `docs/api-contract.md` §12 (as built), and the 501 plumbing BE-17 removed
  (`server.not_implemented` in `ErrorCodes`, `ErrorStatusCodes`, `problem.ts`; the stub attribute and test), re-added
  as api-contract.md §10.4 says.
- **Contract:** §12: `POST /api/taste/picks`, `PUT /api/rooms/{code}/taste` with every documented status.
- **Scope:** in: as BE-01 for the two rows (DTOs, actions, 501 stubs, user-only / member access as §12 says). Out: logic
  (BE-14c).
- **Acceptance:** both endpoints in `openapi.json`, answering 501; a guest gets 401 on `POST /api/taste/picks`.
  **Tests:** stub slice test.

### BE-14c — Film picker and taste-room readiness (ADR-0029) · `Done` (PR #132)
- **Objective:** the picker rows work, and guests count in group taste.
- **Deps:** BE-14b. **Modules:** `Domain/Rooms` (`RoomMember`: a guest's picks), `Application/Taste`
  (`TasteService`, `TasteProfileReader`), `Application/Rooms` (`RoomReader`, `RoomDeckService`, `GuestUpgrade`),
  `RoomEvents.cs` + `contracts/realtime-events.json` (`memberReady` description), `docs/realtime.md`, migration.
- **Contract:** §12 (picker rows, readiness in taste rooms); no shape change.
- **Scope:** in, on top of what BE-14 built (§12 as built): `POST /api/taste/picks` marks each film `liked` (only adds)
  and answers the updated `TasteDto`; `PUT /api/rooms/{code}/taste` routes a user's picks to likes and stores a guest's
  on their `RoomMember` (replacing earlier ones; gone with the row); `RoomReader.IsReady` in taste rooms: a user who
  meets A16 (`TasteProfileReader.IsReady`) or a guest with picks (today every taste-room member is ready); the room
  blend in `RoomDeckService` adds a guest's picks as liked films (+1 each, as `TasteProfileReader` weighs likes);
  `memberReady` after a `PUT …/taste` that makes the member ready; `GuestUpgrade` turns a guest's picks into likes in
  both of its branches (moved or ended membership); remove the two 501 stubs and, once nothing returns it, the 501
  plumbing again (as BE-17). Out: the screens (FE-23).
- **Acceptance:** per §12. **Tests:** picks (10–20, repeated ids, unknown film → nothing saved, user vs guest, replace,
  only adds); taste-room readiness for users and guests; a guest's picks lean the shared deck; `memberReady` published
  once; upgrade moves guest picks to likes; grep finds no `server.not_implemented`.

### FE-13 — By taste screen · `Done`
- **Objective:** the "Solo — by taste" board, and no dead end for people without history.
- **Deps:** BE-14a, FE-05. **Modules:** `src/features/taste/`, `src/mocks/`, and
  `src/features/import/components/LetterboxdHelpSheet.tsx` if FE-14 hasn't built it yet (used via `@/features/import`).
- **Contract:** §12 (readiness), §13 (link only).
- **Scope:** in: `/taste` per the board. **Empty state** (ADR-0024): when §12 says the user hasn't enough history, show an
  "Import your Letterboxd" screen instead of the deck: one line on why ("We need a few films you love first"), a primary
  button to `/import`, a secondary "Just swipe instead" to `/deck`, and the **"?" help** that opens the Letterboxd export
  steps (the same `LetterboxdHelpSheet` FE-14 uses; whichever task lands first builds it, see frontend-conventions.md →
  Help sheets). Guests never reach `/taste` (user-only route). Out: the import itself (FE-14).
- **Acceptance:** with mocks: not ready → the import screen, its "?" opens the steps, both buttons navigate; ready → the
  board as designed; the decision comes only from the API.
- **Tests:** ready vs not-ready rendering; "?" opens and closes the sheet (focus returns to the button).

### FE-23 — Film picker and taste-room lobby (ADR-0029) · `Done` (PR #129)
- **Objective:** "pick 10–20 films you love" for anyone without history, solo and in taste rooms.
- **Deps:** BE-14b, FE-13, FE-09. **Modules:** `src/features/taste/`, `src/features/rooms/`, `src/mocks/`.
- **Contract:** §12 (picker rows, `isReady` in taste rooms), §9 (search).
- **Scope:** in: a picker screen (search + popular films from `GET /api/films`, tap to select, "7 of 10" counter, submit
  enabled at 10–20); the `/taste` empty state's third option ("Pick films you love") next to import and "Just swipe
  instead"; in taste rooms, a lobby step for members who aren't ready (picker) and the note that their taste isn't in
  the blend yet; the host sees who isn't ready before starting; `taste` in the room mode options. No design board:
  follow the visual language (frontend-conventions.md → Design reference). Out: the logic (BE-14c).
- **Acceptance:** with mocks: the picker submits only at 10–20; solo not-ready → three options; a guest in a taste
  room picks and becomes ready; readiness comes only from the API.
- **Tests:** picker limits; empty state options; lobby step for a not-ready member.

### BE-25a — Taste recommendations contract and stubs (ADR-0033) · `Done` (PR #103)
- **Objective:** unblock FE-24 before the recommendation logic exists.
- **Deps:** BE-14. **Modules:** `Application/Taste` (DTOs, stub methods), `TasteController`, the 501 plumbing BE-17
  removed (`ContractStub`, `[ContractStub]`, `server.not_implemented` in `ErrorCodes`, `ErrorStatusCodes`, `problem.ts`),
  `contracts/openapi.json`, `schema.d.ts`, `docs/api-contract.md` §12, ADR-0033, glossary.
- **Contract:** §12: `GET /api/taste/recommendations?limit=`, `POST /api/taste/dismissals`; the taste deck deprecated.
- **Scope:** in: as BE-14b for the two rows. Out: logic (BE-25), the room blend (BE-26).
- **Acceptance:** both endpoints in `openapi.json`; user → 501, anonymous → 401, `limit` outside 1–50 → 400 `errors.limit`.
  **Tests:** stub slice test; only the stub code maps to 501.

### BE-25 — Taste recommendations and dismissals (ADR-0033) · `Done` (PRs #112, #108–#111, #113)
- **Objective:** By taste answers with the films nearest to the user's `TasteProfile`, without a deck.
- **Deps:** BE-25a. **Modules:** `Domain/Taste` (`TasteDismissal`), `Application/Taste` (`TasteService`,
  `TasteProfileReader`, a pure `TasteRecommender`), `IAppDbContext` + `AppDbContext` (a vector search that can return
  more than `hnsw.ef_search` rows), `Application/Users` (delete dismissals with the account), migration.
- **Contract:** §12 (recommendation rows); no shape change.
- **Scope:** in: the pool = the 200 nearest available films of the profile's model (`SET LOCAL hnsw.iterative_scan =
  relaxed_order` and a wider `hnsw.ef_search` in one transaction; pgvector ≥ 0.8), minus films the user has seen, liked,
  rated or dismissed and films under `Taste:MinVoteCount` votes (new option, default 200); ranked by cosine to the
  profile plus a small quality prior, then an MMR pass (λ ≈ 0.8) so the list isn't one franchise; `match` scaled 1–99
  across the pool; `because` = the 1–2 positive-weight films behind the profile nearest to each pick
  (`TasteProfileReader` returns its source films so no second query is needed); dismissals stored in
  `taste_dismissals` (user, film, time; idempotent), weight −0.5 in the profile; remove the two stubs and, if nothing
  else is stubbed, the 501 plumbing again (as BE-17). Out: screens (FE-24), rooms (BE-26), removing the taste deck.
- **Acceptance:** per §12. **Tests:** `TasteRecommender` unit tests (order, diversity, `because`, exclusions, match
  range); slice tests: 401, 422, seen / liked / rated / dismissed never recommended, `limit` honoured, a dismissal
  twice is 204, unknown film 404, nearest films beyond 40 are reachable; account deletion removes dismissals.

### BE-26 — Taste rooms: pooled films to a result (ADR-0035) · `Done` (PR #122)
- **Objective:** a taste room gets films for everyone at once, without swiping, by treating the room as one user.
- **Deps:** BE-25. **Modules:** `Application/Rooms` (start, result), `Application/Taste` (`TasteProfileReader`,
  `TasteRecommender` and the nearest-film search from BE-25), `docs/api-contract.md` §6/§12, `docs/realtime.md`.
- **Contract:** §6: `RoomResultDto.kind` gains `"blend"`; `RoomPickDto` gains `match: number | null` and
  `because: FilmSummaryDto[]`; `POST /api/rooms/{code}/start` in a taste room decides at once (status `result`,
  `roomMatched`). If FE-25 is waiting, split the contract into BE-26a first (§10.1).
- **Scope:** in: collect the source films of every present ready member (users: liked and rated library rows, ≤ 200
  each, as solo; guests: their picks once BE-14c stores them, until then guests add nothing) and build **one**
  `TasteProfile` from all of them; run the solo recommendation path on it, excluding films any user member has seen,
  liked or rated and every member's hard nos; the top 3 are the room's result after commit (ADR-0026); `because` from
  the pooled films, never naming a member; no AI reason. Out: mood and Just swipe rooms; per-member weighting (ADR-0035
  consequences).
- **Acceptance:** per §6. **Tests:** slice: host start → result + one `roomMatched`; the pooled profile leans towards
  films both members' libraries point to; seen films and hard nos never picked; members not ready add nothing.

### FE-24 — By taste recommendations screen (ADR-0033) · `Done` (PR #105)
- **Objective:** `/taste` shows the films we recommend instead of "Deal my deck".
- **Deps:** BE-25a, FE-13. **Modules:** `src/features/taste/`, `src/shared/query/queryKeys.ts`, `src/mocks/`.
- **Contract:** §12 (recommendation rows), §7 (watchlist, seen / loved).
- **Scope:** in: `useTasteRecommendations` and `useDismissRecommendation` hooks; mock handlers and a store; the board
  keeps the taste receipt and lists cards (poster, title, year, match %, "Because you loved …", Save / Seen it / Not
  for me, tap → film page); an action refreshes the list; empty list → "Still learning your taste" with import and
  picker links; the "Deal my deck" button goes. Out: rooms (FE-25).
- **Acceptance:** with mocks: the list renders from the API only; each action calls its endpoint and the card leaves;
  422 → the import screen. **Tests:** list, actions, empty state, not ready.

### FE-25 — Taste room blend result (ADR-0035) · `Done` (PR #130)
- **Objective:** taste rooms go from the lobby straight to the group's films.
- **Deps:** BE-26 (or BE-26a), FE-23. **Modules:** `src/features/rooms/`, `src/mocks/`.
- **Scope:** in: "Find our film" as the host's start button in taste rooms; `RoomResultPage` shows `kind: "blend"` with
  the group match and "Because the group loved …" instead of vote counts. Out: other room modes.
- **Acceptance / Tests:** with mocks: everyone lands on the result after `roomMatched`; blend picks show no vote counts.

### FE-27 — By taste "Show me others" (ADR-0036) · `Done` (PR #127)
- **Objective:** someone who doesn't like the list can see other films without dismissing each one.
- **Deps:** BE-28a, FE-24. **Modules:** `src/features/taste/`, `src/shared/query/queryKeys.ts`, `src/mocks/`.
- **Contract:** §12 (`exclude`, `taste.too_many_excluded`).
- **Scope:** in: a "Show me others" button under the list; the page keeps the TMDB ids it has shown during the visit
  (component state, not storage) and passes them as `exclude` (in the query key); a card's "Not for me" still dismisses;
  `items: []` after exclusions → "That's everything for now" with "Start over" (clears the ids and refetches); the mock
  handler honours `exclude` and answers 400 `taste.too_many_excluded` over 200. Out: rooms (FE-28).
- **Acceptance / Tests:** with mocks: "Show me others" shows films not shown before this visit; "Start over" shows the
  first list again; the empty state; a reload starts over.

### FE-28 — Taste room "None of these" and "Show us others" (ADR-0036) · `Todo`
- **Objective:** a taste room that doesn't like its three films can ask for three others.
- **Deps:** BE-28a, FE-25. **Modules:** `src/features/rooms/`, `src/mocks/`.
- **Contract:** §6 (`RoomResultDto.round` / `rejectCount` / `canRefresh` / `meRejected`, `…/result/rejection`,
  `…/result/refresh`, `room.refresh_not_allowed`, `room.no_more_films`); events `resultRejected`, `roomMatched`.
- **Scope:** in: on a `kind: "blend"` result, a "None of these" toggle for every member (`meRejected`; `PUT` / `DELETE`),
  an "N of M want other films" line (`rejectCount` of the present members), and for the host a "Show us others" button
  enabled only by `canRefresh`; non-hosts see "Waiting for {host}"; `resultRejected` patches the count and refetches
  the result (for `canRefresh`), as does `memberLeft`; `roomMatched` → refetch the new round; `room.no_more_films` →
  its message; mocks with a store for rejections and rounds. Out: other room modes.
- **Acceptance / Tests:** with mocks: toggling updates the line for everyone; the host's button enables at half;
  refresh shows three new films and clears the toggles; non-hosts see the waiting line; no controls on match or
  compromise results.

### BE-28a — Refresh: contract and stubs (ADR-0036) · `Done` (PR #123)
- **Objective:** unblock FE-27 and FE-28 before the refresh logic exists.
- **Deps:** BE-26. **Modules:** `Application/Taste` (`TasteExclusions`, `TasteErrors`, the stub path of
  `RecommendationsAsync`), `Application/Rooms` (`RoomResultDto` fields, stub methods on `RoomResultService`,
  `RoomErrors`), `TasteController`, `RoomsController`, `RoomEvents.cs` + `contracts/realtime-events.json`, the 501 plumbing
  BE-25 removed (`ContractStub`, `[ContractStub]`, `server.not_implemented`), `ErrorCodes`, `ErrorStatusCodes`,
  `problem.ts`, `contracts/openapi.json`, `schema.d.ts`, `docs/api-contract.md` §2/§6/§12, `docs/realtime.md`, ADR-0036.
- **Contract:** §12: `exclude` on `GET /api/taste/recommendations` (400 `taste.too_many_excluded`); §6:
  `RoomResultDto.round` / `rejectCount` / `canRefresh` / `meRejected`, `PUT` + `DELETE /api/rooms/{code}/result/rejection`,
  `POST /api/rooms/{code}/result/refresh` (409 `room.refresh_not_allowed` / `room.no_more_films`); event `resultRejected`.
- **Scope:** in: the shapes, error codes and event above; `exclude` parsed and validated (malformed → 400 `errors.exclude`,
  more than 200 → 400 `taste.too_many_excluded`), any exclusion → 501; the three room rows → 501; the new DTO fields at
  their defaults (`round` 1, `rejectCount` 0, `canRefresh` false, `meRejected` false). Out: logic (BE-28), screens
  (FE-27, FE-28).
- **Acceptance:** all rows and the parameter in `openapi.json`; the new rows and `exclude` answer 501
  `server.not_implemented`; without `exclude` recommendations are unchanged. **Tests:** stub slice tests; `exclude`
  parsing unit tests; only the stub code maps to 501; results carry the defaults.

### BE-28 — Refresh: skip for now and taste-room "None of these" (ADR-0036) · `Done` (PR #126)
- **Objective:** people who don't like the films they're shown can ask for others, alone or as a taste room.
- **Deps:** BE-28a. **Modules:** `Application/Taste` (`TasteService`, `TasteFinder`), `Domain/Rooms` (`Room`,
  `RoomResultRules.CanRefresh`, a rejection per member and round), `Application/Rooms` (`RoomResultService`,
  `RoomDealer.BlendAsync`, leave), `IAppDbContext` + `AppDbContext`, migration, `docs/api-contract.md` §6/§12 as built,
  `docs/realtime.md`.
- **Contract:** as BE-28a; no shape change.
- **Scope:** in: solo: the `exclude` ids are an extra filter on the films `TasteFinder` searches (nothing stored, the
  profile untouched; all excluded → 200 `items: []`). Rooms: a rejection per present member for the current round
  (users and guests; idempotent both ways; deleted with the member, guest or room); `CanRefresh` = blend result, not
  closed, `rejects * 2 >= present` with only present members counted; refresh (host): `RoomDealer.BlendAsync` again
  with every film shown in any round excluded (store the shown film ids on the room), the top 3 replace the result,
  `round` + 1, rejections cleared, `memberCount` and `decidedAt` taken anew, one `roomMatched` after commit (the room's
  concurrency token: a racing refresh or close → 409); nothing found → 409 `room.no_more_films` and the result stays;
  `resultRejected` after a rejection is added or taken back (not on a repeat); leaving drops the leaver's rejection;
  remove the stubs and, if nothing else is stubbed, the 501 plumbing again (as BE-17, BE-25). Out: screens
  (FE-27, FE-28), refresh in Just swipe or mood rooms.
- **Acceptance:** per §6, §12 and ADR-0036. **Tests:** `CanRefresh` unit tests (1 of 2 → yes, 1 of 3 → no, leavers
  don't count, closed → no, non-blend → no); slice: `exclude` keeps those films out and all excluded is `[]`; rejection
  as a guest, twice is 204, `DELETE` twice is 204, `room.no_result` in a mood room, `room.closed`; refresh: non-host 403,
  below the threshold 409, new films never shown before, round 2, rejections cleared, one `roomMatched`; `room.no_more_films`.

## Rooms

### BE-10a — Lobby events contract · `Done`
- **Objective:** let the lobby learn "member ready" and "room started" from the hub instead of polling (issue #23).
- **Deps:** BE-01. **Modules:** `contracts/realtime-events.json`, `RoomEvents.cs`, `docs/realtime.md`, `docs/api-contract.md` §6.
- **Scope:** in: events `memberReady { roomId, memberId }` and `roomStarted { roomId }`. Out: publishing them (BE-11 owns
  mood and start, which are still stubs), the frontend handlers and removing the polling (a frontend task).
- **Acceptance:** `RealtimeContractTests` green. **Tests:** the existing contract drift test.

### BE-10 — Rooms core: create, preview, join, leave, close, hub membership · `Done` (PR #37)
- **Objective:** rooms with a share code, guests joining without an account, and hub groups only for members.
- **Deps:** BE-02. **Modules:** `Domain/Rooms`, `Application/Rooms`, `Api/Controllers/RoomsController.cs`,
  `Api/Hubs/RoomHub.cs`, migration.
- **Contract:** §6 (create, preview, join, get, leave, close); events `memberJoined`, `memberLeft`, `roomClosed`.
- **Scope:** in: `Room`, `RoomMember` (user or guest), codes, guest cookie on join (ADR-0012), max 8, `JoinRoom(code)` /
  `LeaveRoom(code)` via a membership service, events after commit, guest upgrade on register/sign-in. Out: mood step,
  deck, votes (BE-11), result (BE-12).
- **Acceptance:** §6 for these rows; a guest cookie works only for its room; non-members can't join the hub group; a
  failed publish never fails the request.
- **Tests:** slice tests; hub membership (SignalR client package, with the reason in the PR); guest scope; upgrade.
- **Docs:** docs/realtime.md as built; api-contract.md §6.

### BE-11 — Room swiping: mood step, start, shared deck, votes, progress · `Done` (PR #48)
- **Objective:** everyone swipes the same deck; votes are HTTP (ADR-0015).
- **Deps:** BE-10, BE-08, BE-09. **Modules:** `Application/Rooms`, `Application/Decks`, `Domain/Rooms`, migration.
- **Contract:** §6 (mood, start, deck, votes, progress); events `memberReady`, `roomStarted` (BE-10a), `voteCast`, `deckExtended`.
- **Scope:** in: per-member mood + private hard nos with the ADR-0022 rules (`RoomMoodDto.textIgnored`, `mood.unclear`),
  readiness, start (first batch from the combined moods or the sampler,
  hard nos excluded), idempotent votes, progress, extension near the end. Out: match/compromise (BE-12).
- **Acceptance:** hard-no films never enter the deck; duplicate votes are no-ops; `voteCast` carries no values.
- **Tests:** slice tests; hard-no exclusion; concurrent votes on one item (≥ 20 runs).
- **Docs:** api-contract.md §6.

### BE-12 — Room result: match and best compromise · `Done` (PR #54)
- **Objective:** the server decides the match or the best compromise.
- **Deps:** BE-11. **Modules:** `Application/Rooms`, `Domain/Rooms`.
- **Contract:** §6 (finish, result); event `roomMatched`.
- **Scope:** in: match on each vote, automatic compromise when everyone finished, host `finish`, the §6 ranking rule,
  per-member votes on the picks. Out: AI reasons (BE-13), tiebreak / "swipe more" (P-04).
- **Acceptance:** unanimous right → exactly one match under concurrency; compromise order as specified; hard nos never
  in the result.
- **Tests:** rule units (ties); concurrency; slice tests.
- **Docs:** api-contract.md §6; glossary if Match / Best compromise wording changes.

### FE-09 — Rooms: create, join, lobby · `Done`
- **Objective:** the "Group — lobby" board and the way in for guests.
- **Deps:** BE-01, FE-02, FE-03. **Modules:** `src/features/rooms/`, `src/shared/realtime/` (hub invocation),
  `src/mocks/`.
- **Contract:** §6; events from `contracts/realtime-events.json`.
- **Scope:** in: create a room (name, mode); join by code; `/rooms/:code` for a non-member = preview + display-name form
  (guest) or one-tap join (user); lobby (ticket header with code, copy / Web Share, members with ready state, host "Start
  swiping · N OF M READY", leave); `useRoomHub` with `JoinRoom`, handlers invalidate room queries; a scriptable mock room
  store. Out: Nudge / invited seats (P-04), room settings menu.
- **Acceptance:** with mocks: create → lobby → leave; host-only controls hidden for others (the server enforces them);
  a two-browser guest join is checked against the real API once BE-10 is Done.
- **Tests:** join form validation; lobby readiness; hub handlers invalidate the right keys.
- **Docs:** docs/realtime.md client section.

### FE-10 — Room mood step · `Done`
- **Objective:** the "Group — your mood tonight" board. **Deps:** FE-09, FE-06, BE-09a. **Modules:** `src/features/rooms/`,
  `src/mocks/`.
- **Contract:** §6 (`PUT …/mood` → `RoomMoodDto`).
- **Scope:** in: `MoodPicker`, "How long can you stay up?", hard nos (marked private), "I'm ready", who's ready;
  ADR-0022 copy with "your vibe for tonight".
- **Acceptance:** with mocks: submit → ready; `mood.unclear` and `textIgnored` handled as in FE-06.
  **Tests:** submit + ready state; `mood.unclear`.

### FE-11 — Group swipe and result · `Done`
- **Objective:** the "Group — swipe", "It's a match" and "Close call" boards, and the desktop group swipe.
- **Deps:** FE-09, FE-05. **Modules:** `src/features/rooms/`, `src/mocks/`.
- **Contract:** §6 (deck, votes, progress, finish, result); events `voteCast`, `deckExtended`, `roomMatched`, `roomClosed`.
- **Scope:** in: `/rooms/:code/swipe` (reuses `SwipeCard`; "LIVE · N SWIPING", "4 OF 12"), votes with `voteId`,
  `roomMatched` → `/rooms/:code/result`; match (Shrikhand big moment) and close call (names who said yes or has seen it,
  shows only the number of noes: A7); host finish; ≥ lg layout. Out:
  "Watch on Netflix", "Run it back", tiebreak, "Swipe 6 more" (P-01, P-04).
- **Acceptance:** with mocks: vote through a deck; a scripted `roomMatched` moves to the result; reconnect invalidates
  room queries.
- **Tests:** vote idempotency; event → navigation; both result kinds render.

### BE-27 — Room decks of 15, recommendations on a close call, extend to 30 (ADR-0034) · `Done` (PR #115)
- **Objective:** a room deck is 15 cards; a close call adds films like the ones the group liked; the host may extend to 30.
- **Deps:** BE-12, BE-13. **Modules:** `Domain/Decks`, `Domain/Rooms`, `Application/Rooms`, `prompts/`, `evals/cases/`,
  `docs/api-contract.md` §6, `docs/realtime.md`.
- **Contract:** §6: `POST /api/rooms/{code}/extend` (host) → `RoomDto`, 409 `room.invalid_state` / `room.deck_full`;
  `RoomPickDto.source` (`"deck"` | `"recommended"`); `RoomResultDto.canExtend`; `deckSize` fixed per round. Lands in
  this PR: FE-26 starts after it (§10).
- **Scope:** in: deal 15 at start, no extension on votes; a close call = the best compromise card + up to 2 films
  outside the deck nearest the yes-weighted centroid of the yes cards (room filters, hard nos, seen films excluded);
  no yeses → no picks; `extend` (Result → Swiping, 15 more, result cleared, decided again); reasons for recommended
  picks (`explain-pick.v3`). Out: taste-room blend (BE-26), tiebreak (P-04), the screens (FE-26).
- **Acceptance:** per §6 and ADR-0034. **Tests:** start deals 15 and votes never extend; recommendations never include a
  deck film, a hard no or a seen film; extend: host only, back to swiping at 30, `room.deck_full`, not after a match;
  the room is decided again; eval cases for `explain-pick.v3`.

### FE-26 — Close call with recommendations and "Swipe 15 more" (ADR-0034) · `Done`
- **Objective:** the close-call board shows recommended films and lets the host extend the deck.
- **Deps:** BE-27, FE-11. **Modules:** `src/features/rooms/`, `src/mocks/`.
- **Contract:** §6 (`extend`, `RoomPickDto.source`, `RoomResultDto.canExtend`); event `deckExtended`.
- **Scope:** in: `useExtendRoom`; `source: "recommended"` picks labelled "Recommended for your group" with their reason
  and no vote lines; host button "Swipe 15 more" when `canExtend` (others: "The host can deal 15 more"); `deckExtended`
  during a result → back to swiping for everyone; mocks. Out: taste-room blend (FE-25).
- **Acceptance / Tests:** with mocks: a close call renders deck and recommended picks; the host extends and lands on
  swiping at "15 OF 30"; a non-host follows on `deckExtended`; no button after a match.

### BE-32 — Away members leave rooms on their own (ADR-0042) · `Done`
- **Objective:** a room is never stuck because someone closed the tab: after 3 minutes without a live connection a
  member leaves with the rules of Leave, and comes back into the same membership when they return.
- **Deps:** OPS-25. **Modules:** `Api/Hubs` (`RoomConnectionRegistry`: when each `(room, member)` lost its last
  connection; `RoomHub`), a presence `BackgroundService` in the Api or Infrastructure (schedules and calls one service),
  `Application/Rooms` (one shared leave path used by `RoomService.LeaveAsync` and the away sweep; `JoinAsync` brings back
  an earlier membership), an options class `Rooms` (`AwayAfter` 3 min, sweep interval 30 s) with `AddValidatedOptions`,
  docs/realtime.md, docs/api-contract.md §6 (text only: no new shapes or codes).
- **Contract:** §6 Host, Join and Leave as ADR-0042 decisions 2–4; `memberLeft` already covers a disconnect.
- **Scope:** in: ADR-0042 decisions 1–6; fix issue #39 in the shared leave path (the room closes when the last two
  leave at once). Out: screens (FE-32); the hub's give-up-after-45-s reconnect (separate frontend work).
- **Acceptance:** a host away > `AwayAfter` → the next member hosts (`memberLeft` with `newHostMemberId`); every member
  away → the room closes (`roomClosed`); a reconnect within `AwayAfter` changes nothing; the last away member of a swiping
  room lets the referee decide; a returning guest (same cookie) or user rejoins the same member id with votes kept,
  without `displayName`, also once the room is `result`; a decided room's members are never swept; two last members
  leaving at once close the room.
- **Tests:** registry unit tests with `FakeTimeProvider`; slice tests for each acceptance line; the sweep service with a
  fake clock (no real waiting).

### FE-32 — Back into the room after being away (ADR-0042) · `Done`
- **Objective:** someone who was away comes back to their room without the join form.
- **Deps:** BE-32 (behaviour; no new shapes, so mocks can start once OPS-25 is merged). **Modules:**
  `src/features/rooms/` (`RoomLayout` / `useRoom` / `useJoinRoom`, the pages' `room.not_member` handling), `src/mocks/`
  (join brings back an earlier membership, without a name).
- **Contract:** §6 Join as amended by BE-32.
- **Scope:** in: when a room the member had open answers `room.not_member`, call join once without a name; on success
  `notify` "You were away, so you left the room. You're back in." and carry on where the room is (lobby, swipe or
  result); on `room.full` / `room.closed` the usual message; a first visit to a room still shows the join form. Out: any
  presence logic in the client (the server decides).
- **Acceptance:** at 375px with mocks: a member removed while away reloads the room and is back in with a toast; a full
  room shows the full message; against the real API once BE-32 is Done. **Tests:** the auto-rejoin path, a single try
  (no loop), the first-visit join form unchanged.

### FE-34 — Live updates survive a locked phone · `Done` (PR #160)
- **Objective:** a room screen keeps getting updates after the phone was locked or the network dropped (bug hunt
  2026-12-15, #2): today the hub gives up after its 0/2/10/30 s retries, a failed first connect never retries, and
  there is no polling fallback.
- **Deps:** none (no contract change). **Modules:** `src/shared/realtime/` (`useRoomHub`), `src/features/rooms/api/useRoomLive.ts`,
  `docs/realtime.md`.
- **Scope:** in: keep reconnecting while mounted (5, 15, 30 s, then every 60 s) after SignalR's quick retries end or the
  first start fails; no tries while the page is hidden; try at once when it becomes visible or the browser goes online;
  rejoin the room and refetch after such a restart; while the screen is visible and not live, refetch the room every
  10 s and once on becoming visible. Out: rejoining a room the server left the member out of (FE-32), any server change.
- **Acceptance:** with mocks at 375px nothing changes while connected (no polling); unit tests cover the cases below.
- **Tests:** restart after close; retry after a failed first start; instant retry on `visibilitychange`; polling only
  while not live, stopping once live.

### FE-35 — Your own vote counts once in the live progress · `Done` (PR #159)
- **Objective:** "LIVE · N SWIPING" and your own "N OF M" never count your vote twice.
- **Deps:** none (bug fix; no contract change). **Modules:** `src/features/rooms/api/` (`useCastVote`, `roomCache`).
- **Problem:** the server publishes `voteCast` (with the voter's `votedCount`) before it answers `POST …/votes`, and
  `useCastVote` then added +1 locally, so the voter showed one card ahead; the monotonic `Math.max` guard kept it there.
- **Scope:** in: after a vote succeeds, raise your own `votedCount` to at least the number of cards in the cached deck
  with a recorded vote that is no longer in flight (never increment). Out: a retried vote with another direction
  (bug-hunt #10), the hub reconnect (FE-34).
- **Acceptance:** event before or after the response, two fast swipes with one in flight, and a failed vote all leave
  your count exact. **Tests:** those cases on `roomCache` and `useCastVote`.

## Library

### BE-05 — My Cinema: UserFilm and catalog retention (ADR-0019) · `Done` (PR #18)
- **Objective:** the user's library, and films users reference are refreshed, never purged.
- **Deps:** BE-02. **Modules:** `Domain/Library`, `Application/Library`, `Api/Controllers/LibraryController.cs`,
  `CatalogSyncService`, configurations, migration.
- **Contract:** §7 (incl. the `/watchlist` pair) and `DeckItemDto.onWatchlist` (§3).
- **Scope:** in: `UserFilm` (FK to films `ON DELETE RESTRICT`), list/summary/get/put (rating ⇒ seen), watchlist
  add/remove, `DeckItemDto.onWatchlist` filled for decks, the sync's
  refresh-by-reference step and orphan-only purge, TMDB 404 → keep the row, clear TMDB fields, mark unavailable (A14).
  Out: import (BE-15), taste (BE-14).
- **Acceptance:** §7 as written; a referenced film past `MaxAgeDays` is refreshed, not purged; deleting a referenced film
  fails at the database.
- **Tests:** slice tests per endpoint/error; retention (referenced vs orphan, TMDB 404).
- **Docs:** api-contract.md §7; docs/ai.md catalog sync.

### FE-07 — My Cinema screen · `Done` (PR #17)
- **Objective:** the "My Cinema" board. **Deps:** BE-01, FE-02, FE-03. **Modules:** `src/features/library/`, `src/mocks/`.
- **Contract:** §7.
- **Scope:** in: `/cinema`: counts, shelves Liked / Watchlist / Seen (no Watching tab: A9), genre filter, sort, poster grid, empty
  state ("Nothing on the reel yet"), load more, link to `/import`. Out: import itself, "FROM SAMI" (P-04).
- **Acceptance:** with mocks, each shelf lists, filters and pages; user-only.
- **Tests:** shelf switch and empty state.

### BE-20 — Half-star ratings: contract and code (ADR-0024) · `Done` (PR #46)
- **Objective:** Ithaca ratings become 0.5–5 in steps of 0.5 everywhere (the BE-05 follow-up), before BE-15.
- **Deps:** BE-05, OPS-12. **Modules:** `Domain/Library/UserFilm.cs` (`MinRating`/`MaxRating`, `Rating`, `Set`,
  half-star conversion), `Application/Library/LibraryDtos.cs` (`UpdateUserFilmRequest.Rating`, `UserFilmDto.Rating`),
  `Application/Library/LibraryService.cs` (projection, `rating` sort), `Application/Library/README.md`,
  `Infrastructure/Persistence/Configurations/UserFilmConfiguration.cs` (column + `ck_user_films_rating`), migration,
  `tests/backend/…/Library/LibraryEndpointTests.cs`, `contracts/openapi.json`, `schema.d.ts`.
- **Contract:** §7 "Half stars" (designed in OPS-12; this task makes it executable). `rating` becomes a JSON number
  (`decimal?` in C#, not `double`), 0.5–5 in steps of 0.5; anything else → 400 `validation` `errors.rating`. Whole numbers
  stay valid, so existing clients keep working. No frontend task waits on it (AGENTS.md §4.3): the generated TS type is
  `number` before and after, so FE-20 builds on mocks from the §7 design and checks the real API once this is Done.
- **Scope:** in: store an integer count of half stars (`rating_half_stars smallint`, check `BETWEEN 1 AND 10`); the
  migration converts existing rows (`× 2`) and replaces the old column and constraint; conversion in one place in
  `UserFilm` (no `× 2` scattered in services); the half-step rule defined once on `UserFilm` (e.g.
  `UserFilm.IsValidRating(decimal)`), called by both the request's validation attribute (→ 400 `errors.rating`) and
  the domain guard; `rating` sort on the stored value; `export-openapi.sh`; `npm run api:types` (only
  `schema.d.ts`, no other frontend file). No rating-source column (ADR-0024 Q5: no). Out: frontend (FE-20), import (BE-15).
- **Acceptance:** `PUT` accepts 0.5, 3.5, 5 and returns them unchanged; 0, 5.5, 3.25, 7 → 400 `errors.rating`; existing
  ratings read back as before after the migration; `sort=rating` orders 4.5 above 4 and unrated last; migration drift
  check green.
- **Tests:** parameterised valid/invalid ratings; migration up on rows with ratings; sort with half steps; rating ⇒ seen
  still holds; `UserFilm` unit tests for the conversion.
- **Docs:** api-contract.md §7 as built; glossary (already says 0.5–5).

### FE-20 — Half-stub rating (ADR-0024) · `Done`
- **Objective:** users rate in half stubs, by touch, keyboard and screen reader, wherever a rating shows.
- **Deps:** OPS-12 (the §7 design), FE-02, FE-04, FE-07; check against the real API once BE-20 is Done. **Modules:** `src/shared/ui/StubRating.tsx` (+ test),
  `src/app/dev/UiGalleryPage.tsx`, `src/features/films/components/FilmActions.tsx`, `src/features/library/pages/CinemaPage.tsx`,
  `src/mocks/handlers.ts`, `src/mocks/libraryStore.ts`, tests that use ratings, `docs/frontend-conventions.md`.
- **Contract:** §7 "Half stars".
- **Scope:** in: `StubRating` keeps five ticket stubs, each can be half or fully on (left half pink); value 0.5–5;
  **touch/mouse**: every target is a whole stub, ≥ 44×44px (five fit in 375px): tapping stub n sets n, tapping it again
  while the value is n sets n − 0.5 (so 3.5 is "tap 4, tap 4"); no half-width tap targets; **keyboard**: one tab stop,
  arrow keys move by 0.5 (Home/End = 0.5/5); **screen reader**: ten visually hidden native radios (0.5…5, the pattern
  frontend-conventions.md → Accessibility requires) labelled "3.5 of 5 stubs";
  clearing a rating stays possible where FE-04 allows it; FE-04's "Your rating" and its optimistic update; My Cinema's
  "YOU · 3.5/5"; mocks accept only half steps (400 `errors.rating` otherwise, as §7) and seed a half rating;
  `/dev/ui` shows 0, 2.5 and 5. Out: any other rating UI.
- **Acceptance:** at 375px a thumb can set any value in at most two taps on one stub; keyboard and VoiceOver set and read half values; FE-04 and
  FE-07 show half ratings from the API; token lint passes.
- **Tests:** `StubRating`: tap and tap-again, arrows by 0.5, Home/End, accessible value text; FE-04 rating
  keyboard test updated; mock 400 for 3.25.
- **Docs:** frontend-conventions.md (the rating interaction, if it differs from the line OPS-12 wrote).

## Browse & details

### BE-06 — Catalog display fields and Browse · `Done` (PR #22)
- **Objective:** the TMDB display fields the boards show, and the browse list.
- **Deps:** BE-01. **Modules:** `Domain/Films`, `Application/Films`, `Application/Catalog`, `FilmsController`, migration.
- **Contract:** §3 (`FilmDto` additions), §9.
- **Scope:** in: sync stores `backdropPath`, `voteAverage`, `voteCount`, `originalLanguage`; `GET /api/films` (search,
  filters, sort, paging) and `GET /api/films/genres`; `hideSeen` once BE-05 is Done. Out: where to watch (P-01).
- **Acceptance:** §9 filters combine; paging per `PageRequest`; anonymous access.
- **Tests:** slice tests for search, each filter, sort, paging bounds.
- **Docs:** api-contract.md §9.

### BE-07 — Trailer, cached · `Done` (PR #29)
- **Objective:** the details page's trailer without TMDB on the hot path.
- **Deps:** BE-01. **Modules:** `Application/Films`, `Infrastructure/Tmdb`, migration (cache table).
- **Contract:** §8.
- **Scope:** in: first YouTube trailer via `ITmdbClient`, cached ≤ 180 days (ADR-0003/0017); `tmdb.unavailable` only
  when nothing is cached. Out: other videos.
- **Acceptance:** a second call inside the window makes no TMDB call; no trailer → `{ trailer: null }`.
- **Tests:** Fake TMDB call counter; 404 film; TMDB failure with/without cache.

### FE-04 — Film details (A) · `Done` (PR #10)
- **Objective:** rebuild `FilmPage` to the "Film details (A)" board (ignore "Direction B").
- **Deps:** BE-01, FE-02, FE-03. **Modules:** `src/features/films/`, `src/mocks/`.
- **Contract:** §7, §8.
- **Scope:** in: backdrop hero, poster, title, year · runtime, genres, ★ score + count, Like / Saved / Seen it / Trailer
  (library `PUT`, optimistic with rollback), overview, "Your rating" in 1–5 stubs, trailer sheet (YouTube
  privacy-enhanced), back and share. Signed-out visitors see the film; actions lead to `/sign-in`. Out: "WHY" note (P-03),
  certification, "Watch on Mubi / Rent on Apple TV / Open in Letterboxd" (P-01).
- **Acceptance:** with mocks: toggles and rating persist across reload; a failed `PUT` rolls back with a toast; 375px
  matches the board.
- **Tests:** toggle + rollback; rating keyboard use.

### FE-08 — Browse · `Done` (PR #19)
- **Objective:** the "Browse" board. **Deps:** BE-01, FE-02. **Modules:** `src/features/browse/`, `src/mocks/`.
- **Contract:** §9.
- **Scope:** in: search, chips (Under 2h, Hide seen, ★ 7+), "Trending this week" (sort popular), genre tiles, results with
  paging, filters in the URL. Out: "On my services", "New on Netflix, Mubi & Prime" (P-01).
- **Acceptance:** with mocks, filters update results and URL; back restores them.
- **Tests:** filter → request query.

## Import

### BE-15a — Import contract and stubs · `Done` (PR #43)
- **Objective:** make §13 (designed in OPS-12, ADR-0024) executable so FE-14 and FE-15 can mock it.
- **Deps:** OPS-12. **Modules:** `Application/Imports` (DTOs, `ImportErrors`, stub `ImportService`),
  `Api/Controllers/ImportsController.cs`, `ErrorCodes.cs`, `ErrorStatusCodes.cs`, `src/frontend/src/shared/api/problem.ts`,
  `contracts/openapi.json`, `schema.d.ts`, `docs/api-contract.md` (as built).
- **Contract:** §13 and its §2 codes: `import.not_found` (404), `import.invalid_file` (400), `import.already_running`
  (409), `import.file_too_large` (413), `import.nothing_to_import` and `import.too_many_films` (422).
- **Scope:** in: as BE-01, for §13: the upload types as §13 "Upload types" fixes them (`IFormFile` stays in Api; the
  service takes `ImportUpload`), the four actions with every documented status, user-only policy, the six `import.*`
  codes and `request.too_large` in all three lists with user text in `problem.ts`, `ProblemDetailsExceptionHandler`
  mapping a request-body-too-large failure to 413 `request.too_large`, `[RequestSizeLimit]` on the upload from
  `ImportLimits.MaxUploadBytes`; `export-openapi.sh`; `npm run api:types`. Out: parsing, the job, other limits (BE-15).
- **Acceptance:** §13 in `openapi.json` with the multipart body and every status; each action answers 501; a guest gets
  401; `ErrorStatusCodesTests` green.
- **Tests:** stub slice test (incl. a multipart POST with the XSRF header); mapping tests.

### BE-15 — Letterboxd import (ImportJob) · `Done` (PR #53)
- **Objective:** a user's Letterboxd export becomes `UserFilm`s, safely, with films we lack added from TMDB (ADR-0024).
- **Deps:** BE-15a, BE-20 (half-star ratings), BE-05. **Modules:** `Domain/Imports` (`ImportJob`, `ImportItem`,
  `LetterboxdFilmLink`), `Application/Imports` (`ImportService`, parser, `ImportOptions`), `Application/Catalog` (the
  add-a-film step **extracted** from `CatalogSyncService` into a small shared class both use; no service calls the
  other), `ITmdbClient` + `Infrastructure/Tmdb` (movie search), `Infrastructure/Jobs/ImportJobRunner.cs` (a
  `BackgroundService` that only schedules and calls one `ImportService` method per batch in a DI scope, like
  `CatalogSyncJob`), configurations, migration.
- **Contract:** §13 (every rule there), §7 merge semantics, A15–A18.
- **Scope:** in: upload checks in §13 order (content type, the four files only, ZIP limits counted while reading,
  413 as ProblemDetails even when the request-size limit trips, row cap, skipped rows); parsed rows stored as
  `ImportItem`s, file dropped before the response; one active job per user (partial unique index → 409); the job:
  matching (remembered URI matches, catalog, then TMDB search with the year rule, rate-limited with back-off), adding
  films like the sync, the merge rules (never remove, Ithaca wins, rating ⇒ seen), progress saved in batches,
  resume after restart (saving once per batch is the resumable-batch exception: say so in `ImportService`'s doc
  comment), `lookupFailed` after the retry budget; not-found list kept for the latest job only; items deleted when
  done; no titles in logs; FKs `import_jobs.user_id → users ON DELETE CASCADE` and `import_items.import_job_id →
  import_jobs ON DELETE CASCADE`, so deleting an account needs no extra code in BE-16. Out: other services (IMDb, Trakt), guest
  imports (A15), Wikidata/embeddings for new films (the next sync does them).
- **Acceptance:** §13 as written; a real Letterboxd export (fixture, anonymised, no `profile.csv` content) imports with
  the expected counts; importing it twice changes nothing the second time; an Ithaca rating survives an import;
  `profile.csv`/`reviews.csv` are never opened (test); a ZIP bomb, a renamed binary and an oversized upload are refused
  with the right codes; no network in tests.
- **Tests:** parser units per file and edge row; limit tests with generated archives; matching rules with a Fake TMDB
  (exact, ±1 year, several results, none, failures → `lookupFailed`); merge rules table; re-import idempotency;
  concurrent upload → 409; job resume; slice tests per endpoint and code.
- **Docs:** api-contract.md §13 as built; docs/backend-conventions.md (file uploads: limits and never storing them),
  glossary if names change.

### FE-14 — Import screen · `Done`
- **Objective:** the "Import from Letterboxd" board: upload, progress, result and the "not found" list, on a phone.
- **Deps:** BE-15a, FE-02, FE-03. **Modules:** `src/features/import/` (`useCreateImport`, `useImport` (polling),
  `useImports`, `useImportNotFound`, `components/LetterboxdHelpSheet.tsx` exported from `index.ts`),
  `src/shared/query/queryKeys.ts`,
  `src/shared/api/client.ts` (multipart body, if openapi-fetch needs a serializer), `src/app/routes.tsx`, `src/mocks/`
  (`importStore.ts`, scriptable progress).
- **Contract:** §13; §7 (invalidate library queries when an import completes).
- **Scope:** in: `/import` (user-only; replaces the `PlaceholderPage`): intro, "Choose your Letterboxd ZIP" (native
  file picker, `accept=".zip,.csv"`, never reads the file in JS beyond handing it to the upload), upload with the XSRF
  header; on load, resume the latest import (`GET /api/imports?pageSize=1`) if it is `queued`/`running`, or show its
  result; progress ("312 of 1,204 films") polled every ~2 s only while queued/running; result: counts from
  `changes` ("418 new in My Cinema · 27 ratings you already had were kept") and `notFoundCount`; the **not-found list** (title ·
  year, a link to the Letterboxd page, a short line per reason), paged with "Load more"; every §13 error code mapped to
  text (`problem.ts`), shown near the picker; "Go to My Cinema" when done. The **"?" help** (`LetterboxdHelpSheet`,
  see frontend-conventions.md → Help sheets) with these steps, worded for phones, checked against Letterboxd's help
  pages and on a real iPhone and Android phone before merging:
  1. Letterboxd's export works only on its website in a **desktop** browser view, not in the Letterboxd app.
  2. On your phone: open letterboxd.com in Safari or Chrome, switch to the desktop site (Safari: the page-settings
     menu → "Request Desktop Website"; Chrome: ⋮ → "Desktop site"; verify the names), and sign in. Or use a computer.
  3. Go to Settings → **Data** → "Export your data" (direct link: `letterboxd.com/user/exportdata/`) and tap
     **Export Data**. A ZIP file downloads.
  4. Come back to Ithaca, tap "Choose your Letterboxd ZIP" and pick the file (Files / Downloads).
  5. A line: "We only read your watched films, ratings, likes and watchlist. We never keep the file."
  `/import` is inside `RequireUser`: a guest or visitor is sent to `/sign-in?next=/import`, where "Create account" is
  (A15; guest upgrade keeps their room votes). No guest-specific screen.
  Out: other services, editing a not-found row by hand (later).
- **Acceptance:** with mocks: upload → progress → result; reload mid-import resumes the progress; each error code shows
  its text; the not-found list pages; library queries refresh after completion; the "?" sheet is usable with
  VoiceOver-style navigation and at 375px; ≥ 44px targets.
- **Tests:** upload sends multipart + XSRF; polling starts and stops with the status; error mapping (incl.
  `request.too_large`); not-found paging (and an older import whose list wasn't kept);
  help sheet open/close.

## Profile

### BE-16a — Profile contract and stubs · `Done` (PR #47)
- **Objective:** unblock FE-15. **Deps:** BE-02. **Modules:** `docs/api-contract.md` (new §14), DTOs, stubs, contracts.
- **Contract:** writes §14: display name, password change, delete account (what deletion removes: decided with the owner;
  imports and their lists go with the account by FK cascade, ADR-0024 / BE-15).
- **Scope:** in: as BE-01, for §14. **Acceptance:** §14 in `openapi.json`, answering 501. **Tests:** stub slice test.

### BE-16 — Profile · `Done` (PR #57)
- **Objective:** implement §14. **Deps:** BE-16a. **Modules:** `Application/Users`, `AuthController` or `ProfileController`.
- **Contract:** §14. **Scope / Acceptance / Tests:** per §14.

### FE-15 — Profile & settings screen · `Done` (PR #49)
- **Objective:** the "Profile & settings" board. **Deps:** BE-16a, BE-15a, FE-03. **Modules:** `src/features/profile/`,
  `src/mocks/`. **Contract:** §14, §13 (latest import, read-only). **Scope:** in: `/profile` per the board, plus a
  "Letterboxd" row: "Import your history" → `/import`, or the latest import's date and counts when there is one
  (ADR-0024 Q3: the second entry point next to My Cinema's link).

## Tonight

### FE-12 — Tonight (home) · `Done`
- **Objective:** the home screen, direction **A**: "Tonight — Just me" and "Tonight — With friends" (ignore "Direction B
  (refined)"), plus "Desktop — Tonight" at ≥ lg.
- **Deps:** FE-05, FE-07, FE-09. **Modules:** `src/features/tonight/`, `src/app/routes.tsx`.
- **Contract:** §4 (`me`), §5, §6, §7 (summary).
- **Scope:** in: greeting with day/time, Just me / With friends toggle, hero ticket (Just swipe / Start a room), By mood and
  By taste tickets (taste disabled until FE-13), room-code join. Out: "Restart Friday Film Club" (P-04), the
  "Keep watching" row (dropped, A9).
- **Acceptance:** signed-out visitors can toggle and join by code; everything else leads to `/sign-in`.
- **Tests:** toggle and navigation targets.

## Ops/QA

### OPS-02 — GitHub issue labels and template · `Todo`
- **Objective:** the labels AGENTS.md §4.4 uses exist. **Deps:** OPS-01. **Modules:** GitHub settings, `.github/`.
- **Contract:** none.
- **Scope:** in: areas `backend`, `frontend`, `contract`, `docs`, `infra`; kinds `bug`, `blocker`, `decision-needed`,
  `security`, `tech-debt`; a short issue template. **Acceptance:** `gh label list` shows them.

### OPS-03 — Playwright smoke on the Docker stack · `Todo`
- **Objective:** one end-to-end path in CI. **Deps:** BE-02, BE-08, FE-03, FE-05. **Modules:** `src/frontend` (or
  `tests/e2e`), `.github/workflows/ci.yml`.
- **Contract:** §4, §5, §8.
- **Scope:** in: phone viewport, Fake providers: register → Just swipe → swipe 3 cards → film details. Out: rooms (later).
- **Acceptance:** green in CI with no external network.

### OPS-04 — Mood input guard: decision and contract (ADR-0022) · `Done`
- **Objective:** decide how unclear, off-topic and injected mood text is handled, end to end, before BE-09 / FE-06.
- **Deps:** OPS-01. **Modules:** `docs/decisions/0022-mood-input-guard.md`, `docs/api-contract.md`, `docs/ai.md`,
  `docs/backlog.md`.
- **Contract:** §2 (`mood.unclear`), §5 (`MoodQueryDto.textIgnored`), §6 (`PUT /api/rooms/{code}/mood` → `RoomMoodDto`).
- **Scope:** in: ADR, design contract, AI doc, new task BE-09a, scope of BE-09 / BE-11 / FE-06 / FE-10. Out: code (BE-09a,
  BE-09).
- **Acceptance:** the four rows of ADR-0022's table are in the contract; FE-06 / FE-10 depend on BE-09a.
- **Tests:** none (docs).

### OPS-12 — Letterboxd import and half-star ratings: decision and contract (ADR-0024) · `Done`
- **Objective:** record the owner's Letterboxd-import and half-star decisions and turn them into contract and tasks.
- **Deps:** OPS-01, BE-05. **Modules:** `docs/decisions/0024-…`, `docs/api-contract.md`, `docs/backlog.md`,
  `docs/glossary.md`, `docs/frontend-conventions.md`.
- **Contract:** writes the design of §13 Import (+ its §2 codes), the §7 half-star change, A15–A18.
- **Scope:** in: ADR-0024; BE-15a, BE-15, FE-13, FE-14, FE-15, BE-14, BE-14a, BE-16a, BE-19 scope; new BE-20, FE-20.
  Out: code (BE-15a, BE-15, BE-20, FE-20…).
- **Acceptance:** every owner decision is in the ADR and the contract; each change to merged work has a task with deps;
  open questions Q1–Q5 are listed for the owner. **Tests:** none (docs).

### OPS-13 — Record the owner's answers to ADR-0024 Q1–Q5 · `Done`
- **Objective:** turn ADR-0024's open questions into decisions in the ADR, contract and backlog.
- **Deps:** OPS-12. **Modules:** `docs/decisions/0024-…`, `docs/api-contract.md` §11, `docs/backlog.md`.
- **Contract:** A15–A17 become decided (no shape changes). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-14 — Taste readiness and the film picker: decision and contract design (ADR-0029) · `Done` (PR #44)
- **Objective:** record the owner's decisions on group taste (A11) and a "pick films you love" path for people without
  history, so BE-14b, BE-14c and FE-23 can start from one design.
- **Deps:** BE-14a. **Modules:** `docs/decisions/0029-…`, `docs/api-contract.md` §11–§12, `docs/backlog.md`.
- **Scope:** in: ADR-0029; §12 design (readiness in taste rooms, the picker, guest picks, the warning count); A11
  decided; new BE-14b, BE-14c and FE-23 (BE-14 merged first, so the picker logic is BE-14c; the FE-13 follow-up
  is in FE-23). Out: code (BE-14b, BE-14c, FE-23). **Tests:** none (docs).

### OPS-15 — Record the owner's email-provider decision (L4) · `Done`
- **Objective:** record L4 and stop it blocking the password-reset contract.
- **Deps:** OPS-05. **Modules:** `docs/backlog.md` (L4, BE-18a, BE-18).
- **Contract:** none. **Scope:** in: docs only. **Tests:** none (docs).

### OPS-16 — Record the AI budget (L3) and the AI fallback rule · `Done`
- **Objective:** record L3 ($25/month) and the owner's rule for when the AI fails, so BE-19 can start.
- **Deps:** OPS-05. **Modules:** `docs/backlog.md` (L3, BE-19).
- **Contract:** none here (BE-19 makes the mood change). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-18 — Record two owner decisions: `Deck`/`Swipe` names and type-only mock fixes · `Done`
- **Objective:** close #35 and #62 with the owner's answers (2026-11-16).
- **Deps:** OPS-05. **Modules:** `AGENTS.md` §3 and §4.3, `docs/glossary.md`, `docs/api-contract.md` (§10, A12),
  `docs/backlog.md`.
- **Contract:** none (A12 becomes decided; no shape changes). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-20 — Record the VPS provider (OVHcloud VPS-2, Frankfurt) · `Done`
- **Objective:** record the owner's VPS choice so OPS-06 (the hosting ADR) and OPS-07 can go ahead.
- **Deps:** OPS-05. **Modules:** `docs/backlog.md` (L1, OPS-06).
- **Contract:** none. **Scope:** in: docs only. **Tests:** none (docs).

### OPS-17 — Error tracking and monitoring: decision and tasks (ADR-0028) · `Done` (PR #71)
- **Objective:** record L7 (Sentry for errors and logs, an uptime monitor) and plan the work, so BE-21 and FE-21 can start.
- **Deps:** OPS-05. **Modules:** `docs/decisions/0028-…`, `docs/backlog.md` (L7, BE-21, FE-21, OPS-07, OPS-08, OPS-09).
- **Contract:** none here (BE-21 adds the readiness check). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-21 — Anonymous accounts for solo use: decision and tasks (ADR-0039) · `Done` (PR #146)
- **Objective:** record the owner's decision (2026-12-10) to let people swipe, use By mood and By taste, import
  Letterboxd and keep a library without signing in, and to move all of it to their account when they register or sign
  in; plan the work so BE-30a, BE-30 and FE-30 can start.
- **Deps:** none. **Modules:** `docs/decisions/0039-…`, `docs/decisions/README.md`, `docs/backlog.md` (P-05, L5 texts,
  BE-30a, BE-30, FE-30), `docs/glossary.md`.
- **Contract:** none here (BE-30a writes it). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-25 — Away members leave rooms: decision and tasks (ADR-0042) · `Done`
- **Objective:** record the owner's decision (2026-12-15) that a member with no live connection for 3 minutes leaves the
  room with the rules of Leave and can come back into the same membership; plan BE-32 and FE-32.
- **Deps:** none. **Modules:** `docs/decisions/0042-…`, `docs/decisions/README.md`, `docs/backlog.md`.
- **Contract:** none here (BE-32 amends §6 text). **Scope:** in: docs only. **Tests:** none (docs).

### OPS-22 — Search and link previews: decision and tasks (ADR-0040) · `Done`
- **Objective:** record how Ithaca gets found in search and shows real link previews (owner, 2026-12-15: full scope,
  film pages included), and plan the work so BE-31, FE-31 and OPS-23 can start.
- **Deps:** none. **Modules:** `docs/decisions/0040-…`, `docs/decisions/README.md`, `docs/backlog.md`.
- **Contract:** none here (BE-31 writes it). **Scope:** in: docs only. **Tests:** none (docs).

### BE-17 — Remove the contract-stub plumbing · `Done` (PR #67)
- **Objective:** no stubs left. **Deps:** BE-12, BE-14, BE-15, BE-16. **Modules:** `ErrorCodes.cs`,
  `ErrorStatusCodes.cs`, `problem.ts`, stub test.
- **Contract:** §2 (`server.not_implemented` removed).
- **Scope:** in: delete the code everywhere once nothing returns it. **Acceptance:** grep finds no
  `server.not_implemented`. **Tests:** `ErrorStatusCodesTests`.

---

## Launch

Everything here is needed (or flagged optional) before real users get the link. Several tasks start with an owner
decision (L1–L8 below); a task whose decision is open stays `Todo`. Known so far: the domain is registered at
**Cloudflare** and Cloudflare will sit in front of the site.

### OPS-19 — Record the Terms and Privacy texts (L5) · `Done`
- **Objective:** record the owner's short Terms and Privacy texts (L5), so FE-17 can start.
- **Deps:** OPS-05. **Modules:** `docs/backlog.md` (L5, its texts, FE-17).
- **Contract:** none. **Scope:** in: docs only. **Tests:** none (docs).

### OPS-05 — Launch plan in the backlog · `Done`
- **Objective:** list what going live needs so it is planned, not discovered at the end.
- **Deps:** OPS-01. **Modules:** `docs/backlog.md`. **Contract:** none.
- **Scope:** in: this section and decisions L1–L8. Out: doing any of it.
- **Acceptance:** every launch gap has a task or a decision. **Tests:** none (docs).

### OPS-06 — Hosting decision (ADR) · `Done` (ADR-0030, accepted 2026-11-16: Pages + Worker + OVHcloud VPS-2; domain ithacamovies.com)
- **Objective:** an ADR fixing where the API, database and site run, and how they stay one origin.
- **Deps:** owner decisions L1, L2. **Modules:** `docs/decisions/`, `docs/architecture.md` (Runtime table).
- **Contract:** none.
- **Scope:** in: the options below, the choice, cost, and what it means for ADR-0009 (HTTP locally, TLS in front),
  ADR-0012 (cookies) and ADR-0016 (single instance). Out: provisioning (OPS-07).
  - **API + database (recommended): one VPS** (2–4 GB RAM) running the existing `docker compose` stack (db, migrate,
    api), Cloudflare proxied DNS in front (TLS "Full (strict)" with a Cloudflare origin certificate, WebSockets on).
    Cloudflare Workers can't run ASP.NET Core and Cloudflare has no Postgres with pgvector, so the backend can't live on
    Cloudflare itself. Alternative: a managed container host + managed Postgres with pgvector (more cost, less upkeep).
  - **Site, option A (recommended): also on the VPS** (the existing `web` nginx container), cached by Cloudflare. One
    origin, no code change.
  - **Site, option B: Cloudflare Pages** + a Cloudflare Worker routing `/api/*` and `/hubs/*` (WebSockets) on the same
    domain to the VPS. Still one origin; one more piece to run.
  - **Rejected:** API on `api.<domain>` (cross-origin cookies, CORS, antiforgery changes, two ADRs reopened).
- **Owner decision (2026-11-13): option B with a Worker ("B1").** Site on Cloudflare Pages; a Cloudflare Worker on the
  same domain forwards `/api/*` and `/hubs/*` (incl. WebSocket upgrades, cookies and `X-XSRF-TOKEN` untouched) to the
  VPS, which runs db + migrate + api only. One origin, so ADR-0009/0012 and the app code stay as they are. Rejected:
  everything on the VPS (A: simpler, but the owner prefers Pages); `api.<domain>` subdomain ("B2": CORS, preflights,
  antiforgery-cookie and client changes, a new ADR).
- **Owner decision (2026-11-16): OVHcloud VPS-2 in Frankfurt (Germany).** 4 vCores, 8 GB RAM, 75 GB NVMe, unlimited
  traffic, daily automatic backups kept 7 days; billed monthly (about £6.29 + VAT a month when checked, 2026-11-16).
  Chosen for CPU and RAM per pound and no long commitment; region near the expected users (Europe / Middle East).
  Compared: Hostinger KVM 2 (runner-up: better-rated support, but 2 vCores and 24 months prepaid), Hetzner (2026 price
  rises, new servers unavailable), DigitalOcean (≈ $48/month at 8 GB). Weak point: OVH support is slow, so the app must
  not depend on it: off-server database backups (OPS-08) and the Docker stack keep a move to another VPS to a DNS and
  Worker change plus a restore. 8 GB, not the 2–4 GB above, for Postgres + pgvector + the API side by side.
- **Acceptance:** ADR accepted by the owner (records B1, the VPS provider and its region); architecture.md Runtime table
  has a "Production" column.

### OPS-07 — Production deployment · `In progress`
- **Objective:** the site runs on the domain over HTTPS and every merge to `main` can be deployed safely.
- **Deps:** OPS-06. **Modules:** `docker-compose.prod.yml` (or override; no `web` service in production),
  `.github/workflows/deploy.yml`, `deploy/cloudflare-worker/`, `docs/`.
- **Contract:** none.
- **Scope:** in: server setup (firewall, automatic security updates, non-root deploy user, SSH keys only), Cloudflare
  DNS/proxy/TLS/WebSockets; the Pages project for `src/frontend` (build `npm run build`, output `dist`, previews per PR);
  the Worker (route `<domain>/api/*` and `<domain>/hubs/*` → the VPS origin, WebSocket pass-through, in the repo with its
  own small test); the VPS reachable only through Cloudflare (firewall allows Cloudflare's IP ranges); production secrets on the server (never in the repo or CI logs), `ASPNETCORE_ENVIRONMENT=Production`
  (Secure cookies, no dev seed, no `/dev/*`), migrations run before the new API starts (the existing `migrate` service),
  a manual-approval deploy job from CI, a documented rollback; Sentry in production (ADR-0028): `Sentry__Dsn` on the
  server, `VITE_SENTRY_DSN` and the release name at the Pages build, and the SPA's source maps uploaded to Sentry at
  build time (`SENTRY_AUTH_TOKEN` as a CI secret, maps not served publicly). Out: backups (OPS-08), monitoring (OPS-09).
- **Acceptance:** the domain serves the app from Pages over HTTPS; sign-in works through the Worker (Secure cookies,
  antiforgery); a room works across two phones (WebSockets through the Worker); the VPS refuses direct traffic; site and
  API rollbacks were each rehearsed once; a production frontend error shows readable source lines in Sentry.
- **Tests:** the Docker smoke test against the production compose file in CI.
- **Owner decision (2026-11-16):** the repo parts land first (production compose file, Worker + test, Pages headers,
  server setup, deploy workflow, CI smoke, docs/deployment.md); the PR stays open until the owner has done the account
  steps in docs/deployment.md and the acceptance has been checked on the live domain. Going live also needs BE-23 (#64, done in PR #88)
  and BE-24 (#74) (backend code, so not in this task).

### OPS-08 — Production data: backups, nightly sync, catalog size · `Todo`
- **Objective:** user data survives a broken server; the catalog is fresh and big enough for good decks.
- **Deps:** OPS-07, BE-03, BE-04. **Modules:** server scripts, `appsettings.Production.json` (no secrets), `docs/`.
- **Scope:** in: nightly `pg_dump` to off-server storage (e.g. Cloudflare R2) with retention, a tested restore, and a
  heartbeat (a Sentry cron check-in or an uptime-monitor heartbeat) that alerts when a backup didn't run (ADR-0028);
  `CatalogSync:Enabled=true`; a catalog size target (L6) and the sync settings to reach it within TMDB's rate limits;
  embeddings for the whole catalog within Voyage limits (OPS-10). Out: analytics.
- **Acceptance:** a restore into a fresh database was done once and is documented; the catalog meets L6.

### OPS-09 — Monitoring and alerts · `Todo`
- **Objective:** know about errors and downtime before users report them.
- **Deps:** OPS-07, BE-21, FE-21. **Modules:** Sentry and uptime-monitor settings (owner's accounts), server, `docs/`.
- **Scope:** in (ADR-0028; error capture itself is BE-21/FE-21): an uptime monitor on `https://<domain>/api/health/ready`
  every minute with response-time alerts (Better Stack free tier, or Sentry Uptime); Sentry alert rules (new issue →
  email; production only; warning counts above a threshold, e.g. AI or TMDB failures per hour; the catalog-sync cron
  monitor); disk and memory alerts on the VPS; where the owner gets alerts (L7) written down in `docs/`. Never log
  emails, mood text or keys (backend-conventions.md). Out: product analytics.
- **Acceptance:** a forced 500 and a stopped API both reach the owner within minutes.

### BE-21 — Sentry in the API, readiness check, container health (ADR-0028) · `Done` (PR #72)
- **Objective:** every backend error reaches Sentry with what happened, and the API reports whether it can serve.
- **Deps:** OPS-17. **Modules:** `Ithaca.Api` (Sentry setup, options, readiness action), `Ithaca.Application` (readiness
  service), `Ithaca.Infrastructure/Jobs/CatalogSyncJob.cs` (cron check-in), `ErrorCodes`, `ErrorStatusCodes`,
  `problem.ts` (own code), `docker-compose.yml`, `.env.example`, `docs/backend-conventions.md`.
- **Contract:** §1 adds `GET /api/health/ready` (200 `{ status: "ok" }`, 503 `health.database_unavailable`); additive, no
  FE task waits on it.
- **Scope:** in: Sentry.AspNetCore configured from a `Sentry` options section (off without a DSN; environment and release
  set; traces 1.0 in Development, 0.1 otherwise; `SendDefaultPii` off, no request bodies, cookies or auth headers; the
  user as internal id only); Error-and-above logs from anywhere (requests, jobs, hub) as issues and Warning-and-above to
  Sentry Logs; a cron check-in around each catalog-sync run; the readiness check (database reachable); the `api`
  container's healthcheck on it, `restart: unless-stopped` and log rotation for every service. Out: alert rules and
  uptime (OPS-09), production DSN (OPS-07).
- **Acceptance:** with a DSN, a forced exception from the running API arrives in `ithaca-server` with its stack trace,
  route and internal user id, and nothing personal; without one, nothing is sent; ready answers 503 with the database
  stopped; `docker compose ps` shows the api healthy.
- **Tests:** options and scrubbing (a captured event has no cookies, body or email); readiness ok and unavailable;
  error-code mapping.

### BE-22 — Taste decks reach films close to the taste, not only popular ones (ADR-0002) · `Done` (PR #89)
- **Objective:** decks and rooms by taste deal films whose embeddings are nearest to the `TasteProfile`, as ADR-0002 planned,
  instead of only re-ranking the most popular films. Owner request (2026-12-05).
- **Deps:** BE-14. **Modules:** `Application/Decks` (`DeckDealer`), `Application/Common` (`IAppDbContext`),
  `Infrastructure/Persistence` (`AppDbContext`).
- **Scope:** in: with a taste profile, the candidate pool is the most popular eligible films **plus** the eligible films
  nearest to the profile (pgvector `<=>`, the HNSW cosine index), same filters, then `DeckSampler` as today. Out: contract
  changes, sampler weights, mood-only and "Just swipe" decks.
- **Acceptance:** a taste deck can deal an eligible film outside the popular pool when it is the closest to the profile;
  decks without taste are unchanged. **Tests:** slice test with the Fake embedding client.

### BE-23 — Persist the Data Protection keys (issue #64) · `Done` (PR #88)
- **Objective:** sessions, antiforgery tokens and reset links survive restarts and deploys.
- **Deps:** none (needed before OPS-07 goes live). **Modules:** `Ithaca.Infrastructure` (Identity/DI), a migration.
- **Contract:** none. **Scope:** in: keys in PostgreSQL (so the OPS-08 dumps cover them), application name `Ithaca`.
  Out: key encryption at rest (decide with OPS-08 if wanted).
- **Acceptance:** still signed in after an API restart or recreate; a reset link sent before it still works.
  **Tests:** a cookie survives a new host on the same database.

### BE-24 — Real client IPs behind Cloudflare (issue #74) · `Done` (PR #102)
- **Objective:** per-IP rate limits see each user, not a Cloudflare address.
- **Deps:** none (needed before OPS-07 goes live). **Modules:** `Ithaca.Api/RateLimiting` (`EdgeClientAddress`,
  `RateLimitOptions.EdgeProxyKey`), `Program.cs`, `.env.example`, `docs/backend-conventions.md`, `docs/api-contract.md` §2.
- **Contract:** none (§2 wording only). **Scope:** in: the API believes a client IP only from our Worker, which sends
  it in `X-Ithaca-Client-IP` with a shared secret in `X-Ithaca-Edge-Key` (`RateLimits:EdgeProxyKey`); with a key set,
  `X-Forwarded-For` is ignored; a mismatch is logged (never the key); without a key, development and the local Docker
  stack are unchanged. Trusting Cloudflare's IP ranges was rejected: any Cloudflare customer's Worker can reach the
  proxied origin with any headers. Out: the Worker, the deploy and the production `.env` (OPS-07).
- **Acceptance:** two clients through the Worker get separate limits; without the right key (another Worker, a direct
  call to `origin.<domain>`, a forged `X-Forwarded-For`) the peer address counts; the edge headers never reach the app;
  checked once on the live domain after the first deploy (OPS-07). **Tests:** `ClientIpTests` through the real
  middleware order, `Fixes #74`.

### FE-21 — Sentry in the SPA and a crash screen (ADR-0028) · `Done` (PR #77)
- **Objective:** errors on users' phones reach Sentry, and a crash shows a friendly screen instead of a blank page.
- **Deps:** OPS-17. **Modules:** `src/main.tsx` or `src/app/` (Sentry init, error boundary, router error element),
  `src/shared/` (the init, so `@sentry/react` is only imported there), `.env.example`, `docs/frontend-conventions.md`.
- **Contract:** none.
- **Scope:** in: `@sentry/react` initialised from `VITE_SENTRY_DSN` (off without it, so tests and mocks send nothing);
  environment from the build mode; browser tracing (1.0 in development, 0.1 in production, traces propagated to
  same-origin `/api` only); Session Replay on errors only with all text and inputs masked and media blocked; no default
  PII; the user as internal id only, set when the session is known; a crash screen in the brand style (tokens only, a
  "Reload" action) for render errors and router errors. Out: source-map upload (OPS-07).
- **Acceptance:** with a DSN, a forced render error from the running SPA arrives in `ithaca-frontend` and the crash
  screen shows at 375px; without one, nothing is sent; the bundle-size change is recorded in the PR.
- **Tests:** the crash screen renders for a throwing child and a router error; init does nothing without a DSN.

### OPS-10 — Paid API accounts, keys and budgets · `Todo` (owner)
- **Objective:** production keys with spending limits, so a busy day can't run up a surprise bill.
- **Deps:** L3. **Modules:** provider dashboards (owner), production secrets (OPS-07).
- **Scope:** in: Anthropic production key with a monthly spend limit; Voyage payment method (today's free tier has very
  low rate limits); TMDB terms check for a public, possibly commercial site (ADR-0017); a separate key per environment.
- **Acceptance:** each provider has a production key and a limit at or below L3.

### BE-19 — Rate limits and AI spend cap · `Done` (PR #70)
- **Objective:** one person or a bot can't flood the API or burn the AI budget.
- **Deps:** BE-09, L3 (decided: $25/month). **Modules:** `Program.cs` (ASP.NET Core rate limiter), `Application/Ai`,
  `Application/Moods`, `ErrorCodes`, `ErrorStatusCodes`, `problem.ts`, options class.
- **Contract:** §2 adds 429 `rate.limited` with `Retry-After`; §5/§6 (mood) say what happens when the AI can't read the
  text (below), additively, so the client can tell "not a mood" from "AI unavailable" (contract changes in this task;
  no FE task waits on them, the screens show the new case in a follow-up).
- **Scope:** in: per-user and per-IP limits on sign-in/register, room join, deck creation, **import creation**
  (`POST /api/imports`, e.g. 5 per user per day; ADR-0024) and every AI-backed call;
  a daily global AI budget counter (the monthly L3 budget, **$25**, as a daily share; in config) that switches mood
  parsing off (chips still work, ADR-0022) when reached; limits in config.
  **AI fallback (owner, 2026-11-16):** when mood parsing fails for any reason (provider down or timing out, refusal,
  invalid reply, or the budget reached), a solo deck or a room mood **with chips** is built from the chips and says the
  text was not used (like `textIgnored`); **without chips** it answers one clear code the screens turn into "mood text
  isn't available right now, pick a few moods instead", with nothing saved. No second AI provider as a standby. AI picks
  (reasons → null) and By taste (stored vectors, no live embedding call) already degrade this way; keep them so.
  Out: billing.
- **Acceptance:** exceeding a limit → 429 `rate.limited` with `Retry-After`; when the budget is reached or the model
  fails, mood text with chips still gives a deck (text marked unused) and without chips a clear code, never a 5xx.
- **Tests:** limiter slice tests with `FakeTimeProvider`; budget switch; mood with a failing Fake LLM, with and without
  chips (solo and room).

### BE-18a — Password reset contract and stubs · `Done` (PR #59)
- **Objective:** unblock FE-16. **Deps:** BE-02 (the contract doesn't depend on the provider; L4 is only BE-18's). **Modules:** `docs/api-contract.md` (§4), DTOs, stubs, contracts.
- **Contract:** writes `POST /api/auth/forgot-password` (always 204, never reveals whether the email exists) and
  `POST /api/auth/reset-password` (token + new password).
- **Scope:** in: as BE-01. **Acceptance:** both in `openapi.json`, answering 501.

### BE-18 — Password reset by email · `Done` (PR #63)
- **Objective:** users who forget their password can get back in.
- **Deps:** BE-18a, the owner's Resend account, sending domain and API key (L4). **Modules:** `Application/Users`, an `IEmailSender` (Application) + provider client
  (Infrastructure), options, templates.
- **Scope:** in: Identity reset tokens (short expiry, single use), the email via Resend (L4; SPF/DKIM on the
  Cloudflare domain, sent from a subdomain such as `mail.<domain>`), rate-limited (BE-19). Out: marketing email.
- **Acceptance:** reset works end to end on staging; unknown emails get the same response; tokens expire.
- **Tests:** stub email sender; token expiry and reuse.

### FE-16 — Forgot / reset password screens · `Done` (PR #65)
- **Objective:** the screens for BE-18. **Deps:** BE-18a, FE-03. **Modules:** `src/features/auth/`, `src/mocks/`.
- **Scope:** in: "Forgot password?" on `/sign-in`, `/reset-password?token=…`. **Acceptance:** with mocks, both flows and
  their errors.

### FE-17 — Terms, Privacy and account deletion · `Done` (PR #80) (L5 texts below; owner fills the [placeholders] before launch)
- **Objective:** the legal pages the Welcome board links to, and a way to delete an account.
- **Deps:** L5 (the texts), BE-16 (delete account), FE-15. **Modules:** `src/app/pages/`, routes, footer, `/profile`.
- **Scope:** in: `/terms`, `/privacy` with the L5 texts exactly as written under "L5 texts" below (kept short on purpose:
  providers are described, not named; the [placeholders] stay visible until the owner fills them), footer links, "Delete account" in profile with confirmation. Out: cookie
  banner (only essential cookies are used; revisit if analytics are added, L8).
- **Acceptance:** pages reachable from Welcome and the footer; deletion removes the account and signs out.

### FE-18 — Link previews for shared rooms and films · `Done` (site-wide tags, image and icons; per-room/film injection built in OPS-23 (ADR-0040, #84); `og:image` hardcodes `https://ithacamovies.com`, keep in sync with the domain)
- **Objective:** a room link pasted into WhatsApp or iMessage shows a proper title and image.
- **Deps:** OPS-06. **Modules:** `index.html`, an Open Graph image, (option B) the Worker.
- **Scope:** in: site-wide Open Graph/Twitter tags and image, app icons and theme colour. Per-room or per-film previews
  through the Worker (B1 chosen), which can inject per-room and per-film tags; generic tags first. Out: SEO pages.
- **Acceptance:** a pasted link shows the Ithaca card in WhatsApp and iMessage.

### FE-31 — Page tags, robots.txt and a lighter first load (ADR-0040) · `Done`
- **Objective:** each public page has its own title, description and canonical URL; crawlers find the sitemap; phones
  load less before the first screen.
- **Deps:** OPS-22. **Modules:** `src/shared/seo/` (one `usePageMeta` hook), public pages (Tonight, Browse, Rooms,
  film details, Terms, Privacy, not found), `src/app/routes.tsx`, `index.html`, `public/robots.txt`.
- **Contract:** none. **Scope:** in: a `usePageMeta` hook that updates `index.html`'s tags (titles end in " · Ithaca")
  and restores them on leave; `noindex` on the not-found page; `WebSite` JSON-LD in `index.html`; `robots.txt` (allow all but `/api/` and `/hubs/`, `Sitemap:
  https://ithacamovies.com/sitemap.xml`); lazy routes except Tonight; `preconnect` to `image.tmdb.org`. Out: Worker and
  `_headers` (OPS-23), the sitemap (BE-31), any new library.
- **Acceptance:** each public page shows its own title in the tab; the not-found page has `noindex`; the main bundle is
  smaller than before (numbers in the PR); a Lighthouse mobile run before and after is recorded in the PR.
- **Tests:** a test that `usePageMeta` sets title, description and canonical and restores them; existing page tests pass.

### BE-31 — Sitemap from the catalog (ADR-0040) · `Done`
- **Objective:** search engines can find every film page.
- **Deps:** OPS-22. **Modules:** `Ithaca.Application/Seo/` (`SitemapService`), `SeoController`, contract
  (`docs/api-contract.md`, `contracts/openapi.json`).
- **Contract:** new `GET /api/seo/sitemap.xml`, anonymous, `application/xml`, `Cache-Control: public, max-age=3600`.
  No frontend task waits on it, so the contract lands in this PR (AGENTS.md §4.3).
- **Scope:** in: a sitemaps.org `urlset` with the static public pages (`/`, `/browse`, `/rooms`, `/terms`,
  `/privacy`) and every available film (`/films/{tmdbId}`, `lastmod` = `SyncedAt` date); the base URL from an options
  class (`Seo:SiteUrl`, validated as an absolute https URL). Out: a sitemap index (only near 50,000 URLs), the Worker
  route (OPS-23).
- **Acceptance:** the XML validates against the sitemaps.org schema; unavailable films are left out.
- **Tests:** slice test (seeded films → URLs and `lastmod`; an unavailable film absent), contract test.

### OPS-23 — Film and room tags at the edge, noindex headers, sitemap route (ADR-0040) · `Done` (repo parts; live checks in docs/deployment.md after the next deploy)
- **Objective:** shared film and room links show real previews; film pages carry their own tags before JavaScript;
  private screens stay out of search. Closes #84.
- **Deps:** OPS-07, BE-31, FE-31. **Modules:** `deploy/cloudflare-worker/` (routes, head rewrite, test),
  `deploy/pages/_headers`, `docs/deployment.md`.
- **Contract:** none (reads `GET /api/films/{tmdbId}` and `GET /api/seo/sitemap.xml`).
- **Scope:** in: Worker routes `ithacamovies.com/films/*`, `/rooms/*` and `/sitemap.xml`; film head rewrite (title,
  description, `og:*`, canonical, `Movie` JSON-LD without `aggregateRating`), edge cache for a day, 404 + `noindex`
  for `film.not_found`, unchanged page when the API is slow (> 1.5 s) or down; fixed room text with no room data;
  `X-Robots-Tag: noindex` for the private paths in ADR-0040 §5; the owner's Search Console and Bing steps in
  `docs/deployment.md`. First check that a Worker route in front of the Pages custom domain gets the page with
  `fetch(request)`; otherwise fetch the `*.pages.dev` URL from a `PAGES_ORIGIN` var.
- **Acceptance:** `curl https://ithacamovies.com/films/550` shows the film's title and `og:image` in the HTML; a room
  link shows the room card in WhatsApp; `/films/999999999` answers 404; `/deck` answers with `X-Robots-Tag: noindex`;
  Google's Rich Results Test sees a valid `Movie`; `/sitemap.xml` serves the XML.
- **Tests:** `node --test` in the Worker folder: film rewrite, room rewrite, 404 path, API-down fallback, sitemap route.

### BE-35 — Owner metrics endpoint behind a server-side key (ADR-0046) · `Done` (PR #164)
- **Objective:** the owner reads the daily product metrics of the OPS-24 metrics script (PR #153) through the API;
  anyone else gets the 404 of an unknown address.
- **Deps:** none. **Modules:** `Ithaca.Application/Owner/` (`OwnerMetricsService`, `OwnerOptions`), `OwnerController`,
  config (`Owner:MetricsKey`, `Owner:TimeZone`), contract (`docs/api-contract.md` §17, `contracts/openapi.json`).
- **Contract:** new `GET /api/owner/metrics/{days}` with `X-Owner-Key` → `OwnerMetricsDto`; 404 `not_found` otherwise.
- **Scope:** in: key check (constant time, ≥ 32 characters or empty = off), counts per day in the owner's time zone with
  a total, `.env` templates; a Result's generic `not_found` is written by `UseStatusCodePages`, like an unknown address. Out: the page (FE-38), roles or an admin area.
- **Acceptance:** no key, a wrong key, no configured key or a bad `days` → 404 `not_found` like `/api/no-such-endpoint`;
  the right key → one row per day, newest first, today included, days cut in Amman time, and a total.
- **Tests:** slice tests for each 404 case (body and headers equal to an unknown address's), day cutting around Amman
  midnight, decks/rooms/guests, totals; contract test.

### FE-38 — Owner metrics page and a real Page Not Found (ADR-0046) · `Done` (PR #165)
- **Objective:** the owner opens `/owner` on their phone and sees the daily metrics table; everyone else sees Page Not
  Found, the same screen as any unknown address.
- **Deps:** BE-35. **Modules:** `src/features/owner/`, `src/app/pages/NotFoundPage.tsx`, `src/app/routes.tsx`, mocks.
- **Contract:** §17. **Scope:** in: key from `#key=` stored on the device and removed from the address bar; the API's
  404 or no key → Page Not Found; 7/14/30-day switch; a table that scrolls sideways with the date pinned and a total
  row; "Forget key"; `noindex`; a designed not-found screen with ways back (Tonight, Just swipe, Rooms). Out: charts.
- **Acceptance:** at 375px the table is readable and scrolls sideways; without a key or with a wrong one the page is
  exactly Page Not Found; the key never stays in the address bar.
- **Tests:** page tests for no key, wrong key (404), right key (rows and total), forgetting the key; not-found page test.

### OPS-11 — Pre-launch quality pass · `Todo`
- **Objective:** check the finished app the way users will meet it.
- **Deps:** OPS-07, FE-12. **Modules:** tests, `docs/`.
- **Scope:** in: accessibility pass on phones (VoiceOver and TalkBack: sign-in, deck, room); speed on a mid-range
  phone over 4G (first load, swipe); OPS-03's Playwright smoke extended to a two-browser room; fix list as issues.
- **Acceptance:** no blocker issues open; the numbers are recorded in the PR.

### FE-19 — Installable app (PWA) · `Todo` (optional)
- **Objective:** "Add to Home Screen" with an icon and a full-screen launch. **Deps:** FE-18.
- **Scope:** in: web app manifest, icons, a minimal service worker for the shell only (never caching `/api`). Out:
  offline mode, push notifications (ADR-0014).

### Launch decisions for the owner
| Id | Decision | Recommendation |
|---|---|---|
| L1 | Where the API and database run | **Decided (2026-11-13): one VPS with Docker (db, migrate, api), behind Cloudflare.** Provider: **Hostinger KVM 2, EU data centre** (2026-11-17, ADR-0032; OVHcloud VPS-2 had no European stock). ADR-0030 |
| L2 | Where the site runs | **Decided (2026-11-13): Cloudflare Pages + a Worker routing `/api` and `/hubs` to the VPS (B1).** ADR-0030 |
| L3 | Monthly AI budget (Anthropic + Voyage) | **Decided (2026-11-16): $25 per month.** BE-19 enforces a daily share of it (and falls back to the mood chips when it's reached or the AI fails); OPS-10 sets each provider's dashboard limit at or below it |
| L4 | Email provider for password reset | **Decided (2026-11-15): Resend**, sending from a subdomain (e.g. `no-reply@mail.<domain>`), SPF/DKIM on Cloudflare DNS. Behind `IEmailSender`, so Postmark stays a one-class swap. The owner creates the account and key (user-secrets locally, `.env` on the VPS). Only BE-18 needs it; BE-18a doesn't |
| L5 | Terms and Privacy texts | **Decided (2026-11-16): the short texts under "L5 texts" below**, drafted by an agent and kept by the owner (not legal advice). The owner fills [name or company], [email] and [date] before launch ([country] dropped with the "Where." point, 2026-12-10) |
| L6 | Catalog size at launch | Enough for varied decks, e.g. several thousand films (843 today). Not a prerequisite for the Letterboxd import (ADR-0024 Q4, decided) |
| L7 | Error tracking: logs only or an error service | **Decided (2026-11-16): Sentry** (EU region, org `osama-vz`, projects `ithaca-server` and `ithaca-frontend`) for errors, logs, traces, cron check-ins and masked error replays; users reported by internal id only; an uptime monitor on `/api/health/ready` (OPS-09). Alerts by email. ADR-0028 |
| L8 | Analytics at launch? | None at launch (no cookie banner needed); decide later |
| P-02 | Google / Apple sign-in at launch? | Not required for launch; email works |

### L5 texts

Short on purpose (owner, 2026-11-16): providers are described, not named. Keep a list of them (AI: Anthropic, Voyage;
email: Resend; errors: Sentry, EU) ready for anyone who asks. The TMDB sentence is required by TMDB's terms (ADR-0017).

**Terms of Use** · *Last updated: [date]*

1. **What Ithaca is.** A free site that helps you pick a film, alone or with friends. Run by [your name or company].
2. **Accounts.** You can try Ithaca without an account; create one to keep what you did. Keep your password safe. You can delete your account anytime in Profile.
3. **Rooms.** Anyone with a room link can join as a guest. Share links only with people you want in.
4. **Be decent.** Don't misuse the site: no spam, scraping, attacks, or flooding it with requests.
5. **Film info.** Film data and images come from TMDB. This product uses the TMDB API but is not endorsed or certified
   by TMDB. Recommendations are suggestions, nothing more.
6. **No guarantees.** We provide Ithaca "as is" and may change or stop it at any time.
7. **Changes.** We may update these terms. If you keep using Ithaca, you accept the new version.
8. **Contact.** [email]

**Privacy Policy** · *Last updated: [date]*

1. **What we keep.** Your email, display name, and what you do in the app: swipes, ratings, your watchlist, imports.
   Guests only give a display name. If you use Ithaca without an account, we keep what you do for 30 days after your
   last visit, or move it to your account when you create one or sign in.
2. **Why.** To run your account, build your decks and room results, and send password-reset emails. Nothing else.
3. **No selling, no ads.** We don't sell your data or show ads. We use only the cookies needed to keep you signed in.
4. **Services we use.** These help us run Ithaca, and each gets only what it needs:
   - an AI provider for mood text and pick reasons, with no account details attached;
   - an email provider for password resets;
   - an error-tracking service that sees an internal id, never your name or email.
5. **Deleting.** Delete your account in Profile and your data goes with it. A guest's data goes when they leave the room.
6. **Contact.** Questions or requests: [email]

(Owner, 2026-12-10: the "Where." point was removed; it said the servers were in Jordan, but they are in Germany, ADR-0032.)

---

## Proposed, unscheduled (need the owner's approval before anyone starts)

| Id | Proposal | Why it's parked |
|---|---|---|
| P-01 | **Where to watch**: "Watch on Mubi / Rent on Apple TV / Open in Letterboxd" (details, top 3, match), "On my services", "New on Netflix, Mubi & Prime". Source: TMDB watch providers (data by JustWatch, which requires JustWatch attribution); Letterboxd link by TMDB id. | Out of scope for now; new attribution and terms to check (ADR-0017). |
| P-02 | Google / Apple sign-in ("Continue with Google" on the Welcome board) | ADR-0012 says "later". |
| P-03 | Personal "WHY" note on film details | Needs BE-03, BE-14 and a new prompt. |
| P-04 | Room extras: Nudge / invited seats, "Restart with the same friends", tiebreak, "Swipe 6 more", "Run it back", shared watchlist ("FROM SAMI") | Invites and nudges border on notifications (ADR-0014). |
| P-05 | ~~Anonymous solo "Just swipe"~~ | Rejected by the owner (A3), then accepted in a wider form (2026-12-10): ADR-0039, BE-30a, BE-30, FE-30. |
| P-06 | "Learning" chips on the solo deck (+ Mysteries, − Horror) | Needs a contract for deck signals. |
| P-07 | **Public list pages** from our catalog for search: "Feel-good films for a group night", genre and mood lists, "films like X" from embeddings; indexable, each with a "Swipe these with friends" button. | Needs the owner's approval and content rules; ADR-0040 consequences. |

## Open questions for the owner

Contract assumptions A1–A14 are in [api-contract.md §11](api-contract.md#11-open-questions). Also:
- **Task order:** Wikidata and Voyage (BE-03, BE-04) come right after auth as requested, although only BE-13 and BE-14 need them.
