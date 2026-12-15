# Architecture Decision Records

One file per decision: `NNNN-title.md` with Status (Proposed / Accepted / Superseded by ADR-XXXX), Context, Decision, Consequences, Alternatives rejected. To change a decision, add a new ADR that supersedes the old one; never rewrite an accepted ADR's decision.

ADRs marked *deviation* record where Ithaca differs from the FlowOps reference project and why.

| ADR | Decision |
|---|---|
| [0001](0001-layering.md) | Modular monolith with four backend layers (mirrors FlowOps) |
| [0002](0002-pgvector-in-postgres.md) | Embeddings stored in PostgreSQL with pgvector (dimension amended by 0013) |
| [0003](0003-tmdb-sync-not-live.md) | TMDB is synced nightly into our catalog, not called live |
| [0004](0004-result-type.md) | Expected failures are returned as Result, not thrown (deviation from FlowOps) |
| [0005](0005-frontend-structure.md) | Frontend `shared/` + feature folders with `api/` subfolders (deviation from FlowOps) |
| [0006](0006-sonner-toasts.md) | Toasts with sonner behind `shared/notify` (deviation from FlowOps) |
| [0007](0007-hub-in-api.md) | RoomHub and its publisher live in the Api (deviation from FlowOps) |
| [0008](0008-background-jobs.md) | Plain BackgroundService for the nightly sync; no job framework |
| [0009](0009-local-http-and-ports.md) | Plain HTTP locally; ports chosen to coexist with FlowOps (deviation from FlowOps) |
| [0010](0010-skeleton-dependencies.md) | Only the dependencies the skeleton uses (deviation from FlowOps; MSW part superseded by 0020) |
| [0011](0011-agent-files.md) | AGENTS.md as the only rule source; `.claude/commands` instead of rules/skills (deviation from FlowOps) |
| [0012](0012-auth-users-and-guests.md) | Cookie auth for users; guests as room-scoped cookie identities |
| [0013](0013-embeddings-voyage-1024.md) | Embeddings from Voyage AI at 1024 dimensions, model recorded per vector |
| [0014](0014-no-notifications-yet.md) | No notifications feature for now |
| [0015](0015-votes-over-http.md) | Votes are HTTP requests; the hub only broadcasts |
| [0016](0016-single-instance-assumptions.md) | One API instance for now; what to add before scaling out |
| [0017](0017-tmdb-terms-and-ai.md) | TMDB for display, Wikidata for AI (TMDB API terms) |
| [0018](0018-anthropic-llm-client.md) | Anthropic client: official SDK, schema-enforced JSON, Result errors, server-side fallback |
| [0019](0019-catalog-retention.md) | Films users reference are refreshed, never purged |
| [0020](0020-msw-mock-api.md) | Mock API with MSW for the dev server and Vitest (deviation from FlowOps: mocks everything when on) |
| [0021](0021-contract-first-parallel-agents.md) | Contract first, one task per branch and worktree, backend and frontend agents in parallel |
| [0022](0022-mood-input-guard.md) | Unclear, off-topic and injected mood text: the model labels, the server decides, chips win |
| [0023](0023-auth-as-built.md) | Auth as built: 30-day sliding sessions, Lax cookies, no antiforgery exemption, guests in the Identity scheme |
| [0024](0024-letterboxd-import-and-half-star-ratings.md) | Letterboxd import by file upload (never stored, missing films added from TMDB in the background, never removes, Ithaca wins) and half-star ratings 0.5–5 |
| [0025](0025-room-events-in-application.md) | `RoomEvents` (event names) live in Application so services can publish them; amends ADR-0007 |
| [0026](0026-room-decision-after-commit.md) | A room is decided after the commit that triggers it (`RoomReferee`, its own save), so concurrent last votes can't miss the match |
| [0027](0027-security-stamp-every-request.md) | The security stamp is checked on every user request, so a password change or account deletion ends other sessions at once |
| [0028](0028-error-tracking-and-monitoring.md) | Sentry (EU) for errors, logs, traces, cron check-ins and masked error replays; users by internal id only; a readiness check and an uptime monitor (L7) |
| [0029](0029-taste-readiness-and-film-picker.md) | Taste readiness per mode; a 10–20 film picker for people without history (users: likes; guests: kept in the room) |
| [0030](0030-hosting-pages-worker-vps.md) | Hosting: the site on Cloudflare Pages, a same-domain Worker forwarding `/api` and `/hubs` to one VPS (provider superseded by 0032) running db, migrate and api; TLS Full (strict) (L1, L2) |
| [0031](0031-state-bearing-room-events.md) | State-bearing room-public event payloads on `RoomHub` to avoid $O(N^2)$ refetch storms while keeping private/per-user data HTTP-only |
| [0032](0032-vps-hostinger-kvm2.md) | VPS provider: Hostinger KVM 2 in a European data centre, because OVH had no VPS-2 in Europe; supersedes ADR-0030 §2 |
| [0033](0033-taste-recommends-rooms-blend.md) | By taste is a ranked list of films nearest the user's Voyage taste vector ("Because you loved …", "Not for me"), not a deck; taste rooms blend members' tastes straight to a result |
| [0034](0034-room-deck-15-recommend-extend.md) | Room decks are 15 cards dealt at start; a close call adds up to two films nearest the group's yeses; the host may extend once to 30 |
| [0035](0035-taste-rooms-pool-films.md) | Taste rooms pool every ready member's films into one `TasteProfile` and get the top 3 like solo By taste; supersedes ADR-0033 decision 4 |
| [0036](0036-taste-refresh.md) | Refresh By taste: solo "Show me others" skips the shown films for one request (`exclude`, nothing stored); in taste rooms any member says "None of these" and at half the room the host gets 3 new films; amends ADR-0035 |
| [0037](0037-password-complexity-rules.md) | New passwords require 8–128 chars, uppercase, lowercase, digit and special char with live UI checklist and confirm-password; amends ADR-0023 |
| [0038](0038-mood-picks-not-a-deck.md) | Solo By mood ends in 3 picks Claude chooses from candidates we retrieve by the embedded mood text, refined by nudges or words for up to 4 turns; rooms keep the mood deck; amends ADR-0022 |
| [0039](0039-anonymous-accounts.md) | Visitors use solo features as anonymous users (a real `User` with no email, same cookie); everything moves to their account on register or sign-in; purged after 30 idle days; supersedes A3 and ADR-0024 Q1 |
| [0040](0040-search-and-link-previews.md) | Search and link previews: page tags in the SPA, film and room tags rewritten by the Worker (amends 0030), noindex headers for private screens, a sitemap from our catalog; closes #84 |
| [0042](0042-away-members-leave-rooms.md) | A member with no live connection for 3 minutes leaves the room with the rules of Leave (host passes on, the room decides or closes) and comes back into the same membership; fixes issue #39 in the shared leave path; amends api-contract.md §6 and ADR-0012 |
| [0043](0043-share-result-card-in-browser.md) | A room result can be shared as a picture (9:16 or 1:1) drawn in the browser on a canvas with our tokens and TMDB posters; it shows films only, never member names or votes; shared as a file where the phone allows, downloaded elsewhere |
| [0046](0046-owner-metrics-page.md) | The owner reads the daily product metrics on a hidden `/owner` page: a key only the server knows (`Owner__MetricsKey`), sent in `X-Owner-Key`; anyone else gets the 404 of an unknown address; plus a real Page Not Found screen |
