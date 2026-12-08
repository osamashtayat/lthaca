using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Common;

namespace Ithaca.Application.Taste;

/// <summary><c>Taste</c> section: when By taste is ready (api-contract.md §12, A16) and what it may recommend (ADR-0033).</summary>
public sealed class TasteOptions : IConfigSection
{
    public static string SectionName => "Taste";

    /// <summary>Films with a positive signal (liked, rated ≥ 3.5, or "loved it") needed for By taste (A16: 10).</summary>
    [Range(1, 1_000)]
    public int SignalsNeeded { get; init; } = 10;

    /// <summary>
    /// TMDB votes a film needs to be recommended (ADR-0033): films with fewer (or none) are too obscure or too new for the
    /// list. Default 200.
    /// </summary>
    [Range(0, 1_000_000)]
    public int MinVoteCount { get; init; } = 200;
}
