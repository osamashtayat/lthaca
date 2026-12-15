# ADR-0041: Cookieless analytics — Cloudflare Web Analytics for visits, our own tables for the funnel

- **Status:** Accepted (owner, 2026-12-15; OPS-24)
- **Date:** 2026-12-15
- **Decides:** L8 (backlog, Launch decisions). Replaces its earlier answer, "none at launch; decide later".

## Context
Ithaca is about to be marketed with no ad budget, mostly by word of mouth and posts on X and Instagram. Without any
analytics the owner can't tell which post brought visitors, or whether visitors finish a deck, open a room or get a
match. L8 chose no analytics so that the site needs no cookie banner and the Privacy text stays short (L5). Both reasons
still hold, so whatever we add must set no cookies and collect no new personal data.

Two different questions need answers:
1. **Traffic:** how many visits, to which pages, from which sites (referrers), countries and devices.
2. **Product:** what people do once they are in: decks, swipes, mood queries, rooms, matches, imports.

The second one is already in PostgreSQL: every deck, swipe, mood query, room, member, vote and import job has a
timestamp, and anonymous users (ADR-0039) are real `users` rows with `created_at` and `is_anonymous`.

## Decision
1. **Traffic: Cloudflare Web Analytics**, switched on for the `ithaca` Pages project (Workers & Pages → `ithaca` →
   Metrics → Web Analytics). Cloudflare injects its beacon into `index.html` on the next deploy. It sets no cookies,
   doesn't fingerprint, follows SPA route changes, and is free on the account we already use (ADR-0030). The site's CSP
   (`deploy/pages/_headers`) allows `https://static.cloudflareinsights.com` in `script-src` and
   `https://cloudflareinsights.com` in `connect-src`. Local and Docker builds (`nginx.conf`) don't load it.
2. **Product funnel: our own tables, read-only.** `scripts/metrics.sql` prints daily counts for the last N days. The
   owner runs it on the VPS with `psql` (docs/deployment.md → Product metrics). It reads only; there is no new table,
   endpoint, client event or tracking code.
3. **Privacy text (L5):** "Services we use" gains one line: a web-analytics service that counts visits without cookies
   and never learns who you are. No cookie banner is needed.

## Consequences
+ The owner sees which posts and sites bring visitors, and how many of them reach a match, at no cost.
+ No cookies, no banner, no new personal data; nothing to delete when an account is deleted.
- Cloudflare's beacon has no custom events, and ad blockers (Brave, uBlock and others) block it, so visit counts are a
  floor. The funnel numbers come from the database and are exact.
- Anonymous users are purged after 30 idle days (ADR-0039), so "new visitors" for days older than that undercount.
  Record numbers you want to keep.
- Adding a third-party script means CSP changes; the ADR names exactly which hosts.

## Alternatives rejected
- **Plausible or Umami (hosted):** cookieless too, with custom events, but a paid plan or another service to run.
  Revisit if custom events are needed.
- **Self-hosted Umami on the VPS:** free, but another container, database and backup on a small server before launch.
- **Google Analytics:** sets cookies and needs a consent banner; contradicts L5.
- **Our own client events table:** custom events for free, but new code, a new table, Privacy and retention questions,
  and most of what it would record is already in the database.
