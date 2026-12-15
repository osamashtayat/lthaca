using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Api.Hubs;
using Ithaca.Application.Realtime;
using Ithaca.Application.Rooms;
using Ithaca.Domain.Rooms;
using Ithaca.Infrastructure.Jobs;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Ithaca.Tests.Rooms;

/// <summary>
/// ADR-0042 / BE-32: a member with no live hub connection for <c>Rooms:AwayAfter</c> (3 minutes) leaves with the rules of
/// Leave, and comes back into the same membership. The background sweep is off; each test moves the clock and runs one
/// sweep itself. Also issue #39: two last members leaving at once close the room.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class RoomPresenceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PastAwayAfter = TimeSpan.FromMinutes(4);

    private readonly ShiftableClock _clock = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(postgres.ConnectionString, new Dictionary<string, string> { ["Rooms:SweepEnabled"] = "false" });
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _base.DisposeAsync();
    }

    [Fact]
    public async Task HostAway_LeavesAndHostingPassesOn_ThenComesBackAsTheSameMember()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        var hostMemberId = room.GetProperty("me").GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        var guestMemberId = await JoinAsync(guest, code, "Omar");

        await using var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        var left = Expect(guestConnection, "memberLeft");
        var hostConnection = await ConnectAsync(host);
        await hostConnection.InvokeAsync("JoinRoom", code, Ct);
        await hostConnection.DisposeAsync(); // the host closes the tab
        await WaitDisconnectedAsync(roomId, hostMemberId);

        _clock.Offset += PastAwayAfter;
        (await SweepAsync()).ShouldBeGreaterThanOrEqualTo(1);

        var leftPayload = await left.WaitAsync(EventTimeout, Ct);
        leftPayload.GetProperty("memberId").GetGuid().ShouldBe(hostMemberId);
        leftPayload.GetProperty("newHostMemberId").GetGuid().ShouldBe(guestMemberId);
        (await GetRoomAsync(guest, code)).GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue();
        (await host.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Back, still signed in: the same member, no longer host.
        using var back = await host.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = (string?)null }, Ct);
        back.StatusCode.ShouldBe(HttpStatusCode.OK, await back.Content.ReadAsStringAsync(Ct));
        var me = (await back.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me");
        me.GetProperty("id").GetGuid().ShouldBe(hostMemberId);
        me.GetProperty("isHost").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task ShortAbsenceOrReconnect_ChangesNothing()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        var hostMemberId = room.GetProperty("me").GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        var guestMemberId = await JoinAsync(guest, code, "Omar");

        var hostConnection = await ConnectAsync(host);
        await hostConnection.InvokeAsync("JoinRoom", code, Ct);
        await hostConnection.DisposeAsync();
        var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        await guestConnection.DisposeAsync();
        await WaitDisconnectedAsync(roomId, hostMemberId);
        await WaitDisconnectedAsync(roomId, guestMemberId);

        _clock.Offset += TimeSpan.FromMinutes(1); // a locked phone, not gone
        await SweepAsync();
        (await GetRoomAsync(host, code)).GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue();

        await using var again = await ConnectAsync(host); // the host is back in time
        await again.InvokeAsync("JoinRoom", code, Ct);
        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await GetRoomAsync(host, code)).GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue();
        (await guest.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "the guest stayed away");
    }

    [Fact]
    public async Task EveryoneAway_ClosesTheRoom()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        var hostConnection = await ConnectAsync(host);
        await hostConnection.InvokeAsync("JoinRoom", code, Ct);
        await hostConnection.DisposeAsync();
        await WaitDisconnectedAsync(roomId, room.GetProperty("me").GetProperty("id").GetGuid());

        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await StatusAsync(roomId)).ShouldBe(RoomStatus.Closed);
    }

    [Fact]
    public async Task GuestAway_ComesBackWithTheirVotes_AlsoOnceTheRoomIsDecided()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        var guestMemberId = await JoinAsync(guest, code, "Omar");
        (await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();
        var card = (await DeckAsync(guest, code))[0].GetProperty("id").GetGuid();
        using (var vote = await guest.PostAsJsonAsync($"/api/rooms/{code}/votes", new { voteId = Guid.NewGuid(), deckItemId = card, direction = "right", seenVerdict = (string?)null }, Ct))
        {
            vote.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        await guestConnection.DisposeAsync();
        await WaitDisconnectedAsync(roomId, guestMemberId);
        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await guest.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetRoomAsync(host, code)).GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue("never connected: never away");
        (await host.PostAsync(new Uri($"/api/rooms/{code}/finish", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();

        // The guest's cookie still names the room: back in as the same member, without a name, to read the result.
        using var back = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = (string?)null }, Ct);
        back.StatusCode.ShouldBe(HttpStatusCode.OK, await back.Content.ReadAsStringAsync(Ct));
        var rejoined = await back.Content.ReadFromJsonAsync<JsonElement>(Ct);
        rejoined.GetProperty("me").GetProperty("id").GetGuid().ShouldBe(guestMemberId);
        rejoined.GetProperty("status").GetString().ShouldBe("result");
        (await DeckAsync(guest, code)).Single(i => i.GetProperty("id").GetGuid() == card)
            .GetProperty("swipe").GetProperty("direction").GetString().ShouldBe("right");

        // A new person still can't join a decided room.
        using var stranger = await BrowserClient.StartAsync(_factory, Ct);
        await (await stranger.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Noor" }, Ct)).ShouldBeProblem(HttpStatusCode.Conflict, "room.closed");
    }

    [Fact]
    public async Task DecidedRoom_KeepsItsAwayMembers()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        var guestMemberId = await JoinAsync(guest, code, "Omar");
        (await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();
        (await host.PostAsync(new Uri($"/api/rooms/{code}/finish", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();
        var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        await guestConnection.DisposeAsync();
        await WaitDisconnectedAsync(roomId, guestMemberId);

        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await GetRoomAsync(guest, code)).GetProperty("status").GetString().ShouldBe("result");
    }

    [Fact]
    public async Task LastTwoLeavingAtOnce_CloseTheRoom()
    {
        for (var run = 0; run < 5; run++)
        {
            using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
            var room = await RoomsEndpointTests.CreateAsync(host);
            var code = RoomsEndpointTests.Code(room);
            using var guest = await BrowserClient.StartAsync(_factory, Ct);
            await JoinAsync(guest, code, "Omar");

            var leaves = await Task.WhenAll(
                host.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct),
                guest.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct));

            leaves.ShouldAllBe(r => r.StatusCode == HttpStatusCode.NoContent);
            (await StatusAsync(room.GetProperty("id").GetGuid())).ShouldBe(RoomStatus.Closed, $"run {run} (issue #39)");
            foreach (var response in leaves)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task LastAwayMemberOfASwipingRoom_LetsTheRoomDecide()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        var guestMemberId = await JoinAsync(guest, code, "Omar");
        (await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct)).EnsureSuccessStatusCode();
        foreach (var card in await DeckAsync(host, code))
        {
            using var vote = await host.PostAsJsonAsync($"/api/rooms/{code}/votes", new { voteId = Guid.NewGuid(), deckItemId = card.GetProperty("id").GetGuid(), direction = "left", seenVerdict = (string?)null }, Ct);
            vote.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await StatusAsync(roomId)).ShouldBe(RoomStatus.Swiping, "the guest hasn't finished");
        var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        await guestConnection.DisposeAsync();
        await WaitDisconnectedAsync(roomId, guestMemberId);

        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await StatusAsync(roomId)).ShouldBe(RoomStatus.Result, "everyone still present finished the deck");
    }

    [Fact]
    public async Task AfterARestart_MembersAlreadyInARoomGetTheFullTimeToReconnect()
    {
        // The room exists before this instance starts (another instance made it), and its host never reconnects.
        using var before = await BrowserClient.RegisteredAsync(_base, Ct);
        var room = await RoomsEndpointTests.CreateAsync(before);
        var code = RoomsEndpointTests.Code(room);
        var roomId = room.GetProperty("id").GetGuid();
        await Task.Delay(50, Ct);
        var presence = _factory.Services.GetRequiredService<IRoomPresence>(); // this instance starts tracking now
        presence.TrackingSince.ShouldBeGreaterThan(room.GetProperty("me").GetProperty("joinedAt").GetDateTimeOffset());
        using var newcomer = await BrowserClient.StartAsync(_factory, Ct);
        var newcomerMemberId = await JoinAsync(newcomer, code, "Noor");

        _clock.Offset += TimeSpan.FromMinutes(1);
        await SweepAsync();
        (await GetRoomAsync(before, code)).GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue("still within the time to reconnect");

        _clock.Offset += PastAwayAfter;
        await SweepAsync();

        (await before.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var stillIn = await GetRoomAsync(newcomer, code);
        stillIn.GetProperty("me").GetProperty("id").GetGuid().ShouldBe(newcomerMemberId, "joined since the start and never connected: never away");
        stillIn.GetProperty("me").GetProperty("isHost").GetBoolean().ShouldBeTrue();
        (await StatusAsync(roomId)).ShouldBe(RoomStatus.Lobby);
    }

    [Fact]
    public void Registry_RecordsWhenTheLastConnectionCloses()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-15T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var registry = new RoomConnectionRegistry(time);
        var roomId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        registry.TrackingSince.ShouldBe(time.GetUtcNow());
        registry.PresenceOf(roomId, memberId).ShouldBe(new MemberPresence(false, null));

        registry.Add("tab-1", roomId, memberId);
        registry.Add("tab-2", roomId, memberId);
        registry.PresenceOf(roomId, memberId).Connected.ShouldBeTrue();

        time.Advance(TimeSpan.FromSeconds(5));
        registry.RemoveConnection("tab-1");
        registry.PresenceOf(roomId, memberId).Connected.ShouldBeTrue("another tab is still open");

        time.Advance(TimeSpan.FromSeconds(5));
        registry.Remove("tab-2", roomId);
        registry.PresenceOf(roomId, memberId).ShouldBe(new MemberPresence(false, time.GetUtcNow()));

        registry.Add("tab-3", roomId, memberId);
        registry.PresenceOf(roomId, memberId).ShouldBe(new MemberPresence(true, null));

        registry.RemoveConnection("tab-3");
        registry.TakeMemberConnections(roomId, memberId);
        registry.PresenceOf(roomId, memberId).ShouldBe(new MemberPresence(false, null), "a member who left is forgotten");

        registry.Add("tab-4", roomId, memberId);
        registry.RemoveConnection("tab-4");
        registry.TakeRoomConnections(roomId);
        registry.PresenceOf(roomId, memberId).ShouldBe(new MemberPresence(false, null), "a closed room is forgotten");
    }

    /// <summary>One round of the sweep job, as it runs it; a failing leave fails the test.</summary>
    private Task<int> SweepAsync() => RoomPresenceJob.SweepAsync(_factory.Services.GetRequiredService<IServiceScopeFactory>(), Ct);

    private async Task<RoomStatus> StatusAsync(Guid roomId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Rooms.Where(r => r.Id == roomId).Select(r => r.Status).SingleAsync(Ct);
    }

    /// <summary>The server sees a closed client connection a moment later.</summary>
    private async Task WaitDisconnectedAsync(Guid roomId, Guid memberId)
    {
        var presence = _factory.Services.GetRequiredService<IRoomPresence>();
        for (var i = 0; i < 100 && presence.PresenceOf(roomId, memberId).Connected; i++)
        {
            await Task.Delay(50, Ct);
        }

        presence.PresenceOf(roomId, memberId).Connected.ShouldBeFalse();
    }

    private static async Task<Guid> JoinAsync(HttpClient client, string code, string displayName)
    {
        using var join = await client.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName }, Ct);
        join.StatusCode.ShouldBe(HttpStatusCode.OK, await join.Content.ReadAsStringAsync(Ct));
        return (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me").GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GetRoomAsync(HttpClient client, string code)
    {
        using var response = await client.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<List<JsonElement>> DeckAsync(HttpClient client, string code)
    {
        using var response = await client.GetAsync(new Uri($"/api/rooms/{code}/deck", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).EnumerateArray()];
    }

    private async Task<HubConnection> ConnectAsync(HttpClient browser)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "hubs/rooms"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Headers["Cookie"] = BrowserClient.CookieHeader(browser);
            })
            .Build();
        await connection.StartAsync(Ct);
        return connection;
    }

    private static Task<JsonElement> Expect(HubConnection connection, string eventName)
    {
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(eventName, payload => received.TrySetResult(payload));
        return received.Task;
    }
}
