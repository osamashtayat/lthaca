namespace Ithaca.Application.Realtime;

/// <summary>
/// Pushes room events to connected members and manages their SignalR group membership (docs/realtime.md). Implemented
/// over SignalR in the Api next to RoomHub. Services call <see cref="PublishAsync{TPayload}"/>,
/// <see cref="RemoveMemberAsync"/> and <see cref="ClearRoomAsync"/> only AFTER <c>SaveChangesAsync</c> succeeded; those
/// calls never throw (a failed push or eviction is logged and must not fail the committed request).
/// </summary>
public interface IRoomEventPublisher
{
    Task PublishAsync<TPayload>(Guid roomId, string eventName, TPayload payload, CancellationToken ct)
        where TPayload : notnull;

    /// <summary>Adds a hub connection to the room's group and tracks it for that member.</summary>
    Task JoinGroupAsync(string connectionId, Guid roomId, Guid memberId, CancellationToken ct);

    /// <summary>Removes a hub connection from the room's group and stops tracking it for that room.</summary>
    Task LeaveGroupAsync(string connectionId, Guid roomId, CancellationToken ct);

    /// <summary>Drops all tracking entries for a connection that disconnected.</summary>
    void UntrackConnection(string connectionId);

    /// <summary>Evicts every tracked connection of a member who left the room (issue #40). Best-effort; never throws.</summary>
    Task RemoveMemberAsync(Guid roomId, Guid memberId, CancellationToken ct);

    /// <summary>Evicts every tracked connection of a closed room (issue #40). Best-effort; never throws.</summary>
    Task ClearRoomAsync(Guid roomId, CancellationToken ct);
}
