using Ithaca.Application.Common;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Rooms;

/// <summary>
/// Away members leave (ADR-0042): a present member of a <c>lobby</c> or <c>swiping</c> room with no live hub connection for
/// <see cref="RoomPresenceOptions.AwayAfter"/> leaves through <see cref="RoomDeparture"/>, like a tap on Leave but without
/// signing out, so they can come back into the same membership (<see cref="RoomService.JoinAsync"/>). Called by the
/// sweep job. Away since:
/// <list type="bullet">
/// <item>their last connection closed during this stay in the room (after their <c>JoinedAt</c>);</item>
/// <item>or, for someone already in the room when this instance started (its registry starts empty), the start, so
/// everyone gets the full time to reconnect after a restart;</item>
/// <item>otherwise never: a member who joined since and never connected keeps working over HTTP.</item>
/// </list>
/// A decided room keeps its members, so they can still read the result. The sweep job asks for the away members
/// (<see cref="FindAwayAsync"/>) and makes each leave (<see cref="LeaveAwayAsync"/>) in its own scope, so one failing leave
/// doesn't stop the others. A member who reconnects between the two still leaves; they can come back (accepted).
/// </summary>
public sealed class RoomPresenceService(
    IAppDbContext db,
    IRoomPresence presence,
    RoomDeparture departure,
    IOptions<RoomPresenceOptions> options,
    TimeProvider time)
{
    /// <summary>The present members of <c>lobby</c> and <c>swiping</c> rooms who are away now.</summary>
    public async Task<IReadOnlyList<RoomHubMembership>> FindAwayAsync(CancellationToken ct)
    {
        var cutoff = time.GetUtcNow() - options.Value.AwayAfter;
        var present = await db.RoomMembers.AsNoTracking()
            .Where(m => m.LeftAt == null)
            .Join(
                db.Rooms.Where(r => r.Status == RoomStatus.Lobby || r.Status == RoomStatus.Swiping),
                m => m.RoomId,
                r => r.Id,
                (m, _) => new { m.Id, m.RoomId, m.JoinedAt })
            .ToListAsync(ct);
        return [.. present.Where(m => AwaySince(m.RoomId, m.Id, m.JoinedAt) <= cutoff).Select(m => new RoomHubMembership(m.RoomId, m.Id))];
    }

    /// <summary>The away member leaves, without signing out (ADR-0042). False when they had already left.</summary>
    public Task<bool> LeaveAwayAsync(RoomHubMembership member, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(member);
        return departure.LeaveAsync(member.RoomId, member.MemberId, ct);
    }

    /// <summary>When the member went away, or null while connected (or never seen, see the class remarks).</summary>
    private DateTimeOffset? AwaySince(Guid roomId, Guid memberId, DateTimeOffset joinedAt)
    {
        var now = presence.PresenceOf(roomId, memberId);
        if (now.Connected)
        {
            return null;
        }

        if (now.LastDisconnectedAt is { } disconnected && disconnected >= joinedAt)
        {
            return disconnected;
        }

        return joinedAt < presence.TrackingSince ? presence.TrackingSince : null;
    }
}
