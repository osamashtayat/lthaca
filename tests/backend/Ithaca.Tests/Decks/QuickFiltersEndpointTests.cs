using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Decks;

/// <summary>
/// BE-34: quick filters on a Just swipe deck through the real API (api-contract.md §5). The films added here (TMDB ids
/// 794xxx) are the only ones in <see cref="Genre"/>, so a deck limited to it holds exactly the ones that pass.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class QuickFiltersEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Genre = "Quick Filter Test";
    private const int FirstTmdbId = 794000;
    private const int FilmCount = 24;

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.Films.Any(f => f.TmdbId == FirstTmdbId))
        {
            // Film i: released 1984 + i, runs 80 + 5i minutes, Korean when i is even, English otherwise.
            for (var i = 0; i < FilmCount; i++)
            {
                var film = Film.Create(FirstTmdbId + i, $"Quick filter film {i}", DateTimeOffset.UtcNow);
                film.UpdateDetails(
                    $"Quick filter film {i}", 1984 + i, "Overview", null, 80 + (i * 5), [Genre], 40 - i, null, 7, 100, i % 2 == 0 ? "ko" : "en", DateTimeOffset.UtcNow);
                db.Films.Add(film);
            }

            await db.SaveChangesAsync(Ct);
        }
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, object body) => client.PostAsJsonAsync("/api/decks", body, Ct);

    private static object Filters(string maxRuntime = "any", int? decade = null, string? language = null, string? genre = Genre) =>
        new { source = "justSwipe", mood = (object?)null, filters = new { maxRuntime, decade, language, genre } };

    /// <summary>Every film the deck deals, batch after batch, until it says nothing is left.</summary>
    private static async Task<List<int>> DealAllAsync(HttpClient client, JsonElement deck)
    {
        var id = deck.GetProperty("id").GetString();
        var all = deck.GetProperty("items").EnumerateArray().Select(TmdbId).ToList();
        for (var i = 0; i < 10; i++)
        {
            using var response = await client.PostAsync($"/api/decks/{id}/items", null, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var batch = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).EnumerateArray().Select(TmdbId).ToList();
            if (batch.Count == 0)
            {
                return all;
            }

            all.AddRange(batch);
        }

        throw new InvalidOperationException("The deck never ended.");
    }

    private static int TmdbId(JsonElement item) => item.GetProperty("film").GetProperty("tmdbId").GetInt32();

    private static IEnumerable<int> Films(Func<int, bool> passes) =>
        Enumerable.Range(0, FilmCount).Where(passes).Select(i => FirstTmdbId + i);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Genre_LimitsEveryBatch()
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await CreateAsync(client, Filters());
        var deck = await ReadAsync(response);

        deck.GetProperty("items").GetArrayLength().ShouldBe(10);
        (await DealAllAsync(client, deck)).ShouldBe(Films(_ => true), ignoreOrder: true);
    }

    [Fact]
    public async Task AllFilters_AddUp_AndAreEchoedNormalised()
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await CreateAsync(client, Filters(maxRuntime: "upTo2h", decade: 1990, language: "KO"));
        var deck = await ReadAsync(response);

        // 1990s: i = 6..15; up to 2h: i <= 8; Korean: even i.
        (await DealAllAsync(client, deck)).ShouldBe(Films(i => i is 6 or 8), ignoreOrder: true);
        var filters = deck.GetProperty("filters");
        filters.GetProperty("maxRuntime").GetString().ShouldBe("upTo2h");
        filters.GetProperty("decade").GetInt32().ShouldBe(1990);
        filters.GetProperty("language").GetString().ShouldBe("ko");
        filters.GetProperty("genre").GetString().ShouldBe(Genre);

        using var again = await client.GetAsync($"/api/decks/{deck.GetProperty("id").GetString()}", Ct);
        (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("filters").GetProperty("decade").GetInt32().ShouldBe(1990);
    }

    [Fact]
    public async Task Decade_AndRuntime_Alone()
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var decade = await CreateAsync(client, Filters(decade: 2000));
        (await DealAllAsync(client, await ReadAsync(decade))).ShouldBe(Films(i => 1984 + i >= 2000), ignoreOrder: true);

        using var runtime = await CreateAsync(client, Filters(maxRuntime: "under90"));
        (await DealAllAsync(client, await ReadAsync(runtime))).ShouldBe(Films(i => 80 + (i * 5) < 90), ignoreOrder: true);
    }

    [Fact]
    public async Task NothingMatches_IsAnEmptyDeck()
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await CreateAsync(client, Filters(language: "zz"));
        var deck = await ReadAsync(response);

        deck.GetProperty("items").GetArrayLength().ShouldBe(0);
        (await DealAllAsync(client, deck)).ShouldBeEmpty();
    }

    [Fact]
    public async Task NoFilters_OrOnlyAny_IsAPlainDeck()
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var none = await CreateAsync(client, new { source = "justSwipe", mood = (object?)null });
        (await ReadAsync(none)).GetProperty("filters").ValueKind.ShouldBe(JsonValueKind.Null);

        using var any = await CreateAsync(client, Filters(genre: null));
        var deck = await ReadAsync(any);
        deck.GetProperty("filters").ValueKind.ShouldBe(JsonValueKind.Null);
        deck.GetProperty("items").GetArrayLength().ShouldBe(10);
    }

    public static TheoryData<string, string> Invalid => new()
    {
        { "mood", """{"source":"mood","mood":{"moods":["cozy"],"maxRuntime":"any","language":null,"text":null},"filters":{"maxRuntime":"upTo2h","decade":null,"language":null,"genre":null}}""" },
        { "taste", """{"source":"taste","mood":null,"filters":{"maxRuntime":"upTo2h","decade":null,"language":null,"genre":null}}""" },
        { "unknown genre", """{"source":"justSwipe","mood":null,"filters":{"maxRuntime":"any","decade":null,"language":null,"genre":"Not A Genre"}}""" },
        { "decade not a decade", """{"source":"justSwipe","mood":null,"filters":{"maxRuntime":"any","decade":1995,"language":null,"genre":null}}""" },
        { "decade too old", """{"source":"justSwipe","mood":null,"filters":{"maxRuntime":"any","decade":1800,"language":null,"genre":null}}""" },
        { "decade in the future", """{"source":"justSwipe","mood":null,"filters":{"maxRuntime":"any","decade":2990,"language":null,"genre":null}}""" },
        { "language", """{"source":"justSwipe","mood":null,"filters":{"maxRuntime":"any","decade":null,"language":"k1","genre":null}}""" },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task InvalidFilters_Are400_AndCreateNothing(string reason, string body)
    {
        var client = await BrowserClient.RegisteredAsync(_factory, Ct);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/decks", content, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, reason);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().ShouldBe("validation");
        problem.GetProperty("errors").TryGetProperty("filters", out _).ShouldBeTrue(reason);
    }
}
