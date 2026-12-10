using Ithaca.Application.Common;
using Ithaca.Domain.Films;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Taste;

/// <summary>
/// The films nearest to a taste, ranked (ADR-0033): a collaborator of <see cref="TasteService"/> (solo By taste) and
/// <c>RoomDealer</c> (taste rooms, ADR-0035), not a use-case service. Only stored film vectors are compared (no AI call,
/// ADR-0017).
/// </summary>
public sealed class TasteFinder(IAppDbContext db, IOptions<TasteOptions> options)
{
    /// <summary>Nearest eligible films the recommender ranks (ADR-0033): enough for variety beyond the 50 shown at most.</summary>
    private const int PoolSize = 200;

    /// <summary>
    /// The best <paramref name="limit"/> of the <see cref="PoolSize"/> films of <paramref name="films"/> nearest to
    /// <paramref name="taste"/>, ranked by <see cref="TasteRecommender"/>: available, with a vector of the taste's model
    /// and at least <c>Taste:MinVoteCount</c> TMDB votes. The caller narrows <paramref name="films"/> (films already
    /// known, dismissed, hard nos).
    /// </summary>
    public async Task<IReadOnlyList<TasteRecommendation>> FindAsync(UserTaste taste, IQueryable<Film> films, int limit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(taste);
        ArgumentNullException.ThrowIfNull(films);
        var model = taste.Profile.EmbeddingModel;
        var minVotes = options.Value.MinVoteCount;
        var eligible = films.Where(f =>
            f.IsAvailable && f.Embedding != null && f.EmbeddingModel == model && (f.VoteCount ?? 0) >= minVotes);
        var nearest = await db.NearestAsync(eligible, taste.Profile.Vector, PoolSize, ct);

        var ids = nearest.Select(n => n.FilmId).ToList();
        var vectors = await db.Films.AsNoTracking()
            .Where(f => ids.Contains(f.Id))
            .Select(f => new { f.Id, f.TmdbId, f.Embedding, f.VoteAverage })
            .ToListAsync(ct);
        var candidates = nearest
            .Join(vectors, n => n.FilmId, f => f.Id, (n, f) => new TasteCandidate(f.Id, f.TmdbId, f.Embedding!, n.Similarity, f.VoteAverage))
            .ToList();
        return TasteRecommender.Rank(candidates, taste.Sources, limit);
    }
}
