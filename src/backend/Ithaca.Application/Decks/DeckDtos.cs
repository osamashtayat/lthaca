using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Films;
using Ithaca.Application.Moods;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Films;
using Ithaca.Domain.Moods;

namespace Ithaca.Application.Decks;

/// <summary>
/// <c>POST /api/decks</c>. <see cref="Mood"/> is required iff <see cref="Source"/> is <c>mood</c> (service rule, 400
/// <c>errors.mood</c>); <see cref="Filters"/> only with <c>justSwipe</c> (400 <c>errors.filters</c>; BE-34).
/// </summary>
public sealed record CreateDeckRequest(DeckSource Source, MoodInput? Mood, QuickFiltersInput? Filters = null);

/// <summary>
/// Quick filters for a Just swipe deck (BE-34): runtime, a decade (its first year, e.g. 1990), the original language (ISO
/// 639-1) and one catalog genre. Null or "any" means no limit.
/// </summary>
public sealed record QuickFiltersInput(
    RuntimeLimit MaxRuntime,
    int? Decade,
    [StringLength(LanguageCode.Length, MinimumLength = LanguageCode.Length)] string? Language,
    [MaxLength(QuickFilters.GenreMaxLength)] string? Genre);

/// <summary>A deck's quick filters as stored: the input normalised (language lowercase).</summary>
public sealed record QuickFiltersDto(RuntimeLimit MaxRuntime, int? Decade, string? Language, string? Genre)
{
    public static QuickFiltersDto? From(QuickFilters? filters) =>
        filters is null ? null : new(filters.MaxRuntime, filters.Decade, filters.Language, filters.Genre);
}

/// <summary><c>POST /api/decks/{deckId}/swipes</c>. <see cref="SwipeId"/> makes retries idempotent; a verdict only with "up".</summary>
public sealed record SwipeRequest(
    Guid SwipeId,
    Guid DeckItemId,
    SwipeDirection Direction,
    SeenVerdict? SeenVerdict);

/// <summary>The caller's own swipe (solo) or vote (room) on a card.</summary>
public sealed record SwipeDto(SwipeDirection Direction, SeenVerdict? SeenVerdict);

/// <summary>A card in a solo deck or a room's shared deck.</summary>
public sealed record DeckItemDto(Guid Id, int Position, FilmDto Film, SwipeDto? Swipe, bool OnWatchlist);

/// <summary>A solo deck with every item so far, in position order.</summary>
public sealed record DeckDto(
    Guid Id,
    DeckSource Source,
    DateTimeOffset CreatedAt,
    MoodQueryDto? Mood,
    QuickFiltersDto? Filters,
    IReadOnlyList<DeckItemDto> Items,
    int SwipeCount,
    int YesCount);

/// <summary>One of the deck's top picks; <see cref="Reason"/> is the AI's one-liner (BE-13), null when there is none.</summary>
public sealed record TopPickDto(FilmDto Film, string? Reason);

/// <summary><c>GET /api/decks/{deckId}/top</c>: 1–3 picks from the right swipes, best first.</summary>
public sealed record DeckTopDto(int SwipeCount, int YesCount, IReadOnlyList<TopPickDto> Picks);
