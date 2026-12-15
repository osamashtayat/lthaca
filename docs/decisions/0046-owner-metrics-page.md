# ADR-0046: The owner reads the daily metrics on a hidden page guarded by a server-side key

- **Status:** Accepted (owner, 2026-12-15: "ok" to the plan)
- **Date:** 2026-12-15
- **Built by:** BE-35 (endpoint), FE-38 (page and Page Not Found)

## Context
The owner sees traffic in Cloudflare Web Analytics and product numbers by running `scripts/metrics.sql` over SSH
(OPS-24, PR #153, not merged when this was written): one row per day with new users, accounts, solo decks, swipes, mood queries, rooms, votes,
results, matches, guests and imports. They want the same table on a page in the app, from their phone, that only they
can open. Ithaca has no roles: every account is a normal user, and adding an admin role, a sign-in rule and a
migration for one person is more than the job needs. The owner asked that anyone else get a plain "not found".

## Decision
1. **A key only the server knows.** `Owner:MetricsKey` (production: `Owner__MetricsKey` in `/opt/ithaca/.env`) is a
   random string of at least 32 characters (`openssl rand -hex 32`); startup refuses a shorter one. Empty (the default,
   and every non-production setup) turns the page off.
2. **One endpoint, hidden behind 404.** `GET /api/owner/metrics/{days}` with the key in `X-Owner-Key`. A missing or wrong
   key, or no key configured, answers the same 404 `not_found` problem as any unknown address, before anything is read.
   `days` (1–90) is a route constraint, so a bad value is also that 404, never a 400 that would show the endpoint
   exists. The key is compared as SHA-256 hashes in constant time. No rate limit: a 429 would reveal the endpoint, and
   a 32+ character random key can't be guessed by trying.
3. **The same counts as the OPS-24 metrics script.** `OwnerMetricsService` reads them through `IAppDbContext`, newest
   day first, today included, plus a total; the column meanings are written in api-contract.md §17. Days are cut in
   `Owner:TimeZone` (default `Asia/Amman`, the owner's). The answer carries no cache header, because a header the
   wrong-key 404 lacked would tell the two apart; the SPA fetches it with `cache: 'no-store'`, and Cloudflare doesn't
   cache API JSON.
4. **The page is `/owner`, opened once with the key in the fragment.** `https://ithacamovies.com/owner#key=…` stores the
   key on that device (local storage) and removes it from the address bar. A fragment never reaches Cloudflare, the
   server or its logs, and never travels in a `Referer`. Without a key, or when the API answers 404, the page shows the
   same Page Not Found screen as any unknown address. It is not linked from anywhere, not in the sitemap and `noindex`.
5. **Page Not Found is a real screen.** Any unknown address shows a designed not-found screen with ways back (Tonight,
   Just swipe, Rooms), `noindex`. The SPA still answers HTTP 200 for unknown paths (Cloudflare Pages serves the app for
   every path); a true 404 status would mean routing every page through the Worker, which isn't worth it while these
   pages are `noindex`.

## Consequences
- The owner sets one line in the server's `.env` and opens one link per device. Changing the key locks out every
  device that stored the old one; "Forget key" on the page removes it from that device.
- Anyone who has the key reads aggregate counts only: no names, emails or ids are ever in the answer.
- The SQL script stays for SSH use; a change to a column's meaning changes both.
- A role-based admin area, if ever needed, replaces this page rather than extending the key.
