using Ithaca.Application.Common;
using Ithaca.Application.Realtime;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// "None of these" on a taste room's blend as the room counts it (ADR-0036): a collaborator of <see cref="RoomResultService"/>
/// and <see cref="RoomService"/> (leave), not a use-case service. Only present members' rejections for the room's current
/// round count, and so does only the room's present size.
/// </summary>
public sealed class RoomRejections(IAppDbContext db, IRoomEventPublisher events)
{
    /// <summary>Rejections this round from present members, and how many members are present.</summary>
    public async Task<(int Rejects, int Present)> CountAsync(Guid roomId, int round, CancellationToken ct)
    {
        var present = db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null);
        var rejects = await db.RoomResultRejections.AsNoTracking()
            .CountAsync(r => r.RoomId == roomId && r.Round == round && present.Any(m => m.Id == r.RoomMemberId), ct);
        return (rejects, await present.CountAsync(ct));
    }

    public Task<bool> HasRejectedAsync(Guid roomId, Guid memberId, int round, CancellationToken ct) =>
        db.RoomResultRejections.AsNoTracking().AnyAsync(r => r.RoomId == roomId && r.RoomMemberId == memberId && r.Round == round, ct);

    /// <summary>Publishes <c>resultRejected</c> with the room's counts as committed now; call it after the commit.</summary>
    public async Task PublishAsync(Guid roomId, CancellationToken ct)
    {
        var round = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => r.ResultRound).SingleAsync(ct);
        var (rejects, present) = await CountAsync(roomId, round, ct);
        await events.PublishAsync(roomId, RoomEvents.ResultRejected, new ResultRejectedEvent(roomId, rejects, present), ct);
    }

    /// <summary>
    /// A leaver's rejections go with them (ADR-0036), after the leave's own commit: idempotent, so a concurrent take-back or
    /// refresh can't fail the leave. True when one was removed (the room's counts changed).
    /// </summary>
    public async Task<bool> DropAsync(Guid memberId, CancellationToken ct) =>
        await db.RoomResultRejections.Where(r => r.RoomMemberId == memberId).ExecuteDeleteAsync(ct) > 0;
}
