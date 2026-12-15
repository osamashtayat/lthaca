using Ithaca.Application.Common;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// The one leave path (ADR-0042): a collaborator of <see cref="RoomService"/> (the member taps Leave) and
/// <see cref="RoomPresenceService"/> (the member stayed away), not a use-case service. The member leaves; the last one out
/// closes the room; their "None of these" goes (ADR-0036); their connections are evicted and <c>memberLeft</c> names the
/// new host; then the room closes (<c>roomClosed</c>) or <see cref="RoomReferee"/> decides it if a result is now due.
/// <para>Whether the room is now empty is checked <b>after</b> the leave's commit, with a second save, so two last members
/// leaving at the same moment can't each still see the other (issue #39): whichever commits last sees nobody left, and
/// the room's concurrency token lets only one of them close it and publish <c>roomClosed</c>.</para>
/// </summary>
public sealed class RoomDeparture(
    IAppDbContext db,
    RoomAccess access,
    RoomReferee referee,
    RoomRejections rejections,
    IRoomEventPublisher events,
    TimeProvider time)
{
    /// <summary>A conflict means a start, decision or close changed the room first, so a later read settles it.</summary>
    private const int CloseAttempts = 3;

    /// <summary>The member leaves the room. False when they had already left (nothing changed, nothing announced).</summary>
    public async Task<bool> LeaveAsync(Guid roomId, Guid memberId, CancellationToken ct)
    {
        var member = await db.RoomMembers.SingleAsync(m => m.Id == memberId && m.RoomId == roomId, ct);
        if (!member.IsPresent)
        {
            return false;
        }

        member.Leave(time.GetUtcNow());
        await db.SaveChangesAsync(ct);

        var closes = await CloseIfEmptyAsync(roomId, ct);

        // A leaver stops counting as a "None of these" (ADR-0036); the others' count and the host's refresh follow.
        var dropped = await rejections.DropAsync(memberId, ct);
        await events.RemoveMemberAsync(roomId, memberId, ct);
        var newHostMemberId = await access.FindHostIdAsync(roomId, ct);
        await events.PublishAsync(roomId, RoomEvents.MemberLeft, new MemberLeftEvent(roomId, memberId, newHostMemberId), ct);
        if (closes)
        {
            await events.PublishAsync(roomId, RoomEvents.RoomClosed, new RoomEvent(roomId), ct);
            await events.ClearRoomAsync(roomId, ct);
        }
        else if (newHostMemberId is not null)
        {
            if (dropped)
            {
                await rejections.PublishAsync(roomId, ct);
            }

            // Without the one who left, the rest may now agree or be done (owner, 2026-11-15; BE-12).
            await referee.DecideIfDueAsync(roomId, ct);
        }

        return true;
    }

    /// <summary>Closes the room when no present member is left. True when this call closed it.</summary>
    private async Task<bool> CloseIfEmptyAsync(Guid roomId, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await db.RoomMembers.AnyAsync(m => m.RoomId == roomId && m.LeftAt == null, ct))
            {
                return false;
            }

            var room = await db.Rooms.SingleAsync(r => r.Id == roomId, ct);
            if (!room.Close(time.GetUtcNow()))
            {
                return false; // already closed (by the other last leaver, or the host)
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return true;
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
            {
                // The other last leaver closed it, or a start changed it, at the same moment: read it again. The leave
                // itself is committed, so after the last try this call just doesn't close it (memberLeft still goes out).
                await db.Rooms.Entry(room).ReloadAsync(ct);
                if (attempt >= CloseAttempts)
                {
                    return false;
                }
            }
        }
    }
}
