# ADR-0040: Search and link previews: page tags in the SPA, film and room tags at the edge, a sitemap from our catalog

- **Status:** Accepted (owner, 2026-12-15: "full plan, with film pages")
- **Date:** 2026-12-15
- **Amends:** ADR-0030 §1 (the Worker gains HTML routes besides `/api/*` and `/hubs/*`)
- **Closes:** issue #84 (per-room and per-film link previews, left open by FE-18)
- **Built by:** FE-31 (page tags, robots.txt, lighter first load), BE-31 (sitemap), OPS-23 (Worker and Pages headers)

## Context
Ithaca is a Vite SPA on Cloudflare Pages (ADR-0030). Every URL gets the same `index.html`, so before JavaScript runs
every page has the same title, description and Open Graph tags (FE-18). An audit on 2026-12-15 found:

1. No page sets its own title or description; there is no canonical URL and no `og:url`.
2. No `robots.txt` and no `sitemap.xml`.
3. Private screens (decks, mood picks, My Cinema, profile, sign-in, password reset, room links) can be indexed.
4. Pages answers 200 with the SPA for any path, so unknown URLs are "soft 404s" to search engines.
5. Per-film and per-room previews in WhatsApp and iMessage were never built (#84): the Worker only forwards `/api` and
   `/hubs`.
6. No structured data.
7. The whole app is one bundle with no per-route loading: slower first load on phones (≈95% of users).

Google renders JavaScript, but late and not always; Bing renders less; link-preview bots (WhatsApp, iMessage, Slack,
X) never do. Whatever must be right for them has to be in the HTML the server sends.

The only part of Ithaca that can rank in volume is the film page (`/films/{tmdbId}`, public, anonymous): one per
catalog film (843 today, several thousand at launch, L6). Everything else is one landing page (Tonight) and a few
static pages.

## Decision
1. **Page tags in the SPA (FE-31).** Each public page calls one hook from `src/shared/seo` that sets its title,
   description, `og:title`, `og:description` and canonical URL by updating the tags `index.html` already has (and adding
   the canonical), and puts the site-wide values back when the page is left. Titles end in " · Ithaca". The not-found
   page adds `<meta name="robots" content="noindex">`. `index.html` gains `WebSite` JSON-LD (the site name). This is for
   Google, which renders the SPA; bots that don't render get decision 3 for films and rooms and the site-wide tags for
   the rest.
2. **robots.txt (FE-31)** in `public/`: allow everything except `/api/` and `/hubs/`, and name the sitemap. Private
   screens are **not** disallowed there: a crawler must fetch them to see their `noindex`.
3. **Film and room tags at the edge (OPS-23).** The Worker also takes the routes `ithacamovies.com/films/*` and
   `ithacamovies.com/rooms/*`. It fetches the page from Pages and rewrites the head (as built in OPS-23: a plain rewrite of our own
   `index.html` tags rather than `HTMLRewriter`, so the Worker test runs in Node against the real file):
   - **Films:** title "Title (Year) · Ithaca", a description built from year, genres, runtime and the overview
     (cut at ≈155 characters), `og:title`, `og:description`, `og:image` (TMDB poster, w500), `og:url`, `canonical`
     and `Movie` JSON-LD (`name`, `datePublished`, `genre`, `image`, `description`, `duration`, `url`). Data comes from
     `GET /api/films/{tmdbId}` on the origin (with the edge key), cached at the edge for a day. An unknown film
     (`404 film.not_found`) is served with status 404 and `noindex`. If the API is slow (> 1.5 s) or down, the page is
     served unchanged with the site-wide tags: SEO never breaks a page.
   - **Rooms:** fixed text, no API call: "Join the movie room · Ithaca", "Your friends are picking a movie on Ithaca.
     Tap to join and vote, no account needed." No room name, member names or votes ever appear in a preview.
   - The Worker stays logic-free otherwise: it reads the API and formats tags; nothing it shows is decided there.
4. **No `aggregateRating` in JSON-LD.** The TMDB score is not our users' rating, and Google's review-snippet rules
   require ratings collected on the site. TMDB text (overview, poster) appears in tags only as display, which
   ADR-0017 allows; nothing here reaches an LLM.
5. **noindex by header (OPS-23).** `deploy/pages/_headers` sends `X-Robots-Tag: noindex` on `/deck*`, `/mood*`,
   `/taste*`, `/cinema`, `/import`, `/profile`, `/rooms/*`, `/sign-in`, `/forgot-password`, `/reset-password` and
   `/verify-email`. One home for the private-page list, and it works before any JavaScript.
6. **Sitemap from our catalog (BE-31).** `GET /api/seo/sitemap.xml` (anonymous, `application/xml`, cached for an
   hour) lists the indexable static pages and every available film, with `lastmod` from `SyncedAt`. The Worker maps
   `ithacamovies.com/sitemap.xml` to it. One file is enough below 50,000 URLs; a sitemap index comes when the catalog
   gets near that.
7. **Lighter first load (FE-31).** Routes load lazily (React Router `lazy`), except Tonight, which is the usual entry;
   `preconnect` to `image.tmdb.org`. FE-31 records a Lighthouse mobile score before and after.
8. **Owner steps:** verify `ithacamovies.com` in Google Search Console and Bing Webmaster Tools with a DNS TXT record in
   Cloudflare, then submit the sitemap (docs/deployment.md, OPS-23).

## Consequences
+ Film pages can be indexed with real titles and descriptions, and shared film and room links show real previews.
+ Private screens stay out of search results; unknown films answer 404.
+ No server rendering to run: Pages still serves static files; the Worker only edits the head.
- The Worker now handles HTML for two path prefixes: a broken Worker can break film and room pages, not only the API
  (rollback as in docs/deployment.md). Its test grows to cover the rewrites and the fallback.
- One extra API read per uncached film page view at the edge (cached a day).
- Film page text is mostly the TMDB overview, like many other sites. Pages that only Ithaca can write (for example
  public mood or genre lists from our catalog) would rank better; that is proposal P-07, not this ADR.
- Unknown paths other than films still answer 200 with a `noindex` page (a Pages SPA limitation).

## Alternatives rejected
- **Server-side rendering (a Node or .NET renderer):** a second runtime and a rewrite of data loading for a handful of
  public pages; the head is all crawlers need.
- **Prerendering at build time:** can't cover a catalog that changes nightly, and would rebuild the site for every
  sync.
- **React 19 `<title>`/`<meta>` in components, or a head library (react-helmet-async):** they add second copies next
  to the static tags in `index.html` (which non-rendering bots need), and browsers and crawlers read the first one.
- **Slugs in film URLs (`/films/550-fight-club`):** a small ranking gain, but the slug rule would live in three places
  (C#, the Worker, the SPA) and old shared links would need redirects. Revisit with P-07.
- **Room previews with the room's name or host:** leaks who is in a room to anyone holding the link preview.
