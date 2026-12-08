# ADR-0034: Taste rooms pool everyone's films into one taste

- **Status:** Accepted (owner, 2026-12-08)
- **Date:** 2026-12-08
- **Supersedes:** ADR-0033 decision 4 (how a taste room ranks films); the rest of ADR-0033 stands
- **Built by:** BE-26 (backend), FE-25 (screens)

## Context
ADR-0033 decision 4 ranked a taste room's films per member (each member's similarity, mixing the mean and the minimum)
and needed its own ranker. Solo By taste (BE-25) already turns a set of loved and rated films into a `TasteProfile` and
recommends the films nearest to it. The owner asked for the simplest room version: treat the room as one person.

## Decision
1. **One pooled taste.** When the host starts a taste room, the server collects the films behind every present ready
   member's taste (users: their liked and rated library rows, as `TasteProfileReader` reads them, at most 200 each;
   guests: their picks once BE-14c stores them) and builds **one** `TasteProfile` from all of them together, as if they
   were one user's films (`TasteProfile.Build`, same weights as solo).
2. **Recommend like solo.** The room's films come from the same path as solo By taste (BE-25: nearest films,
   `TasteRecommender`), excluding films any user member has seen, liked or rated and every member's hard nos. The top 3
   become the room's result: `kind: "blend"`, stored after commit (ADR-0026), `roomMatched` published. `because` lists
   films from the pool, never which member loved them (A7's spirit). No AI reason for blend picks.
3. Members not ready add nothing (ADR-0029's warning still applies). Mood and Just swipe rooms keep swiping.

## Consequences
+ No room-only ranking logic: BE-26 reuses BE-25's search and recommender, so it is small.
+ Easy to explain: "films for all of your favourites together".
- A member with many films weighs more than one with few (each is capped at 200 films). If results lean too much
  towards one person, a later change can weigh each member's films so every member counts the same.
- The result is three films to choose from, not a unanimous match.

## Alternatives rejected
Per-member scoring with mean + minimum (ADR-0033 decision 4: more code and tests for a first version); the mean of each
member's unit taste vector (`TasteProfile.Blend`, what the room taste deck uses today) is kept for the deck but not used
here, as the owner asked for one pooled set of films.
