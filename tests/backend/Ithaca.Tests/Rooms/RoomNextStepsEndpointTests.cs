using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Rooms;

/// <summary>
/// BE-33 (ADR-0044): what comes after a room's result, through the real API (api-contract.md §6): the host's "We're
/// watching this" and "Run it back". The catalog gets films 794001–794020 (unpopular, so no other test's deck deals them).
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class RoomNextStepsEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int Base = 794000;

    private readonly RoomSwipingEndpointTests.RecordingPublisher _events = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IRoomEventPublisher>(_events)));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Films.AnyAsync(f => f.TmdbId == Base + 1, Ct))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        for (var i = 1; i <= 20; i++)
        {
            var film = Film.Create(Base + i, $"Next steps film {i}", now);
            film.UpdateDetails($"Next steps film {i}", 1990 + i, "Overview", null, 95, ["Comedy"], 1 + i, null, 7, 100, "en", now);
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
    public async Task Watching_IsTheHostsPickOfTheResult_ShownToEveryone_AndAnnouncedOncePerChange()
    {
        var room = await StartedRoomAsync(guests: 1);
        using var _ = room;
        var (host, guest) = (room.Members[0], room.Members[1]);
        await (await PutWatchingAsync(host.Client, room.Code, Base + 1)).ShouldBeProblem(HttpStatusCode.Conflict, "room.no_result");

        var deck = await DeckAsync(host.Client, room.Code);
        await VoteOkAsync(host.Client, room.Code, deck[0].Id, "right");
        await VoteOkAsync(host.Client, room.Code, deck[1].Id, "right");
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/finish")).Dispose();
        var result = await ResultAsync(guest.Client, room.Code);
        result.GetProperty("watchingTmdbId").ValueKind.ShouldBe(JsonValueKind.Null);
        result.GetProperty("nextRoomCode").ValueKind.ShouldBe(JsonValueKind.Null);
        var picks = result.GetProperty("picks").EnumerateArray().Select(p => p.GetProperty("film").GetProperty("tmdbId").GetInt32()).ToList();
        picks.Count.ShouldBeGreaterThanOrEqualTo(2);

        await (await PutWatchingAsync(guest.Client, room.Code, picks[0])).ShouldBeProblem(HttpStatusCode.Forbidden, "room.not_host");
        using (var notAPick = await PutWatchingAsync(host.Client, room.Code, Base + 20))
        {
            notAPick.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await notAPick.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("tmdbId", out var field).ShouldBeTrue(field.ToString());
        }

        _events.Of(room.Id, RoomEvents.RoomWatching).ShouldBeEmpty();

        using (var watch = await PutWatchingAsync(host.Client, room.Code, picks[0]))
        {
            watch.StatusCode.ShouldBe(HttpStatusCode.OK, await watch.Content.ReadAsStringAsync(Ct));
            (await watch.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("watchingTmdbId").GetInt32().ShouldBe(picks[0]);
        }

        (await PutWatchingAsync(host.Client, room.Code, picks[0])).Dispose();
        JsonSerializer.Serialize(_events.Of(room.Id, RoomEvents.RoomWatching).ShouldHaveSingleItem())
            .ShouldBe(JsonSerializer.Serialize(new RoomWatchingEvent(room.Id, picks[0])), "the same film again announces nothing");
        (await ResultAsync(guest.Client, room.Code)).GetProperty("watchingTmdbId").GetInt32().ShouldBe(picks[0]);

        (await PutWatchingAsync(host.Client, room.Code, picks[1])).Dispose();
        _events.Of(room.Id, RoomEvents.RoomWatching).Count.ShouldBe(2, "the host may change their mind");
        (await ResultAsync(guest.Client, room.Code)).GetProperty("watchingTmdbId").GetInt32().ShouldBe(picks[1]);

        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/close")).Dispose();
        await (await PutWatchingAsync(host.Client, room.Code, picks[0])).ShouldBeProblem(HttpStatusCode.Conflict, "room.closed");
    }

    [Fact]
    public async Task Watching_IsCleared_WhenTheHostExtendsTheCloseCall()
    {
        var room = await StartedRoomAsync(guests: 1);
        using var _ = room;
        var host = room.Members[0];
        var deck = await DeckAsync(host.Client, room.Code);
        await VoteOkAsync(host.Client, room.Code, deck[0].Id, "right");
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/finish")).Dispose();
        var pick = (await ResultAsync(host.Client, room.Code)).GetProperty("picks")[0].GetProperty("film").GetProperty("tmdbId").GetInt32();
        (await PutWatchingAsync(host.Client, room.Code, pick)).Dispose();

        using var extend = await PostAsync(host.Client, $"/api/rooms/{room.Code}/extend");
        extend.StatusCode.ShouldBe(HttpStatusCode.OK, await extend.Content.ReadAsStringAsync(Ct));
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/finish")).Dispose();

        (await ResultAsync(host.Client, room.Code)).GetProperty("watchingTmdbId").ValueKind.ShouldBe(JsonValueKind.Null, "a new result: nothing picked yet");
    }

    [Fact]
    public async Task RunItBack_MakesOneNextRoom_WithTheSameNameAndMode_ThatDealsNoneOfTheOldDeck()
    {
        var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Ada");
        var created = await RoomsEndpointTests.CreateAsync(host, "Movie Monday");
        var code = RoomsEndpointTests.Code(created);
        var roomId = created.GetProperty("id").GetGuid();
        var guest = await JoinAsync(code, "Noor");
        using var hostClient = host;
        using var guestClient = guest.Client;
        await (await PostAsync(host, $"/api/rooms/{code}/rematch")).ShouldBeProblem(HttpStatusCode.Conflict, "room.no_result");
        (await PostAsync(host, $"/api/rooms/{code}/start")).Dispose();
        var oldDeck = (await DeckAsync(host, code)).Select(c => c.TmdbId).ToList();
        (await PostAsync(host, $"/api/rooms/{code}/finish")).Dispose();

        await (await PostAsync(guest.Client, $"/api/rooms/{code}/rematch")).ShouldBeProblem(HttpStatusCode.Forbidden, "room.not_host");
        var taps = await Task.WhenAll(PostAsync(host, $"/api/rooms/{code}/rematch"), PostAsync(host, $"/api/rooms/{code}/rematch"));
        var codes = new List<string>();
        foreach (var tap in taps)
        {
            using var _ = tap;
            tap.StatusCode.ShouldBe(HttpStatusCode.OK, await tap.Content.ReadAsStringAsync(Ct));
            codes.Add((await tap.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!);
        }

        var next = codes.Distinct().ShouldHaveSingleItem("a double tap makes one room");
        next.ShouldNotBe(code);
        JsonSerializer.Serialize(_events.Of(roomId, RoomEvents.RoomRematched).ShouldHaveSingleItem())
            .ShouldBe(JsonSerializer.Serialize(new RoomRematchedEvent(roomId, next)));
        (await ResultAsync(guest.Client, code)).GetProperty("nextRoomCode").GetString().ShouldBe(next, "the old room keeps its result and points on");

        var nextRoom = await host.GetFromJsonAsync<JsonElement>($"/api/rooms/{next}", Ct);
        nextRoom.GetProperty("name").GetString().ShouldBe("Movie Monday");
        nextRoom.GetProperty("mode").GetString().ShouldBe("justSwipe");
        nextRoom.GetProperty("status").GetString().ShouldBe("lobby");
        nextRoom.GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue();

        // The guest's cookie names the old room, so they join the next one as a new guest with their name.
        using (var join = await guest.Client.PostAsJsonAsync($"/api/rooms/{next}/join", new { displayName = "Noor" }, Ct))
        {
            join.StatusCode.ShouldBe(HttpStatusCode.OK, await join.Content.ReadAsStringAsync(Ct));
            (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("members").GetArrayLength().ShouldBe(2);
        }

        using var start = await PostAsync(host, $"/api/rooms/{next}/start");
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        var newDeck = (await DeckAsync(host, next)).Select(c => c.TmdbId).ToList();
        newDeck.ShouldNotBeEmpty();
        newDeck.Intersect(oldDeck).ShouldBeEmpty("running it back never deals a film the group was shown");

        using var again = await PostAsync(host, $"/api/rooms/{code}/rematch");
        (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe(next, "once run back, the same room");
        _events.Of(roomId, RoomEvents.RoomRematched).Count.ShouldBe(1);
    }

    [Fact]
    public async Task RunItBack_NeedsAHostWithAnAccount()
    {
        var room = await StartedRoomAsync(guests: 1);
        using var _ = room;
        var (host, guest) = (room.Members[0], room.Members[1]);
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/finish")).Dispose();
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/leave")).Dispose(); // the guest hosts now

        await (await PostAsync(guest.Client, $"/api/rooms/{room.Code}/rematch")).ShouldBeProblem(HttpStatusCode.Forbidden, "auth.forbidden");
        _events.Of(room.Id, RoomEvents.RoomRematched).ShouldBeEmpty();
    }

    [Fact]
    public async Task RunItBack_IsRefused_OnceTheRoomIsClosed()
    {
        var room = await StartedRoomAsync(guests: 1);
        using var _ = room;
        var host = room.Members[0];
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/finish")).Dispose();
        (await PostAsync(host.Client, $"/api/rooms/{room.Code}/close")).Dispose();

        await (await PostAsync(host.Client, $"/api/rooms/{room.Code}/rematch")).ShouldBeProblem(HttpStatusCode.Conflict, "room.closed");
    }

    private async Task<StartedRoom> StartedRoomAsync(int guests)
    {
        var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Ada");
        var created = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(created);
        List<Member> members = [new(host, created.GetProperty("me").GetProperty("id").GetGuid())];
        for (var g = 0; g < guests; g++)
        {
            members.Add(await JoinAsync(code, $"Guest {g}"));
        }

        using var start = await PostAsync(host, $"/api/rooms/{code}/start");
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        var roomId = (await start.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await RoomTestDecks.ReplaceAsync(_factory.Services, roomId, Enumerable.Range(Base + 1, Deck.RoomBatchSize), Ct);
        return new StartedRoom(roomId, code, members);
    }

    private async Task<Member> JoinAsync(string code, string name)
    {
        var guest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = name }, Ct);
        join.StatusCode.ShouldBe(HttpStatusCode.OK);
        return new Member(guest, (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me").GetProperty("id").GetGuid());
    }

    private static async Task<List<Card>> DeckAsync(HttpClient client, string code)
    {
        var deck = await client.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/deck?fromPosition=0", Ct);
        return [.. deck.EnumerateArray().Select(i => new Card(i.GetProperty("id").GetGuid(), i.GetProperty("film").GetProperty("tmdbId").GetInt32()))];
    }

    private static async Task VoteOkAsync(HttpClient client, string code, Guid deckItemId, string direction)
    {
        using var vote = await client.PostAsJsonAsync(
            $"/api/rooms/{code}/votes", new { voteId = Guid.NewGuid(), deckItemId, direction, seenVerdict = (string?)null }, Ct);
        vote.StatusCode.ShouldBe(HttpStatusCode.NoContent, await vote.Content.ReadAsStringAsync(Ct));
    }

    private static Task<HttpResponseMessage> PutWatchingAsync(HttpClient client, string code, int tmdbId) =>
        client.PutAsJsonAsync($"/api/rooms/{code}/result/watching", new { tmdbId }, Ct);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path) =>
        client.PostAsync(new Uri(path, UriKind.Relative), null, Ct);

    private static async Task<JsonElement> ResultAsync(HttpClient client, string code)
    {
        using var response = await client.GetAsync(new Uri($"/api/rooms/{code}/result", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private sealed record Member(HttpClient Client, Guid Id);

    private sealed record Card(Guid Id, int TmdbId);

    private sealed record StartedRoom(Guid Id, string Code, List<Member> Members) : IDisposable
    {
        public void Dispose()
        {
            foreach (var member in Members)
            {
                member.Client.Dispose();
            }
        }
    }
}
