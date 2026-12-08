using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// A room's result (api-contract.md §6, BE-12): the host's <c>finish</c> and reading the result. Votes and leaving decide a
/// room on their own through <see cref="RoomReferee"/>. The picks name who said yes and who has seen it, and only count
/// the noes (A7), counting only the votes the decision saw (<see cref="Room.ResultVotes"/>). Each pick carries the reason
/// the <see cref="RoomPickExplainer"/> wrote once for the room (BE-13). A close call's recommended films follow its deck
/// picks, without votes (ADR-0034).
/// </summary>
public sealed class RoomResultService(IAppDbContext db, RoomAccess access, RoomReader reader, RoomReferee referee, RoomPickExplainer explainer)
{
    /// <summary>
    /// Host only. While swiping: decides now (the match if there is one, else the best compromise). Once decided: the same
    /// result again. In the lobby or once closed: <c>room.invalid_state</c>. It never waits for the AI: the reasons come
    /// with the stored ones, or null until the first read of the result writes them (owner, 2026-11-16).
    /// </summary>
    public async Task<Result<RoomResultDto>> FinishAsync(string code, CancellationToken ct)
    {
        var host = await access.HostAsync(code, ct);
        if (!host.IsSuccess)
        {
            return host.Error;
        }

        var roomId = host.Value.RoomId;
        if (await StatusAsync(roomId, ct) == RoomStatus.Swiping)
        {
            await referee.DecideNowAsync(roomId, ct);
        }

        // Decided here, by a concurrent vote, or earlier; a room closed meanwhile (or in the lobby) has nothing to show.
        return await StatusAsync(roomId, ct) == RoomStatus.Result && await ResultAsync(roomId, explain: false, ct) is { } result
            ? result
            : RoomErrors.InvalidState;
    }

    /// <summary>Any member, once the room is decided (also after it was closed); before that <c>room.no_result</c>.</summary>
    public async Task<Result<RoomResultDto>> GetResultAsync(string code, CancellationToken ct)
    {
        var membership = await access.MemberAsync(code, ct);
        if (!membership.IsSuccess)
        {
            return membership.Error;
        }

        return await ResultAsync(membership.Value.RoomId, explain: true, ct) is { } result ? result : RoomErrors.NoResult;
    }

    private Task<RoomStatus> StatusAsync(Guid roomId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => r.Status).SingleAsync(ct);

    /// <summary>
    /// The stored result with each pick's film and votes, or null when the room isn't decided. With
    /// <paramref name="explain"/>, missing reasons are written now (<see cref="RoomPickExplainer"/>); without, they stay null.
    /// </summary>
    private async Task<RoomResultDto?> ResultAsync(Guid roomId, bool explain, CancellationToken ct)
    {
        var room = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId)
            .Select(r => new { r.Status, r.ResultKind, r.DecidedAt, r.ResultPicks, r.ResultRecommendations, r.ResultMembers, r.ResultVotes, r.ResultReasons })
            .SingleAsync(ct);
        if (room is not { ResultKind: { } kind, DecidedAt: { } decidedAt })
        {
            return null;
        }

        var picks = room.ResultPicks;
        var members = room.ResultMembers;
        var counted = room.ResultVotes;
        var filmOf = await db.DeckItems.AsNoTracking()
            .Where(i => picks.Contains(i.Id))
            .Join(db.Films, i => i.FilmId, f => f.Id, (i, f) => new { i.Id, f.TmdbId })
            .ToDictionaryAsync(x => x.Id, x => x.TmdbId, ct);
        var recommendedIds = room.ResultRecommendations;
        var recommended = await db.Films.AsNoTracking()
            .Where(f => recommendedIds.Contains(f.Id))
            .Select(f => new { f.Id, f.TmdbId })
            .ToDictionaryAsync(x => x.Id, x => x.TmdbId, ct);
        var tmdbIds = filmOf.Values.Concat(recommended.Values).ToList();
        var films = await db.Films.AsNoTracking().Where(f => tmdbIds.Contains(f.TmdbId)).Select(FilmProjections.Summary).ToDictionaryAsync(f => f.TmdbId, ct);
        var votes = await db.Votes.AsNoTracking()
            .Where(v => counted.Contains(v.Id))
            .OrderBy(v => v.CreatedAt).ThenBy(v => v.Id)
            .Select(v => new { v.DeckItemId, v.RoomMemberId, v.Direction })
            .ToListAsync(ct);

        var dtos = picks
            .Select((itemId, i) =>
            {
                var on = votes.Where(v => v.DeckItemId == itemId).ToList();
                var yes = on.Where(v => v.Direction == SwipeDirection.Right).Select(v => v.RoomMemberId).ToList();
                var seen = on.Where(v => v.Direction == SwipeDirection.Up).Select(v => v.RoomMemberId).ToList();
                var noCount = on.Count(v => v.Direction == SwipeDirection.Left);
                return new RoomPickDto(i + 1, films[filmOf[itemId]], yes.Count, noCount, yes, seen, null, RoomPickSource.Deck);
            })
            .ToList();
        dtos.AddRange(recommendedIds
            .Select(filmId => recommended.TryGetValue(filmId, out var tmdbId) && films.TryGetValue(tmdbId, out var film) ? film : null)
            .Select((film, i) => film is null ? null : new RoomPickDto(picks.Length + i + 1, film, 0, 0, [], [], null, RoomPickSource.Recommended))
            .OfType<RoomPickDto>()); // the purge keeps them (ADR-0019); a missing one is skipped, never a 500
        // Stored reasons align with every pick the room kept; if a recommended film went missing they can't be matched.
        var complete = dtos.Count == picks.Length + recommendedIds.Length;
        IReadOnlyList<string?> reasons = complete && room.ResultReasons is { } stored ? stored : new string?[dtos.Count];
        if (explain && complete && room.ResultReasons is null)
        {
            reasons = await explainer.ReasonsAsync(roomId, kind, members.Length, dtos, ct);
        }

        var canExtend = RoomResultRules.CanExtend(room.Status, kind, await reader.DeckItemsOf(roomId).CountAsync(ct));
        return new RoomResultDto(kind, dtos.Select((p, i) => p with { Reason = reasons[i] }).ToList(), members.Length, decidedAt, canExtend);
    }
}
