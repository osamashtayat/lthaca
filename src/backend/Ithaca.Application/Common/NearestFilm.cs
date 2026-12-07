namespace Ithaca.Application.Common;

/// <summary>A film found by <see cref="IAppDbContext.NearestAsync"/>: its id and cosine similarity to the query vector (−1…1).</summary>
public sealed record NearestFilm(Guid FilmId, double Similarity);
