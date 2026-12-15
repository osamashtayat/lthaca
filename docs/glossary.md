# Glossary

Use these names exactly in code (types, tables, routes, UI copy where it fits). Snake_case plural for tables.

| Term | Meaning | Notes |
|---|---|---|
| `User` | A registered person, or an anonymous user (below). | Identity cookie auth (ADR-0012, ADR-0023). |
| `Guest` | Someone who joined a room from a shared link without an account. | Can vote in that room only. |
| Anonymous user | A `User` with no email or password, made when a visitor starts a solo action without signing in (ADR-0039). | Same tables and endpoints as a user, except account-only ones; everything moves to the account on register or sign-in; deleted after 30 idle days. Not a `Guest`. |
| `Film` | A movie in **our** catalog, synced from TMDB, with an optional embedding and the model that made it. | Public id is `TmdbId`. Table `films`. Refreshed at least every 180 days (TMDB terms); films user data references are refreshed by id and never purged (ADR-0019). |
| `FilmFacts` | What Wikidata (CC0) says about a `Film` — genres, subjects, directors, cast, countries, languages, year, runtime, awards — and the embedding text built only from them. | The only film data AI may see (ADR-0017). Table `film_facts`, one row per matched film. |
| `FilmTrailer` | The cached answer to "what is this film's trailer?": the first YouTube trailer TMDB lists, or none. | Table `film_trailers`, one row per film; refreshed after 30 days, never kept past 180 (ADR-0003, ADR-0017). |
| `UserFilm` | A user's relation to a film: liked, watchlist, seen, personal rating (0.5–5 in half steps, shown as ticket stubs). No "watching" state. | Powers "My Cinema" (Library). Stored as half stars 1–10 (ADR-0024). |
| `Room` | A group session with one shared deck, joined by link or code. | Stored in the DB (table `rooms`, codes like `POP-428`); real-time via RoomHub. |
| `RoomMember` | A `User` or `Guest` in a `Room`. | Host is a member with extra rights: the one present longest (BE-10). Leaving keeps the row (`left_at`). Table `room_members`. |
| `Deck` | A user's solo deck or a room's shared deck: how it was started (just swipe, mood, taste) and the `DeckItem`s dealt so far. | Table `decks`, exactly one owner (user or room); one deck per room (BE-11). Confirmed by the owner (A12, 2026-11-16). |
| `DeckItem` | One card (a `Film`) at a position in a deck — solo or a room's shared deck. | Group "Just swipe" adds them in batches. |
| `Swipe` | A user's gesture on a card in their own `Deck`: right, left or up (+ optional loved it / not for me). | Table `swipes`, one per `DeckItem`, keyed by the client's `swipeId`. A room member's is a `Vote`. Confirmed by the owner (A12, 2026-11-16). |
| `RoomResultRejection` | A present member's "None of these" on a taste room's blend for one round (ADR-0036). | Counts only while the member is present and the round is current (`RoomResultRules.CanRefresh`). Table `room_result_rejections`, one per room, member and round (BE-28). |
| `Vote` | A member's swipe on a `DeckItem`: right (I'd watch it), left (not for me), up (seen it → loved it / not for me). | Same three gestures everywhere. Table `votes`, one per card and member, keyed by the client's `voteId`, never changed (BE-11). |
| `TasteProfile` | A user's (or room's) taste vector in the film-embedding space, plus what built it. | Built after a few swipes or from history. |
| `TasteDismissal` | "Not for me" on a recommendation: a film the user never wants recommended again. | Counts against their `TasteProfile`. Table `taste_dismissals` (ADR-0033). |
| `MoodQuery` | A mood request: tapped moods and/or free text, and the structured filters the LLM parsed from it. | Output of `mood-parse.vN`. |
| `MoodTurn` | One round of by-mood picks: 3 films with reasons, and the nudge or words that asked for them (ADR-0038). A `MoodQuery` has up to 4. | Turn 1 answers the mood; each refine adds one. |
| `ImportJob` | One upload of a user's Letterboxd export (ZIP or one CSV from it), processed in the background: progress, counts, and the films it couldn't match. Its parsed rows are `ImportItem`s; the file itself is never stored. | Feeds `UserFilm`; only adds, never removes; existing Ithaca choices win (ADR-0024). Tables `import_jobs`, `import_items`. |
| `LetterboxdFilmLink` | A Letterboxd film URI and the TMDB id an import matched it to (ids only), shared by all users so re-imports don't search TMDB again. | Written by the import job (ADR-0024). Table `letterboxd_film_links`. |

Other words used in docs and UI:
- **Deck** — the swipeable stack. **Sampler** — the varied first cards of "Just swipe" before a `TasteProfile` exists.
- **Just swipe / By mood / By taste** — the three ways to start a deck. **Solo / Group** — alone or in a `Room`.
- **Quick filters** — the limits on a Just swipe deck: runtime, decade, original language and one genre (`QuickFilters`, BE-34). Plain catalog filters, never LLM input; changing them starts a new deck.
- **Match** — every (present) member said yes to the same film. **Best compromise** — the highest-scoring films (up to three) when there's no match: the room's result once everyone finished or the host finishes (`RoomResultRules`). On a close call the best one may be followed by up to two **recommended** films: outside the deck, nearest to the films the group said yes to (ADR-0034). **Extend** — the host deals a close-call room one more round of 15 (30 at most) and it swipes again. **Blend** — a taste room's result (ADR-0035): no swiping; when the host starts, every ready member's films are pooled into one taste and its 3 nearest films are the result (`RoomResultKind.Blend`). **None of these** — a present member's rejection of a blend's films for the current round; at half the present members the host may **refresh**: 3 new films from the same pooled taste, a new **round** (ADR-0036). **Show me others** — solo By taste skipping the films shown this visit for one request (`exclude`, nothing stored), unlike a `TasteDismissal`.
- **Hard no** — a member's explicit exclusion; must never appear in the group's deck or result. What each one rules out: `HardNoRules` (api-contract.md §6, as built BE-11).
- **Taste picks** — the 10–20 films someone picks as "films I love" when they have too little history (ADR-0029): a
  user's become likes in My Cinema; a guest's are kept on their `RoomMember` for that room only.
- **My Cinema** — the Library screen. **Tonight** — the home screen.
