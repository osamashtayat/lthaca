using Ithaca.Application.Common;
using Ithaca.Domain.Library;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Library;

/// <summary>Library changes other features cause (api-contract.md §5 "Library effects"), in one place. Not saved here.</summary>
public static class LibraryEffects
{
    /// <summary>"Seen it" (an "up" swipe, or mood picks' "Seen these"): the film's row, created if needed, marked seen (and liked when loved).</summary>
    public static async Task MarkSeenAsync(IAppDbContext db, Guid userId, Guid filmId, bool loved, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var row = db.UserFilms.Local.SingleOrDefault(u => u.UserId == userId && u.FilmId == filmId)
            ?? await db.UserFilms.SingleOrDefaultAsync(u => u.UserId == userId && u.FilmId == filmId, ct);
        if (row is null)
        {
            row = UserFilm.Create(userId, filmId, now);
            db.UserFilms.Add(row);
        }

        row.MarkSeen(loved, now);
    }
}
