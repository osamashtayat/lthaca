# ADR-0042: Members who stay away leave the room on their own, and can come back

- **Status:** Accepted (owner, 2026-12-15)
- **Date:** 2026-12-15
- **Amends:** api-contract.md §6 (Host, Join, Leave), ADR-0012 (a guest's way back into their own room)
- **Built by:** BE-32 (backend), FE-32 (screens)

## Context
A member is present in a room until they tap Leave (`POST …/leave`). Nobody does that on a phone: they close the tab,
the battery dies, or they put the phone away. The hub sees the connection drop (`RoomHub.OnDisconnectedAsync`) but only
untracks it. So:
- **The host can vanish.** The host is the longest-present member (owner's rule, BE-10). When they vanish, nobody else can
  start, finish or extend, and the room is stuck in the lobby or mid-swipe for good.
- **The vote waits for someone who is gone.** A room decides on its own when every present member has finished the deck
  (BE-12). One member who wandered off blocks that.
- **Rooms never close.** "The last one out closes the room" only fires on a tap.

`contracts/realtime-events.json` already describes `memberLeft` as "left or was disconnected", but nothing publishes it
on a disconnect.

## Decision
1. **Away = no live connection for 3 minutes.** The server tracks when each `(room, member)` loses its last hub
   connection, in the in-memory `RoomConnectionRegistry` (single instance, ADR-0016). A member with no connection for
   `Rooms:AwayAfter` (default 3 minutes) is away. A connection that comes back within that time changes nothing, so
   locking the phone or sharing the link in another app doesn't count. Only rooms in `lobby` or `swiping` are checked:
   those are the states an absent member blocks. A decided room keeps its members, so they can still read the result.
2. **An away member leaves, with the same rules as Leave.** A background job (every 30 s) makes each away member leave
   through one shared leave path with `POST …/leave`: hosting passes on, `memberLeft` is published, their "None of
   these" goes, the referee decides the room if a result is now due, and the last member out closes the room
   (`roomClosed`). The same path closes the race where the last two members leave at once (issue #39).
3. **No sign-out.** Unlike tapping Leave, the session stays: a guest keeps their cookie for this room, an anonymous user
   or account stays signed in.
4. **Coming back is a join of the same membership.** `POST …/join` by someone with an earlier membership of this room
   (a user, an anonymous user, or the guest whose cookie names this room) brings back that membership, with its votes
   and mood answer, in a free seat, and no longer as host (joined-at restarts, as for a user today). It needs no
   `displayName`. A returning member may also rejoin a room that was decided while they were away (`result`), to read
   the result; new people still can't join a decided room. A guest who tapped Leave has no cookie left, so they still
   join as a new guest (owner's rule, BE-10).
5. **Members who never connect aren't touched.** Only a member whose connection dropped (or who was present when the
   server started; see 6) can become away. Someone whose hub never connects keeps working over HTTP as today.
6. **Restart.** The registry is empty after a restart. The job treats every present member of a `lobby` or `swiping` room
   as disconnected at startup, so each gets the full 3 minutes to reconnect (clients reconnect and rejoin the group on
   their own) before being counted away.
7. **The app rejoins for you.** When a member's room screen comes back with `room.not_member` for a room they were in,
   the SPA calls join once without a name and tells them "You were away, so you left the room. You're back in." A room
   that is full or closed shows the usual message.

## Consequences
+ A room can't be stuck by one person leaving without tapping Leave: hosting passes on, the vote stops waiting, empty
  rooms close.
+ One leave path for taps and timeouts, so the host, referee, rejection and closing rules stay in one place and issue #39
  is fixed there.
+ No database change: presence is in memory, like the hub groups it comes from.
- A host who is away for more than 3 minutes comes back as an ordinary member.
- A member away during the decision isn't in the result's `memberCount` or votes, as for anyone who leaves.
- Presence is per instance; a second API replica needs the backplane of ADR-0016 and a shared presence store.

## Alternatives rejected
- **An "away" state that keeps them in the room.** Host handoff, the referee, progress and the "None of these" counts
  would all need to learn a third state; bigger and riskier for the same result.
- **Only pass hosting on.** Smallest change, but an absent member still blocks the room's own decision.
- **Persist `last_seen_at` on `room_members`.** Survives restarts without the startup rule, but costs a migration and a
  write per connect and disconnect for no gain on a single instance.
