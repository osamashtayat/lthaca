using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Application.Taste;
using Ithaca.Domain.Films;
using Ithaca.Domain.Taste;
using Ithaca.Infrastructure.Ai;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Taste;

/// <summary>
/// BE-25: the vector search behind By taste recommendations (<c>IAppDbContext.NearestAsync</c>) and the source films of a
/// <c>TasteProfile</c>. Its own database: <see cref="FilmCount"/> embedded films close to one direction, more than
/// pgvector's <c>hnsw.ef_search</c> of 40; every other one has fewer than <see cref="PopularVotes"/> votes.
/// </summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class TasteVectorSearchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int FilmBase = 796000;
    private const int FilmCount = 120;

    /// <summary>The vote count the iterative-scan test filters on; even-indexed films have it, odd-indexed ones don't.</summary>
    private const int PopularVotes = 1000;

    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await IthacaApiFactory.StartAsync(await postgres.CreateDatabaseAsync(Ct));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var fake = new FakeEmbeddingClient();
        var texts = new List<string> { "cluster taste" };
        texts.AddRange(Enumerable.Range(0, FilmCount).Select(i => $"noise {i}"));
        var vectors = (await fake.EmbedAsync(texts, EmbeddingInputType.Document, Ct)).Value;
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < FilmCount; i++)
        {
            var film = Film.Create(FilmBase + i, $"Vector film {i}", now);
            var votes = i % 2 == 0 ? PopularVotes * 5 : PopularVotes / 2;
            film.UpdateDetails($"Vector film {i}", 1980 + (i % 40), "Overview", null, 100, ["Drama"], 10, null, 7, votes, "en", now);
            film.SetEmbedding(
                vectors[0].Zip(vectors[1 + i], (c, n) => (c * 0.9f) + (n * 0.3f)).ToArray(), fake.ModelName, new string('a', Film.EmbeddingSourceHashLength));
            db.Films.Add(film);
        }

        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    /// <summary>
    /// The HNSW index itself: with sequential scans and iterative scans off (pgvector before 1.0, or a database that turns
    /// them off), a plain nearest-first query stops at <c>hnsw.ef_search</c> rows; <c>NearestAsync</c> turns iterative scan
    /// on for its own query and doesn't, even with a filter. Half the films pass the filter, so the <c>ef_search</c> of 60
    /// that <c>NearestAsync</c> sets would yield about 30 of the 60 asked for: only iterative scanning returns all 60. The
    /// settings are transaction-local, so the plain query afterwards is back at the session's settings.
    /// </summary>
    [Fact]
    public async Task NearestAsync_ThroughTheIndex_ReturnsMoreThanEfSearch()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vector = (await db.Films.AsNoTracking().FirstAsync(f => f.TmdbId == FilmBase, Ct)).Embedding!;
        await db.Database.OpenConnectionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SET enable_seqscan = off; SET hnsw.iterative_scan = off", Ct);
        var films = db.Films.AsNoTracking().Where(f => f.Embedding != null && f.VoteCount >= PopularVotes);
        const int count = FilmCount / 2;

        var plain = await db.NearestFirst(films, vector).Take(count).Select(f => f.Id).ToListAsync(Ct);
        var nearest = await db.NearestAsync(films, vector, count, Ct);
        var plainAfter = await db.NearestFirst(films, vector).Take(count).Select(f => f.Id).ToListAsync(Ct);

        plain.Count.ShouldBeLessThanOrEqualTo(40, "the test must go through the HNSW index");
        plainAfter.Count.ShouldBeLessThanOrEqualTo(40, "NearestAsync's settings must end with its transaction");
        nearest.Count.ShouldBe(count, "every film that passes the filter, past what ef_search alone finds");
        var ids = nearest.Select(n => n.FilmId).ToList();
        (await db.Films.CountAsync(f => ids.Contains(f.Id) && f.VoteCount >= PopularVotes, Ct)).ShouldBe(count);
        nearest.Select(n => n.Similarity).ShouldBeInOrder(SortDirection.Descending);
        nearest[0].Similarity.ShouldBe(1, 1e-4, "the query vector is the first film's own");
    }

    [Fact]
    public async Task TasteAsync_ReturnsTheSourceFilms_WithDismissalsAtMinusHalf()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        var userId = Guid.Parse((await user.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("id").GetString()!);
        using (var put = await user.PutAsJsonAsync($"/api/library/{FilmBase}", new { liked = true, onWatchlist = false, seen = false, rating = (decimal?)null }, Ct))
        {
            put.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dismissed = await db.Films.Where(f => f.TmdbId == FilmBase + 1).Select(f => f.Id).SingleAsync(Ct);
        db.TasteDismissals.Add(TasteDismissal.Create(userId, dismissed, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(Ct);

        var taste = await scope.ServiceProvider.GetRequiredService<TasteProfileReader>().TasteAsync(userId, Ct);

        taste.ShouldNotBeNull();
        taste.Sources.Select(s => (s.TmdbId, s.Weight)).ShouldBe([(FilmBase, 1.0), (FilmBase + 1, TasteProfile.DismissalWeight)], ignoreOrder: true);
        taste.Profile.EmbeddingModel.ShouldBe(new FakeEmbeddingClient().ModelName);
    }

    [Fact]
    public async Task TasteAsync_FilmLikedAndDismissed_CountsOnceWithTheLibraryWeight()
    {
        using var user = await BrowserClient.RegisteredAsync(_factory, Ct);
        var userId = Guid.Parse((await user.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("id").GetString()!);
        using (var put = await user.PutAsJsonAsync($"/api/library/{FilmBase + 2}", new { liked = true, onWatchlist = false, seen = false, rating = (decimal?)null }, Ct))
        {
            put.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var film = await db.Films.Where(f => f.TmdbId == FilmBase + 2).Select(f => f.Id).SingleAsync(Ct);
        db.TasteDismissals.Add(TasteDismissal.Create(userId, film, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(Ct);

        var taste = await scope.ServiceProvider.GetRequiredService<TasteProfileReader>().TasteAsync(userId, Ct);

        taste.ShouldNotBeNull();
        taste.Sources.Select(s => (s.TmdbId, s.Weight)).ShouldBe([(FilmBase + 2, 1.0)]);
    }
}
