# ADR-0043: Shareable result cards are drawn in the browser and carry films only

- **Status:** Accepted (owner, 2026-12-15: "Go: made in the browser")
- **Date:** 2026-12-15
- **Built by:** FE-33

## Context
A room result (a match, a close call or a taste blend) is the moment people most want to tell others about, and a
picture in WhatsApp or Instagram Stories is the cheapest way for Ithaca to be seen by people who don't use it yet. The
product roadmap (December 2026) lists a shareable result card as a quick win. Ithaca shares links today
(`shareOrCopy`), not pictures.

The card needs a poster, a title, the wordmark and the site address, in 9:16 for Stories and 1:1 for chats. It can be
made on the server (an image endpoint) or in the browser (a canvas).

## Decision
1. **Drawn in the browser.** `renderResultCard` draws the card on a `<canvas>` with the design tokens (read from the CSS
   variables in `tokens.css`) and the fonts the app already loads, and exports a PNG. No endpoint, no contract change,
   no image library. Posters load from `image.tmdb.org` with `crossOrigin = "anonymous"`; TMDB answers
   `Access-Control-Allow-Origin: *` (checked 2026-12-15), so the canvas stays exportable. A poster that fails to load
   becomes a plain beige panel.
2. **Films only.** The card shows a headline ("Our room matched on" or "Our room's top 3") and up to three films (poster,
   title, year). It never shows member names, vote counts, reasons or the room name: the picture leaves the room, like
   the room link preview in ADR-0040. `resultCardContent` builds the card from the films alone, so nothing else can reach
   it.
3. **Shared as a file.** The picture is made when the share sheet opens, so the share runs straight from the tap (phones
   only open the OS share sheet from a user gesture). `shareFileOrDownload` uses the Web Share API with files where
   `navigator.canShare({ files })` allows it (most phones) and downloads the PNG elsewhere (most desktops).
4. **Room results first.** Mood picks and the solo top 3 can reuse `resultCardContent` and `renderResultCard` later; they
   are not part of FE-33.

## Consequences
+ One frontend task; nothing to deploy or scale on the server, and no runtime TMDB calls from the API (AGENTS.md §2).
+ The picture matches the app exactly, because it uses the same tokens and fonts.
- The card's layout is canvas code, not JSX, and jsdom can't draw it: tests check what goes on the card and the share
  flow, and the drawing was checked by rendering all four layouts in Chromium (PR #158).
- If TMDB ever drops its CORS header, exporting fails ("Couldn't make the picture"); the fix is then a poster proxy or
  the server option below.
- A server-made image could also have served as `og:image` for shared result links; nothing links to a result today.

## Alternatives rejected
- **Image made on the server** (an endpoint returning a PNG): needs an image library and fonts in the API container, a
  contract task and runtime poster fetches from TMDB, for the same picture.
- **A screenshot of the result page** (html2canvas or similar): a new dependency, page chrome in the picture, and sizes
  that depend on the phone.
