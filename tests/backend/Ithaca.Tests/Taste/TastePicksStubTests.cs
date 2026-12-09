using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Tests.Harness;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-14b: the film picker rows of api-contract.md §12 (ADR-0029) exist as contract stubs: access and input validation
/// answer as documented, the use case answers 501 <c>server.not_implemented</c> until BE-14c builds it.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TastePicksStubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly int[] TenPicks = [.. Enumerable.Range(1, 10)];
    private static readonly int[] OnePick = [550];

    private IthacaApiFactory _factory = null!;
    private HttpClient _host = null!;
    private HttpClient _anonymous = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        _host = await BrowserClient.RegisteredAsync(_factory, Ct);
        _anonymous = await BrowserClient.StartAsync(_factory, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _host.Dispose();
        _anonymous.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Picks_Anonymous_Is401()
    {
        using var response = await _anonymous.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = TenPicks }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Picks_Guest_Is401()
    {
        var code = await CreateRoomAsync();
        using var guest = await JoinAsGuestAsync(code);

        using var response = await guest.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = TenPicks }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Picks_User_IsTheStub()
    {
        using var response = await _host.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = TenPicks }, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(21)]
    public async Task Picks_CountOutsideTenToTwenty_Is400(int count)
    {
        using var response = await _host.PostAsJsonAsync("/api/taste/picks", new { tmdbIds = Enumerable.Range(1, count) }, Ct);

        await ShouldBeTmdbIdsErrorAsync(response);
    }

    [Fact]
    public async Task Picks_WithoutTmdbIds_Is400()
    {
        using var response = await _host.PostAsJsonAsync("/api/taste/picks", new { }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RoomTaste_Member_IsTheStub()
    {
        var code = await CreateRoomAsync();
        using var guest = await JoinAsGuestAsync(code);

        using var asHost = await _host.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = TenPicks }, Ct);
        using var asGuest = await guest.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = TenPicks }, Ct);

        await ShouldBeTheStubAsync(asHost);
        await ShouldBeTheStubAsync(asGuest);
    }

    [Fact]
    public async Task RoomTaste_Anonymous_Is401()
    {
        var code = await CreateRoomAsync();

        using var response = await _anonymous.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = TenPicks }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RoomTaste_NotAMember_Is403()
    {
        var code = await CreateRoomAsync();
        using var stranger = await BrowserClient.RegisteredAsync(_factory, Ct, "Stranger");

        using var response = await stranger.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = TenPicks }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ProblemCodeAsync(response)).ShouldBe("room.not_member");
    }

    [Fact]
    public async Task RoomTaste_UnknownRoom_Is404()
    {
        using var response = await _host.PutAsJsonAsync("/api/rooms/ZZZ-999/taste", new { tmdbIds = TenPicks }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(response)).ShouldBe("room.not_found");
    }

    [Fact]
    public async Task RoomTaste_TooFewPicks_Is400()
    {
        var code = await CreateRoomAsync();

        using var response = await _host.PutAsJsonAsync($"/api/rooms/{code}/taste", new { tmdbIds = OnePick }, Ct);

        await ShouldBeTmdbIdsErrorAsync(response);
    }

    private async Task<string> CreateRoomAsync()
    {
        using var response = await _host.PostAsJsonAsync("/api/rooms", new { name = "Picks", mode = "justSwipe", startsAt = (string?)null }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!;
    }

    private async Task<HttpClient> JoinAsGuestAsync(string code)
    {
        var guest = await BrowserClient.StartAsync(_factory, Ct);
        using var join = await guest.PostAsJsonAsync($"/api/rooms/{code}/join", new { displayName = "Omar" }, Ct);
        join.StatusCode.ShouldBe(HttpStatusCode.OK, await join.Content.ReadAsStringAsync(Ct));
        return guest;
    }

    private static async Task ShouldBeTheStubAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented, await response.Content.ReadAsStringAsync(Ct));
        (await ProblemCodeAsync(response)).ShouldBe("server.not_implemented");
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
