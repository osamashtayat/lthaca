namespace Ithaca.Domain.Rooms;

/// <summary>
/// A member's "None of these" on a taste room's blend result for one round (ADR-0036). One row per room, member and
/// round; only present members' rows for the room's current <see cref="Room.ResultRound"/> count
/// (<see cref="RoomResultRules.CanRefresh"/>). Taken back by deleting it; dropped when the member leaves or a refresh
/// starts a new round; deleted with the member or the room.
/// </summary>
public sealed class RoomResultRejection
{
    private RoomResultRejection(Guid roomId, Guid roomMemberId, int round, DateTimeOffset now)
    {
        RoomId = roomId;
        RoomMemberId = roomMemberId;
        Round = round;
        CreatedAt = now;
    }

    /// <summary>For persistence materialization only.</summary>
    private RoomResultRejection()
    {
    }

    public Guid RoomId { get; private set; }

    public Guid RoomMemberId { get; private set; }

    public int Round { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static RoomResultRejection Create(Guid roomId, Guid roomMemberId, int round, DateTimeOffset now) =>
        new(roomId, roomMemberId, round, now);
}
