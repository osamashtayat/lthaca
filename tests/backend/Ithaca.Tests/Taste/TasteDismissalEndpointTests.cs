using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Taste;

/// <summary>BE-25: "Not for me" (<c>POST /api/taste/dismissals</c>, api-contract.md §12, ADR-0033) through the real API.</summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteDismissalEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int FightClub = 550;
    private const int Inception = 27205;

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Dismiss_Twice_Is204_AndStoresOneRow()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        (await DismissAsync(user, FightClub)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DismissAsync(user, FightClub)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var userId = Guid.Parse((await user.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("id").GetString()!);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.TasteDismissals.CountAsync(d => d.UserId == userId, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Dismiss_AtTheSameTime_IsAlways204()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DismissAsync(user, Inception)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.NoContent);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Dismiss_UnknownFilm_Is404()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await DismissAsync(user, 999_999_999);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("film.not_found");
    }

    [Fact]
    public async Task Dismiss_Anonymous_Is401()
    {
        using var anonymous = await BrowserClient.StartAsync(_factory, Ct);

        using var response = await DismissAsync(anonymous, FightClub);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Dismiss_WithoutTmdbId_Is400()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);

        using var response = await user.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static Task<HttpResponseMessage> DismissAsync(HttpClient client, int tmdbId) =>
        client.PostAsJsonAsync(new Uri("/api/taste/dismissals", UriKind.Relative), new { tmdbId }, Ct);
}
