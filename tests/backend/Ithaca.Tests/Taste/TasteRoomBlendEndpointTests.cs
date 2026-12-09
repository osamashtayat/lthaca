using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Films;
using Ithaca.Domain.Moods;
using Ithaca.Infrastructure.Ai;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Ithaca.Tests.Rooms;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-26: taste rooms go straight to a result (api-contract.md §6/§12, ADR-0035). Its own database: two well-voted
/// clusters of Fake embeddings, sci-fi (796000+) and westerns (796100+), so a pooled taste must lean towards whichever
/// cluster the members' films point to.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteRoomBlendEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int SciFiBase = 796000;
    private const int WesternBase = 796100;
    private const int ClusterSize = 40;

    private readonly RoomSwipingEndpointTests.RecordingPublisher _events = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IEnumerable<int> SciFi => Enumerable.Range(SciFiBase, ClusterSize);

    private static IEnumerable<int> Western => Enumerable.Range(WesternBase, ClusterSize);

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IRoomEventPublisher>(_events)));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var texts = new List<string> { "cluster sci-fi", "cluster western" };
        texts.AddRange(Enumerable.Range(0, ClusterSize * 2).Select(i => $"noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < ClusterSize * 2; i++)
        {
            var sciFi = i < ClusterSize;
            var tmdbId = sciFi ? SciFiBase + i : WesternBase + i - ClusterSize;
            var film = Film.Create(tmdbId, $"Blend film {tmdbId}", now);
            film.UpdateDetails($"Blend film {tmdbId}", 1970 + (i % 50), "Overview", null, 100, [sciFi ? "Science Fiction" : "Western"], 20, null, 7, 5000, "en", now);
            film.SetEmbedding(
                vectors[sciFi ? 0 : 1].Zip(vectors[2 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(), fake.ModelName, new string('a', Film.EmbeddingSourceHashLength));
            db.Films.Add(film);
        }

        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _base.DisposeAsync();
    }

    [Fact]
    public async Task Start_PoolsTheReadyMembers_AndGoesStraightToABlend()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var hostRated = SciFi.Take(10).ToList();
        await RateAsync(host, hostRated);
        var room = await CreateRoomAsync(host);
        var code = room.GetProperty("code").GetString()!;
        var roomId = room.GetProperty("id").GetGuid();

        using var friend = await BrowserClient.RegisteredAsync(_factory, Ct, "Lina");
        var friendRated = SciFi.Skip(10).Take(10).ToList();
        var friendSeen = SciFi.Skip(20).Take(6).ToList();
        await RateAsync(friend, friendRated);
        foreach (var tmdbId in friendSeen)
        {
            await PutAsync(friend, tmdbId, liked: false, seen: true, rating: null);
        }

        using var notReady = await BrowserClient.RegisteredAsync(_factory, Ct, "Sami");
        var notReadyLiked = Western.Take(5).ToList();
        foreach (var tmdbId in notReadyLiked)
        {
            await PutAsync(notReady, tmdbId, liked: true, seen: true, rating: null);
        }

        await JoinAsync(friend, code, null);
        await JoinAsync(notReady, code, null);
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        await JoinAsync(guest, code, "Omar");

        using var start = await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);

        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        (await start.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString().ShouldBe("result");
        _events.Of(roomId, RoomEvents.RoomStarted).ShouldBeEmpty("a taste room doesn't swipe");
        var result = await guest.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct);
        result.GetProperty("kind").GetString().ShouldBe("blend");
        result.GetProperty("memberCount").GetInt32().ShouldBe(4);
        result.GetProperty("canExtend").GetBoolean().ShouldBeFalse();
        // ADR-0036 fields, defaults until BE-28 builds the refresh (BE-28a).
        result.GetProperty("round").GetInt32().ShouldBe(1);
        result.GetProperty("rejectCount").GetInt32().ShouldBe(0);
        result.GetProperty("canRefresh").GetBoolean().ShouldBeFalse();
        result.GetProperty("meRejected").GetBoolean().ShouldBeFalse();
        var picks = result.GetProperty("picks").EnumerateArray().ToList();
        picks.Count.ShouldBe(3);
        var ids = picks.Select(TmdbId).ToList();
        ids.ShouldAllBe(id => SciFi.Contains(id), "the ready members love sci-fi; the member not ready adds nothing");
        ids.ShouldNotContain(id => hostRated.Contains(id) || friendRated.Contains(id) || friendSeen.Contains(id), "never a film a member has seen or rated");
        picks.Select(p => p.GetProperty("rank").GetInt32()).ShouldBe([1, 2, 3]);
        foreach (var pick in picks)
        {
            pick.GetProperty("source").GetString().ShouldBe("recommended");
            pick.GetProperty("match").GetInt32().ShouldBeInRange(1, 99);
            pick.GetProperty("reason").ValueKind.ShouldBe(JsonValueKind.Null);
            pick.GetProperty("yesCount").GetInt32().ShouldBe(0);
            var because = pick.GetProperty("because").EnumerateArray().Select(f => f.GetProperty("tmdbId").GetInt32()).ToList();
            because.Count.ShouldBeInRange(1, 2);
            because.ShouldAllBe(id => hostRated.Contains(id) || friendRated.Contains(id), "because names pooled films");
        }

        JsonSerializer.Serialize(_events.Of(roomId, RoomEvents.RoomMatched).ShouldHaveSingleItem())
            .ShouldBe(JsonSerializer.Serialize(new RoomMatchedEvent(roomId, ids[0])));

        using var again = await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        _events.Of(roomId, RoomEvents.RoomMatched).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Start_PoolsFilmsNotPeople_SoTheMemberWithMoreFilmsLeads()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var hostRated = SciFi.Skip(30).Take(10).ToList();
        await RateAsync(host, hostRated);
        var room = await CreateRoomAsync(host);
        var code = room.GetProperty("code").GetString()!;

        using var friend = await BrowserClient.RegisteredAsync(_factory, Ct, "Lina");
        var friendRated = Western.Take(20).ToList();
        await RateAsync(friend, friendRated);
        await JoinAsync(friend, code, null);

        (await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();

        var picks = (await host.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct)).GetProperty("picks").EnumerateArray().ToList();
        picks.ShouldNotBeEmpty();
        Western.ShouldContain(TmdbId(picks[0]), "20 westerns pooled with 10 sci-fi films lean the taste towards westerns (ADR-0035)");
        picks.Select(TmdbId).ShouldNotContain(id => friendRated.Contains(id) || hostRated.Contains(id));
    }

    [Fact]
    public async Task Start_NeverPicksAFilmAMembersHardNosRuleOut_OrOneAMemberDismissed()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        await RateAsync(host, SciFi.Take(10));
        var room = await CreateRoomAsync(host);
        var code = room.GetProperty("code").GetString()!;
        var roomId = room.GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        await JoinAsync(guest, code, "Omar");

        var subtitled = SciFi.Skip(10).Take(20).ToList();
        var dismissed = SciFi.Skip(30).First();
        (await host.PostAsJsonAsync("/api/taste/dismissals", new { tmdbId = dismissed }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Taste rooms have no mood step today, so hard nos are set on the membership directly to exercise the filter.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Films.Where(f => subtitled.Contains(f.TmdbId)).ExecuteUpdateAsync(s => s.SetProperty(f => f.OriginalLanguage, "fr"), Ct);
            var omar = await db.RoomMembers.SingleAsync(m => m.RoomId == roomId && m.GuestId != null, Ct);
            omar.SetHardNos([HardNo.Subtitles]);
            await db.SaveChangesAsync(Ct);
        }

        (await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();

        var ids = (await guest.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct)).GetProperty("picks").EnumerateArray().Select(TmdbId).ToList();
        ids.ShouldNotBeEmpty();
        ids.ShouldNotContain(id => subtitled.Contains(id), "a member's hard no (subtitles) rules these out");
        ids.ShouldNotContain(dismissed, "a film a present user dismissed is never picked");
    }

    [Fact]
    public async Task Start_WithNobodyReady_IsABlendWithoutPicks()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        await RateAsync(host, SciFi.Take(10));
        var room = await CreateRoomAsync(host);
        var code = room.GetProperty("code").GetString()!;
        var roomId = room.GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        await JoinAsync(guest, code, "Omar");
        (await host.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode(); // the guest hosts now

        using var start = await guest.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);

        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        var result = await guest.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct);
        result.GetProperty("kind").GetString().ShouldBe("blend");
        result.GetProperty("picks").GetArrayLength().ShouldBe(0, "a guest adds no taste until BE-14c");
        JsonSerializer.Serialize(_events.Of(roomId, RoomEvents.RoomMatched).ShouldHaveSingleItem())
            .ShouldBe(JsonSerializer.Serialize(new RoomMatchedEvent(roomId, null)));
    }

    [Fact]
    public async Task Start_ByANonHost_IsForbidden_AndNothingIsDecided()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        await RateAsync(host, SciFi.Take(10));
        var room = await CreateRoomAsync(host);
        var code = room.GetProperty("code").GetString()!;
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        await JoinAsync(guest, code, "Omar");

        using var start = await guest.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);

        start.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _events.Of(room.GetProperty("id").GetGuid(), RoomEvents.RoomMatched).ShouldBeEmpty();
        (await guest.GetAsync(new Uri($"/api/rooms/{code}/result", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    private static int TmdbId(JsonElement pick) => pick.GetProperty("film").GetProperty("tmdbId").GetInt32();

    private static async Task PutAsync(HttpClient client, int tmdbId, bool liked, bool seen, decimal? rating)
    {
        using var response = await client.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked, onWatchlist = false, seen, rating }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Rates each film 5 stars (a positive signal each; ten make a user ready).</summary>
    private static async Task RateAsync(HttpClient client, IEnumerable<int> tmdbIds)
    {
        foreach (var tmdbId in tmdbIds)
        {
            await PutAsync(client, tmdbId, liked: false, seen: true, rating: 5);
        }
    }

    private static async Task<JsonElement> CreateRoomAsync(HttpClient host)
    {
        using var created = await host.PostAsJsonAsync("/api/rooms", new { name = "Blend night", mode = "taste", startsAt = (string?)null }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task JoinAsync(HttpClient client, string code, string? displayName)
    {
        using var joined = await client.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName }, Ct);
        joined.StatusCode.ShouldBe(HttpStatusCode.OK, await joined.Content.ReadAsStringAsync(Ct));
    }
}
