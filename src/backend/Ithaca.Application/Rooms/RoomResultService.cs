using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// A room's result (api-contract.md §6, BE-12): the host's <c>finish</c> and reading the result. Votes and leaving decide a
/// room on their own through <see cref="RoomReferee"/>. The picks name who said yes and who has seen it, and only count
/// the noes (A7), counting only the votes the decision saw (<see cref="Room.ResultVotes"/>). Each pick carries the reason
/// the <see cref="RoomPickExplainer"/> wrote once for the room (BE-13). A close call's recommended films follow its deck
/// picks, without votes (ADR-0034). A taste room's blend takes "None of these" and the host's refresh (ADR-0036).
/// </summary>
public sealed class RoomResultService(
    IAppDbContext db, RoomAccess access, RoomReader reader, RoomReferee referee, RoomPickExplainer explainer, RoomDealer dealer,
    RoomRejections rejections, IRoomEventPublisher events, TimeProvider time)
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

        var (roomId, memberId, _) = host.Value;
        if (await StatusAsync(roomId, ct) == RoomStatus.Swiping)
        {
            await referee.DecideNowAsync(roomId, ct);
        }

        // Decided here, by a concurrent vote, or earlier; a room closed meanwhile (or in the lobby) has nothing to show.
        return await StatusAsync(roomId, ct) == RoomStatus.Result && await ResultAsync(roomId, memberId, explain: false, ct) is { } result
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

        return await ResultAsync(membership.Value.RoomId, membership.Value.MemberId, explain: true, ct) is { } result ? result : RoomErrors.NoResult;
    }

    /// <summary>
    /// "None of these" on a taste room's blend result (ADR-0036): any present member, guests too, for the current round;
    /// idempotent (a repeat changes and publishes nothing). 409 <c>room.closed</c> once closed, else <c>room.no_result</c>
    /// unless the result is a blend. Publishes <c>resultRejected</c> after the commit.
    /// </summary>
    public async Task<Result> RejectAsync(string code, CancellationToken ct)
    {
        var target = await BlendTargetAsync(code, ct);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var (roomId, memberId, round) = target.Value;
        if (await rejections.HasRejectedAsync(roomId, memberId, round, ct))
        {
            return Result.Success();
        }

        db.RoomResultRejections.Add(RoomResultRejection.Create(roomId, memberId, round, time.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
        {
            // The only key a new rejection can hit is its own: a concurrent request (a double tap) stored it first.
            if (!await rejections.HasRejectedAsync(roomId, memberId, round, ct))
            {
                throw;
            }

            return Result.Success();
        }

        await rejections.PublishAsync(roomId, ct);
        return Result.Success();
    }

    /// <summary>Takes back the caller's "None of these" (ADR-0036); idempotent, same errors as <see cref="RejectAsync"/>.</summary>
    public async Task<Result> WithdrawRejectionAsync(string code, CancellationToken ct)
    {
        var target = await BlendTargetAsync(code, ct);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var (roomId, memberId, round) = target.Value;
        var rejection = await db.RoomResultRejections.SingleOrDefaultAsync(r => r.RoomId == roomId && r.RoomMemberId == memberId && r.Round == round, ct);
        if (rejection is null)
        {
            return Result.Success();
        }

        db.RoomResultRejections.Remove(rejection);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
        {
            return Result.Success(); // a concurrent take-back (or a refresh) removed it first: nothing changed here
        }

        await rejections.PublishAsync(roomId, ct);
        return Result.Success();
    }

    /// <summary>
    /// Host only (ADR-0036): 3 new films from the same pooled taste (<see cref="RoomDealer.BlendAsync"/>), never one the room
    /// was shown in any round; a new round with no rejections, <c>memberCount</c> and <c>decidedAt</c> taken anew; publishes
    /// <c>roomMatched</c> after the commit. 409 <c>room.closed</c>, <c>room.no_result</c> (not a blend),
    /// <c>room.refresh_not_allowed</c> below the threshold (<see cref="RoomResultRules.CanRefresh"/>), <c>room.no_more_films</c>
    /// when nothing is left (the result stays). A refresh racing another refresh or a close loses on the room's concurrency
    /// token and answers what the winner left: <c>room.closed</c> or <c>room.refresh_not_allowed</c>. A member leaving between
    /// the threshold check and the commit doesn't touch the room's row, so that narrow race isn't guarded (accepted, like
    /// ADR-0036's late rejection).
    /// </summary>
    public async Task<Result<RoomResultDto>> RefreshAsync(string code, CancellationToken ct)
    {
        var host = await access.HostAsync(code, ct);
        if (!host.IsSuccess)
        {
            return host.Error;
        }

        var (roomId, memberId, _) = host.Value;
        var room = await db.Rooms.SingleAsync(r => r.Id == roomId, ct);
        if (CheckBlend(room.Status, room.ResultKind) is { } error)
        {
            return error;
        }

        var (rejects, present) = await rejections.CountAsync(roomId, room.ResultRound, ct);
        if (!RoomResultRules.CanRefresh(room.Status, room.ResultKind, rejects, present))
        {
            return RoomErrors.RefreshNotAllowed;
        }

        var picks = await dealer.BlendAsync(roomId, [.. room.ResultShownFilms.Union(room.ResultRecommendations)], ct);
        if (picks.Count == 0)
        {
            return RoomErrors.NoMoreFilms;
        }

        var members = await db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null).Select(m => m.Id).ToListAsync(ct);
        var previousRound = room.ResultRound;
        if (!room.Refresh(picks, members, time.GetUtcNow()))
        {
            return RoomErrors.NoResult;
        }

        db.RoomResultRejections.RemoveRange(await db.RoomResultRejections.Where(r => r.RoomId == roomId && r.Round <= previousRound).ToListAsync(ct));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
        {
            return await StatusAsync(roomId, ct) == RoomStatus.Closed ? RoomErrors.Closed : RoomErrors.RefreshNotAllowed;
        }

        var first = picks[0].FilmId;
        var tmdbId = await db.Films.Where(f => f.Id == first).Select(f => (int?)f.TmdbId).SingleOrDefaultAsync(ct);
        await events.PublishAsync(roomId, RoomEvents.RoomMatched, new RoomMatchedEvent(roomId, tmdbId), ct);
        return await ResultAsync(roomId, memberId, explain: false, ct) is { } result ? result : RoomErrors.NoResult;
    }

    /// <summary>
    /// "We're watching this" (ADR-0044): the host names one of the result's films (any kind of result) as the one the group
    /// is watching; changing it is allowed. Idempotent: the same film again changes and publishes nothing; a change
    /// publishes <c>roomWatching</c> after the commit. 409 <c>room.closed</c> once closed, <c>room.no_result</c> before the
    /// room is decided; 400 <c>validation</c> (<c>tmdbId</c>) for a film that isn't one of the result's. Nobody's library
    /// changes: each member saves it to their own watchlist (owner, 2026-12-15).
    /// </summary>
    public async Task<Result<RoomResultDto>> WatchAsync(string code, WatchingRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var host = await access.HostAsync(code, ct);
        if (!host.IsSuccess)
        {
            return host.Error;
        }

        var (roomId, memberId, _) = host.Value;
        var room = await db.Rooms.SingleAsync(r => r.Id == roomId, ct);
        if (room.Status == RoomStatus.Closed)
        {
            return RoomErrors.Closed;
        }

        if (room.Status != RoomStatus.Result)
        {
            return RoomErrors.NoResult;
        }

        var picks = room.ResultPicks;
        var deckFilms = await db.DeckItems.AsNoTracking().Where(i => picks.Contains(i.Id)).Select(i => i.FilmId).ToListAsync(ct);
        var candidates = deckFilms.Concat(room.ResultRecommendations).ToList();
        var filmId = await db.Films.AsNoTracking()
            .Where(f => f.TmdbId == request.TmdbId && candidates.Contains(f.Id))
            .Select(f => (Guid?)f.Id)
            .SingleOrDefaultAsync(ct);
        if (filmId is not { } watched)
        {
            return Error.Validation("tmdbId", "Pick one of this room's films.");
        }

        if (room.Watch(watched))
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
            {
                // An extend, a refresh or a close changed the room at the same moment: what it left decides the answer.
                return await StatusAsync(roomId, ct) == RoomStatus.Closed ? RoomErrors.Closed : RoomErrors.NoResult;
            }

            await events.PublishAsync(roomId, RoomEvents.RoomWatching, new RoomWatchingEvent(roomId, request.TmdbId), ct);
        }

        return await ResultAsync(roomId, memberId, explain: false, ct) is { } result ? result : RoomErrors.NoResult;
    }

    /// <summary>The caller's present membership of a room whose result is a blend, with its current round.</summary>
    private async Task<Result<(Guid RoomId, Guid MemberId, int Round)>> BlendTargetAsync(string code, CancellationToken ct)
    {
        var membership = await access.MemberAsync(code, ct);
        if (!membership.IsSuccess)
        {
            return membership.Error;
        }

        var (roomId, memberId, _) = membership.Value;
        var room = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => new { r.Status, r.ResultKind, r.ResultRound }).SingleAsync(ct);
        return CheckBlend(room.Status, room.ResultKind) is { } error ? error : (roomId, memberId, room.ResultRound);
    }

    /// <summary>The contract's check order (§6): closed first, then "not a blend".</summary>
    private static Error? CheckBlend(RoomStatus status, RoomResultKind? kind) =>
        status == RoomStatus.Closed ? RoomErrors.Closed : kind == RoomResultKind.Blend ? null : RoomErrors.NoResult;

    /// <summary>The film the group is watching and the room that runs this one back (ADR-0044), each null until set.</summary>
    private async Task<(int? WatchingTmdbId, string? NextRoomCode)> NextStepsAsync(Guid roomId, CancellationToken ct)
    {
        var watching = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId && r.WatchingFilmId != null)
            .Join(db.Films, r => r.WatchingFilmId, f => (Guid?)f.Id, (r, f) => (int?)f.TmdbId)
            .SingleOrDefaultAsync(ct);
        var next = await db.Rooms.AsNoTracking().Where(r => r.PreviousRoomId == roomId).Select(r => r.Code).SingleOrDefaultAsync(ct);
        return (watching, next);
    }

    private Task<RoomStatus> StatusAsync(Guid roomId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => r.Status).SingleAsync(ct);

    /// <summary>
    /// A taste room's stored blend (ADR-0035): its films with their match and pooled films, no votes, no AI reason; never
    /// extended. A film gone from the catalog is skipped (the purge keeps them, ADR-0019), never a 500.
    /// </summary>
    private async Task<RoomResultDto> BlendAsync(Guid roomId, Guid memberId, DateTimeOffset decidedAt, int memberCount, CancellationToken ct)
    {
        var blend = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId)
            .Select(r => new { r.Status, r.ResultRecommendations, r.ResultMatches, r.ResultBecause, r.ResultRound })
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

        var (rejects, present) = await rejections.CountAsync(roomId, blend.ResultRound, ct);
        var (watching, next) = await NextStepsAsync(roomId, ct);
        return new RoomResultDto(
            RoomResultKind.Blend, picks, memberCount, decidedAt, CanExtend: false, blend.ResultRound, rejects,
            RoomResultRules.CanRefresh(blend.Status, RoomResultKind.Blend, rejects, present),
            await rejections.HasRejectedAsync(roomId, memberId, blend.ResultRound, ct), watching, next);
    }

    /// <summary>
    /// The stored result with each pick's film and votes, or null when the room isn't decided. With
    /// <paramref name="explain"/>, missing reasons are written now (<see cref="RoomPickExplainer"/>); without, they stay null.
    /// </summary>
    private async Task<RoomResultDto?> ResultAsync(Guid roomId, Guid memberId, bool explain, CancellationToken ct)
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
            return await BlendAsync(roomId, memberId, decidedAt, room.ResultMembers.Length, ct);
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
        var (watching, next) = await NextStepsAsync(roomId, ct);
        return new RoomResultDto(
            kind, dtos.Select((p, i) => p with { Reason = reasons[i] }).ToList(), members.Length, decidedAt, canExtend,
            Round: 1, RejectCount: 0, CanRefresh: false, MeRejected: false, watching, next); // refresh is blend-only (ADR-0036)
    }
}
