# Real-time: rooms and RoomHub

One hub, `RoomHub` at **`/hubs/rooms`** (Ithaca.Api/Hubs), for group rooms. State lives in the database; the hub pushes
small, room-public state deltas (ADR-0031) and receives member actions that it forwards to services.

## Contract
`contracts/realtime-events.json` is the single list of server → client events. The backend mirrors it in
`Ithaca.Application/Realtime/RoomEvents.cs` (ADR-0025; `RealtimeContractTests` fails on drift); the frontend imports the JSON (`src/shared/realtime/events.ts`).

| Event | Payload | Client reaction |
|---|---|---|
| `memberJoined` | `{ roomId, memberId, member }` | patch room members (`member`: `RoomMemberDto`) |
| `memberLeft` | `{ roomId, memberId, newHostMemberId }` | remove member; update host (`newHostMemberId` is null when no members remain) |
| `memberReady` | `{ roomId, memberId }` | mark member ready ("2 OF 3 READY") |
| `roomStarted` | `{ roomId, deckSize }` | mark room `swiping` with `deckSize` → go to the room deck |
| `voteCast` | `{ roomId, deckItemId, memberId, votedCount, deckSize }` | patch voter progress and `deckSize` (no vote values in the event) |
| `deckExtended` | `{ roomId, fromPosition, deckSize }` | the host extended a close call (ADR-0034): back to swiping, update `deckSize` and fetch new cards from `fromPosition` |
| `roomMatched` | `{ roomId, tmdbId }` | go to the result screen (a taste room gets it straight from the lobby, no `roomStarted`); on a taste room's result it means the host refreshed (ADR-0036): refetch the result |
| `resultRejected` | `{ roomId, rejectCount, memberCount }` | a member said "None of these" to a taste blend, or took it back (ADR-0036): patch the count, refetch the result for `canRefresh` (never who said it) |
| `roomClosed` | `{ roomId }` | leave the room screen |

Payloads carry **room-public** deltas only (ADR-0031) — never private or per-user data (no vote directions or verdicts,
no `HardNos`, no `MoodQuery` text, no `onWatchlist`, no `swipe`, no caller-specific `Me`). Deck cards and private
details stay on HTTP so authorization stays in one place, and group eviction ensures former members stop receiving
broadcasts immediately. Group name per room: `RoomEvents.GroupFor(roomId)` → `room:<guid>`.

## Server rules
- Auth (ADR-0012): users and guests both carry a cookie principal (a guest's is scoped to one room). The `JoinRoom(code)` hub
  method asks `RoomMembershipService` to confirm the caller is a present `RoomMember` before adding the connection to the
  room's group; a refusal is a `HubException` whose message is the error code. `LeaveRoom(code)` removes the connection
  from the group (it doesn't leave the room).
- In a hub method the caller is the connection's principal: `HubCallerPrincipalFilter` hands it to `ICurrentActor`, so
  services read users and guests the same way as over HTTP. A principal is fixed when the connection starts, so a client
  that joins a room (or signs in) over HTTP reconnects before calling `JoinRoom`.
- Eviction (issue #40): `RoomConnectionRegistry` (in-memory, single instance per ADR-0016) tracks each connection's
  `(roomId, memberId)` while it is in a room's group and clears it on `LeaveRoom` and disconnect. When a member leaves
  (`RoomService.LeaveAsync`, `ProfileService.DeleteAccountAsync`), `IRoomEventPublisher.RemoveMemberAsync` evicts their
  open connections from the group before publishing `memberLeft`; when a room closes, `ClearRoomAsync` evicts all
  remaining connections after publishing `roomClosed`.
- Presence (ADR-0042, BE-32): the same registry records when a member's last connection in a room closed and implements
  `IRoomPresence`. `RoomPresenceJob` runs `RoomPresenceService.SweepAsync` every `Rooms:SweepInterval` (30 s): a present
  member of a `lobby` or `swiping` room with no connection for `Rooms:AwayAfter` (3 min) leaves through `RoomDeparture`,
  the one leave path shared with `POST …/leave` (so `memberLeft`, host handoff, the referee and `roomClosed` follow), without
  being signed out. The registry starts empty after a restart, so members already in a room count from the start.
- Publishers: `memberJoined`/`memberLeft`/`roomClosed` BE-10; `memberReady` (after `PUT …/mood` in mood rooms, and
  after `PUT …/taste` makes a member ready in taste rooms, BE-14c, ADR-0029),
  `roomStarted` (after `POST …/start`, not in taste rooms), `voteCast`, `deckExtended` BE-11; `roomMatched` BE-12 (and
  BE-26: after a taste room's `POST …/start`; BE-28: after the host's `POST …/result/refresh`); `resultRejected` BE-28
  (after `PUT` / `DELETE …/result/rejection` changes the caller's rejection, not for a repeat; and after a member who had
  said "None of these" leaves, so the count and the host's refresh follow).
- Built (BE-12): `roomMatched` (`RoomMatchedEvent`: the matched film, or the compromise's #1; `tmdbId` null when the
  compromise has no picks), published once per room by `RoomReferee` after the vote, leave or finish that decided it.
- Built (BE-26, ADR-0035): a taste room's `POST …/start` decides at once (`kind: "blend"`): `RoomDeckService` publishes
  `roomMatched` (the blend's #1, `tmdbId` null without picks) after its commit, once; there is no `roomStarted` and no deck.
- Hub methods are thin: call one Application service, return. Group membership changes happen only after the service
  confirmed the member.
- Services publish through `IRoomEventPublisher.PublishAsync(roomId, RoomEvents.X, payload, ct)` **after** `SaveChangesAsync`,
  with the strongly-typed payload records in `Ithaca.Application/Realtime/RoomEvents.cs` (`MemberJoinedEvent`,
  `MemberLeftEvent`, `RoomMemberEvent`, `RoomStartedEvent`, `RoomEvent`, `VoteCastEvent`, `DeckExtendedEvent`,
  `RoomMatchedEvent`, `ResultRejectedEvent`). A failed publish must not fail the request (clients refetch on reconnect):
  `SignalRRoomEventPublisher` is the one place that catches and logs it.
- Built (BE-11, BE-14c, ADR-0029, ADR-0031): `memberReady` (first answer to the mood step in a mood room, or when `PUT …/taste` transitions a member to ready in a taste room), `roomStarted` (`RoomStartedEvent`: initial
  `deckSize`), `voteCast` (`VoteCastEvent`: room, card, voter, voter's `votedCount` and `deckSize`, never a vote value;
  not for a retried or rejected vote), `deckExtended` (`DeckExtendedEvent`: first new position and new `deckSize`;
  since BE-27 only from the host's extend after a close call, ADR-0034).
- Built (BE-10, ADR-0031): `JoinRoom`, `LeaveRoom`; `memberJoined` (`MemberJoinedEvent` with the new/returning
  `RoomMemberDto`; not for a repeated join), `memberLeft` (`MemberLeftEvent` with `newHostMemberId`, or `null` when no
  members remain), `roomClosed` (host close, or the last member leaving).

## Client rules
- `useRoomHub({ enabled, handlers })` is the only hub access. It opens one connection while mounted, auto-reconnects
  (0, 2, 10, 30 s) and reports `connecting | connected | reconnecting | disconnected`. It never gives up while mounted
  (FE-34): after those retries, or when a start fails, it starts again after 5, 15, 30 s and then every 60 s; it doesn't
  try while the page is hidden and tries at once on `visibilitychange` to visible or `online` (a phone unlocked).
  `live` is true only while connected and, with `room`, joined to the group (a failed `JoinRoom` is tried again when the page
  comes back into view); `available` is false when realtime is off (mock API). Any connect after the first one, including
  one that follows a failed first start, calls `onSynced(true)`.
- `useRoomHub({ room: code, onSynced })` also invokes `JoinRoom(code)` after the first connect and after every reconnect (the
  server drops group membership with the connection), then calls `onSynced(isReconnect)`.
- Rooms mount one persistent `useRoomLive(code, enabled)` inside `RoomLayout` (wrapping `/rooms/:code`, `/swipe`, and
  `/result`), disconnecting automatically once `status === 'closed'`. Hot-path events (`voteCast`, `deckExtended`) patch
  TanStack Query's cache directly (with incremental `?fromPosition=N` deck fetches); rare lobby/lifecycle events use a
  200 ms coalesced room refetch; `onSynced(true)` refetches all room queries after a short random jitter (0–400 ms) so
  a server restart doesn't thundering-herd, while initial connect (`onSynced(false)`) does not double-fetch. While the hub is `available` but not `live` and the page
  is visible, it refetches the room and progress every 10 s and when the page comes back into view (the full refetch
  follows `onSynced(true)`); a live screen, or one on the mock API, never polls.
- Votes and swipes are HTTP mutations (retry 0) with a client-generated id, never hub calls (ADR-0015).
- Scaling out needs a SignalR backplane first (ADR-0016).

## Transport
Same origin: Vite proxies `/hubs` with `ws: true` in dev; nginx forwards WebSocket upgrades in Docker.
