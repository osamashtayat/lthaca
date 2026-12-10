using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Ai;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-25: By taste recommendations through the real API (api-contract.md §12, ADR-0033). Its own
/// database: ten films the users rate 5 stars, <see cref="NearCount"/> well-voted films close to them (more than pgvector's
/// <c>hnsw.ef_search</c> of 40) and a few near films with too few votes to be recommended.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteRecommendationEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int RatedBase = 795000;
    private const int NearBase = 795100;
    private const int ObscureBase = 795400;
    private const int RatedCount = 10;
    private const int NearCount = 120;
    private const int ObscureCount = 5;

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IEnumerable<int> Rated => Enumerable.Range(RatedBase, RatedCount);

    private static IEnumerable<int> Obscure => Enumerable.Range(ObscureBase, ObscureCount);

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var total = RatedCount + NearCount + ObscureCount;
        var texts = new List<string> { "cluster taste" };
        texts.AddRange(Enumerable.Range(0, total).Select(i => $"noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;
        var tmdbIds = Rated.Concat(Enumerable.Range(NearBase, NearCount)).Concat(Obscure).ToList();
        for (var i = 0; i < total; i++)
        {
            var tmdbId = tmdbIds[i];
            var votes = Obscure.Contains(tmdbId) ? 50 : 5000;
            var film = Film.Create(tmdbId, $"Rec film {tmdbId}", now);
            film.UpdateDetails($"Rec film {tmdbId}", 1980 + (i % 40), "Overview", null, 100, ["Drama"], 10, null, 7, votes, "en", now);
            film.SetEmbedding(
                vectors[0].Zip(vectors[1 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(), fake.ModelName, new string('a', Film.EmbeddingSourceHashLength));
            db.Films.Add(film);
        }

        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Recommendations_Anonymous_Is401()
    {
        using var anonymous = await BrowserClient.StartAsync(_factory, Ct);

        using var response = await anonymous.GetAsync(new Uri("/api/taste/recommendations", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Recommendations_NotReady_Is422()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        await PutAsync(user, RatedBase, liked: true, seen: false, rating: null);

        using var response = await user.GetAsync(new Uri("/api/taste/recommendations", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(response)).ShouldBe("taste.not_ready");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task Recommendations_LimitOutOfRange_Is400(int limit)
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await user.GetAsync(new Uri($"/api/taste/recommendations?limit={limit}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("limit", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    [Fact]
    public async Task Recommendations_Ready_HonoursLimit_ReachesPastEfSearch_AndExplainsEachPick()
    {
        using var user = await ReadyUserAsync();

        var items = await RecommendationsAsync(user, 50);
        var byDefault = await RecommendationsAsync(user, null);

        items.Count.ShouldBe(50, "more than hnsw.ef_search (40) films are reachable");
        byDefault.Count.ShouldBe(20);
        var ids = items.Select(TmdbId).ToList();
        ids.ShouldBeUnique();
        ids.ShouldAllBe(id => id >= NearBase && id < NearBase + NearCount, "never a rated film, never one under Taste:MinVoteCount votes");
        items[0].GetProperty("match").GetInt32().ShouldBe(99);
        items.ShouldAllBe(i => i.GetProperty("match").GetInt32() >= 1 && i.GetProperty("match").GetInt32() <= 99);
        foreach (var item in items)
        {
            item.GetProperty("film").GetProperty("overview").GetString().ShouldBe("Overview");
            var because = item.GetProperty("because").EnumerateArray().Select(b => b.GetProperty("tmdbId").GetInt32()).ToList();
            because.Count.ShouldBeInRange(1, 2);
            because.ShouldAllBe(id => Rated.Contains(id));
            item.GetProperty("onWatchlist").GetBoolean().ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Recommendations_NeverSeenLikedRatedOrDismissed_AndShowTheWatchlist()
    {
        using var user = await ReadyUserAsync();
        var first = (await RecommendationsAsync(user, 10)).Select(TmdbId).ToList();
        var (seen, liked, rated, dismissed, saved) = (first[0], first[1], first[2], first[3], first[4]);

        await PutAsync(user, seen, liked: false, seen: true, rating: null);
        await PutAsync(user, liked, liked: true, seen: false, rating: null);
        await PutAsync(user, rated, liked: false, seen: true, rating: 2);
        (await DismissAsync(user, dismissed)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using (var watchlist = await user.PutAsJsonAsync($"/api/library/{saved}", new { liked = false, onWatchlist = true, seen = false, rating = (decimal?)null }, Ct))
        {
            watchlist.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var after = await RecommendationsAsync(user, 50);

        var ids = after.Select(TmdbId).ToList();
        ids.ShouldNotContain(seen);
        ids.ShouldNotContain(liked);
        ids.ShouldNotContain(rated);
        ids.ShouldNotContain(dismissed);
        after.Single(i => TmdbId(i) == saved).GetProperty("onWatchlist").GetBoolean().ShouldBeTrue("the watchlist doesn't exclude a film");
    }

    [Fact]
    public async Task Recommendations_WithExclude_SkipThoseFilmsForThisRequestOnly()
    {
        using var user = await ReadyUserAsync();
        var first = (await RecommendationsAsync(user, 10)).Select(TmdbId).ToList();

        var others = (await RecommendationsAsync(user, 10, string.Join(',', first))).Select(TmdbId).ToList();
        var again = (await RecommendationsAsync(user, 10)).Select(TmdbId).ToList();

        others.Count.ShouldBe(10);
        others.ShouldAllBe(id => !first.Contains(id), "\"Show me others\" never repeats a shown film");
        again.ShouldBe(first, "nothing was stored: the next request without exclude is as before");
    }

    [Fact]
    public async Task Recommendations_ExcludingEveryCandidate_IsAnEmptyList()
    {
        using var user = await ReadyUserAsync();
        var all = (await RecommendationsAsync(user, 50)).Select(TmdbId).ToList();
        var shown = new List<int>(all);
        while (all.Count > 0)
        {
            all = (await RecommendationsAsync(user, 50, string.Join(',', shown))).Select(TmdbId).ToList();
            shown.AddRange(all);
        }

        shown.Count.ShouldBe(NearCount, "every well-voted near film, once each, then nothing");
        shown.ShouldBeUnique();
    }

    [Fact]
    public async Task Recommendations_ExcludingMoreThan200Films_Is400TooManyExcluded()
    {
        using var user = await ReadyUserAsync();
        var exclude = string.Join(',', Enumerable.Range(1, 201));

        using var response = await user.GetAsync(new Uri($"/api/taste/recommendations?exclude={exclude}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("taste.too_many_excluded");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("550,,680")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task Recommendations_WithAMalformedExclude_Is400OnExclude(string exclude)
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await user.GetAsync(new Uri($"/api/taste/recommendations?exclude={Uri.EscapeDataString(exclude)}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("exclude", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    private async Task<HttpClient> ReadyUserAsync()
    {
        var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        foreach (var tmdbId in Rated)
        {
            await PutAsync(user, tmdbId, liked: false, seen: true, rating: 5);
        }

        return user;
    }

    private static async Task<List<JsonElement>> RecommendationsAsync(HttpClient client, int? limit, string? exclude = null)
    {
        var query = new List<string>();
        if (limit is { } l)
        {
            query.Add($"limit={l}");
        }

        if (exclude is not null)
        {
            query.Add($"exclude={exclude}");
        }

        var path = query.Count == 0 ? "/api/taste/recommendations" : $"/api/taste/recommendations?{string.Join('&', query)}";
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return body.GetProperty("items").EnumerateArray().ToList();
    }

    private static Task<HttpResponseMessage> DismissAsync(HttpClient client, int tmdbId) =>
        client.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { tmdbId }, Ct);

    private static async Task PutAsync(HttpClient client, int tmdbId, bool liked, bool seen, decimal? rating)
    {
        using var response = await client.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked, onWatchlist = false, seen, rating }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<string> CodeOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!;

    private static int TmdbId(JsonElement item) => item.GetProperty("film").GetProperty("tmdbId").GetInt32();
}
