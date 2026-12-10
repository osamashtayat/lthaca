namespace Ithaca.Domain.Taste;

/// <summary>
/// "Not for me" on a By taste recommendation (glossary: <c>TasteDismissal</c>, ADR-0033): the film is never recommended to
/// the user again and counts against their <see cref="TasteProfile"/> (<see cref="TasteProfile.DismissalWeight"/>). One row
/// per user and film; its own store, not a <c>UserFilm</c> flag, so My Cinema is unchanged. Deleted with the account; its
/// film can't be purged while it exists (ADR-0019).
/// </summary>
public sealed class TasteDismissal
{
    private TasteDismissal(Guid userId, Guid filmId, DateTimeOffset now)
    {
        UserId = userId;
        FilmId = filmId;
        CreatedAt = now;
    }

    /// <summary>For persistence materialization only.</summary>
    private TasteDismissal()
    {
    }

    public Guid UserId { get; private set; }

    public Guid FilmId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TasteDismissal Create(Guid userId, Guid filmId, DateTimeOffset now) => new(userId, filmId, now);
}
