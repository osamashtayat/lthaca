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

    /// <summary>
    /// "None of these" on a taste room's blend result (ADR-0036): any present member, guests too, for the current round;
    /// idempotent. 409 <c>room.closed</c> once closed, else <c>room.no_result</c> unless the result is a blend. Publishes
    /// <c>resultRejected</c>. Contract stub (BE-28a); BE-28 builds it.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = ContractStub.Justification)]
    public Task<Result> RejectAsync(string code, CancellationToken ct) => ContractStub.Command();

    /// <summary>Takes back the caller's "None of these" (ADR-0036); idempotent, same errors as <see cref="RejectAsync"/>. Contract stub (BE-28a).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = ContractStub.Justification)]
    public Task<Result> WithdrawRejectionAsync(string code, CancellationToken ct) => ContractStub.Command();

    /// <summary>
    /// Host only (ADR-0036): 3 new films from the same pooled taste, never one the room was shown in any round; a new round
    /// with no rejections; publishes <c>roomMatched</c>. 409 <c>room.refresh_not_allowed</c> below the threshold
    /// (<c>RoomResultRules.CanRefresh</c>), <c>room.no_more_films</c> when nothing is left. Contract stub (BE-28a); BE-28 builds it.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = ContractStub.Justification)]
    public Task<Result<RoomResultDto>> RefreshAsync(string code, CancellationToken ct) => ContractStub.Of<RoomResultDto>();

    private Task<RoomStatus> StatusAsync(Guid roomId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => r.Status).SingleAsync(ct);

    /// <summary>
    /// A taste room's stored blend (ADR-0035): its films with their match and pooled films, no votes, no AI reason; never
    /// extended. A film gone from the catalog is skipped (the purge keeps them, ADR-0019), never a 500.
    /// </summary>
    private async Task<RoomResultDto> BlendAsync(Guid roomId, DateTimeOffset decidedAt, int memberCount, CancellationToken ct)
    {
        var blend = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId)
            .Select(r => new { r.ResultRecommendations, r.ResultMatches, r.ResultBecause })
            .SingleAsync(ct);
        var filmIds = blend.ResultRecommendations;
        var tmdbOf = await db.Films.AsNoTracking().Where(f => filmIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.TmdbId, ct);
        var tmdbIds = tmdbOf.Values.Concat(blend.ResultBecause.Where(id => id > 0)).Distinct().ToList();
        var films = await db.Films.AsNoTracking().Where(f => tmdbIds.Contains(f.TmdbId)).Select(FilmProjections.Summary).ToDictionaryAsync(f => f.TmdbId, ct);

        var picks = new List<RoomPickDto>();
        for (var i = 0; i < filmIds.Length; i++)
        {
            if (!tmdbOf.TryGetValue(filmIds[i], out var tmdbId) || !films.TryGetValue(tmdbId, out var film))
            {
                continue;
            }

            var because = blend.ResultBecause
                .Skip(i * RoomResultRules.MaxBlendBecause).Take(RoomResultRules.MaxBlendBecause)
                .Where(id => id > 0 && films.ContainsKey(id))
                .Select(id => films[id])
                .ToList();
            picks.Add(new RoomPickDto(picks.Count + 1, film, 0, 0, [], [], null, RoomPickSource.Recommended, blend.ResultMatches[i], because));
        }

        // Round, rejections and refresh: defaults until BE-28 builds them (contract BE-28a, ADR-0036).
        return new RoomResultDto(RoomResultKind.Blend, picks, memberCount, decidedAt, CanExtend: false, Round: 1, RejectCount: 0, CanRefresh: false, MeRejected: false);
    }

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

        if (kind == RoomResultKind.Blend)
        {
            return await BlendAsync(roomId, decidedAt, room.ResultMembers.Length, ct);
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
                return new RoomPickDto(i + 1, films[filmOf[itemId]], yes.Count, noCount, yes, seen, null, RoomPickSource.Deck, null, []);
            })
            .ToList();
        dtos.AddRange(recommendedIds
            .Select(filmId => recommended.TryGetValue(filmId, out var tmdbId) && films.TryGetValue(tmdbId, out var film) ? film : null)
            .OfType<FilmSummaryDto>()
            .Select((film, i) => new RoomPickDto(picks.Length + i + 1, film, 0, 0, [], [], null, RoomPickSource.Recommended, null, []))); // the purge keeps them (ADR-0019); a missing one is skipped, never a 500
        // Stored reasons align with every pick the room kept; if a recommended film went missing they can't be matched.
        var complete = dtos.Count == picks.Length + recommendedIds.Length;
        IReadOnlyList<string?> reasons = complete && room.ResultReasons is { } stored ? stored : new string?[dtos.Count];
        if (explain && complete && room.ResultReasons is null)
        {
            reasons = await explainer.ReasonsAsync(roomId, kind, decidedAt, members.Length, dtos, ct);
        }

        var canExtend = RoomResultRules.CanExtend(room.Status, kind, await reader.DeckItemsOf(roomId).CountAsync(ct));
        return new RoomResultDto(
            kind, dtos.Select((p, i) => p with { Reason = reasons[i] }).ToList(), members.Length, decidedAt, canExtend,
            Round: 1, RejectCount: 0, CanRefresh: false, MeRejected: false); // refresh is blend-only (ADR-0036)
    }
}
