using Ithaca.Application.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace Ithaca.Api.Hubs;

/// <summary>
/// <see cref="IRoomEventPublisher"/> over SignalR. Lives in the Api because it needs <c>IHubContext&lt;RoomHub&gt;</c>
/// (ADR-0007). Application services call it after their commit; it never decides anything. The one place a failed
/// publish is caught: the change is already committed and clients refetch on reconnect, so it is logged, never thrown.
/// </summary>
internal sealed partial class SignalRRoomEventPublisher(
    IHubContext<RoomHub> hub,
    RoomConnectionRegistry registry,
    ILogger<SignalRRoomEventPublisher> logger)
    : IRoomEventPublisher
{
    public async Task PublishAsync<TPayload>(Guid roomId, string eventName, TPayload payload, CancellationToken ct)
        where TPayload : notnull
    {
        try
        {
            await hub.Clients.Group(RoomEvents.GroupFor(roomId)).SendAsync(eventName, payload, ct);
        }
#pragma warning disable CA1031 // Any failure (transport, serialization, cancellation) must not fail the committed request.
        catch (Exception e)
#pragma warning restore CA1031
        {
            LogPublishFailed(logger, e, eventName, roomId);
        }
    }

    public async Task JoinGroupAsync(string connectionId, Guid roomId, Guid memberId, CancellationToken ct)
    {
        await hub.Groups.AddToGroupAsync(connectionId, RoomEvents.GroupFor(roomId), ct);
        registry.Add(connectionId, roomId, memberId);
    }

    public async Task LeaveGroupAsync(string connectionId, Guid roomId, CancellationToken ct)
    {
        registry.Remove(connectionId, roomId);
        await hub.Groups.RemoveFromGroupAsync(connectionId, RoomEvents.GroupFor(roomId), ct);
    }

    public void UntrackConnection(string connectionId) => registry.RemoveConnection(connectionId);

    public Task RemoveMemberAsync(Guid roomId, Guid memberId, CancellationToken ct) =>
        EvictAsync(roomId, registry.TakeMemberConnections(roomId, memberId), ct);

    public Task ClearRoomAsync(Guid roomId, CancellationToken ct) =>
        EvictAsync(roomId, registry.TakeRoomConnections(roomId), ct);

    private async Task EvictAsync(Guid roomId, string[] connectionIds, CancellationToken ct)
    {
        if (connectionIds.Length == 0)
        {
            return;
        }

        var group = RoomEvents.GroupFor(roomId);
        foreach (var connectionId in connectionIds)
        {
            try
            {
                await hub.Groups.RemoveFromGroupAsync(connectionId, group, ct);
            }
#pragma warning disable CA1031 // Eviction happens after commit and must not fail the committed request.
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogEvictionFailed(logger, e, roomId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing {EventName} to room {RoomId} failed")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, string eventName, Guid roomId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removing a connection from room {RoomId} failed")]
    private static partial void LogEvictionFailed(ILogger logger, Exception exception, Guid roomId);
}
