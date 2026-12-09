using System.Net;
using System.Text.Json;
using Ithaca.Tests.Harness;

namespace Ithaca.Tests.Rooms;

/// <summary>
/// BE-28a: the taste-room refresh rows of api-contract.md §6 (ADR-0036) and the <c>exclude</c> of §12 exist as contract
/// stubs: they answer 501 <c>server.not_implemented</c> until BE-28 builds them; <c>exclude</c> is validated already.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class RoomRefreshStubTests(PostgresFixture postgres) : IAsyncLifetime
{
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
    public async Task Reject_IsTheStub()
    {
        using var response = await _user.PutAsync(new Uri("/api/rooms/POP-428/result/rejection", UriKind.Relative), null, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task WithdrawRejection_IsTheStub()
    {
        using var response = await _user.DeleteAsync(new Uri("/api/rooms/POP-428/result/rejection", UriKind.Relative), Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Refresh_IsTheStub()
    {
        using var response = await _user.PostAsync(new Uri("/api/rooms/POP-428/result/refresh", UriKind.Relative), null, Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Recommendations_WithExclusions_IsTheStub()
    {
        using var response = await _user.GetAsync(new Uri("/api/taste/recommendations?limit=20&exclude=550,680", UriKind.Relative), Ct);

        await ShouldBeTheStubAsync(response);
    }

    [Fact]
    public async Task Recommendations_WithoutExclusions_IsUnchanged()
    {
        using var response = await _user.GetAsync(new Uri("/api/taste/recommendations?exclude=", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, "a new user isn't ready: the live path, not the stub");
    }

    [Fact]
    public async Task Recommendations_ExcludingMoreThan200Films_Is400TooManyExcluded()
    {
        var exclude = string.Join(',', Enumerable.Range(1, 201));
        using var response = await _user.GetAsync(new Uri($"/api/taste/recommendations?exclude={exclude}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("taste.too_many_excluded");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("550,,680")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task Recommendations_WithAMalformedExclude_Is400OnExclude(string exclude)
    {
        using var response = await _user.GetAsync(new Uri($"/api/taste/recommendations?exclude={Uri.EscapeDataString(exclude)}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("errors").TryGetProperty("exclude", out _).ShouldBeTrue(problem.RootElement.ToString());
    }

    private static async Task ShouldBeTheStubAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("server.not_implemented");
    }
}
