using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Application.Realtime;
using Ithaca.Domain.Films;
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
/// BE-14c (ADR-0029): solo and taste-room film picker, taste-room readiness for users and guests, guest picks in the
/// taste-room blend, and guest-upgrade pick migration (both branches).
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TastePicksEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int SciFiBase = 798000;
    private const int WesternBase = 798100;
    private const int ClusterSize = 30;

    private readonly RoomSwipingEndpointTests.RecordingPublisher _events = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int[] SciFi(int skip = 0, int take = 10) => [.. Enumerable.Range(SciFiBase + skip, take)];

    private static int[] Western(int skip = 0, int take = 10) => [.. Enumerable.Range(WesternBase + skip, take)];

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IRoomEventPublisher>(_events)));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var texts = new List<string> { "picker cluster sci-fi", "picker cluster western" };
        texts.AddRange(Enumerable.Range(0, ClusterSize * 2).Select(i => $"picker noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < ClusterSize * 2; i++)
        {
            var sciFi = i < ClusterSize;
            var tmdbId = sciFi ? SciFiBase + i : WesternBase + i - ClusterSize;
            var film = Film.Create(tmdbId, $"Picker film {tmdbId}", now);
            film.UpdateDetails($"Picker film {tmdbId}", 1980 + (i % 40), "Overview", null, 100, [sciFi ? "Science Fiction" : "Western"], 20, null, 7, 5000, "en", now);
            film.SetEmbedding(
                vectors[sciFi ? 0 : 1].Zip(vectors[2 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(),
                fake.ModelName,
                new string('b', Film.EmbeddingSourceHashLength));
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
    public async Task SoloPicks_AnonymousAndGuest_Are401()
    {
        using var anonymous = await BrowserClient.StartAsync(_factory, Ct);
        using var anonResp = await anonymous.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = SciFi() }, Ct);
        anonResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = await CreateRoomAsync(host, "justSwipe");
        using var guest = await JoinAsGuestAsync(code, "Guest");

        using var guestResp = await guest.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = SciFi() }, Ct);
        guestResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(21)]
    public async Task SoloPicks_CountOutsideTenToTwenty_Is400(int count)
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await user.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = SciFi(0, count) }, Ct);

        await ShouldBeTmdbIdsErrorAsync(response);
    }

    [Fact]
    public async Task SoloPicks_RepeatedIds_Is400_AndSavesNothing()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        var repeated = SciFi(0, 9).Append(SciFiBase).ToArray();

        using var response = await user.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = repeated }, Ct);

        await ShouldBeTmdbIdsErrorAsync(response);
        var taste = await user.GetFromJsonAsync<JsonElement>("/api/taste", Ct);
        taste.GetProperty("signalCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task SoloPicks_UnknownFilm_Is404_AndSavesNothing()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        var withUnknown = SciFi(0, 9).Append(9999999).ToArray();

        using var response = await user.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = withUnknown }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(response)).ShouldBe("film.not_found");
        var taste = await user.GetFromJsonAsync<JsonElement>("/api/taste", Ct);
        taste.GetProperty("signalCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task SoloPicks_AddsLikesOnly_PreservesExistingFlagsAndRatings_AndMakesUserReady()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        // Existing film with seen + watchlist + rating, not yet liked; and another already liked.
        await PutLibraryAsync(user, SciFiBase, liked: false, onWatchlist: true, seen: true, rating: 4.0m);
        await PutLibraryAsync(user, SciFiBase + 1, liked: true, onWatchlist: false, seen: true, rating: 2.0m);

        using var response = await user.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = SciFi(0, 12) }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var taste = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        taste.GetProperty("ready").GetBoolean().ShouldBeTrue();
        taste.GetProperty("signalCount").GetInt32().ShouldBe(12);

        var first = await user.GetFromJsonAsync<JsonElement>($"/api/library/{SciFiBase}", Ct);
        first.GetProperty("liked").GetBoolean().ShouldBeTrue();
        first.GetProperty("onWatchlist").GetBoolean().ShouldBeTrue();
        first.GetProperty("seen").GetBoolean().ShouldBeTrue();
        first.GetProperty("rating").GetDecimal().ShouldBe(4.0m);

        var second = await user.GetFromJsonAsync<JsonElement>($"/api/library/{SciFiBase + 1}", Ct);
        second.GetProperty("liked").GetBoolean().ShouldBeTrue();
        second.GetProperty("rating").GetDecimal().ShouldBe(2.0m);

        var newlyLiked = await user.GetFromJsonAsync<JsonElement>($"/api/library/{SciFiBase + 2}", Ct);
        newlyLiked.GetProperty("liked").GetBoolean().ShouldBeTrue();
        newlyLiked.GetProperty("seen").GetBoolean().ShouldBeFalse();
        newlyLiked.GetProperty("onWatchlist").GetBoolean().ShouldBeFalse();
        newlyLiked.GetProperty("rating").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task RoomTaste_AccessValidationAndStateErrors()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        using var anonymous = await BrowserClient.StartAsync(_factory, Ct);
        using var stranger = await BrowserClient.RegisteredAsync(_factory, Ct, "Stranger");
        await SubmitSoloPicksAsync(host, SciFi());

        // Unknown room → 404
        using var unknown = await host.PutAsJsonAsync("/api/rooms/ZZZ-999/taste", new { tmdbIds = SciFi() }, Ct);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(unknown)).ShouldBe("room.not_found");

        // Non-taste room → 409 room.invalid_state
        var justSwipeCode = await CreateRoomAsync(host, "justSwipe");
        using var anonResp = await anonymous.PutAsJsonAsync($"/api/rooms/{justSwipeCode}/taste", new { tmdbIds = SciFi() }, Ct);
        anonResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var notMember = await stranger.PutAsJsonAsync($"/api/rooms/{justSwipeCode}/taste", new { tmdbIds = SciFi() }, Ct);
        notMember.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ProblemCodeAsync(notMember)).ShouldBe("room.not_member");

        using var wrongMode = await host.PutAsJsonAsync($"/api/rooms/{justSwipeCode}/taste", new { tmdbIds = SciFi() }, Ct);
        wrongMode.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(wrongMode)).ShouldBe("room.invalid_state");

        // Finished / closed taste room → 409 room.closed
        var tasteCode = await CreateRoomAsync(host, "taste");
        using var start = await host.PostAsync(new Uri($"/api/rooms/{tasteCode}/start", UriKind.Relative), null, Ct);
        start.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var finished = await host.PutAsJsonAsync($"/api/rooms/{tasteCode}/taste", new { tmdbIds = SciFi() }, Ct);
        finished.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(finished)).ShouldBe("room.closed");

        // Unknown film in taste room → 404, nothing saved
        var openTasteCode = await CreateRoomAsync(host, "taste");
        using var guest = await JoinAsGuestAsync(openTasteCode, "Omar");
        using var unknownFilm = await guest.PutAsJsonAsync($"/api/rooms/{openTasteCode}/taste", new { tmdbIds = SciFi(0, 9).Append(9999999) }, Ct);
        unknownFilm.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(unknownFilm)).ShouldBe("film.not_found");
        var roomAfterFail = await guest.GetFromJsonAsync<JsonElement>($"/api/rooms/{openTasteCode}", Ct);
        roomAfterFail.GetProperty("me").GetProperty("isReady").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task RoomTaste_ReadinessAndMemberReadyEvent_ForUsersAndGuests()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Host");
        await SubmitSoloPicksAsync(host, SciFi());
        var created = await CreateRoomJsonAsync(host, "taste");
        var code = created.GetProperty("code").GetString()!;
        var roomId = created.GetProperty("id").GetGuid();

        using var unreadyUser = await BrowserClient.RegisteredAsync(_factory, Ct, "Lina");
        await JoinAsUserAsync(unreadyUser, code);
        using var guest = await JoinAsGuestAsync(code, "Omar");

        // Lobby readiness: host ready (true), unready user (false), unpicked guest (false).
        var lobby = await host.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}", Ct);
        var members = lobby.GetProperty("members").EnumerateArray().ToList();
        members.Select(m => m.GetProperty("isReady").GetBoolean()).ShouldBe([true, false, false]);

        // Unready user submits picks → becomes ready, likes saved, memberReady published once.
        using var userPick1 = await unreadyUser.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = SciFi(10, 10) }, Ct);
        userPick1.StatusCode.ShouldBe(HttpStatusCode.OK, await userPick1.Content.ReadAsStringAsync(Ct));
        var userMember = await userPick1.Content.ReadFromJsonAsync<JsonElement>(Ct);
        userMember.GetProperty("isReady").GetBoolean().ShouldBeTrue();
        var userMemberId = userMember.GetProperty("id").GetGuid();

        // Repeat submit by now-ready user does not publish memberReady again.
        using var userPick2 = await unreadyUser.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = SciFi(10, 10) }, Ct);
        userPick2.StatusCode.ShouldBe(HttpStatusCode.OK);
        _events.Of(roomId, RoomEvents.MemberReady)
            .Cast<RoomMemberEvent>()
            .Count(e => e.MemberId == userMemberId)
            .ShouldBe(1);

        // Guest submits picks → becomes ready, memberReady published once; repeat replaces picks without second event.
        using var guestPick1 = await guest.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = SciFi(0, 10) }, Ct);
        guestPick1.StatusCode.ShouldBe(HttpStatusCode.OK, await guestPick1.Content.ReadAsStringAsync(Ct));
        var guestMember = await guestPick1.Content.ReadFromJsonAsync<JsonElement>(Ct);
        guestMember.GetProperty("isReady").GetBoolean().ShouldBeTrue();
        var guestMemberId = guestMember.GetProperty("id").GetGuid();

        using var guestPick2 = await guest.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = Western(0, 12) }, Ct);
        guestPick2.StatusCode.ShouldBe(HttpStatusCode.OK);
        _events.Of(roomId, RoomEvents.MemberReady)
            .Cast<RoomMemberEvent>()
            .Count(e => e.MemberId == guestMemberId)
            .ShouldBe(1);

        // Verify guest's stored picks were replaced with the 12 western films.
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storedIds = await db.RoomMembers.AsNoTracking()
            .Where(m => m.Id == guestMemberId)
            .Select(m => m.TastePickFilmIds)
            .SingleAsync(Ct);
        storedIds.Length.ShouldBe(12);
        var westernFilmIds = await db.Films.AsNoTracking()
            .Where(f => Western(0, 12).Contains(f.TmdbId))
            .Select(f => f.Id)
            .ToListAsync(Ct);
        storedIds.ShouldBe(westernFilmIds, ignoreOrder: true);
    }

    [Fact]
    public async Task TasteRoomBlend_IncludesGuestPicks_AndExcludesPickedFilms()
    {
        // Host likes 10 sci-fi films; two guests pick 20 western films each (40 western weights vs 10 sci-fi),
        // so the pooled taste must lean strongly towards westerns and never recommend films guests picked.
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Host");
        await SubmitSoloPicksAsync(host, SciFi(0, 10));
        var code = await CreateRoomAsync(host, "taste");

        using var guest1 = await JoinAsGuestAsync(code, "Guest1");
        using var guest2 = await JoinAsGuestAsync(code, "Guest2");
        var guestPicked = Western(0, 20);
        (await guest1.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = guestPicked }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await guest2.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = guestPicked }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var start = await host.PostAsync(new Uri($"/api/rooms/{code}/start", UriKind.Relative), null, Ct);
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));

        var result = await guest1.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}/result", Ct);
        result.GetProperty("kind").GetString().ShouldBe("blend");
        var picks = result.GetProperty("picks").EnumerateArray().ToList();
        picks.Count.ShouldBe(3);
        var pickTmdbIds = picks.Select(p => p.GetProperty("film").GetProperty("tmdbId").GetInt32()).ToList();
        pickTmdbIds.ShouldAllBe(id => id >= WesternBase && id < WesternBase + ClusterSize, "guest western picks should dominate the pooled blend");
        pickTmdbIds.ShouldAllBe(id => !guestPicked.Contains(id), "guest-picked films should not be recommended back");
    }

    [Fact]
    public async Task GuestUpgrade_TransferredMembership_MovesPicksToUserLikes()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Host");
        await SubmitSoloPicksAsync(host, SciFi(0, 10));
        var code = await CreateRoomAsync(host, "taste");

        using var guest = await JoinAsGuestAsync(code, "Omar");
        var picked = Western(0, 10);
        using var pickResp = await guest.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = picked }, Ct);
        pickResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var guestMemberId = (await pickResp.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        // Guest registers → membership transfers to new user, picks become likes in My Cinema.
        using var reg = await guest.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"upgraded-{Guid.NewGuid():N}@example.com",
            password = "TestPass123!",
            displayName = "Omar User",
        }, Ct);
        reg.StatusCode.ShouldBe(HttpStatusCode.Created, await reg.Content.ReadAsStringAsync(Ct));

        var taste = await guest.GetFromJsonAsync<JsonElement>("/api/taste", Ct);
        taste.GetProperty("ready").GetBoolean().ShouldBeTrue();
        taste.GetProperty("signalCount").GetInt32().ShouldBe(10);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var remainingGuestPicks = await db.RoomMembers.AsNoTracking()
            .Where(m => m.Id == guestMemberId)
            .Select(m => m.TastePickFilmIds)
            .SingleAsync(Ct);
        remainingGuestPicks.ShouldBeEmpty();
    }

    [Fact]
    public async Task GuestUpgrade_EndedMembershipWhenUserAlreadyPresent_MovesPicksAndPreservesLibrary()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct, "Host");
        await SubmitSoloPicksAsync(host, SciFi(0, 10));
        var code = await CreateRoomAsync(host, "taste");

        // Existing user joins the taste room and has one film already rated/watchlisted (not liked).
        var existingEmail = $"present-{Guid.NewGuid():N}@example.com";
        using var existingUser = await BrowserClient.StartAsync(_factory, Ct);
        using var regUser = await existingUser.PostAsJsonAsync("/api/auth/register", new
        {
            email = existingEmail,
            password = "TestPass123!",
            displayName = "Lina",
        }, Ct);
        regUser.StatusCode.ShouldBe(HttpStatusCode.Created);
        await PutLibraryAsync(existingUser, WesternBase, liked: false, onWatchlist: true, seen: true, rating: 4.5m);
        await JoinAsUserAsync(existingUser, code);

        // Another browser joins the same room as a guest, picks 10 western films (incl. WesternBase), then signs in as Lina.
        using var guest = await JoinAsGuestAsync(code, "Lina Guest");
        (await guest.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = Western(0, 10) }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var signIn = await guest.PostAsJsonAsync("/api/auth/sign-in", new
        {
            email = existingEmail,
            password = "TestPass123!",
        }, Ct);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK, await signIn.Content.ReadAsStringAsync(Ct));

        var taste = await existingUser.GetFromJsonAsync<JsonElement>("/api/taste", Ct);
        taste.GetProperty("ready").GetBoolean().ShouldBeTrue();
        taste.GetProperty("signalCount").GetInt32().ShouldBe(10);

        var preserved = await existingUser.GetFromJsonAsync<JsonElement>($"/api/library/{WesternBase}", Ct);
        preserved.GetProperty("liked").GetBoolean().ShouldBeTrue();
        preserved.GetProperty("onWatchlist").GetBoolean().ShouldBeTrue();
        preserved.GetProperty("seen").GetBoolean().ShouldBeTrue();
        preserved.GetProperty("rating").GetDecimal().ShouldBe(4.5m);
    }

    private static async Task SubmitSoloPicksAsync(HttpClient client, int[] tmdbIds)
    {
        using var response = await client.PostAsJsonAsync("/api/taste/picks", new { tmdbIds }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task PutLibraryAsync(HttpClient client, int tmdbId, bool liked, bool onWatchlist, bool seen, decimal? rating)
    {
        using var response = await client.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked, onWatchlist, seen, rating }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<string> CreateRoomAsync(HttpClient host, string mode) =>
        (await CreateRoomJsonAsync(host, mode)).GetProperty("code").GetString()!;

    private static async Task<JsonElement> CreateRoomJsonAsync(HttpClient host, string mode)
    {
        using var response = await host.PostAsJsonAsync("/api/rooms", new { name = "Taste picks room", mode, startsAt = (string?)null }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task JoinAsUserAsync(HttpClient user, string code)
    {
        using var response = await user.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = (string?)null }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<HttpClient> JoinAsGuestAsync(string code, string name)
    {
        var guest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = name }, Ct);
        join.StatusCode.ShouldBe(HttpStatusCode.OK, await join.Content.ReadAsStringAsync(Ct));
        return guest;
    }

    private static async Task ShouldBeTmdbIdsErrorAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("tmdbIds", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return problem.RootElement.GetProperty("code").GetString();
    }
}
