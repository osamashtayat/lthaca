using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Realtime;
using Ithaca.Application.Taste;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// Group rooms (api-contract.md §6, ADR-0012). BE-10: create, preview, join, get, leave, close. The mood step, start, deck,
/// votes and progress are <see cref="RoomDeckService"/>'s (BE-11); finish and the result are <see cref="RoomResultService"/>'s (BE-12). Codes like
/// <c>POP-428</c> are case-insensitive. At most <see cref="Room.MaxMembers"/> present members, enforced by their seats.
/// The host is the longest-present member, so hosting passes on when the host leaves; the last one out closes the room.
/// Events are published after the commit; a failed publish never fails the request (<see cref="IRoomEventPublisher"/>).
/// </summary>
public sealed class RoomService(
    IAppDbContext db,
    ICurrentActor current,
    RoomAccess access,
    RoomReader reader,
    ISessionManager sessions,
    RoomDeparture departure,
    TasteProfileReader tastes,
    TastePickApplier picks,
    IRoomEventPublisher events,
    TimeProvider time)
{
    /// <summary>Tries at creating a room when a concurrent request drew the same code.</summary>
    private const int CreateAttempts = 3;

    /// <summary>
    /// Tries at joining. A failed try means a concurrent join took a seat (or this user joined from another tab), so after
    /// at most <see cref="Room.MaxMembers"/> of them the room is full or the caller is in: the loop always ends in an answer.
    /// </summary>
    private const int JoinAttempts = Room.MaxMembers + 1;

    /// <summary>Tries at closing a room when a concurrent start (or a leave) changed it first (rooms carry a concurrency token).</summary>
    private const int WriteAttempts = 3;

    /// <summary>
    /// The creator is the first member, so the host, of a new lobby. Nobody is listening yet: no event. A taste room ("Blend
    /// your histories") needs a host with enough history (<c>taste.not_ready</c>, checked after the name; §12).
    /// </summary>
    public async Task<Result<RoomDto>> CreateAsync(CreateRoomRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (current.Actor is not { IsAccount: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Error.Validation("name", "Enter a room name.");
        }

        if (request.Mode == RoomMode.Taste && !await tastes.IsReadyAsync(actor.Id, ct))
        {
            return TasteErrors.NotReady; // no room
        }

        for (var attempt = 1; ; attempt++)
        {
            var now = time.GetUtcNow();
            var room = Room.Create(RoomCode.New(), request.Name, request.Mode, request.StartsAt, now);
            var host = RoomMember.ForUser(room.Id, actor.Id, seat: 1, now);
            db.Rooms.Add(room);
            db.RoomMembers.Add(host);
            try
            {
                await db.SaveChangesAsync(ct);
                return await reader.RoomDtoAsync(room.Id, host.Id, ct);
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e) && attempt < CreateAttempts)
            {
                // Another room took this code a moment ago: draw another.
                db.RoomMembers.Remove(host);
                db.Rooms.Remove(room);
            }
        }
    }

    public async Task<Result<RoomPreviewDto>> GetPreviewAsync(string code, CancellationToken ct)
    {
        if (await access.FindRoomIdAsync(code, ct) is not { } roomId)
        {
            return RoomErrors.NotFound;
        }

        var room = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => new { r.Code, r.Name, r.Mode, r.Status }).SingleAsync(ct);
        var members = await reader.MembersAsync(roomId, room.Mode, ct);
        return new RoomPreviewDto(room.Code, room.Name, members.FirstOrDefault()?.DisplayName ?? "", room.Mode, room.Status, members.Count, Room.MaxMembers);
    }

    /// <summary>
    /// Idempotent: a present member gets the room again (no event). Someone with an earlier membership of this room (a
    /// user or anonymous user, or the guest whose session names this room) comes back as that member, votes kept, without a
    /// name, also once the room is decided, to read its result (ADR-0042). Otherwise a signed-in account joins as themself
    /// (the name is ignored), an anonymous user with a name, and anyone else (no session, or a guest of another room, A1)
    /// becomes a new <see cref="Guest"/> with a session for this room only. New members join in the lobby and while swiping.
    /// </summary>
    public async Task<Result<RoomDto>> JoinAsync(string code, JoinRoomRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.FindRoomIdAsync(code, ct) is not { } roomId)
        {
            return RoomErrors.NotFound;
        }

        var room = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => new { r.Code, r.Status }).SingleAsync(ct);
        var actor = current.Actor;
        var name = request.DisplayName?.Trim(); // guests and anonymous users join with a name (ADR-0039); accounts use theirs
        Guest? guest = null;
        RoomMember member;
        for (var attempt = 1; ; attempt++)
        {
            var existing = actor is null ? null : await RoomAccess.OfActor(db.RoomMembers, roomId, actor).SingleOrDefaultAsync(ct);
            if (existing is { IsPresent: true })
            {
                return await reader.RoomDtoAsync(roomId, existing.Id, ct);
            }

            if (existing is null ? !Room.AcceptsJoinsIn(room.Status) : !Room.AcceptsReturnsIn(room.Status))
            {
                return RoomErrors.Closed;
            }

            if (await FreeSeatAsync(roomId, ct) is not { } seat)
            {
                return RoomErrors.Full;
            }

            var now = time.GetUtcNow();
            if (existing is not null)
            {
                // Back after leaving or being away (ADR-0042): the same member, so the votes and the mood answer follow.
                member = existing;
                member.Rejoin(seat, now);
            }
            else if (actor is not { IsAccount: true } && string.IsNullOrEmpty(name))
            {
                return Error.Validation("displayName", "Enter your name to join.");
            }
            else if (actor is { IsUser: true })
            {
                // An anonymous user joins like a guest, with a name, but keeps its session and solo data (ADR-0039); the
                // name is staged and saved with the membership.
                if (actor.IsAnonymous && !await sessions.StageDisplayNameAsync(actor.Id, name!, ct))
                {
                    return AuthErrors.Unauthenticated;
                }

                member = db.RoomMembers.Add(RoomMember.ForUser(roomId, actor.Id, seat, now)).Entity;
            }
            else
            {
                guest ??= db.Guests.Add(Guest.Create(name!, now)).Entity;
                member = db.RoomMembers.Add(RoomMember.ForGuest(roomId, guest.Id, seat, now)).Entity;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e) && attempt < JoinAttempts)
            {
                // Someone took this seat (or this user joined from another tab) at the same moment: look again.
                if (member == existing)
                {
                    await db.RoomMembers.Entry(member).ReloadAsync(ct);
                }
                else
                {
                    db.RoomMembers.Remove(member);
                }
            }
        }

        if (guest is not null)
        {
            await sessions.SignInGuestAsync(guest.Id, roomId, room.Code);
        }

        var dto = await reader.RoomDtoAsync(roomId, member.Id, ct);
        await events.PublishAsync(roomId, RoomEvents.MemberJoined, new MemberJoinedEvent(roomId, member.Id, dto.Me), ct);
        return dto;
    }

    public async Task<Result<RoomDto>> GetAsync(string code, CancellationToken ct)
    {
        var membership = await access.MemberAsync(code, ct);
        return membership.IsSuccess ? await reader.RoomDtoAsync(membership.Value.RoomId, membership.Value.MemberId, ct) : membership.Error;
    }

    /// <summary>
    /// The film picker in a taste room (api-contract.md §12, ADR-0029): any member, while <c>lobby</c> or <c>swiping</c>.
    /// A user's picks become likes; a guest's are kept on their membership for this room (replacing earlier ones).
    /// Publishes <c>memberReady</c> once when this makes the member ready, and answers the caller's updated
    /// <see cref="RoomMemberDto"/>.
    /// </summary>
    public async Task<Result<RoomMemberDto>> SetTasteAsync(string code, TastePicksRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var membership = await access.MemberAsync(code, ct);
        if (!membership.IsSuccess)
        {
            return membership.Error;
        }

        var (roomId, memberId, actor) = membership.Value;
        var room = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => new { r.Mode, r.Status }).SingleAsync(ct);
        if (room.Mode != RoomMode.Taste)
        {
            return RoomErrors.InvalidState;
        }

        if (!Room.AcceptsJoinsIn(room.Status))
        {
            return RoomErrors.Closed;
        }

        var resolved = await picks.ResolveAsync(request.TmdbIds, ct);
        if (!resolved.IsSuccess)
        {
            return resolved.Error;
        }

        bool wasReady;
        if (actor.IsUser)
        {
            wasReady = await tastes.IsReadyAsync(actor.Id, ct);
            await picks.StageLikesAsync(actor.Id, resolved.Value, time.GetUtcNow(), ct);
        }
        else
        {
            var member = await db.RoomMembers.SingleAsync(m => m.Id == memberId, ct);
            wasReady = member.TastePickFilmIds.Length > 0;
            member.SetTastePicks(resolved.Value);
        }

        await db.SaveChangesAsync(ct);

        var isReadyNow = !actor.IsUser || await tastes.IsReadyAsync(actor.Id, ct);
        if (!wasReady && isReadyNow)
        {
            await events.PublishAsync(roomId, RoomEvents.MemberReady, new RoomMemberEvent(roomId, memberId), ct);
        }

        return (await reader.MembersAsync(roomId, room.Mode, ct)).Single(m => m.Id == memberId);
    }

    /// <summary>
    /// The caller leaves (the host too: the next longest-present member hosts), through <see cref="RoomDeparture"/>: the
    /// last one out closes the room, otherwise the members left may now have a result; their "None of these" goes with
    /// them (ADR-0036). A guest's session ends with it (owner's rule, BE-10): coming back means joining as a new guest.
    /// </summary>
    public async Task<Result> LeaveAsync(string code, CancellationToken ct)
    {
        var membership = await access.MemberAsync(code, ct);
        if (!membership.IsSuccess)
        {
            return membership.Error;
        }

        var (roomId, memberId, actor) = membership.Value;
        await departure.LeaveAsync(roomId, memberId, ct);
        if (actor.IsGuest)
        {
            await sessions.SignOutAsync();
        }

        return Result.Success();
    }

    /// <summary>Host only. Ends the room for everyone; closing it again is still 204.</summary>
    public async Task<Result> CloseAsync(string code, CancellationToken ct)
    {
        var host = await access.HostAsync(code, ct);
        if (!host.IsSuccess)
        {
            return host.Error;
        }

        var roomId = host.Value.RoomId;
        for (var attempt = 1; ; attempt++)
        {
            var room = await db.Rooms.SingleAsync(r => r.Id == roomId, ct);
            if (!room.Close(time.GetUtcNow()))
            {
                return Result.Success(); // already closed: nothing changed, nothing to announce
            }

            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e) && attempt < WriteAttempts)
            {
                // A start (or a leave) changed the room at the same moment: read it again and decide again.
                await db.Rooms.Entry(room).ReloadAsync(ct);
            }
        }
        await events.PublishAsync(roomId, RoomEvents.RoomClosed, new RoomEvent(roomId), ct);
        await events.ClearRoomAsync(roomId, ct);
        return Result.Success();
    }

    /// <summary>
    /// "Run it back with the same friends" (ADR-0044). Host only, and the host needs an account, as creating a room does
    /// (<c>auth.forbidden</c>); a taste room's host needs enough history (<c>taste.not_ready</c>). Only a decided room:
    /// 409 <c>room.closed</c> once closed, <c>room.no_result</c> before. Makes a new lobby with this room's name and mode,
    /// the host its first member, linked to this room so its deal leaves out the films this room was shown, and publishes
    /// <c>roomRematched</c> to this room after the commit; everyone else joins the new room by its code. Idempotent: once the
    /// room was run back (also by an earlier host, or a double tap that lost the race) it answers that room's code and
    /// publishes nothing. This room keeps its result.
    /// </summary>
    public async Task<Result<RoomRematchDto>> RematchAsync(string code, CancellationToken ct)
    {
        var host = await access.HostAsync(code, ct);
        if (!host.IsSuccess)
        {
            return host.Error;
        }

        var (roomId, _, actor) = host.Value;
        if (!actor.IsAccount)
        {
            return AuthErrors.Forbidden;
        }

        var room = await db.Rooms.AsNoTracking().SingleAsync(r => r.Id == roomId, ct);
        if (room.Status == RoomStatus.Closed)
        {
            return RoomErrors.Closed;
        }

        if (room.Status != RoomStatus.Result)
        {
            return RoomErrors.NoResult;
        }

        if (await NextRoomCodeAsync(roomId, ct) is { } existing)
        {
            return new RoomRematchDto(existing);
        }

        if (room.Mode == RoomMode.Taste && !await tastes.IsReadyAsync(actor.Id, ct))
        {
            return TasteErrors.NotReady;
        }

        for (var attempt = 1; ; attempt++)
        {
            var now = time.GetUtcNow();
            var next = room.RunBack(RoomCode.New(), now)!;
            var member = RoomMember.ForUser(next.Id, actor.Id, seat: 1, now);
            db.Rooms.Add(next);
            db.RoomMembers.Add(member);
            try
            {
                await db.SaveChangesAsync(ct);
                await events.PublishAsync(roomId, RoomEvents.RoomRematched, new RoomRematchedEvent(roomId, next.Code), ct);
                return new RoomRematchDto(next.Code);
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
            {
                db.RoomMembers.Remove(member);
                db.Rooms.Remove(next);
                if (await NextRoomCodeAsync(roomId, ct) is { } won)
                {
                    return new RoomRematchDto(won); // a concurrent "Run it back" made it first
                }

                if (attempt >= CreateAttempts)
                {
                    throw;
                }

                // Another room took this code a moment ago: draw another.
            }
        }
    }

    private Task<string?> NextRoomCodeAsync(Guid roomId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().Where(r => r.PreviousRoomId == roomId).Select(r => r.Code).SingleOrDefaultAsync(ct);

    /// <summary>The lowest seat no present member holds, or null when the room is full.</summary>
    private async Task<int?> FreeSeatAsync(Guid roomId, CancellationToken ct)
    {
        var taken = await db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null).Select(m => m.Seat).ToListAsync(ct);
        return Enumerable.Range(1, Room.MaxMembers).Cast<int?>().FirstOrDefault(s => !taken.Contains(s!.Value));
    }
}
