# ADR-0033: By taste recommends films; taste rooms blend to a result

- **Status:** Accepted (owner, 2026-12-07); decision 4 superseded by ADR-0034 (pooled films)
- **Date:** 2026-12-07
- **Amends:** ADR-0029 (what By taste does once ready), api-contract.md §12 and §6
- **Built by:** BE-25a (contract and stubs), BE-25 (solo), BE-26 (group blend, after BE-14c), FE-24 (solo screen),
  FE-25 (room screens)

## Context
Just swipe, By mood and By taste all end in the same swipe deck. For By taste that wastes what the user already gave us:
a Letterboxd import or 10–20 loved films is enough to know their taste, and we already hold it as a `TasteProfile` (a
unit vector in the Voyage film-embedding space, ADR-0013) and can search the catalog by it (pgvector, ADR-0002). Asking
them to swipe a deck that only leans towards that vector (`DeckSampler.TasteWeight`) adds work and hides the answer.
In a taste room the same is true for the group: everyone's taste is known before the first card.

## Decision
1. **Solo By taste is a list, not a deck.** `GET /api/taste/recommendations` returns the films nearest to the caller's
   `TasteProfile`, best first (default 20, at most 50), each with a `match` (1–99) and `because`: the 1–2 films the
   caller loved or rated high that are nearest to it ("Because you loved Heat, Collateral"). Films the caller has seen,
   liked, rated or dismissed are never recommended. No swiping and no LLM call: only stored film vectors are compared,
   so nothing new reaches an AI provider (ADR-0017).
2. **Feedback on the list** reuses My Cinema (save to watchlist, seen it, loved it: §7) plus one new action, "Not for
   me" (`POST /api/taste/dismissals`): the film is never recommended again and counts against the caller's taste. A
   dismissal is its own small store (user, film, time), not a `UserFilm` flag, so My Cinema's shelves and its
   "all false deletes the row" rule are unchanged.
3. **Readiness is unchanged** (A16, ADR-0029): not ready → 422 `taste.not_ready`; the import screen and the film picker
   stay the ways in.
4. **Taste rooms blend to a result.** The host starts a taste room and the server decides at once: it ranks films for
   the present ready members together (each member's similarity counts; the score mixes the mean and the minimum, so
   one person's taste can't be ignored), skips films a member has seen and any member's hard nos, and stores the top 3
   as the room's result (`kind: "blend"`, `roomMatched`). `because` names films members loved, never which member
   (A7's spirit). Mood and Just swipe rooms keep swiping. The room contract change lands with BE-26 (its own `a` task if
   a frontend task waits for it).
5. The solo `POST /api/decks` with `source: "taste"` stays in the API for now (deprecated, §12); the UI stops using it.

## Consequences
+ By taste shows its answer at once; imports and picks pay off immediately.
+ No AI cost per visit; recommendations are deterministic for the same library, so the list is stable between visits.
+ "Not for me" makes the list better over time without a deck.
- A new table (`taste_dismissals`) and a deletion path for it with the account.
- pgvector's HNSW scan returns at most `hnsw.ef_search` rows (40, BE-22); filters on seen films leave fewer. BE-25
  widens the scan for this query (iterative scan, pgvector ≥ 0.8).
- Group taste loses the vote: the group gets three films to choose from, not a unanimous match.

## Alternatives rejected
Keep the taste deck and only re-order it (still swiping); an LLM writes the list (cost, latency, and ADR-0017's
guardrails for every film); dismissals as a `UserFilm` flag (changes My Cinema's semantics); a vote round on the blend
result (brings swiping back).
