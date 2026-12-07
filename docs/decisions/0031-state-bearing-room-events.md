# ADR-0031: State-bearing room-public event payloads on RoomHub

- **Status:** Accepted
- **Date:** 2026-12-06

## Context
Originally, `RoomHub` events carried only IDs (`{ roomId, memberId }`, `{ roomId }`, `{ roomId, deckItemId }`,
`{ roomId, fromPosition }`) and every connected client reacted by invalidating TanStack Query and refetching
`GET /api/rooms/{code}` or `GET /api/rooms/{code}/progress` (`docs/realtime.md`).

That kept authorization in one place, but it turns every single swipe or lobby change in a room of $N$ members into
$N$ HTTP refetches: a full 30-card session with $N$ swipers produces $O(N^2)$ read requests on the API and database.
Two prerequisites make carrying small state deltas on the hub safe:
1. **Group eviction (#90, issue #40):** when a member leaves a room or a room closes, their open SignalR connections are
   evicted from `room:<guid>` immediately, so former members cannot receive subsequent broadcasts.
2. **Room-public data only:** every present member of a room is equally authorized to read the room's member roster
   (`RoomMemberDto`), deck size, and per-member vote counts (`MemberProgressDto`).

## Decision
1. **Enrich `RoomHub` server → client events with small, room-public deltas** so clients can patch TanStack Query's
   cache in memory with zero HTTP refetches on the happy path:
   - `memberJoined`: `{ roomId, memberId, member }` (`RoomMemberDto`)
   - `memberLeft`: `{ roomId, memberId, newHostMemberId }` (the remaining host's member id, or `null` when no members remain)
   - `memberReady`: `{ roomId, memberId }` (unchanged; flips `isReady` to `true`)
   - `roomStarted`: `{ roomId, deckSize }`
   - `voteCast`: `{ roomId, deckItemId, memberId, votedCount, deckSize }`
   - `deckExtended`: `{ roomId, fromPosition, deckSize }`
   - `roomMatched`: `{ roomId, tmdbId }` (unchanged)
   - `roomClosed`: `{ roomId }` (unchanged)
2. **Strict privacy invariant:** a SignalR broadcast must never carry private or per-user data — no vote directions
   (`right`/`left`/`up`) or `seenVerdict`, no `HardNos`, no `MoodQuery` text, no `onWatchlist`, no `swipe`, and no
   caller-specific `Me`. Anything private or per-user continues to come from HTTP endpoints only.
3. **Reconnect remains the safety net:** because SignalR does not replay missed messages and a failed publish never fails
   a request (`SignalRRoomEventPublisher`), clients still refetch the room's queries on `onSynced` after connecting or
   reconnecting.
4. **Deck cards stay on HTTP:** `deckExtended` announces `fromPosition` and `deckSize`, not the cards themselves,
   because `DeckItemDto` includes per-user fields (`swipe`, `onWatchlist`) and full film summaries.

## Consequences
+ Eliminates the $O(N^2)$ refetch storm during room lobbies and swiping: every present member updates its cached roster,
  host badge, deck size, and vote progress in memory.
+ Backwards-compatible wire format: existing clients that ignore extra fields keep working while the frontend adopts
  cache patching.
+ Authorization and privacy boundaries stay intact: group eviction (#90) prevents former members from hearing events,
  and payloads contain only room-public fields.
- Payload shapes in `contracts/realtime-events.json`, `Ithaca.Application/Realtime/RoomEvents.cs`, and the frontend's
  event types must stay in sync (guarded by contract and hub tests).
- Concurrent votes from the same member could momentarily report the same `votedCount`; the next vote or reconnect sync
  reconciles it.

## Alternatives rejected
- **Keep ID-only hints and refetch on every event:** simple, but scales as $O(N^2)$ HTTP requests per room session on a
  single VPS (ADR-0030).
- **Broadcast full `RoomDto` or `DeckItemDto` objects:** leaks caller-specific fields (`Me`, `swipe`, `onWatchlist`) and
  wastes bandwidth on every swipe.
- **Per-connection tailored SignalR messages:** moves HTTP projection logic into the hub and breaks single-broadcast
  `Clients.Group(...)` fan-out.
