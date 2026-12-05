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
/// BE-22: a taste deck reaches films close to the taste that are outside the popular candidate pool (ADR-0002). Its own
/// database: more popular films than the pool holds, none of them embedded, and a few unpopular films right at the taste.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteNearestFilmsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int RatedBase = 790000;
    private const int GemBase = 790100;
    private const int PopularBase = 791000;
    private const int RatedCount = 10;
    private const int GemCount = 8;
    private const int PopularCount = 520; // more than DeckDealer's popular pool (500)

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IEnumerable<int> Gems => Enumerable.Range(GemBase, GemCount);

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var texts = new List<string> { "cluster taste" };
        texts.AddRange(Enumerable.Range(0, RatedCount + GemCount).Select(i => $"noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;

        // Rated and gem films: no popularity (last in the popular order), embedded close to one direction.
        for (var i = 0; i < RatedCount + GemCount; i++)
        {
            var tmdbId = i < RatedCount ? RatedBase + i : GemBase + i - RatedCount;
            var film = Film.Create(tmdbId, $"Near film {tmdbId}", now);
            film.UpdateDetails($"Near film {tmdbId}", 1980 + i, "Overview", null, 100, ["Drama"], null, null, 7, 100, "en", now);
            film.SetEmbedding(
                vectors[0].Zip(vectors[1 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(), fake.ModelName, new string('a', Film.EmbeddingSourceHashLength));
            db.Films.Add(film);
        }

        // Popular films without embeddings: they fill the whole popular pool.
        for (var i = 0; i < PopularCount; i++)
        {
            var film = Film.Create(PopularBase + i, $"Popular film {i}", now);
            film.UpdateDetails($"Popular film {i}", 2000 + (i % 20), "Overview", null, 100, ["Documentary"], 1000 + i, null, 7, 100, "en", now);
            db.Films.Add(film);
        }

        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task TasteDeck_DealsFilmsNearTheTaste_EvenOutsideThePopularPool()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        foreach (var tmdbId in Enumerable.Range(RatedBase, RatedCount))
        {
            using var put = await user.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked = false, onWatchlist = false, seen = true, rating = 5m }, Ct);
            put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(Ct));
        }

        using var response = await user.PostAsJsonAsync("/api/decks", new { source = "taste", mood = (object?)null }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var deck = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var dealt = deck.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("film").GetProperty("tmdbId").GetInt32()).ToList();
        dealt.Count(id => Gems.Contains(id)).ShouldBeGreaterThanOrEqualTo(5, "the exploited share is the films nearest to the taste");
    }
}
