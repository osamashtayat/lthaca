using System.Net;
using System.Text.Json;
using Ithaca.Tests.Harness;

namespace Ithaca.Tests.Auth;

/// <summary>
/// BE-30a: <c>POST /api/auth/anonymous</c> (api-contract.md §4, ADR-0039) exists as a contract stub: it answers 501
/// <c>server.not_implemented</c> until BE-30 builds it. Like every unsafe endpoint it needs the antiforgery header.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class AnonymousStubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly Uri Anonymous = new("/api/auth/anonymous", UriKind.Relative);

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Create_WithoutSession_IsTheStub()
    {
        using var visitor = await BrowserClient.StartAsync(_factory, Ct);
        using var response = await visitor.PostAsync(Anonymous, content: null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("server.not_implemented");
    }

    [Fact]
    public async Task Create_WithoutAntiforgeryHeader_Is400()
    {
        using var bare = _factory.CreateClient();
        using var response = await bare.PostAsync(Anonymous, content: null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("auth.antiforgery_failed");
    }
}
