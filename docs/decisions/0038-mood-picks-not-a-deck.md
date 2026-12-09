# ADR-0038: Solo By mood ends in 3 picks from Claude, refined by talking back, not a deck

- **Status:** Accepted (owner, 2026-12-09)
- **Date:** 2026-12-09
- **Amends:** ADR-0022 (its guard now also covers refine text); the §5 `source: "mood"` deck stays until a cleanup task
- **Built by:** BE-29a (contract and stubs), BE-29 (backend), FE-29 (screens)

## Context
By mood turns the person's words and chips into genre, runtime and year filters (`mood-parse.v2`) and deals a normal
swipe deck. In use it feels like "just swiping" with a filter: the words never reach retrieval (the mood text isn't
embedded and `keywords` filter nothing), and Claude's reading of the words is thrown away once it has picked genres. The
owner: "making it another swipe isn't useful".

## Decision
1. **3 picks with a reason.** `POST /api/moods` answers with 3 films and one warm line each (api-contract.md §15).
2. **We retrieve, Claude picks.** About 40 candidates come from our `films` table: the parsed hard filters, ordered by
   nearness to the **embedded mood text** (Voyage, `EmbeddingInputType.Query`; blended 3:1 with the caller's
   `TasteProfile` when they have one), topped up by popularity. A new prompt `mood-pick.v1` gets the person's words, the
   chips, the turns so far and the candidates' Wikidata facts, and returns 3 ids with reasons. Ids are validated against
   the candidates; Claude never names or invents a film (docs/ai.md, ADR-0017).
3. **Refine by talking back.** A nudge (`lighter`, `darker`, `shorter`, `older`, `newer`, `different`, `seenThese`)
   and/or a few words give a new turn; shown films are excluded; refine text passes the ADR-0022 guard and is ignored,
   never refused, when it isn't a mood. At most 4 turns per session, stored as `MoodTurn`s under the `MoodQuery`.
4. **Models:** `mood-parse` moves to Haiku (it's a classifier; it fell through to Opus); `mood-pick` runs on Sonnet.
5. **Degrade, never fail** (BE-19): no AI → our retrieval order, no reasons.
6. **Rooms unchanged:** a room's mood step still builds the group deck; voting together is the point there.

## Consequences
+ The words finally shape which films come up (embedding) and why (the pick), not only genres.
+ One screen to a decision; refining is cheap and keeps context.
- Two AI calls plus one embedding per turn: more cost and ~3–6 s latency; the AI rate limit covers both endpoints.
- A new table (`mood_turns`) and a second mood path until the deck-by-mood source is removed.
- The film embeddings are built from Wikidata facts, so mood-to-film nearness is approximate; Claude's pick does the
  fine work.

## Alternatives rejected
Keeping the deck and only embedding the text (still a swipe, the owner's complaint); letting Claude search the catalog
with tool calls (slower, harder to bound and to validate); one confident pick (too often wrong without a way to compare);
a longer ranked list (browsing, not deciding).
