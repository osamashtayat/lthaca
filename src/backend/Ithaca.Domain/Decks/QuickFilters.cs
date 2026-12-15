using Ithaca.Domain.Errors;
using Ithaca.Domain.Films;
using Ithaca.Domain.Moods;

namespace Ithaca.Domain.Decks;

/// <summary>
/// The limits a person put on a Just swipe deck before swiping (glossary: Quick filters; BE-34): how long, which decade, the
/// film's original language and one genre. Plain catalog filters, never LLM input. Stored on the <see cref="Deck"/> and
/// applied to every batch.
/// </summary>
public sealed record QuickFilters
{
    /// <summary>The first decade on offer; the catalog has next to nothing older.</summary>
    public const int EarliestDecade = 1900;

    public const int GenreMaxLength = 50;

    private QuickFilters(RuntimeLimit maxRuntime, int? decade, string? language, string? genre)
    {
        MaxRuntime = maxRuntime;
        Decade = decade;
        Language = language;
        Genre = genre;
    }

    public RuntimeLimit MaxRuntime { get; }

    /// <summary>The decade's first year (1990 = the 1990s), or null for any year.</summary>
    public int? Decade { get; }

    /// <summary>ISO 639-1 (lowercase), or null for any language.</summary>
    public string? Language { get; }

    /// <summary>One of our catalog genres (checked by the caller), or null for any genre.</summary>
    public string? Genre { get; }

    public int? MinReleaseYear => Decade;

    public int? MaxReleaseYear => Decade + 9;

    /// <summary>
    /// The filters as given, normalised (language lowercase, blanks null); null when nothing limits the deck. A decade must be
    /// a multiple of 10 from <see cref="EarliestDecade"/> to the current one; a language two letters.
    /// </summary>
    public static QuickFilters? Create(RuntimeLimit maxRuntime, int? decade, string? language, string? genre, DateTimeOffset now)
    {
        if (!Enum.IsDefined(maxRuntime))
        {
            throw new DomainException(ErrorCodes.Validation, "Unknown runtime limit.", "filters");
        }

        if (decade is { } d && (d % 10 != 0 || d < EarliestDecade || d > now.Year))
        {
            throw new DomainException(ErrorCodes.Validation, "decade must be the first year of a decade, 1900 to now.", "filters");
        }

        var lang = LanguageCode.Normalize(language, "filters");

        var trimmedGenre = string.IsNullOrWhiteSpace(genre) ? null : genre.Trim();
        if (trimmedGenre is { Length: > GenreMaxLength })
        {
            throw new DomainException(ErrorCodes.Validation, "genre is too long.", "filters");
        }

        return maxRuntime == RuntimeLimit.Any && decade is null && lang is null && trimmedGenre is null
            ? null
            : new QuickFilters(maxRuntime, decade, lang, trimmedGenre);
    }

    /// <summary>Back from storage, already validated when it was created.</summary>
    public static QuickFilters? FromStored(RuntimeLimit? maxRuntime, int? decade, string? language, string? genre) =>
        maxRuntime is null && decade is null && language is null && genre is null
            ? null
            : new QuickFilters(maxRuntime ?? RuntimeLimit.Any, decade, language, genre);
}
