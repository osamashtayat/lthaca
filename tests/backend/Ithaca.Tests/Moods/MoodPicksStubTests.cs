using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Tests.Harness;

namespace Ithaca.Tests.Moods;

/// <summary>
/// BE-29a: the mood-picks rows of api-contract.md §15 (ADR-0038) exist as contract stubs: they answer 501
/// <c>server.not_implemented</c> until BE-29 builds them; the refine body is validated already.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class MoodPicksStubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] CozyOnly = ["cozy"];

    private IthacaApiFactory _factory = null!;
    private HttpClient _user = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        _user = await BrowserClient.RegisteredAsync(_factory, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _user.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Create_IsTheStub()
    {
        using var response = await _user.PostAsJsonAsync(
            "/api/moods", new { moods = CozyOnly, maxRuntime = "any", language = (string?)null, text = "rainy sunday" }, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Get_IsTheStub()
    {
        using var response = await _user.GetAsync(new Uri($"/api/moods/{Guid.NewGuid()}", UriKind.Relative), Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Refine_IsTheStub()
    {
        using var response = await _user.PostAsJsonAsync($"/api/moods/{Guid.NewGuid()}/refine", new { nudge = "lighter", text = (string?)null }, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Refine_WithoutNudgeOrText_Is400OnNudge()
    {
        using var response = await _user.PostAsJsonAsync($"/api/moods/{Guid.NewGuid()}/refine", new { nudge = (string?)null, text = "  " }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("nudge", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    [Fact]
    public async Task Create_Anonymous_Is401()
    {
        using var anonymous = _factory.CreateClient();
        using var response = await anonymous.PostAsJsonAsync("/api/moods", new { moods = Array.Empty<string>(), maxRuntime = "any" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task ShouldBeTheStubAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("server.not_implemented");
    }
}
