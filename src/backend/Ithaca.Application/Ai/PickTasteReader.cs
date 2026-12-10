using Ithaca.Application.Common;
using Ithaca.Application.Decks;
using Ithaca.Domain.Library;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Ai;

/// <summary>Wikidata genre lists of library films: loved (liked or rated well) and disliked (rated low), one list per film.</summary>
public sealed record LibraryGenres(List<string[]> Loved, List<string[]> Disliked);

/// <summary>
/// Reads what the AI may know about a user's taste (Wikidata genres only, ADR-0017) from their library and "Not for me"
/// dismissals. A collaborator of <c>DeckService</c> (the solo top 3) and <c>MoodPickService</c>, not a use-case service; the
/// one home for "which library rows say what the user likes" (<see cref="DeckSignals.OfLibrary"/>).
/// </summary>
public sealed class PickTasteReader(IAppDbContext db)
{
    /// <summary>Most recently changed library rows read.</summary>
    public const int LibraryLimit = 200;

    /// <summary>Liked or rated library films, newest first, except <paramref name="skipFilms"/>, split by the sign of their weight.</summary>
    public async Task<LibraryGenres> LibraryAsync(Guid userId, IQueryable<Guid>? skipFilms, CancellationToken ct)
    {
        var rows = db.UserFilms.AsNoTracking().Where(u => u.UserId == userId && (u.Liked || u.RatingHalfStars != null));
        if (skipFilms is not null)
        {
            rows = rows.Where(u => !skipFilms.Contains(u.FilmId));
        }

        var library = await rows
            .OrderByDescending(u => u.UpdatedAt)
            .Take(LibraryLimit)
            .Join(db.FilmFacts.AsNoTracking(), u => u.FilmId, ff => ff.FilmId, (u, ff) => new { u.Liked, u.RatingHalfStars, ff.Genres })
            .ToListAsync(ct);
        var weighed = library.Select(l => (l.Genres, Weight: DeckSignals.OfLibrary(l.Liked, onWatchlist: false, UserFilm.ToRating(l.RatingHalfStars)))).ToList();
        return new LibraryGenres(
            weighed.Where(l => l.Weight > 0).Select(l => l.Genres).ToList(),
            weighed.Where(l => l.Weight < 0).Select(l => l.Genres).ToList());
    }

    /// <summary>The genre lists of the films the user marked "Not for me" (ADR-0033).</summary>
    public Task<List<string[]>> DismissedAsync(Guid userId, CancellationToken ct) =>
        db.TasteDismissals.AsNoTracking()
            .Where(d => d.UserId == userId)
            .Join(db.FilmFacts.AsNoTracking(), d => d.FilmId, ff => ff.FilmId, (d, ff) => ff.Genres)
            .ToListAsync(ct);
}
