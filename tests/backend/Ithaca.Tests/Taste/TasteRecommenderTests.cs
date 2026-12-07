using Ithaca.Application.Taste;

namespace Ithaca.Tests.Taste;

/// <summary>BE-25: the pure ranking of By taste recommendations (ADR-0033): order, diversity, <c>because</c>, exclusions, match.</summary>
public sealed class TasteRecommenderTests
{
    private static readonly float[] X = [1, 0, 0];
    private static readonly float[] Y = [0, 1, 0];
    private static readonly float[] Z = [0, 0, 1];

    [Fact]
    public void Rank_IsBestFirst_ByRelevance()
    {
        var candidates = new[] { Candidate(1, X, 0.70), Candidate(2, Y, 0.90), Candidate(3, Z, 0.80) };

        var picks = TasteRecommender.Rank(candidates, [Loved(100, X)], 3);

        picks.Select(p => p.TmdbId).ShouldBe([2, 3, 1]);
    }

    [Fact]
    public void Rank_QualityPrior_BreaksNearTies()
    {
        var candidates = new[] { Candidate(1, X, 0.80, voteAverage: 5.0), Candidate(2, Y, 0.80, voteAverage: 8.5) };

        var picks = TasteRecommender.Rank(candidates, [Loved(100, X)], 2);

        picks[0].TmdbId.ShouldBe(2);
    }

    [Fact]
    public void Rank_PrefersVariety_OverANearDuplicate()
    {
        float[] almostX = [0.99f, 0.14f, 0];
        var candidates = new[] { Candidate(1, X, 0.95), Candidate(2, almostX, 0.94), Candidate(3, Y, 0.90) };

        var picks = TasteRecommender.Rank(candidates, [Loved(100, X)], 2);

        picks.Select(p => p.TmdbId).ShouldBe([1, 3], "MMR (λ 0.8) skips the near duplicate of the first pick");
    }

    [Fact]
    public void Rank_Because_IsTheNearestPositiveSourceFilms_AtMostTwo()
    {
        float[] nearY = [0.1f, 0.99f, 0];
        var sources = new[] { Loved(100, X), Loved(101, Y), Loved(102, nearY), Source(103, Y, -0.5) };

        var pick = TasteRecommender.Rank([Candidate(1, Y, 0.9)], sources, 1).Single();

        pick.BecauseTmdbIds.ShouldBe([101, 102], "the dismissed film (negative weight) is never a reason");
    }

    [Fact]
    public void Rank_Because_HasOne_WhenOnlyOneFilmIsLoved()
    {
        var pick = TasteRecommender.Rank([Candidate(1, Y, 0.9)], [Loved(100, X), Source(101, Y, -1)], 1).Single();

        pick.BecauseTmdbIds.ShouldBe([100]);
    }

    [Fact]
    public void Rank_NeverReturnsASourceFilm_OrTheSameFilmTwice()
    {
        var loved = Loved(100, X);
        var dismissed = Source(101, Y, -0.5);
        var candidates = new[]
        {
            new TasteCandidate(loved.FilmId, 100, X, 0.99, 7),
            new TasteCandidate(dismissed.FilmId, 101, Y, 0.98, 7),
            Candidate(1, Z, 0.5),
            Candidate(1, Z, 0.5),
        };

        var picks = TasteRecommender.Rank(candidates, [loved, dismissed], 10);

        picks.Select(p => p.TmdbId).ShouldBe([1]);
    }

    [Fact]
    public void Rank_HonoursTheLimit()
    {
        var candidates = Enumerable.Range(1, 30).Select(i => Candidate(i, [i, 1, 0], 0.5 + (i / 100.0))).ToList();

        TasteRecommender.Rank(candidates, [Loved(100, X)], 7).Count.ShouldBe(7);
        TasteRecommender.Rank(candidates, [Loved(100, X)], 50).Count.ShouldBe(30);
        TasteRecommender.Rank([], [Loved(100, X)], 5).ShouldBeEmpty();
    }

    [Fact]
    public void Match_IsScaledAcrossThePool_From1To99()
    {
        var candidates = new[] { Candidate(1, X, 0.90), Candidate(2, Y, 0.70), Candidate(3, Z, 0.50) };

        var all = TasteRecommender.Rank(candidates, [Loved(100, X)], 3);
        var top = TasteRecommender.Rank(candidates, [Loved(100, X)], 1);

        all.Select(p => p.Match).ShouldBe([99, 50, 1]);
        top.Single().Match.ShouldBe(99, "scaled across the films considered, not only the ones shown");
        TasteRecommender.Rank([Candidate(1, X, 0.3)], [Loved(100, X)], 1).Single().Match.ShouldBe(99);
    }

    private static TasteCandidate Candidate(int tmdbId, float[] embedding, double similarity, double? voteAverage = 7) =>
        new(IdOf(tmdbId), tmdbId, embedding, similarity, voteAverage);

    private static TasteSourceFilm Loved(int tmdbId, float[] embedding) => Source(tmdbId, embedding, 1);

    private static TasteSourceFilm Source(int tmdbId, float[] embedding, double weight) => new(IdOf(tmdbId), tmdbId, embedding, weight);

    private static Guid IdOf(int tmdbId) => new(tmdbId, 0, 0, new byte[8]);
}
