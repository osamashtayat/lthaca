using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Domain.Library;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Taste;

/// <summary>
/// Shared film-picker logic (ADR-0029): validates 10–20 distinct catalog films and stages <c>liked</c> library rows
/// without touching other flags or ratings. A collaborator of <see cref="TasteService"/>, <c>RoomService</c> and
/// <c>GuestUpgrade</c>, not a use-case service.
/// </summary>
public sealed class TastePickApplier(IAppDbContext db)
{
    /// <summary>
    /// Validates that <paramref name="tmdbIds"/> holds 10–20 distinct positive TMDB ids present in our catalog and
    /// returns their internal film ids. Returns 400 <c>errors.tmdbIds</c> or 404 <c>film.not_found</c> without saving.
    /// </summary>
    public async Task<Result<Guid[]>> ResolveAsync(IReadOnlyList<int> tmdbIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tmdbIds);
        if (tmdbIds.Count is < TastePicks.Min or > TastePicks.Max || tmdbIds.Any(id => id <= 0))
        {
            return Error.Validation("tmdbIds", $"Pick {TastePicks.Min}-{TastePicks.Max} distinct films.");
        }

        var distinct = tmdbIds.Distinct().ToArray();
        if (distinct.Length != tmdbIds.Count)
        {
            return Error.Validation("tmdbIds", "Each picked film must be distinct.");
        }

        var filmIds = await db.Films.AsNoTracking()
            .Where(f => distinct.Contains(f.TmdbId))
            .Select(f => f.Id)
            .ToArrayAsync(ct);
        return filmIds.Length == distinct.Length ? filmIds : FilmErrors.NotFound;
    }

    /// <summary>
    /// Marks every film in <paramref name="filmIds"/> as <c>liked</c> in <paramref name="userId"/>'s library, creating
    /// rows as needed and leaving <c>Seen</c>, <c>OnWatchlist</c> and ratings untouched. Does not call SaveChangesAsync.
    /// </summary>
    public async Task StageLikesAsync(Guid userId, IReadOnlyCollection<Guid> filmIds, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filmIds);
        if (filmIds.Count == 0)
        {
            return;
        }

        var distinct = filmIds.Distinct().ToList();
        var existing = await db.UserFilms
            .Where(u => u.UserId == userId && distinct.Contains(u.FilmId))
            .ToDictionaryAsync(u => u.FilmId, ct);

        foreach (var filmId in distinct)
        {
            if (existing.TryGetValue(filmId, out var row))
            {
                row.MarkLiked(now);
            }
            else
            {
                var created = UserFilm.Create(userId, filmId, now);
                created.MarkLiked(now);
                db.UserFilms.Add(created);
            }
        }
    }
}
