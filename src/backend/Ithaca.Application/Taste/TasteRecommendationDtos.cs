using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Films;

namespace Ithaca.Application.Taste;

/// <summary>The <c>limit</c> of <c>GET /api/taste/recommendations</c> (api-contract.md §12, ADR-0033): how many films, best first.</summary>
public static class TasteRecommendationLimits
{
    public const int Default = 20;
    public const int Max = 50;
}

/// <summary>
/// The caller's recommendations (ADR-0033): films nearest to their <c>TasteProfile</c> in the Voyage embedding space, best
/// first. Empty when no film the caller loved has a vector yet.
/// </summary>
public sealed record TasteRecommendationsDto(IReadOnlyList<TasteRecommendationDto> Items);

/// <summary>One recommended film.</summary>
/// <param name="Film">The film (never one the caller has seen, liked, rated or dismissed).</param>
/// <param name="Match">1–99: the film's closeness to the caller's taste, scaled across the films considered.</param>
/// <param name="Because">1–2 films the caller loved or rated high that are nearest to this one ("Because you loved …").</param>
/// <param name="OnWatchlist">The caller's watchlist state, for the card's watchlist button.</param>
public sealed record TasteRecommendationDto(FilmSummaryDto Film, int Match, IReadOnlyList<FilmSummaryDto> Because, bool OnWatchlist);

/// <summary><c>POST /api/taste/dismissals</c> body: "Not for me" on a recommendation (ADR-0033).</summary>
public sealed record DismissRecommendationRequest([Range(1, int.MaxValue)] int TmdbId);
