using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Taste;

/// <summary>
/// The caller's taste (api-contract.md §12, BE-14): readiness for By taste, the taste receipt, recommendations and
/// dismissals (ADR-0033, BE-25). Users only (guests have no
/// library, ADR-0012). The server decides readiness; the screen only shows it.
/// </summary>
public sealed class TasteService(
    IAppDbContext db, ICurrentActor current, TasteProfileReader profiles, TasteFinder finder, TastePickApplier picks, TimeProvider time)
{
    /// <summary>Most recent solo swipes read for <c>notForYou</c>.</summary>
    private const int SwipeLimit = 500;

    public async Task<Result<TasteDto>> GetAsync(CancellationToken ct)
    {
        if (current.Actor is not { IsUser: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        var userId = actor.Id;
        var signalCount = await profiles.SignalCountAsync(userId, ct);
        var loggedCount = await db.UserFilms.CountAsync(u => u.UserId == userId && (u.Seen || u.RatingHalfStars != null), ct);
        if (!profiles.IsReady(signalCount))
        {
            return new TasteDto(false, signalCount, profiles.SignalsNeeded, loggedCount, [], []);
        }

        var library = db.UserFilms.AsNoTracking().Where(u => u.UserId == userId);
        var liked = await library
            .Where(TasteProfile.IsPositiveSignal)
            .Join(db.Films, u => u.FilmId, f => f.Id, (u, f) => f.Genres)
            .ToListAsync(ct);
        var lowRated = await library
            .Where(u => !u.Liked && u.RatingHalfStars <= TasteProfile.LowRatingHalfStars)
            .Join(db.Films, u => u.FilmId, f => f.Id, (u, f) => f.Genres)
            .ToListAsync(ct);
        var swipedDown = await (
                from d in db.Decks.AsNoTracking()
                where d.UserId == userId
                join i in db.DeckItems.AsNoTracking() on d.Id equals i.DeckId
                join s in db.Swipes.AsNoTracking() on i.Id equals s.DeckItemId
                where s.Direction == SwipeDirection.Left || (s.Direction == SwipeDirection.Up && s.SeenVerdict == SeenVerdict.NotForMe)
                join f in db.Films.AsNoTracking() on i.FilmId equals f.Id
                orderby s.CreatedAt descending
                select new { f.Id, f.Genres })
            .Take(SwipeLimit)
            .ToListAsync(ct);

        IReadOnlyList<IReadOnlyList<string>> likedGenres = liked;
        var turnedDown = lowRated.Concat(swipedDown.DistinctBy(s => s.Id).Select(s => s.Genres)).ToList<IReadOnlyList<string>>();
        var top = TasteReceipt.TopGenres(likedGenres);
        return new TasteDto(true, signalCount, profiles.SignalsNeeded, loggedCount, top, TasteReceipt.NotForYou(likedGenres, turnedDown, top));
    }

    /// <summary>
    /// The <paramref name="limit"/> films nearest to the caller's taste, best first (api-contract.md §12, ADR-0033), found by
    /// <see cref="TasteFinder"/>, never one the caller has seen, liked, rated or dismissed. 401 for guests, 422 <c>taste.not_ready</c> below the threshold.
    /// <paramref name="exclude"/> ("Show me others", ADR-0036): TMDB ids to skip for this request only
    /// (<see cref="TasteExclusions"/>): an extra filter on the films searched; nothing is stored, the profile is untouched.
    /// </summary>
    public async Task<Result<TasteRecommendationsDto>> RecommendationsAsync(int limit, string? exclude, CancellationToken ct)
    {
        if (current.Actor is not { IsUser: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        var excluded = TasteExclusions.Parse(exclude);
        if (!excluded.IsSuccess)
        {
            return excluded.Error;
        }

        var userId = actor.Id;
        if (!await profiles.IsReadyAsync(userId, ct))
        {
            return TasteErrors.NotReady;
        }

        if (await profiles.TasteAsync(userId, ct) is not { } taste)
        {
            return new TasteRecommendationsDto([]);
        }

        var known = db.UserFilms.Where(u => u.UserId == userId && (u.Seen || u.Liked || u.RatingHalfStars != null)).Select(u => u.FilmId);
        var dismissed = db.TasteDismissals.Where(d => d.UserId == userId).Select(d => d.FilmId);
        var films = db.Films.AsNoTracking().Where(f => !known.Contains(f.Id) && !dismissed.Contains(f.Id));
        if (excluded.Value.Count > 0)
        {
            var skipped = excluded.Value.ToList();
            films = films.Where(f => !skipped.Contains(f.TmdbId));
        }

        var picks = await finder.FindAsync(taste, films, limit, ct);
        if (picks.Count == 0)
        {
            return new TasteRecommendationsDto([]);
        }

        var tmdbIds = picks.Select(p => p.TmdbId).Concat(picks.SelectMany(p => p.BecauseTmdbIds)).Distinct().ToList();
        var details = await db.Films.AsNoTracking()
            .Where(f => tmdbIds.Contains(f.TmdbId))
            .Select(FilmProjections.Dto)
            .ToDictionaryAsync(f => f.TmdbId, ct);
        var pickedIds = picks.Select(p => p.FilmId).ToList();
        var onWatchlist = (await db.UserFilms.AsNoTracking()
                .Where(u => u.UserId == userId && u.OnWatchlist && pickedIds.Contains(u.FilmId))
                .Select(u => u.FilmId)
                .ToListAsync(ct))
            .ToHashSet();

        return new TasteRecommendationsDto(picks
            .Select(p => new TasteRecommendationDto(
                details[p.TmdbId],
                p.Match,
                p.BecauseTmdbIds.Select(id => ToSummary(details[id])).ToList(),
                onWatchlist.Contains(p.FilmId)))
            .ToList());
    }

    private static FilmSummaryDto ToSummary(FilmDto f) =>
        new(f.TmdbId, f.Title, f.ReleaseYear, f.PosterPath, f.RuntimeMinutes, f.Genres, f.VoteAverage);

    /// <summary>
    /// "Not for me" on a recommendation (ADR-0033): the film is never recommended again and counts against the caller's
    /// taste (<see cref="TasteProfile.DismissalWeight"/>). Idempotent (204 again). 401 for guests, 404 <c>film.not_found</c>
    /// for a film not in our catalog.
    /// </summary>
    public async Task<Result> DismissAsync(DismissRecommendationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (current.Actor is not { IsUser: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        var filmId = await db.Films.Where(f => f.TmdbId == request.TmdbId).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
        if (filmId is not { } id)
        {
            return FilmErrors.NotFound;
        }

        if (await IsDismissedAsync(actor.Id, id, ct))
        {
            return Result.Success();
        }

        db.TasteDismissals.Add(TasteDismissal.Create(actor.Id, id, time.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (WriteConflicts.IsWriteConflict(e))
        {
            // The only key a new dismissal can hit is its own: a concurrent request (a double tap) stored it first.
            if (!await IsDismissedAsync(actor.Id, id, ct))
            {
                throw;
            }
        }

        return Result.Success();
    }

    private Task<bool> IsDismissedAsync(Guid userId, Guid filmId, CancellationToken ct) =>
        db.TasteDismissals.AsNoTracking().AnyAsync(d => d.UserId == userId && d.FilmId == filmId, ct);

    /// <summary>
    /// The solo film picker (api-contract.md §12, ADR-0029): marks each film <c>liked</c> in the caller's library, only
    /// adding, and answers the updated <see cref="TasteDto"/>. 400 <c>errors.tmdbIds</c> for repeated ids, 404
    /// <c>film.not_found</c> (nothing saved) for a film not in our catalog.
    /// </summary>
    public async Task<Result<TasteDto>> PickAsync(TastePicksRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (current.Actor is not { IsUser: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        var resolved = await picks.ResolveAsync(request.TmdbIds, ct);
        if (!resolved.IsSuccess)
        {
            return resolved.Error;
        }

        await picks.StageLikesAsync(actor.Id, resolved.Value, time.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }
}
