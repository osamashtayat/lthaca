using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Realtime;
using Ithaca.Application.Taste;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// Guest upgrade (ADR-0012, ADR-0029, api-contract.md §4): a guest who registers or signs in keeps their place in the room;
/// their membership (and so their votes, BE-11) moves to the user, and any taste-room picks they made become likes in the
/// user's library (in both branches below). A collaborator of <see cref="SignInCompletion"/>; it saves only when there is a
/// guest membership to move or end. If the user is already present in that room, their own membership wins and the guest's
/// ends—evicting the guest's hub connections, announcing <c>memberLeft</c> and letting <see cref="RoomReferee"/> decide the
/// room if a result is now due. A user's earlier, already-left membership of that room gives way to the guest's (it is
/// removed), so the room keeps one row per user.
/// </summary>
public sealed class GuestUpgrade(
    IAppDbContext db,
    RoomAccess access,
    RoomReferee referee,
    TastePickApplier picks,
    IRoomEventPublisher events,
    TimeProvider time)
{
    /// <summary>Moves or ends a guest's room membership, committing and publishing room side effects when applicable.</summary>
    public async Task ApplyAsync(Actor? previous, Guid userId, CancellationToken ct)
    {
        if (previous is not { IsGuest: true, RoomId: { } roomId })
        {
            return;
        }

        var guestMember = await RoomAccess.OfActor(db.RoomMembers, roomId, previous).SingleOrDefaultAsync(m => m.LeftAt == null, ct);
        if (guestMember is null)
        {
            return;
        }

        var now = time.GetUtcNow();
        if (guestMember.TastePickFilmIds.Length > 0)
        {
            var picked = guestMember.TastePickFilmIds;
            var existingFilmIds = await db.Films.AsNoTracking()
                .Where(f => picked.Contains(f.Id))
                .Select(f => f.Id)
                .ToListAsync(ct);
            await picks.StageLikesAsync(userId, existingFilmIds, now, ct);
            guestMember.ClearTastePicks();
        }

        var userMember = await db.RoomMembers.SingleOrDefaultAsync(m => m.RoomId == roomId && m.UserId == userId, ct);
        if (userMember is { IsPresent: true })
        {
            guestMember.Leave(now);
            await db.SaveChangesAsync(ct);

            await events.RemoveMemberAsync(roomId, guestMember.Id, ct);
            var newHostMemberId = await access.FindHostIdAsync(roomId, ct);
            await events.PublishAsync(roomId, RoomEvents.MemberLeft, new MemberLeftEvent(roomId, guestMember.Id, newHostMemberId), ct);
            await referee.DecideIfDueAsync(roomId, ct);
            return;
        }

        if (userMember is not null)
        {
            db.RoomMembers.Remove(userMember);
        }

        guestMember.TransferToUser(userId);
        await db.SaveChangesAsync(ct);
    }
}
