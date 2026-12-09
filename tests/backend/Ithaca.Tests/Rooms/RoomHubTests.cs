using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Api.Hubs;
using Ithaca.Tests.Harness;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Rooms;

/// <summary>
/// BE-10 hub membership (docs/realtime.md, ADR-0012): only members' connections join a room's group, and the events of
/// join, leave and close reach them. Uses a real SignalR client over long polling against the in-memory server, carrying
/// the browser client's cookies (users and guests alike), which is why the tests reference Microsoft.AspNetCore.SignalR.Client.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class RoomHubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task JoinRoom_Member_ReceivesJoinLeaveAndCloseEvents()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var code = RoomsEndpointTests.Code(room);
        await using var connection = await ConnectAsync(host);
        var joined = Expect(connection, "memberJoined");
        var left = Expect(connection, "memberLeft");
        var closed = Expect(connection, "roomClosed");

        await connection.InvokeAsync("JoinRoom", code.ToLowerInvariant(), Ct);
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct);
        var guestMemberId = (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me").GetProperty("id").GetString();

        var hostMemberId = room.GetProperty("me").GetProperty("id").GetString();
        var joinedPayload = await joined.WaitAsync(EventTimeout, Ct);
        joinedPayload.GetProperty("roomId").GetString().ShouldBe(room.GetProperty("id").GetString());
        joinedPayload.GetProperty("memberId").GetString().ShouldBe(guestMemberId);
        var joinedMember = joinedPayload.GetProperty("member");
        joinedMember.GetProperty("id").GetString().ShouldBe(guestMemberId);
        joinedMember.GetProperty("displayName").GetString().ShouldBe("Omar");
        joinedMember.GetProperty("kind").GetString().ShouldBe("guest");
        joinedMember.GetProperty("isHost").GetBoolean().ShouldBeFalse();
        joinedMember.GetProperty("isReady").GetBoolean().ShouldBeTrue();
        joinedMember.TryGetProperty("joinedAt", out _).ShouldBeTrue();

        (await guest.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var leftPayload = await left.WaitAsync(EventTimeout, Ct);
        leftPayload.GetProperty("roomId").GetString().ShouldBe(room.GetProperty("id").GetString());
        leftPayload.GetProperty("memberId").GetString().ShouldBe(guestMemberId);
        leftPayload.GetProperty("newHostMemberId").GetString().ShouldBe(hostMemberId);

        (await host.PostAsync(new Uri($"/api/rooms/{code}/close", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await closed.WaitAsync(EventTimeout, Ct)).GetProperty("roomId").GetString().ShouldBe(room.GetProperty("id").GetString());
    }

    [Fact]
    public async Task HostLeaves_PublishesNewHostMemberIdToRemainingMember()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var roomId = room.GetProperty("id").GetString();
        var hostMemberId = room.GetProperty("me").GetProperty("id").GetString();
        var code = RoomsEndpointTests.Code(room);

        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct);
        var guestMemberId = (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me").GetProperty("id").GetString();

        await using var guestConnection = await ConnectAsync(guest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);
        var left = Expect(guestConnection, "memberLeft");

        (await host.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var leftPayload = await left.WaitAsync(EventTimeout, Ct);
        leftPayload.GetProperty("roomId").GetString().ShouldBe(roomId);
        leftPayload.GetProperty("memberId").GetString().ShouldBe(hostMemberId);
        leftPayload.GetProperty("newHostMemberId").GetString().ShouldBe(guestMemberId);
    }

    [Fact]
    public async Task JoinRoom_Guest_JoinsOnlyTheirOwnRoomsGroup()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var codeA = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        var codeB = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{codeA}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();
        await using var connection = await ConnectAsync(guest);

        await connection.InvokeAsync("JoinRoom", codeA, Ct);
        var refused = await Should.ThrowAsync<HubException>(() => connection.InvokeAsync("JoinRoom", codeB, Ct));

        refused.Message.ShouldContain("room.not_member");
    }

    [Fact]
    public async Task JoinRoom_NonMembers_AreRefusedAndHearNothing()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        using var anonymous = await BrowserClient.StartAsync(_factory, Ct);
        using var stranger = await BrowserClient.RegisteredAsync(_factory, Ct);
        await using var anonymousConnection = await ConnectAsync(anonymous);
        await using var strangerConnection = await ConnectAsync(stranger);
        var overheard = Expect(strangerConnection, "memberJoined");

        var unauthenticated = await Should.ThrowAsync<HubException>(() => anonymousConnection.InvokeAsync("JoinRoom", code, Ct));
        var notMember = await Should.ThrowAsync<HubException>(() => strangerConnection.InvokeAsync("JoinRoom", code, Ct));
        var notFound = await Should.ThrowAsync<HubException>(() => strangerConnection.InvokeAsync("JoinRoom", "ZZZ-999", Ct));
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();

        unauthenticated.Message.ShouldContain("auth.unauthenticated");
        notMember.Message.ShouldContain("room.not_member");
        notFound.Message.ShouldContain("room.not_found");
        (await Task.WhenAny(overheard, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(overheard);
    }

    [Fact]
    public async Task LeaveRoom_StopsTheEvents()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        await using var connection = await ConnectAsync(host);
        var joined = Expect(connection, "memberJoined");
        await connection.InvokeAsync("JoinRoom", code, Ct);

        await connection.InvokeAsync("LeaveRoom", code, Ct);
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();

        (await Task.WhenAny(joined, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(joined);
    }

    [Fact]
    public async Task MemberLeaves_EvictsOpenConnectionsFromRoomGroup()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        await using var hostConnection = await ConnectAsync(host);
        await hostConnection.InvokeAsync("JoinRoom", code, Ct);

        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();
        // Two open connections (e.g. two tabs) for the same member: both must be evicted when they leave.
        await using var guestTab1 = await ConnectAsync(guest);
        await using var guestTab2 = await ConnectAsync(guest);
        await guestTab1.InvokeAsync("JoinRoom", code, Ct);
        await guestTab2.InvokeAsync("JoinRoom", code, Ct);

        var hostSawLeft = Expect(hostConnection, "memberLeft");
        var hostSawNextJoin = Expect(hostConnection, "memberJoined");
        var tab1Overheard = Expect(guestTab1, "memberJoined");
        var tab2Overheard = Expect(guestTab2, "memberJoined");

        (await guest.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await hostSawLeft.WaitAsync(EventTimeout, Ct);

        // Another guest joins after Omar left: host hears it, Omar's still-open connections do not.
        using var newcomer = await BrowserClient.StartAsync(_factory, Ct);
        (await newcomer.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Noor" }, Ct)).EnsureSuccessStatusCode();
        await hostSawNextJoin.WaitAsync(EventTimeout, Ct);

        (await Task.WhenAny(tab1Overheard, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(tab1Overheard);
        (await Task.WhenAny(tab2Overheard, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(tab2Overheard);
    }

    [Fact]
    public async Task GuestUpgrade_WhenUserAlreadyPresent_EvictsGuestConnectionAndNotifiesRoom()
    {
        var aliceEmail = BrowserClient.UniqueEmail();
        using var alice = await BrowserClient.StartAsync(_factory, Ct);
        (await alice.PostAsJsonAsync("/api/auth/register", new { email = aliceEmail, password = "CorrectHorse1!", displayName = "Alice" }, Ct)).EnsureSuccessStatusCode();

        var room = await RoomsEndpointTests.CreateAsync(alice);
        var roomId = room.GetProperty("id").GetString();
        var aliceMemberId = room.GetProperty("me").GetProperty("id").GetString();
        var code = RoomsEndpointTests.Code(room);

        await using var aliceConnection = await ConnectAsync(alice);
        await aliceConnection.InvokeAsync("JoinRoom", code, Ct);

        using var duplicateGuest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await duplicateGuest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Alice on phone" }, Ct);
        join.StatusCode.ShouldBe(HttpStatusCode.OK);
        var guestMemberId = (await join.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("me").GetProperty("id").GetString();

        await using var guestConnection = await ConnectAsync(duplicateGuest);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);

        var aliceSawLeft = Expect(aliceConnection, "memberLeft");
        var aliceSawNextJoin = Expect(aliceConnection, "memberJoined");
        var guestOverheard = Expect(guestConnection, "memberJoined");

        using var signIn = await duplicateGuest.PostAsJsonAsync("/api/auth/sign-in", new { email = aliceEmail, password = "CorrectHorse1!" }, Ct);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);

        var leftPayload = await aliceSawLeft.WaitAsync(EventTimeout, Ct);
        leftPayload.GetProperty("roomId").GetString().ShouldBe(roomId);
        leftPayload.GetProperty("memberId").GetString().ShouldBe(guestMemberId);
        leftPayload.GetProperty("newHostMemberId").GetString().ShouldBe(aliceMemberId);

        // Another guest joins afterwards: Alice's user connection hears it, the evicted guest connection does not.
        using var newcomer = await BrowserClient.StartAsync(_factory, Ct);
        (await newcomer.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Noor" }, Ct)).EnsureSuccessStatusCode();
        await aliceSawNextJoin.WaitAsync(EventTimeout, Ct);

        (await Task.WhenAny(guestOverheard, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(guestOverheard);
    }

    [Fact]
    public async Task RoomClosed_DeliversClosedEventThenEvictsAllConnections()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var room = await RoomsEndpointTests.CreateAsync(host);
        var roomId = room.GetProperty("id").GetGuid();
        var code = RoomsEndpointTests.Code(room);
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();

        await using var hostConnection = await ConnectAsync(host);
        await using var guestConnection = await ConnectAsync(guest);
        await hostConnection.InvokeAsync("JoinRoom", code, Ct);
        await guestConnection.InvokeAsync("JoinRoom", code, Ct);

        var hostClosed = Expect(hostConnection, "roomClosed");
        var guestClosed = Expect(guestConnection, "roomClosed");
        var afterCloseHost = Expect(hostConnection, "memberJoined");
        var afterCloseGuest = Expect(guestConnection, "memberJoined");

        (await host.PostAsync(new Uri($"/api/rooms/{code}/close", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await hostClosed.WaitAsync(EventTimeout, Ct);
        await guestClosed.WaitAsync(EventTimeout, Ct);

        // Any subsequent publish to the room group reaches neither connection.
        var publisher = _factory.Services.GetRequiredService<Ithaca.Application.Realtime.IRoomEventPublisher>();
        await publisher.PublishAsync(roomId, Ithaca.Application.Realtime.RoomEvents.MemberJoined, new Ithaca.Application.Realtime.RoomMemberEvent(roomId, Guid.NewGuid()), Ct);

        (await Task.WhenAny(afterCloseHost, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(afterCloseHost);
        (await Task.WhenAny(afterCloseGuest, Task.Delay(TimeSpan.FromSeconds(1), Ct))).ShouldNotBe(afterCloseGuest);
    }

    [Fact]
    public async Task FailedPublish_NeverFailsTheRequest()
    {
        await using var broken = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IHubContext<RoomHub>>(new ThrowingHubContext())));
        using var host = await BrowserClient.RegisteredAsync(broken, Ct);
        var code = RoomsEndpointTests.Code(await RoomsEndpointTests.CreateAsync(host));
        using var guest = await BrowserClient.StartAsync(broken, Ct);

        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct);
        using var leave = await guest.PostAsync(new Uri($"/api/rooms/{code}/leave", UriKind.Relative), null, Ct);
        using var close = await host.PostAsync(new Uri($"/api/rooms/{code}/close", UriKind.Relative), null, Ct);

        join.StatusCode.ShouldBe(HttpStatusCode.OK);
        leave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        close.StatusCode.ShouldBe(HttpStatusCode.NoContent);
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

    private sealed class ThrowingHubContext : IHubContext<RoomHub>
    {
        public IHubClients Clients { get; } = new ThrowingClients();

        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class ThrowingClients : IHubClients
    {
        private static readonly IClientProxy Proxy = new ThrowingProxy();

        public IClientProxy All => Proxy;

        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;

        public IClientProxy Client(string connectionId) => Proxy;

        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;

        public IClientProxy Group(string groupName) => Proxy;

        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;

        public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;

        public IClientProxy User(string userId) => Proxy;

        public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
    }

    private sealed class ThrowingProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The hub is down.");
    }
}
