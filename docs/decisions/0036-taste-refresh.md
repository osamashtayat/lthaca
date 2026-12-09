# ADR-0036: Refresh By taste: skip for now (solo), "None of these" and a host refresh (taste rooms)

- **Status:** Accepted (owner, 2026-12-09)
- **Date:** 2026-12-09
- **Amends:** ADR-0035 (a taste room's blend result can be replaced); ADR-0033 stands (dismissals stay the permanent "Not for me")
- **Built by:** BE-28a (contract and stubs), BE-28 (backend), FE-27 (solo screen), FE-28 (room screen)

## Context
By taste shows a ranked list (solo, ADR-0033) or a taste room's top 3 (a `kind: "blend"` result, ADR-0035). When
people don't like what they see, they have no way to ask for other films except dismissing each card one by one, which
also changes their taste for good. In a room nobody can ask at all: the result is fixed. The owner wants a Refresh.

## Decision
1. **Solo "Show me others" = skip for now.** `GET /api/taste/recommendations` takes `exclude`: TMDB ids, comma-separated,
   to skip for **this request only**. At most 200 distinct ids; more is 400 `taste.too_many_excluded`. Nothing is
   stored and the taste profile is untouched. The screen keeps the ids it has shown during the visit and sends them.
   The per-card "Not for me" (a dismissal) stays the permanent action. Once exclusions leave nothing, the answer is a
   normal 200 with `items: []` ("That's everything for now").
2. **"None of these" in taste rooms.** In a room whose result is `kind: "blend"`, any present member, guests too, can
   say "None of these" for the current round (`PUT …/result/rejection`) and take it back (`DELETE`). Both are
   idempotent. Everyone sees how many said it, never who (A7's spirit); `resultRejected` carries the counts.
3. **Host refresh at half the room.** When at least half of the present members said it (`rejects * 2 >= present`;
   one home: `RoomResultRules.CanRefresh`), the **host only** may refresh (`POST …/result/refresh`): 3 new films from
   the same pooled taste (ADR-0035), excluding every film the room has been shown in any round. A refresh starts a new
   round and clears the "None of these" votes; `roomMatched` announces it. Members who leave stop counting, both as
   rejecters and in the room's size. The server enforces all of this; the button only mirrors `canRefresh`.
4. **Taste rooms only.** Just swipe and By mood rooms don't refresh: a close call there has extend (ADR-0034).

## Consequences
+ Solo stays stateless: no table, no clean-up, the profile can't drift from a skip.
+ A room can't be stuck with three films nobody wants, and nobody's "no" is exposed.
+ No new ranking: the refresh is the blend path again with a longer exclusion list.
- The solo exclusion list lives in the page; a reload starts over (by design: "for this visit").
- A rejection sent just as the host refreshes counts towards the new round. Acceptable for a first version; a later
  change can pass the round the member saw.
- Each refresh moves further from the pooled taste; after enough rounds `room.no_more_films`.

## Alternatives rejected
Storing solo skips (a "snooze" table: more state for a feeling that lasts one visit); making "Show me others" dismiss
the shown films (it would change the taste for good, which "Not for me" already does on purpose); letting any member
refresh (one person could replace the films everyone else liked); a unanimous threshold (one quiet member would block
the room).
