using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Ai;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-28: "None of these" and the host's refresh on a taste room's blend (api-contract.md §6, ADR-0036). Its own database:
/// one well-voted cluster of Fake embeddings. Each test's host rates ten of them (ready), so the rest are candidates.
/// Events are checked against the database as the publisher sees it, so each one is shown to follow its commit.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteRoomRefreshEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int ClusterBase = 797000;
    private const int ClusterSize = 40;

    private readonly CommittedStatePublisher _events = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IEnumerable<int> Cluster => Enumerable.Range(ClusterBase, ClusterSize);

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IRoomEventPublisher>(_events)));
        _events.Services = _factory.Services;
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var texts = new List<string> { "cluster refresh" };
        texts.AddRange(Enumerable.Range(0, ClusterSize).Select(i => $"noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < ClusterSize; i++)
        {
            var tmdbId = ClusterBase + i;
            var film = Film.Create(tmdbId, $"Refresh film {tmdbId}", now);
            film.UpdateDetails($"Refresh film {tmdbId}", 1970 + i, "Overview", null, 100, ["Drama"], 20, null, 7, 5000, "en", now);
            film.SetEmbedding(
                vectors[0].Zip(vectors[1 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(), fake.ModelName, new string('a', Film.EmbeddingSourceHashLength));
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
    public async Task Rejection_AsAGuest_IsIdempotentBothWays_AndPublishesEachChangeAfterItsCommit()
    {
        await using var room = await BlendRoomAsync(guests: 2);
        var guest = room.Guests[0];

        (await RejectAsync(guest, room.Code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RejectAsync(guest, room.Code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var mine = await ResultAsync(guest, room.Code);
        mine.GetProperty("rejectCount").GetInt32().ShouldBe(1);
        mine.GetProperty("meRejected").GetBoolean().ShouldBeTrue();
        mine.GetProperty("canRefresh").GetBoolean().ShouldBeFalse("1 of 3 is under half");
        (await ResultAsync(room.Host, room.Code)).GetProperty("meRejected").GetBoolean().ShouldBeFalse("only the caller's own");
        var added = _events.Of(room.Id, RoomEvents.ResultRejected).ShouldHaveSingleItem("a repeat publishes nothing");
        added.Payload.ShouldBe(new ResultRejectedEvent(room.Id, 1, 3));
        added.CommittedRejections.ShouldBe(1);

        (await WithdrawAsync(guest, room.Code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await WithdrawAsync(guest, room.Code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var after = await ResultAsync(guest, room.Code);
        after.GetProperty("rejectCount").GetInt32().ShouldBe(0);
        after.GetProperty("meRejected").GetBoolean().ShouldBeFalse();
        var events = _events.Of(room.Id, RoomEvents.ResultRejected);
        events.Count.ShouldBe(2);
        events[1].Payload.ShouldBe(new ResultRejectedEvent(room.Id, 0, 3));
        events[1].CommittedRejections.ShouldBe(0);
    }

    [Fact]
    public async Task Rejection_WithoutABlend_IsNoResult_AndOnceClosed_IsClosed()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var mood = await CreateRoomAsync(host, "mood");
        var moodCode = mood.GetProperty("code").GetString()!;

        using (var response = await RejectAsync(host, moodCode))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOf(response)).ShouldBe("room.no_result");
        }

        using (var response = await host.PostAsync(new Uri($"/api/rooms/{moodCode}/result/refresh", UriKind.Relative), null, Ct))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOf(response)).ShouldBe("room.no_result");
        }

        await using var room = await BlendRoomAsync(guests: 1);
        (await room.Host.PostAsync(new Uri($"/api/rooms/{room.Code}/close", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var response in new[] { await RejectAsync(room.Guests[0], room.Code), await WithdrawAsync(room.Guests[0], room.Code), await RefreshAsync(room.Host, room.Code) })
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                (await CodeOf(response)).ShouldBe("room.closed");
            }
        }

        (await ResultAsync(room.Host, room.Code)).GetProperty("canRefresh").GetBoolean().ShouldBeFalse("closed");
    }

    [Fact]
    public async Task Refresh_ByANonHost_Is403_AndBelowTheThreshold_Is409()
    {
        await using var room = await BlendRoomAsync(guests: 2);
        (await RejectAsync(room.Guests[0], room.Code)).EnsureSuccessStatusCode();

        using (var response = await RefreshAsync(room.Guests[0], room.Code))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeOf(response)).ShouldBe("room.not_host");
        }

        using (var response = await RefreshAsync(room.Host, room.Code))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOf(response)).ShouldBe("room.refresh_not_allowed", "1 of 3");
        }

        (await ResultAsync(room.Host, room.Code)).GetProperty("round").GetInt32().ShouldBe(1);
        _events.Of(room.Id, RoomEvents.RoomMatched).Count.ShouldBe(1, "only the start's");
    }

    [Fact]
    public async Task Refresh_AtHalfTheRoom_BringsFilmsNeverShown_StartsANewRound_AndClearsTheRejections()
    {
        await using var room = await BlendRoomAsync(guests: 2);
        var shown = PickIds(await ResultAsync(room.Host, room.Code));
        shown.Count.ShouldBe(3);

        for (var round = 2; round <= 3; round++)
        {
            (await RejectAsync(room.Guests[0], room.Code)).EnsureSuccessStatusCode();
            (await RejectAsync(room.Guests[1], room.Code)).EnsureSuccessStatusCode();
            (await ResultAsync(room.Host, room.Code)).GetProperty("canRefresh").GetBoolean().ShouldBeTrue("2 of 3");

            using var response = await RefreshAsync(room.Host, room.Code);

            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            var refreshed = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            refreshed.GetProperty("kind").GetString().ShouldBe("blend");
            refreshed.GetProperty("round").GetInt32().ShouldBe(round);
            refreshed.GetProperty("rejectCount").GetInt32().ShouldBe(0);
            refreshed.GetProperty("canRefresh").GetBoolean().ShouldBeFalse();
            refreshed.GetProperty("memberCount").GetInt32().ShouldBe(3);
            var picks = PickIds(refreshed);
            picks.Count.ShouldBe(3);
            picks.ShouldAllBe(id => !shown.Contains(id), "never a film the room was shown in any round");
            picks.ShouldAllBe(id => Cluster.Skip(10).Contains(id));
            shown.AddRange(picks);

            var forGuest = await ResultAsync(room.Guests[0], room.Code);
            forGuest.GetProperty("meRejected").GetBoolean().ShouldBeFalse("the new round starts without rejections");
            PickIds(forGuest).ShouldBe(picks);
            var matched = _events.Of(room.Id, RoomEvents.RoomMatched);
            matched.Count.ShouldBe(round, "one roomMatched per refresh, after the start's");
            matched[^1].Payload.ShouldBe(new RoomMatchedEvent(room.Id, picks[0]));
            matched[^1].CommittedRound.ShouldBe(round);
        }
    }

    [Fact]
    public async Task Leaving_ChangesTheThreshold_AndTakesTheLeaversRejection()
    {
        await using var room = await BlendRoomAsync(guests: 3);
        (await RejectAsync(room.Guests[0], room.Code)).EnsureSuccessStatusCode();
        (await ResultAsync(room.Host, room.Code)).GetProperty("canRefresh").GetBoolean().ShouldBeFalse("1 of 4");

        await LeaveAsync(room.Guests[1], room.Code);
        await LeaveAsync(room.Guests[2], room.Code);

        var two = await ResultAsync(room.Host, room.Code);
        two.GetProperty("rejectCount").GetInt32().ShouldBe(1);
        two.GetProperty("canRefresh").GetBoolean().ShouldBeTrue("1 of 2: leavers stop counting in the room's size");
        two.GetProperty("memberCount").GetInt32().ShouldBe(4, "the frozen count of the round's start");

        await LeaveAsync(room.Guests[0], room.Code);

        var alone = await ResultAsync(room.Host, room.Code);
        alone.GetProperty("rejectCount").GetInt32().ShouldBe(0, "the leaver's rejection goes with them");
        alone.GetProperty("canRefresh").GetBoolean().ShouldBeFalse();
        var events = _events.Of(room.Id, RoomEvents.ResultRejected);
        events.Count.ShouldBe(2, "the rejection, then the rejecter leaving; the others leaving changed no rejection");
        events[1].Payload.ShouldBe(new ResultRejectedEvent(room.Id, 0, 1));
        events[1].CommittedRejections.ShouldBe(0);
        await using var scope = _factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().RoomResultRejections.CountAsync(r => r.RoomId == room.Id, Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Refresh_WithNothingLeft_IsNoMoreFilms_AndTheResultStays()
    {
        await using var room = await BlendRoomAsync(guests: 1);
        var before = await ResultAsync(room.Host, room.Code);
        var shown = PickIds(before);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var film in await db.Films.Where(f => f.TmdbId >= ClusterBase && f.TmdbId < ClusterBase + ClusterSize && !shown.Contains(f.TmdbId)).ToListAsync(Ct))
            {
                film.MarkUnavailable(DateTimeOffset.UtcNow);
            }

            await db.SaveChangesAsync(Ct);
        }

        (await RejectAsync(room.Guests[0], room.Code)).EnsureSuccessStatusCode();

        using var response = await RefreshAsync(room.Host, room.Code);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("room.no_more_films");
        var after = await ResultAsync(room.Host, room.Code);
        PickIds(after).ShouldBe(shown);
        after.GetProperty("round").GetInt32().ShouldBe(1);
        after.GetProperty("rejectCount").GetInt32().ShouldBe(1, "the rejections stay with the result");
        _events.Of(room.Id, RoomEvents.RoomMatched).Count.ShouldBe(1);
    }

    /// <summary>A taste room whose ready host started it with <paramref name="guests"/> guests: a blend of three films.</summary>
    private async Task<BlendRoom> BlendRoomAsync(int guests)
    {
        var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        foreach (var tmdbId in Cluster.Take(10))
        {
            using var rated = await host.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked = false, onWatchlist = false, seen = true, rating = 5m }, Ct);
            rated.StatusCode.ShouldBe(HttpStatusCode.OK, await rated.Content.ReadAsStringAsync(Ct));
        }

        var created = await CreateRoomAsync(host, "taste");
        var code = created.GetProperty("code").GetString()!;
        var clients = new List<HttpClient>();
        for (var i = 0; i < guests; i++)
        {
            var guest = await BrowserClient.StartAsync(_factory, Ct);
            using var joined = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = $"Guest {i}" }, Ct);
            joined.StatusCode.ShouldBe(HttpStatusCode.OK, await joined.Content.ReadAsStringAsync(Ct));
            clients.Add(guest);
        }

        using var start = await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        return new BlendRoom(created.GetProperty("id").GetGuid(), code, host, clients);
    }

    private static async Task<JsonElement> CreateRoomAsync(HttpClient host, string mode)
    {
        using var created = await host.PostAsJsonAsync("/api/rooms", new { name = "Refresh night", mode, startsAt = (string?)null }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static Task<HttpResponseMessage> RejectAsync(HttpClient client, string code) =>
        client.PutAsync(new Uri($"/api/rooms/{code}/result/rejection", UriKind.Relative), null, Ct);

    private static Task<HttpResponseMessage> WithdrawAsync(HttpClient client, string code) =>
        client.DeleteAsync(new Uri($"/api/rooms/{code}/result/rejection", UriKind.Relative), Ct);

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string code) =>
        client.PostAsync(new Uri($"/api/rooms/{code}/result/refresh", UriKind.Relative), null, Ct);

    private static async Task LeaveAsync(HttpClient client, string code)
    {
        using var left = await client.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct);
        left.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static Task<JsonElement> ResultAsync(HttpClient client, string code) =>
        client.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct);

    private static List<int> PickIds(JsonElement result) =>
        result.GetProperty("picks").EnumerateArray().Select(p => p.GetProperty("film").GetProperty("tmdbId").GetInt32()).ToList();

    private static async Task<string> CodeOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!;

    private sealed record BlendRoom(Guid Id, string Code, HttpClient Host, IReadOnlyList<HttpClient> Guests) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            Host.Dispose();
            foreach (var guest in Guests)
            {
                guest.Dispose();
            }

            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A published event with what a fresh read of the database saw when it was published.</summary>
    internal sealed record Published(object Payload, int CommittedRejections, int CommittedRound);

    /// <summary>
    /// Records events with the room's committed rejections (this round) and round, read in a new scope at publish time:
    /// had an event gone out before its commit, the counts would lag behind it.
    /// </summary>
    private sealed class CommittedStatePublisher : IRoomEventPublisher
    {
        private readonly ConcurrentQueue<(Guid RoomId, string Name, Published Event)> _published = new();

        public IServiceProvider Services { get; set; } = null!;

        public async Task PublishAsync<TPayload>(Guid roomId, string eventName, TPayload payload, CancellationToken ct)
            where TPayload : notnull
        {
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var round = await db.Rooms.AsNoTracking().Where(r => r.Id == roomId).Select(r => r.ResultRound).SingleAsync(ct);
            var rejections = await db.RoomResultRejections.AsNoTracking().CountAsync(r => r.RoomId == roomId && r.Round == round, ct);
            _published.Enqueue((roomId, eventName, new Published(payload, rejections, round)));
        }

        public Task JoinGroupAsync(string connectionId, Guid roomId, Guid memberId, CancellationToken ct) => Task.CompletedTask;

        public Task LeaveGroupAsync(string connectionId, Guid roomId, CancellationToken ct) => Task.CompletedTask;

        public void UntrackConnection(string connectionId)
        {
        }

        public Task RemoveMemberAsync(Guid roomId, Guid memberId, CancellationToken ct) => Task.CompletedTask;

        public Task ClearRoomAsync(Guid roomId, CancellationToken ct) => Task.CompletedTask;

        public List<Published> Of(Guid roomId, string eventName) =>
            _published.Where(e => e.RoomId == roomId && e.Name == eventName).Select(e => e.Event).ToList();
    }
}
