using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Taste;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// How a room reads to its members: the <see cref="RoomDto"/>, its present members (host first, with readiness) and its
/// shared deck. A collaborator of <see cref="RoomService"/> and <see cref="RoomDeckService"/>, not a use-case service.
/// </summary>
public sealed class RoomReader(IAppDbContext db, TasteProfileReader tastes)
{
    /// <summary>
    /// The readiness rule (ADR-0029): in a mood room a member is ready once they answered the mood step; in a taste room
    /// a user who meets A16 or a guest who picked films in this room; in just-swipe rooms everyone is ready.
    /// </summary>
    public static bool IsReady(RoomMode mode, bool answeredMood, bool tasteReady) => mode switch
    {
        RoomMode.Mood => answeredMood,
        RoomMode.Taste => tasteReady,
        _ => true,
    };

    /// <summary>The cards of the room's shared deck (none before the host starts).</summary>
    public IQueryable<DeckItem> DeckItemsOf(Guid roomId) =>
        db.DeckItems.AsNoTracking().Where(i => db.Decks.Any(d => d.Id == i.DeckId && d.RoomId == roomId));

    /// <summary>The code of the room that runs this one back (ADR-0044), or null.</summary>
    public Task<string?> NextRoomCodeAsync(Guid roomId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().Where(r => r.PreviousRoomId == roomId).Select(r => r.Code).SingleOrDefaultAsync(ct);

    /// <summary>The room's shared deck, or <see cref="Guid.Empty"/> before the host starts.</summary>
    public Task<Guid> DeckIdAsync(Guid roomId, CancellationToken ct) =>
        db.Decks.AsNoTracking().Where(d => d.RoomId == roomId).Select(d => d.Id).SingleOrDefaultAsync(ct);

    /// <summary>Present members, host first, with their names (a user's from the account, a guest's from the join).</summary>
    public async Task<List<RoomMemberDto>> MembersAsync(Guid roomId, RoomMode mode, CancellationToken ct)
    {
        var users = db.Users;
        var guests = db.Guests.AsNoTracking();
        var moods = db.MoodQueries.AsNoTracking();
        var userFilms = db.UserFilms.AsNoTracking();
        var signalsNeeded = tastes.SignalsNeeded;
        var rows = await RoomAccess.InHostOrder(db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null))
            .Select(m => new
            {
                m.Id,
                // An anonymous user's membership shows as a guest's (ADR-0039).
                IsUser = m.UserId != null && users.Any(u => u.Id == m.UserId && !u.IsAnonymous),
                m.JoinedAt,
                AnsweredMood = moods.Any(q => q.RoomMemberId == m.Id),
                TasteReady = m.UserId != null
                    ? userFilms.Where(u => u.UserId == m.UserId).Where(TasteProfile.IsPositiveSignal).Count() >= signalsNeeded
                    : m.TastePickFilmIds.Length > 0,
                Name = m.UserId != null
                    ? users.Where(u => u.Id == m.UserId).Select(u => u.DisplayName).FirstOrDefault()
                    : guests.Where(g => g.Id == m.GuestId).Select(g => g.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return rows
            .Select((m, i) => new RoomMemberDto(
                m.Id, m.Name ?? "", m.IsUser ? RoomMemberKind.User : RoomMemberKind.Guest, IsHost: i == 0, IsReady(mode, m.AnsweredMood, m.TasteReady), m.JoinedAt))
            .ToList();
    }

    public async Task<RoomDto> RoomDtoAsync(Guid roomId, Guid memberId, CancellationToken ct)
    {
        var room = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId)
            .Select(r => new { r.Id, r.Code, r.Name, r.Mode, r.Status, r.StartsAt, r.CreatedAt })
            .SingleAsync(ct);
        var members = await MembersAsync(roomId, room.Mode, ct);
        var deckSize = await DeckItemsOf(roomId).CountAsync(ct);
        return new RoomDto(
            room.Id, room.Code, room.Name, room.Mode, room.Status, room.StartsAt, room.CreatedAt, deckSize, Room.MaxMembers,
            members.Single(m => m.Id == memberId), members);
    }
}
