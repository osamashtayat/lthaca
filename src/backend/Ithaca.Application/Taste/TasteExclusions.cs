using System.Globalization;
using Ithaca.Application.Common;

namespace Ithaca.Application.Taste;

/// <summary>
/// The <c>exclude</c> of <c>GET /api/taste/recommendations</c> (api-contract.md §12, ADR-0036): TMDB ids, comma-separated,
/// to skip for this request only ("Show me others"). Nothing is stored. Repeats count once.
/// </summary>
public static class TasteExclusions
{
    /// <summary>The most distinct ids one request may skip; more is 400 <c>taste.too_many_excluded</c>.</summary>
    public const int Max = 200;

    /// <summary>
    /// The distinct ids in <paramref name="exclude"/> (none for null or blank). An id that isn't a positive whole number is
    /// 400 <c>validation</c> on <c>exclude</c>; more than <see cref="Max"/> distinct ids is <see cref="TasteErrors.TooManyExcluded"/>.
    /// </summary>
    public static Result<IReadOnlySet<int>> Parse(string? exclude)
    {
        var ids = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(exclude))
        {
            return Result<IReadOnlySet<int>>.Success(ids);
        }

        foreach (var part in exclude.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 1)
            {
                return Error.Validation("exclude", "exclude must be TMDB ids separated by commas.");
            }

            if (ids.Add(id) && ids.Count > Max)
            {
                return TasteErrors.TooManyExcluded;
            }
        }

        return Result<IReadOnlySet<int>>.Success(ids);
    }
}
