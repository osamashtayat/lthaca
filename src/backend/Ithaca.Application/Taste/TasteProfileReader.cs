using Ithaca.Application.Common;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Taste;

/// <summary>One film behind a user's <see cref="TasteProfile"/>: which film, its vector and how much it counts.</summary>
public sealed record TasteSourceFilm(Guid FilmId, int TmdbId, float[] Embedding, double Weight);

/// <summary>A user's <see cref="TasteProfile"/> with the films it was built from (all of the profile's model).</summary>
public sealed record UserTaste(TasteProfile Profile, IReadOnlyList<TasteSourceFilm> Sources);

/// <summary>
/// Readiness and <see cref="TasteProfile"/>s from users' libraries (collaborator of <see cref="TasteService"/>,
/// <c>DeckService</c>, <c>RoomService</c> and <c>RoomDeckService</c>, not a use-case service). Every <c>UserFilm</c> counts,
/// imported or not (ADR-0024 decision 9). Only Wikidata-based film vectors are used (ADR-0017); no text is embedded here.
/// </summary>
public sealed class TasteProfileReader(IAppDbContext db, IOptions<TasteOptions> options)
{
    /// <summary>
    /// Most recently changed liked or rated films (and, separately, most recent dismissals) a profile is built from (as many as "Just swipe" reads from the library):
    /// each brings a 1024-float vector, and profiles are rebuilt for every batch.
    /// </summary>
    private const int ProfileFilmLimit = 200;

    public int SignalsNeeded => options.Value.SignalsNeeded;

    /// <summary>Films in the user's library with a positive signal: liked ("loved it" sets liked) or rated ≥ 3.5 (A16).</summary>
    public Task<int> SignalCountAsync(Guid userId, CancellationToken ct) =>
        db.UserFilms.Where(u => u.UserId == userId).Where(TasteProfile.IsPositiveSignal).CountAsync(ct);

    /// <summary>The readiness threshold (api-contract.md §12): at least <see cref="SignalsNeeded"/> positive signals.</summary>
    public bool IsReady(int signalCount) => signalCount >= SignalsNeeded;

    public async Task<bool> IsReadyAsync(Guid userId, CancellationToken ct) => IsReady(await SignalCountAsync(userId, ct));

    /// <summary>
    /// The user's taste (<see cref="TasteAsync"/>) without its source films. Null when nothing counts.
    /// </summary>
    public async Task<TasteProfile?> ProfileAsync(Guid userId, CancellationToken ct) => (await TasteAsync(userId, ct))?.Profile;

    /// <summary>
    /// The user's taste from their liked and rated films that have a vector (<see cref="TasteProfile.WeightOf"/>) and their
    /// "Not for me" dismissals (<see cref="TasteProfile.DismissalWeight"/>, ADR-0033), using the embedding model most of
    /// those films share, with the films it was built from (recommendations name the nearest as "Because you loved …"),
    /// one per film: a dismissed film that is also liked or rated counts by its library row, since such a film is never
    /// recommended and the dismissal predates or contradicts the like. Null when nothing counts.
    /// </summary>
    public async Task<UserTaste?> TasteAsync(Guid userId, CancellationToken ct) => Build(await SourcesAsync(userId, ct));

    /// <summary>
    /// A taste room's taste (ADR-0035, ADR-0029): every ready user's films (as <see cref="TasteAsync"/> reads them, at most
    /// <see cref="ProfileFilmLimit"/> each) and every present guest's picker films (+1 each, as liked films) pooled as if
    /// they were one user's, a film several of them count adding up its weights. Null when nothing counts.
    /// </summary>
    public async Task<UserTaste?> PooledTasteAsync(
        IReadOnlyList<Guid> userIds, IReadOnlyList<Guid>? guestPickFilmIds = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var sources = new List<(string Model, TasteSourceFilm Film)>();
        foreach (var userId in userIds.Distinct())
        {
            sources.AddRange(await SourcesAsync(userId, ct));
        }

        if (guestPickFilmIds is { Count: > 0 })
        {
            var counts = guestPickFilmIds.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
            var ids = counts.Keys.ToList();
            var likeWeight = TasteProfile.WeightOf(liked: true, ratingHalfStars: null);
            var guestFilms = await db.Films.AsNoTracking()
                .Where(f => ids.Contains(f.Id) && f.EmbeddingModel != null && f.Embedding != null)
                .Select(f => new { f.Id, f.TmdbId, f.Embedding, f.EmbeddingModel })
                .ToListAsync(ct);
            sources.AddRange(guestFilms.Select(f =>
                (f.EmbeddingModel!, new TasteSourceFilm(f.Id, f.TmdbId, f.Embedding!, likeWeight * counts[f.Id]))));
        }

        return Build(sources
            .GroupBy(s => s.Film.FilmId)
            .Select(g => (g.First().Model, g.First().Film with { Weight = g.Sum(s => s.Film.Weight) }))
            .ToList());
    }

    /// <summary>The films behind one user's taste, each with its embedding model.</summary>
    private async Task<List<(string Model, TasteSourceFilm Film)>> SourcesAsync(Guid userId, CancellationToken ct)
    {
        var embedded = db.Films.AsNoTracking().Where(f => f.EmbeddingModel != null && f.Embedding != null);
        var likedOrRated = db.UserFilms.AsNoTracking().Where(u => u.UserId == userId && (u.Liked || u.RatingHalfStars != null));
        var library = await likedOrRated
            .Join(embedded, u => u.FilmId, f => f.Id, (u, f) => new
            {
                f.Id,
                f.TmdbId,
                u.Liked,
                u.RatingHalfStars,
                u.UpdatedAt,
                f.Embedding,
                f.EmbeddingModel,
            })
            .OrderByDescending(x => x.UpdatedAt)
            .Take(ProfileFilmLimit)
            .ToListAsync(ct);
        var dismissed = await db.TasteDismissals.AsNoTracking()
            .Where(d => d.UserId == userId && !likedOrRated.Any(u => u.FilmId == d.FilmId))
            .Join(embedded, d => d.FilmId, f => f.Id, (d, f) => new { f.Id, f.TmdbId, d.CreatedAt, f.Embedding, f.EmbeddingModel })
            .OrderByDescending(x => x.CreatedAt)
            .Take(ProfileFilmLimit)
            .ToListAsync(ct);

        return library
            .Select(r => (r.EmbeddingModel!, new TasteSourceFilm(r.Id, r.TmdbId, r.Embedding!, TasteProfile.WeightOf(r.Liked, r.RatingHalfStars))))
            .Concat(dismissed.Select(r => (r.EmbeddingModel!, new TasteSourceFilm(r.Id, r.TmdbId, r.Embedding!, TasteProfile.DismissalWeight))))
            .ToList();
    }

    /// <summary>The profile of the sources' most common embedding model, with the sources of that model; null when nothing counts.</summary>
    private static UserTaste? Build(IReadOnlyList<(string Model, TasteSourceFilm Film)> sources)
    {
        var model = sources
            .GroupBy(s => s.Model, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        if (model is null)
        {
            return null;
        }

        var films = model.Select(s => s.Film).ToList();
        return TasteProfile.Build(films.Select(f => new TasteFilm(f.Embedding, f.Weight)), model.Key) is { } profile
            ? new UserTaste(profile, films)
            : null;
    }
}
