using System.Net;
using System.Xml.Linq;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Seo;

/// <summary>BE-31 (ADR-0040 §6): the sitemap lists the public pages and every available film, end to end.</summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class SitemapEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Sitemap_ListsStaticPagesAndAvailableFilms_NotUnavailableOnes()
    {
        var available = Random.Shared.Next(900_000_000, 1_900_000_000);
        var unavailable = available + 1;
        var syncedAt = new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.Zero);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Films.Add(Film.Create(available, "Listed", syncedAt));
            var gone = Film.Create(unavailable, "Gone", syncedAt);
            gone.MarkUnavailable(syncedAt);
            db.Films.Add(gone);
            await db.SaveChangesAsync(Ct);
        }

        var response = await _factory.CreateClient().GetAsync(new Uri("/api/seo/sitemap.xml", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/xml");
        response.Headers.CacheControl?.Public.ShouldBeTrue();
        response.Headers.CacheControl?.MaxAge.ShouldBe(TimeSpan.FromHours(1));

        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        xml.Root!.Name.ShouldBe(Ns + "urlset");
        var urls = xml.Root.Elements(Ns + "url").ToDictionary(u => u.Element(Ns + "loc")!.Value, u => u.Element(Ns + "lastmod")?.Value);

        foreach (var path in new[] { "/", "/browse", "/rooms", "/terms", "/privacy" })
        {
            urls.ShouldContainKey("https://ithacamovies.com" + path);
        }

        urls.ShouldContainKeyAndValue($"https://ithacamovies.com/films/{available}", "2026-12-01");
        urls.ShouldNotContainKey($"https://ithacamovies.com/films/{unavailable}");
        urls.Keys.ShouldNotContain(k => k.Contains("/deck", StringComparison.Ordinal) || k.Contains("/rooms/", StringComparison.Ordinal));
    }
}
