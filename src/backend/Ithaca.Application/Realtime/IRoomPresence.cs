namespace Ithaca.Application.Realtime;

/// <summary>A member's hub presence in one room: whether a connection is open, and when the last one closed (if seen).</summary>
public readonly record struct MemberPresence(bool Connected, DateTimeOffset? LastDisconnectedAt);

/// <summary>
/// Who has a live hub connection in which room (ADR-0042), read by <see cref="Rooms.RoomPresenceService"/>. Implemented in
/// the Api next to RoomHub from the same in-memory registry as the hub groups (single instance, ADR-0016), so it starts
/// empty after a restart: <see cref="TrackingSince"/> says since when it has been watching.
/// </summary>
public interface IRoomPresence
{
    /// <summary>When this instance started tracking connections.</summary>
    DateTimeOffset TrackingSince { get; }

    MemberPresence PresenceOf(Guid roomId, Guid memberId);
}
