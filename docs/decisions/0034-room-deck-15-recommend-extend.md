# ADR-0034: Room decks of 15, recommendations on a close call, the host may extend to 30

- **Status:** Accepted (owner, 2026-12-08)
- **Date:** 2026-12-08
- **Amends:** BE-11's room deck extension ("owner: cap 30"), BE-12's best compromise, api-contract.md §6; settles part of
  A6 / P-04 ("Swipe more")
- **Built by:** BE-27 (backend and contract), FE-26 (screens)

## Context
A room deck was dealt 10 cards at a time: when a voter had 3 or fewer left, the next 10 came, up to 30. The client only
knew the cards dealt so far, so the counter read "7 OF 10", then "7 OF 20", then "x OF 30", and a group that didn't
match had to swipe 30 cards before the server gave up. Thirty is too many for friends deciding on a film tonight, and a
compromise made only of deck films offers nothing new when the deck itself missed.

## Decision
1. **A room deck is 15 cards, all dealt at start** (`Deck.RoomBatchSize`). Votes never deal cards. `deckSize` is fixed
   for the round, so the counter reads "x OF 15".
2. **A close call keeps one deck film and adds up to two recommendations.** When the deck ends (or the host finishes)
   without a match:
   - pick 1 is the best compromise card (BE-12's ranking: most yes votes, then fewer noes, popularity, position);
   - picks 2–3 are films **outside the deck** nearest to the yes-weighted centroid of the films the group voted yes on
     (stored Voyage vectors, pgvector cosine; ADR-0002, ADR-0013). They keep the room's filters (moods, runtime, hard
     nos) and skip every film a present user has seen. They are marked `source: "recommended"` and carry no votes.
   - Nobody said yes to anything → no picks at all (as today).
   Only stored film vectors are compared, so nothing new reaches an AI provider (ADR-0017). The AI reason (BE-13) is
   written for recommended picks too, from Wikidata facts only.
3. **The host may extend a close call once, to 30** (`POST /api/rooms/{code}/extend`). The room goes back to swiping
   with 15 more cards, its result cleared, and everyone's earlier votes still count; it is decided again by the same
   rules. A match, or a deck already at 30, can't be extended. 30 stays the cap (`Deck.RoomMaxItems`), but nobody is
   made to swipe past 15.

## Consequences
+ The counter never jumps; a group knows the deck's size from the first card.
+ A close call shows something new that the group's own yeses point to, instead of only lukewarm deck cards.
+ Swiping more is the group's choice, not the default.
- A room can be decided twice (Result → Swiping → Result). `roomMatched` can fire twice for one room; clients already
  refetch on it.
- A new room column (`result_recommendations`, film ids) because a recommended film has no deck item.
- `DeckDealer.NearestAsync` uses `IAppDbContext.NearestAsync` (pgvector `hnsw.iterative_scan = relaxed_order`), so
  selective room filters and seen-film exclusions keep scanning past `hnsw.ef_search` (40) instead of starving.

## Alternatives rejected
Keep growing the deck by batches but show the cap ("x OF UP TO 30": still 30 cards by default); only recommendations,
no deck film (drops the one film the group actually saw and liked); any member may extend (one person could drag
everyone back into swiping); an LLM picks the recommendations (cost, and it must never invent films).
