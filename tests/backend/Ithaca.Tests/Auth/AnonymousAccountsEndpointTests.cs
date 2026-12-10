using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Auth;
using Ithaca.Domain.Imports;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Ithaca.Tests.Imports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Auth;

/// <summary>
/// BE-30: anonymous users (ADR-0039, api-contract.md §4) through the real API. A visitor gets one with
/// <c>POST /api/auth/anonymous</c>, uses every solo feature, is refused account endpoints, and on register or sign-in
/// everything moves to the account. The purge deletes idle and merged ones.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class AnonymousAccountsEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly Uri Anonymous = new("/api/auth/anonymous", UriKind.Relative);
    private static readonly Uri Me = new("/api/auth/me", UriKind.Relative);
    private static readonly string[] CozyOnly = ["cozy"];

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString, ImportTestKit.Settings);

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    private async Task<(HttpClient Client, Guid Id)> AnonymousAsync()
    {
        var client = await BrowserClient.StartAsync(_factory, Ct);
        using var response = await client.PostAsync(Anonymous, content: null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (client, body.GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> SetLibraryAsync(HttpClient client, int tmdbId, bool liked, bool onWatchlist, bool seen, decimal? rating) =>
        client.PutAsJsonAsync($"/api/library/{tmdbId}", new { liked, onWatchlist, seen, rating }, Ct);

    private static async Task<JsonElement> LibraryAsync(HttpClient client, int tmdbId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/library/{tmdbId}", Ct);

    private static async Task RegisterAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/auth/register", new { email, password = BrowserClient.DefaultPassword, displayName = "Ada" }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task SignInAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/sign-in", new { email, password = BrowserClient.DefaultPassword }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Create_WithoutSession_SignsInAnAnonymousUser_AndAgainReturnsTheSameOne()
    {
        var (client, id) = await AnonymousAsync();
        using (client)
        {
            var me = await client.GetFromJsonAsync<JsonElement>(Me, Ct);
            me.GetProperty("kind").GetString().ShouldBe("anonymous");
            me.GetProperty("id").GetGuid().ShouldBe(id);
            me.GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
            me.GetProperty("displayName").GetString().ShouldBe("");

            using var again = await client.PostAsync(Anonymous, content: null, Ct);
            (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid().ShouldBe(id);
        }
    }

    [Fact]
    public async Task Create_AsAUser_ReturnsTheUser_AndCreatesNothing()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        using var response = await user.PostAsync(Anonymous, content: null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("kind").GetString().ShouldBe("user");
    }

    [Fact]
    public async Task Create_AsARoomGuest_Is409GuestSession()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = await CreateRoomAsync(host);
        using var guest = await BrowserClient.StartAsync(_factory, Ct);
        (await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct)).EnsureSuccessStatusCode();

        using var response = await guest.PostAsync(Anonymous, content: null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("auth.guest_session");
    }

    [Fact]
    public async Task AnonymousUser_UsesSoloFeatures_ButNotAccountEndpoints()
    {
        var (client, _) = await AnonymousAsync();
        using (client)
        {
            (await SetLibraryAsync(client, 550, liked: true, onWatchlist: false, seen: true, rating: 4m)).EnsureSuccessStatusCode();
            (await LibraryAsync(client, 550)).GetProperty("liked").GetBoolean().ShouldBeTrue();
            using (var deck = await client.PostAsJsonAsync("/api/decks", new { source = "justSwipe", mood = (object?)null }, Ct))
            {
                deck.StatusCode.ShouldBe(HttpStatusCode.Created, await deck.Content.ReadAsStringAsync(Ct));
            }

            using var profile = await client.GetAsync(new Uri("/api/profile", UriKind.Relative), Ct);
            profile.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await profile.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("auth.unauthenticated");

            using var room = await client.PostAsJsonAsync("/api/rooms", new { name = "Mine", mode = "justSwipe", startsAt = (string?)null }, Ct);
            room.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Register_MovesEverythingToTheNewAccount()
    {
        var (client, anonymousId) = await AnonymousAsync();
        using (client)
        {
            (await SetLibraryAsync(client, 550, liked: true, onWatchlist: true, seen: false, rating: null)).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { tmdbId = 27205 }, Ct)).EnsureSuccessStatusCode();
            Guid deckId;
            using (var deck = await client.PostAsJsonAsync("/api/decks", new { source = "justSwipe", mood = (object?)null }, Ct))
            {
                deckId = (await deck.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            }

            using (var import = await ImportTestKit.UploadAsync(client, ImportTestKit.FixtureZip(), "export.zip", Ct))
            {
                import.StatusCode.ShouldBe(HttpStatusCode.Created, await import.Content.ReadAsStringAsync(Ct));
            }

            await RegisterAsync(client, BrowserClient.UniqueEmail());

            var me = await client.GetFromJsonAsync<JsonElement>(Me, Ct);
            me.GetProperty("kind").GetString().ShouldBe("user");
            var accountId = me.GetProperty("id").GetGuid();
            accountId.ShouldNotBe(anonymousId);

            var film = await LibraryAsync(client, 550);
            film.GetProperty("liked").GetBoolean().ShouldBeTrue();
            film.GetProperty("onWatchlist").GetBoolean().ShouldBeTrue();
            (await client.GetAsync(new Uri($"/api/decks/{deckId}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            var imports = await client.GetFromJsonAsync<JsonElement>("/api/imports?page=1&pageSize=5", Ct);
            imports.GetProperty("items").GetArrayLength().ShouldBe(1);

            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.TasteDismissals.CountAsync(d => d.UserId == accountId, Ct)).ShouldBe(1);
            (await db.UserFilms.CountAsync(u => u.UserId == anonymousId, Ct)).ShouldBe(0);
            (await db.Users.SingleAsync(u => u.Id == anonymousId, Ct)).MergedInto.ShouldBe(accountId);
        }
    }

    [Fact]
    public async Task SignIn_MergesOverlappingFilms_AndTheAccountsRatingWins()
    {
        var email = BrowserClient.UniqueEmail();
        using (var account = await BrowserClient.StartAsync(_factory, Ct))
        {
            await RegisterAsync(account, email);
            (await SetLibraryAsync(account, 550, liked: false, onWatchlist: false, seen: true, rating: 4m)).EnsureSuccessStatusCode();
        }

        var (client, _) = await AnonymousAsync();
        using (client)
        {
            (await SetLibraryAsync(client, 550, liked: true, onWatchlist: true, seen: true, rating: 2.5m)).EnsureSuccessStatusCode();
            (await SetLibraryAsync(client, 27205, liked: true, onWatchlist: false, seen: false, rating: null)).EnsureSuccessStatusCode();

            await SignInAsync(client, email);

            var merged = await LibraryAsync(client, 550);
            merged.GetProperty("liked").GetBoolean().ShouldBeTrue();
            merged.GetProperty("onWatchlist").GetBoolean().ShouldBeTrue();
            merged.GetProperty("rating").GetDecimal().ShouldBe(4m);
            (await LibraryAsync(client, 27205)).GetProperty("liked").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task SignIn_WhenBothHaveAnActiveImport_TheAnonymousOneStops()
    {
        var email = BrowserClient.UniqueEmail();
        using (var account = await BrowserClient.StartAsync(_factory, Ct))
        {
            await RegisterAsync(account, email);
            (await ImportTestKit.UploadAsync(account, ImportTestKit.FixtureZip(), "export.zip", Ct)).EnsureSuccessStatusCode();
        }

        var (client, anonymousId) = await AnonymousAsync();
        using (client)
        {
            Guid anonymousImport;
            using (var import = await ImportTestKit.UploadAsync(client, ImportTestKit.FixtureZip(), "export.zip", Ct))
            {
                anonymousImport = (await import.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            }

            await SignInAsync(client, email);

            var stopped = await client.GetFromJsonAsync<JsonElement>($"/api/imports/{anonymousImport}", Ct);
            stopped.GetProperty("status").GetString().ShouldBe("failed");
            var imports = await client.GetFromJsonAsync<JsonElement>("/api/imports?page=1&pageSize=5", Ct);
            imports.GetProperty("items").EnumerateArray().Count(i => i.GetProperty("status").GetString() == "queued").ShouldBe(1);

            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.ImportItems.CountAsync(i => i.ImportJobId == anonymousImport && i.NotFoundReason == null, Ct)).ShouldBe(0);
            (await db.ImportJobs.CountAsync(j => j.UserId == anonymousId, Ct)).ShouldBe(0);
            (await db.ImportJobs.CountAsync(j => j.Status == ImportStatus.Queued && j.Id == anonymousImport, Ct)).ShouldBe(0);
        }
    }

    [Fact]
    public async Task AnonymousMember_ShowsAsAGuest_AndMovesWithTheSignIn()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = await CreateRoomAsync(host);
        var (client, anonymousId) = await AnonymousAsync();
        using (client)
        {
            using (var join = await client.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Noor" }, Ct))
            {
                join.StatusCode.ShouldBe(HttpStatusCode.OK, await join.Content.ReadAsStringAsync(Ct));
            }

            var me = await client.GetFromJsonAsync<JsonElement>(Me, Ct);
            me.GetProperty("kind").GetString().ShouldBe("anonymous", "joining keeps the anonymous session");
            me.GetProperty("displayName").GetString().ShouldBe("Noor");
            var room = await host.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}", Ct);
            room.GetProperty("members").EnumerateArray().Single(m => m.GetProperty("displayName").GetString() == "Noor")
                .GetProperty("kind").GetString().ShouldBe("guest");

            await RegisterAsync(client, BrowserClient.UniqueEmail());

            using var mine = await client.GetAsync(new Uri($"/api/rooms/{code}", UriKind.Relative), Ct);
            mine.StatusCode.ShouldBe(HttpStatusCode.OK, "the membership moved to the account");
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.RoomMembers.CountAsync(m => m.UserId == anonymousId, Ct)).ShouldBe(0);
        }
    }

    [Fact]
    public async Task Purge_DeletesIdleAndMergedAnonymousUsers_AndKeepsActiveOnes()
    {
        var (idle, idleId) = await AnonymousAsync();
        var (active, activeId) = await AnonymousAsync();
        var (merged, mergedId) = await AnonymousAsync();
        idle.Dispose();
        active.Dispose();
        using (merged)
        {
            (await SetLibraryAsync(merged, 550, liked: true, onWatchlist: false, seen: false, rating: null)).EnsureSuccessStatusCode();
            await RegisterAsync(merged, BrowserClient.UniqueEmail());
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        await db.Users.Where(u => u.Id == idleId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, now.AddDays(-32)), Ct);
        await db.Users.Where(u => u.Id == mergedId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, now.AddHours(-2)), Ct);

        await scope.ServiceProvider.GetRequiredService<AnonymousService>().PurgeAsync(Ct);

        (await db.Users.AnyAsync(u => u.Id == idleId, Ct)).ShouldBeFalse();
        (await db.Users.AnyAsync(u => u.Id == mergedId, Ct)).ShouldBeFalse();
        (await db.Users.AnyAsync(u => u.Id == activeId, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task AnonymousMembersMoodAnswer_SurvivesTheSignIn_AndThePurge()
    {
        using var host = await BrowserClient.RegisteredAsync(_factory, Ct);
        var code = await CreateRoomAsync(host, mode: "mood");
        var (client, anonymousId) = await AnonymousAsync();
        using (client)
        {
            (await client.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Noor" }, Ct)).EnsureSuccessStatusCode();
            using (var mood = await client.PutAsJsonAsync(
                $"/api/rooms/{code}/mood", new { moods = CozyOnly, maxRuntime = "any", hardNos = Array.Empty<string>(), text = (string?)null }, Ct))
            {
                mood.StatusCode.ShouldBe(HttpStatusCode.OK, await mood.Content.ReadAsStringAsync(Ct));
            }

            await RegisterAsync(client, BrowserClient.UniqueEmail());
            await using (var scope = _factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Users.Where(u => u.Id == anonymousId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, DateTimeOffset.UtcNow.AddHours(-2)), Ct);
                await scope.ServiceProvider.GetRequiredService<AnonymousService>().PurgeAsync(Ct);
                (await db.Users.AnyAsync(u => u.Id == anonymousId, Ct)).ShouldBeFalse();
            }

            var room = await client.GetFromJsonAsync<JsonElement>($"/api/rooms/{code}", Ct);
            room.GetProperty("me").GetProperty("isReady").GetBoolean().ShouldBeTrue("the mood answer moved with the membership");
        }
    }

    [Fact]
    public async Task Purge_KeepsAUserWhoseSessionMayStillBeAlive()
    {
        var (client, id) = await AnonymousAsync();
        client.Dispose();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Last seen is written once a day, so it can lag the sliding cookie by up to a day.
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, DateTimeOffset.UtcNow.AddDays(-30.5)), Ct);

        await scope.ServiceProvider.GetRequiredService<AnonymousService>().PurgeAsync(Ct);

        (await db.Users.AnyAsync(u => u.Id == id, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Create_IsLimitedByIp()
    {
        await using var limited = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RateLimits:Enabled", "true");
            b.UseSetting("RateLimits:Anonymous:PermitLimit", "2");
        });

        for (var i = 0; i < 2; i++)
        {
            using var visitor = await BrowserClient.StartAsync(limited, Ct);
            (await visitor.PostAsync(Anonymous, content: null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var third = await BrowserClient.StartAsync(limited, Ct);
        using var refused = await third.PostAsync(Anonymous, content: null, Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests, "a fresh cookie is no new count: the IP is");
    }

    private static async Task<string> CreateRoomAsync(HttpClient host, string mode = "justSwipe")
    {
        using var response = await host.PostAsJsonAsync("/api/rooms", new { name = "Friday", mode, startsAt = (string?)null }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!;
    }
}
