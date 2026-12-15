# ADR-0044: A room's result leads somewhere: "We're watching this" and "Run it back"

- **Status:** Accepted (owner, 2026-12-15)
- **Date:** 2026-12-15
- **Amends:** api-contract.md §6 (result, two new endpoints), backlog P-04 ("Run it back" / "Restart with the same friends" leave the parked list)
- **Built by:** BE-33 (contract and backend), FE-36 (screens)

## Context
Once a room is decided, the result screen is a dead end: a match or three picks, then "Back to Tonight". The group still
has to agree out loud which film they are putting on, and running another round means a new room and a new share link
sent to everyone again. The roadmap (I5) asks for next steps on the result. P-04 parked "Run it back" because invites and
nudges border on notifications (ADR-0014); an event to people who are already in the room is not a notification.

## Decision
1. **"We're watching this" is the host's.** The host names one of the result's films (a match, a close call or a taste
   blend) as the one the group is watching, and may change it. Everyone in the room sees it live (`roomWatching`) and on
   the result (`watchingTmdbId`). A new result (an extend or a refresh) clears it.
2. **Each member saves it themselves.** Nobody's library changes because of the host's tap. Signed-in members get a
   one-tap "Add to my watchlist" (the existing `/watchlist` pair); guests see the film and a nudge to sign up
   (owner, 2026-12-15: "Host picks, each saves"; rejected: writing it to every member's watchlist, and a per-member save
   with no group choice).
3. **"Run it back" makes the next room, and people opt in.** The host (with an account, as creating a room needs) gets a
   new lobby with the same name and mode. The old room is told live (`roomRematched`) and keeps its result with
   `nextRoomCode`; everyone else taps "Join the next round" (a normal join by code; guests join as a new guest under the
   same name). Nobody is moved into a room without a tap, and nobody outside the room is contacted (ADR-0014 holds).
   At most one room runs a given room back, so a double tap or two hosts in a row land in the same room.
4. **The next round is new films.** The next room never deals a film the old room was shown: its deck, its close call's
   recommendations and every round of a taste blend.

## Consequences
+ The result ends in an action: a film the group named and a one-tap way to save it, or a next round with the same people.
+ Built from what exists: rooms, join, the watchlist pair, the hub. Two columns on `rooms`, two endpoints, two events.
- A guest who joins the next round is a new guest (their cookie names one room, ADR-0012); their old votes stay in the
  old room, which is fine because the next round deals other films.
- Where to watch on the result waits for P-01 (JustWatch attribution, ADR-0017); the share card is ADR-0043.
- "Exclude what the old room was shown" can leave a narrow mood room with fewer films; the dealer's hard-nos-only
  fallback still fills the deck when the catalog allows.

## Alternatives rejected
- **Move every member into the new room automatically.** A member who wanted to stop would be dragged along, and a
  guest's cookie can't name two rooms.
- **Reuse the same room for the next round.** The result, votes, rejections and the referee would all need a round
  number; a new linked room is simpler and keeps the old result readable.
