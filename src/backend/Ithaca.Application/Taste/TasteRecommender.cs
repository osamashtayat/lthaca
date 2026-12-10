using Ithaca.Domain.Rooms;
using Ithaca.Domain.Taste;

namespace Ithaca.Application.Taste;

/// <summary>A film the recommender may pick: nearest to the taste in SQL, with its vector and TMDB rating for the quality prior.</summary>
public sealed record TasteCandidate(Guid FilmId, int TmdbId, float[] Embedding, double Similarity, double? VoteAverage);

/// <summary>A pick, best first: <see cref="Match"/> 1–99 and the TMDB ids of the 1–2 loved films nearest to it.</summary>
public sealed record TasteRecommendation(Guid FilmId, int TmdbId, int Match, IReadOnlyList<int> BecauseTmdbIds);

/// <summary>
/// Ranks By taste recommendations (ADR-0033), pure and deterministic: no database, no randomness, no AI. Relevance is the
/// cosine similarity to the profile plus a small quality prior (TMDB rating); an MMR pass (λ = <see cref="Lambda"/>)
/// trades a little relevance for variety so the list isn't one franchise. <c>match</c> scales relevance across the whole
/// pool to 1–99; <c>because</c> is the 1–2 positive-weight source films nearest to each pick.
/// </summary>
public static class TasteRecommender
{
    /// <summary>MMR weight of relevance against similarity to films already picked (1 = relevance only).</summary>
    public const double Lambda = 0.8;

    /// <summary>How much the quality prior moves relevance at most (cosine similarities of neighbours differ by a few hundredths).</summary>
    public const double QualityWeight = 0.03;

    /// <summary>Most source films named per pick; one number with a taste room's blend (stored per pick on the room).</summary>
    public const int MaxBecause = RoomResultRules.MaxBlendBecause;

    public const int MinMatch = 1;

    public const int MaxMatch = 99;

    /// <summary>TMDB rating that neither helps nor hurts; <see cref="QualitySpread"/> either side is a full ±1 prior.</summary>
    private const double NeutralVoteAverage = 6.5;

    private const double QualitySpread = 2.5;

    /// <summary>
    /// The best <paramref name="limit"/> of <paramref name="candidates"/>, best first. Candidates that are source films of
    /// the taste (loved, rated or dismissed) or repeat a film are skipped; <c>because</c> is empty only when no source film
    /// has a positive weight.
    /// </summary>
    public static IReadOnlyList<TasteRecommendation> Rank(
        IReadOnlyList<TasteCandidate> candidates, IReadOnlyList<TasteSourceFilm> sources, int limit)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(sources);
        var sourceIds = sources.Select(s => s.FilmId).ToHashSet();
        var pool = candidates
            .Where(c => !sourceIds.Contains(c.FilmId))
            .DistinctBy(c => c.FilmId)
            .Select(c => new Scored(c, Relevance(c), Unit(c.Embedding)))
            .ToList();
        if (pool.Count == 0 || limit <= 0)
        {
            return [];
        }

        var min = pool.Min(p => p.Relevance);
        var max = pool.Max(p => p.Relevance);
        var loved = sources.Where(s => s.Weight > 0).Select(s => (Film: s, Vector: Unit(s.Embedding))).ToList();

        var picked = new List<Scored>(Math.Min(limit, pool.Count));
        var redundancy = new double[pool.Count]; // max similarity to any film picked so far
        var taken = new bool[pool.Count];
        while (picked.Count < limit && picked.Count < pool.Count)
        {
            var best = -1;
            var bestScore = double.NegativeInfinity;
            for (var i = 0; i < pool.Count; i++)
            {
                if (taken[i])
                {
                    continue;
                }

                var score = picked.Count == 0 ? pool[i].Relevance : (Lambda * pool[i].Relevance) - ((1 - Lambda) * redundancy[i]);
                if (score > bestScore || (score == bestScore && pool[i].Candidate.TmdbId < pool[best].Candidate.TmdbId))
                {
                    best = i;
                    bestScore = score;
                }
            }

            taken[best] = true;
            picked.Add(pool[best]);
            for (var i = 0; i < pool.Count; i++)
            {
                if (!taken[i])
                {
                    redundancy[i] = Math.Max(redundancy[i], Dot(pool[i].Vector, pool[best].Vector));
                }
            }
        }

        return picked.Select(p => new TasteRecommendation(
                p.Candidate.FilmId,
                p.Candidate.TmdbId,
                Match(p.Relevance, min, max),
                loved.Where(l => l.Vector.Length == p.Vector.Length)
                    .OrderByDescending(l => Dot(l.Vector, p.Vector)).ThenBy(l => l.Film.TmdbId)
                    .Take(MaxBecause)
                    .Select(l => l.Film.TmdbId)
                    .ToList()))
            .ToList();
    }

    /// <summary>Cosine similarity to the taste plus the quality prior.</summary>
    private static double Relevance(TasteCandidate candidate) =>
        candidate.Similarity + (QualityWeight * Math.Clamp(((candidate.VoteAverage ?? NeutralVoteAverage) - NeutralVoteAverage) / QualitySpread, -1, 1));

    /// <summary>1–99, linear in relevance between the pool's lowest and highest; the whole pool alike → 99.</summary>
    private static int Match(double relevance, double min, double max) =>
        max - min < 1e-9
            ? MaxMatch
            : MinMatch + (int)Math.Round((MaxMatch - MinMatch) * (relevance - min) / (max - min), MidpointRounding.AwayFromZero);

    private static double[] Unit(float[] vector)
    {
        var norm = Math.Sqrt(vector.Sum(v => (double)v * v));
        return norm == 0 ? new double[vector.Length] : vector.Select(v => v / norm).ToArray();
    }

    private static double Dot(double[] a, double[] b)
    {
        if (a.Length != b.Length)
        {
            return 0;
        }

        double dot = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
        }

        return dot;
    }

    private sealed record Scored(TasteCandidate Candidate, double Relevance, double[] Vector);
}
