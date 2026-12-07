using Ithaca.Application.Catalog;
using Ithaca.Application.Common;
using Ithaca.Application.Tmdb;
using Ithaca.Domain.Films;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ithaca.Tests.Catalog;

/// <summary>The sync against a real pgvector database with the Fake TMDB client (3 sample films, already seeded in Development).</summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class CatalogSyncServiceTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Run_UpsertsAndPurgesStale()
    {
        await using var factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stale = Film.Create(424242, "Old Film", DateTimeOffset.UtcNow.AddDays(-200));
        db.Films.Add(stale);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await scope.ServiceProvider.GetRequiredService<CatalogSyncService>().RunAsync(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Pages.ShouldBe(1);
        (result.Value.Added + result.Value.Updated).ShouldBe(3);
        result.Value.Purged.ShouldBeGreaterThanOrEqualTo(1);
        (await db.Films.AnyAsync(f => f.TmdbId == 424242, TestContext.Current.CancellationToken)).ShouldBeFalse("older than the 6-month TMDB cache limit");
    }

    [Theory]
    [InlineData(null, "2026-11-12T10:00:00Z", true)] // empty catalog: catch up
    [InlineData("2026-11-12T03:20:00Z", "2026-11-12T10:00:00Z", false)] // today's run happened
    [InlineData("2026-11-11T03:20:00Z", "2026-11-12T10:00:00Z", true)] // today's 03:00 was missed
    [InlineData("2026-11-11T03:20:00Z", "2026-11-12T02:00:00Z", false)] // before 03:00: yesterday's run counts
    [InlineData("2026-11-10T03:20:00Z", "2026-11-12T02:00:00Z", true)] // before 03:00, and yesterday's was missed
    public void IsOverdue_WhenNothingSyncedSinceTheLastScheduledTime(string? lastSynced, string now, bool expected) =>
        CatalogSyncService.IsOverdue(
                lastSynced is null ? null : DateTimeOffset.Parse(lastSynced, System.Globalization.CultureInfo.InvariantCulture),
                DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture),
                new TimeOnly(3, 0))
            .ShouldBe(expected);

    [Fact]
    public async Task IsOverdue_IsFalseRightAfterAFilmWasSynced()
    {
        await using var factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Films.Add(Film.Create(454545, "Just Synced", DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await scope.ServiceProvider.GetRequiredService<CatalogSyncService>().IsOverdueAsync(TestContext.Current.CancellationToken))
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Run_WhenTmdbFails_ReturnsTheErrorAndPurgesNothing()
    {
        await using var factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Films.Add(Film.Create(434343, "Stale But Kept", DateTimeOffset.UtcNow.AddDays(-200)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = new CatalogSyncService(
            db, new FailingTmdb(), new CatalogFilmWriter(db), scope.ServiceProvider.GetRequiredService<WikidataEnricher>(),
            scope.ServiceProvider.GetRequiredService<FilmEmbedder>(), Options.Create(new CatalogSyncOptions()), TimeProvider.System);

        var result = await service.RunAsync(TestContext.Current.CancellationToken);

        result.Error.ShouldBe(TmdbErrors.Unavailable);
        (await db.Films.AnyAsync(f => f.TmdbId == 434343, TestContext.Current.CancellationToken)).ShouldBeTrue("a failed run must not purge");
    }

    private sealed class FailingTmdb : ITmdbClient
    {
        public Task<Result<IReadOnlyList<TmdbFilmSummary>>> GetCatalogPageAsync(int page, CancellationToken ct) =>
            Task.FromResult<Result<IReadOnlyList<TmdbFilmSummary>>>(TmdbErrors.Unavailable);

        public Task<Result<TmdbFilmDetails?>> GetFilmDetailsAsync(int tmdbId, CancellationToken ct) =>
            Task.FromResult<Result<TmdbFilmDetails?>>(TmdbErrors.Unavailable);

        public Task<Result<IReadOnlyList<TmdbVideo>>> GetTrailersAsync(int tmdbId, CancellationToken ct) =>
            Task.FromResult<Result<IReadOnlyList<TmdbVideo>>>(TmdbErrors.Unavailable);

        public Task<Result<IReadOnlyList<TmdbSearchResult>>> SearchFilmsAsync(string title, int? year, CancellationToken ct) =>
            Task.FromResult<Result<IReadOnlyList<TmdbSearchResult>>>(TmdbErrors.Unavailable);
    }
}
