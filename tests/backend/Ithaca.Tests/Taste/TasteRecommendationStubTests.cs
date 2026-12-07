using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Tests.Harness;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-25a: the recommendation rows of api-contract.md §12 (ADR-0033) exist as contract stubs: access and input validation
/// answer as documented, the use case answers 501 <c>server.not_implemented</c> until BE-25 builds it.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteRecommendationStubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private IthacaApiFactory _factory = null!;
    private HttpClient _user = null!;
    private HttpClient _anonymous = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        _user = await BrowserClient.RegisteredAsync(_factory, Ct);
        _anonymous = await BrowserClient.StartAsync(_factory, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _user.Dispose();
        _anonymous.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Recommendations_Anonymous_Is401()
    {
        using var response = await _anonymous.GetAsync(new Uri("/api/taste/recommendations", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Recommendations_User_IsTheStub()
    {
        using var response = await _user.GetAsync(new Uri("/api/taste/recommendations?limit=20", UriKind.Relative), Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task Recommendations_LimitOutOfRange_Is400(int limit)
    {
        using var response = await _user.GetAsync(new Uri($"/api/taste/recommendations?limit={limit}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("limit", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    [Fact]
    public async Task Dismiss_Anonymous_Is401()
    {
        using var response = await _anonymous.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { tmdbId = 550 }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Dismiss_User_IsTheStub()
    {
        using var response = await _user.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { tmdbId = 550 }, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Dismiss_WithoutTmdbId_Is400()
    {
        using var response = await _user.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task ShouldBeTheStubAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("server.not_implemented");
    }
}
