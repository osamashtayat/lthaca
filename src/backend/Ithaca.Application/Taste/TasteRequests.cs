using System.ComponentModel.DataAnnotations;

namespace Ithaca.Application.Taste;

/// <summary>How many films the film picker takes (api-contract.md §12, ADR-0029): 10–20 films the caller loves.</summary>
public static class TastePicks
{
    public const int Min = 10;
    public const int Max = 20;
}

/// <summary>
/// <c>POST /api/taste/picks</c> and <c>PUT /api/rooms/{code}/taste</c> body (ADR-0029): 10–20 distinct films from our
/// catalog the caller loves. A count outside 10–20 is a 400 <c>errors.tmdbIds</c>; repeated ids are too, and an id not in
/// our catalog is a 404 <c>film.not_found</c> with nothing saved (both checked once BE-14c builds the use cases).
/// </summary>
public sealed record TastePicksRequest([Required, MinLength(TastePicks.Min), MaxLength(TastePicks.Max)] IReadOnlyList<int> TmdbIds);
