using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Taste;

/// <summary>
/// The caller's taste (api-contract.md §12, BE-14): readiness for By taste, the taste receipt, recommendations and
/// dismissals (ADR-0033, BE-25). Users only (guests have no
/// library, ADR-0012). The server decides readiness; the screen only shows it.
/// </summary>
public sealed class TasteService(
    IAppDbContext db, ICurrentActor current, TasteProfileReader profiles, IOptions<TasteOptions> options, TimeProvider time)
{
    /// <summary>Most recent solo swipes read for <c>notForYou</c>.</summary>
    private const int SwipeLimit = 500;

    /// <summary>Nearest eligible films the recommender ranks (ADR-0033): enough for variety beyond the 50 shown at most.</summary>
    private const int PoolSize = 200;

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
    /// The <paramref name="limit"/> films nearest to the caller's taste, best first (api-contract.md §12, ADR-0033): the
    /// <see cref="PoolSize"/> nearest available films of the profile's model with at least <c>Taste:MinVoteCount</c> votes,
    /// never one the caller has seen, liked, rated or dismissed, ranked by <see cref="TasteRecommender"/>. Only stored
    /// vectors are compared (no AI call, ADR-0017). 401 for guests, 422 <c>taste.not_ready</c> below the threshold.
    /// </summary>
    public async Task<Result<TasteRecommendationsDto>> RecommendationsAsync(int limit, CancellationToken ct)
    {
        if (current.Actor is not { IsUser: true } actor)
        {
            return AuthErrors.Unauthenticated;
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

        var model = taste.Profile.EmbeddingModel;
        var minVotes = options.Value.MinVoteCount;
        var known = db.UserFilms.Where(u => u.UserId == userId && (u.Seen || u.Liked || u.RatingHalfStars != null)).Select(u => u.FilmId);
        var dismissed = db.TasteDismissals.Where(d => d.UserId == userId).Select(d => d.FilmId);
        var eligible = db.Films.AsNoTracking().Where(f =>
            f.IsAvailable && f.Embedding != null && f.EmbeddingModel == model && (f.VoteCount ?? 0) >= minVotes
            && !known.Contains(f.Id) && !dismissed.Contains(f.Id));
        var nearest = await db.NearestAsync(eligible, taste.Profile.Vector, PoolSize, ct);

        var ids = nearest.Select(n => n.FilmId).ToList();
        var films = await db.Films.AsNoTracking()
            .Where(f => ids.Contains(f.Id))
            .Select(f => new { f.Id, f.TmdbId, f.Embedding, f.VoteAverage })
            .ToListAsync(ct);
        var candidates = nearest
            .Join(films, n => n.FilmId, f => f.Id, (n, f) => new TasteCandidate(f.Id, f.TmdbId, f.Embedding!, n.Similarity, f.VoteAverage))
            .ToList();
        var picks = TasteRecommender.Rank(candidates, taste.Sources, limit);
        if (picks.Count == 0)
        {
            return new TasteRecommendationsDto([]);
        }

        var tmdbIds = picks.Select(p => p.TmdbId).Concat(picks.SelectMany(p => p.BecauseTmdbIds)).Distinct().ToList();
        var summaries = await db.Films.AsNoTracking()
            .Where(f => tmdbIds.Contains(f.TmdbId))
            .Select(FilmProjections.Summary)
            .ToDictionaryAsync(f => f.TmdbId, ct);
        var pickedIds = picks.Select(p => p.FilmId).ToList();
        var onWatchlist = (await db.UserFilms.AsNoTracking()
                .Where(u => u.UserId == userId && u.OnWatchlist && pickedIds.Contains(u.FilmId))
                .Select(u => u.FilmId)
                .ToListAsync(ct))
            .ToHashSet();

        return new TasteRecommendationsDto(picks
            .Select(p => new TasteRecommendationDto(
                summaries[p.TmdbId],
                p.Match,
                p.BecauseTmdbIds.Select(id => summaries[id]).ToList(),
                onWatchlist.Contains(p.FilmId)))
            .ToList());
    }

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
}
