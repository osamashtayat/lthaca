using Ithaca.Application.Ai;
using Ithaca.Application.Common;
using Ithaca.Application.Decks;
using Ithaca.Domain.Errors;
using Ithaca.Domain.Films;
using Ithaca.Domain.Moods;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ithaca.Application.Moods;

/// <summary>A film the AI may pick for a mood: our id and the TMDB id the prompt uses.</summary>
public sealed record MoodCandidate(Guid FilmId, int TmdbId);

/// <summary>
/// Finds the films a by-mood turn may pick from (ADR-0038). A collaborator of <see cref="MoodPickService"/>, not a use-case
/// service. Only available films of our own catalog that pass the mood's hard filters (<see cref="DeckDealer.Filtered"/>,
/// the same limits a deck by mood uses), that the person hasn't seen or turned down ("Not for me"), and that weren't shown
/// in an earlier turn. Nearest first to the embedded description of what they asked for (Voyage, a query embedding),
/// leaning towards their <see cref="TasteProfile"/> when they have one; topped up by popularity. If the embedding fails,
/// popularity alone orders them. The description is never logged.
/// </summary>
public sealed partial class MoodCandidateFinder(IAppDbContext db, DeckDealer dealer, IEmbeddingClient embeddings, ILogger<MoodCandidateFinder> logger)
{
    /// <summary>Candidates per turn: enough choice for the AI, small enough for its input.</summary>
    public const int PoolSize = 40;

    /// <summary>
    /// Nearest films taken before the popular top-up. Below pgvector's <c>hnsw.ef_search</c> (40) is not required:
    /// <see cref="IAppDbContext.NearestAsync"/> widens the scan.
    /// </summary>
    private const int NearestCount = 30;

    /// <summary>How much the mood counts against the person's taste in the search vector (3:1, ADR-0038).</summary>
    private const double MoodWeight = 0.75;

    public async Task<IReadOnlyList<MoodCandidate>> FindAsync(
        MoodQuery mood, Guid userId, string? description, TasteProfile? taste, IReadOnlyCollection<Guid> shown, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mood);
        ArgumentNullException.ThrowIfNull(shown);
        var seen = db.UserFilms.Where(u => u.UserId == userId && u.Seen).Select(u => u.FilmId);
        var dismissed = db.TasteDismissals.Where(d => d.UserId == userId).Select(d => d.FilmId);
        var shownIds = shown.ToList();
        var films = dealer.Filtered(db.Films.AsNoTracking(), DeckFilter.FromMood(mood))
            .Where(f => f.IsAvailable && !seen.Contains(f.Id) && !dismissed.Contains(f.Id) && !shownIds.Contains(f.Id));

        var picked = new List<Guid>();
        if (await SearchVectorAsync(description, taste, ct) is { } target)
        {
            var sameModel = films.Where(f => f.Embedding != null && f.EmbeddingModel == target.EmbeddingModel);
            var nearest = await db.NearestAsync(sameModel, target.Vector, NearestCount, ct);
            picked.AddRange(nearest.Select(n => n.FilmId));
        }

        if (picked.Count < PoolSize)
        {
            var popular = await films.Where(f => !picked.Contains(f.Id))
                .OrderBy(f => f.Popularity == null).ThenByDescending(f => f.Popularity).ThenBy(f => f.TmdbId)
                .Take(PoolSize - picked.Count)
                .Select(f => f.Id)
                .ToListAsync(ct);
            picked.AddRange(popular);
        }

        var tmdbIds = await db.Films.AsNoTracking().Where(f => picked.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.TmdbId, ct);
        return picked.Select(id => new MoodCandidate(id, tmdbIds[id])).ToList();
    }

    /// <summary>
    /// The vector to search by: the description's query embedding blended with the taste (same model only); the taste alone
    /// when there is no description or it couldn't be embedded; null when there is neither.
    /// </summary>
    private async Task<TasteProfile?> SearchVectorAsync(string? description, TasteProfile? taste, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return taste;
        }

        var embedded = await embeddings.EmbedAsync([description], EmbeddingInputType.Query, ct);
        if (!embedded.IsSuccess || embedded.Value.Count != 1 || embedded.Value[0].Length != Film.EmbeddingDimensions)
        {
            LogEmbeddingFailed(logger, embedded.IsSuccess ? ErrorCodes.AiInvalidOutput : embedded.Error.Code);
            return taste;
        }

        var mood = embedded.Value[0];
        var model = embeddings.ModelName;
        TasteFilm[] parts = taste is not null && taste.EmbeddingModel == model && taste.Vector.Length == mood.Length
            ? [new TasteFilm(mood, MoodWeight), new TasteFilm(taste.Vector, 1 - MoodWeight)]
            : [new TasteFilm(mood, 1)];
        return TasteProfile.Build(parts, model) ?? taste;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mood embedding failed with {Code}; candidates by popularity and taste only")]
    private static partial void LogEmbeddingFailed(ILogger logger, string code);
}
