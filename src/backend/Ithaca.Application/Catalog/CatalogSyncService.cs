using Ithaca.Application.Common;
using Ithaca.Application.Tmdb;
using Ithaca.Domain.Films;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Catalog;

/// <summary>
/// TMDB → <c>films</c> sync (ADR-0003). Pages through TMDB's most popular films and upserts each by <c>TmdbId</c> (display
/// data only, through <see cref="CatalogFilmWriter"/>, the add-a-film step the import shares); re-fetches by id every film user data references that this run hasn't refreshed yet, marking the ones TMDB
/// no longer knows unavailable (ADR-0019); deletes only unreferenced films not refreshed within
/// <see cref="CatalogSyncOptions.MaxAgeDays"/> (TMDB's 6-month caching limit) and cached trailers older than
/// <see cref="FilmTrailer.MaxAge"/>; gives the remaining films their Wikidata
/// facts (<see cref="WikidataEnricher"/>); then embeds the facts' text (<see cref="FilmEmbedder"/>; never TMDB text,
/// ADR-0017). Saves once per page and once per refresh, Wikidata or embedding batch, so a failure mid-run keeps the work
/// already done; the next run continues. A failure before the purge skips it. Called by <c>CatalogSyncJob</c> and the
/// <c>--sync-catalog</c> command.
/// </summary>
public sealed class CatalogSyncService(
    IAppDbContext db,
    ITmdbClient tmdb,
    CatalogFilmWriter writer,
    WikidataEnricher facts,
    FilmEmbedder embedder,
    IOptions<CatalogSyncOptions> options,
    TimeProvider time)
{
    /// <summary>Referenced films per save in the refresh step.</summary>
    private const int RefreshBatchSize = 50;

    /// <summary>
    /// Whether the last scheduled run (<see cref="CatalogSyncOptions.RunAtUtc"/>) was missed: no film was synced since that
    /// time, or the catalog is empty. <c>CatalogSyncJob</c> asks once at startup, so a server that was down or deploying at
    /// the scheduled time catches up instead of waiting a day. Approximate by design: a run cut off part-way, or a film an
    /// import added since, counts as a run; the next night's run completes the catalog as before.
    /// </summary>
    public async Task<bool> IsOverdueAsync(CancellationToken ct)
    {
        var lastSynced = await db.Films.MaxAsync(f => (DateTimeOffset?)f.SyncedAt, ct);
        return IsOverdue(lastSynced, time.GetUtcNow(), options.Value.RunAtUtc);
    }

    /// <summary>The rule behind <see cref="IsOverdueAsync"/>: nothing synced since the most recent scheduled time.</summary>
    public static bool IsOverdue(DateTimeOffset? lastSynced, DateTimeOffset nowUtc, TimeOnly runAtUtc)
    {
        var today = new DateTimeOffset(DateOnly.FromDateTime(nowUtc.UtcDateTime), runAtUtc, TimeSpan.Zero);
        var lastScheduled = today <= nowUtc ? today : today.AddDays(-1);
        return lastSynced is null || lastSynced < lastScheduled;
    }

    public async Task<Result<CatalogSyncReport>> RunAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var runStartedAt = time.GetUtcNow();
        int pages = 0, added = 0, updated = 0, skipped = 0;

        for (var page = 1; page <= settings.Pages; page++)
        {
            var summaries = await tmdb.GetCatalogPageAsync(page, ct);
            if (!summaries.IsSuccess)
            {
                return summaries.Error;
            }

            if (summaries.Value.Count == 0)
            {
                break;
            }

            var ids = summaries.Value.Select(s => s.TmdbId).ToList();
            var existing = await db.Films.Where(f => ids.Contains(f.TmdbId)).ToDictionaryAsync(f => f.TmdbId, ct);

            foreach (var summary in summaries.Value)
            {
                var details = await tmdb.GetFilmDetailsAsync(summary.TmdbId, ct);
                if (!details.IsSuccess)
                {
                    return details.Error;
                }

                var written = details.Value is { } d ? writer.Write(existing.GetValueOrDefault(d.TmdbId), d, time.GetUtcNow()) : null;
                if (written is null)
                {
                    skipped++;
                }
                else if (written.Added)
                {
                    added++;
                }
                else
                {
                    updated++;
                }
            }

            await db.SaveChangesAsync(ct);
            pages++;
        }

        var refresh = await RefreshReferencedAsync(runStartedAt, ct);
        if (!refresh.IsSuccess)
        {
            return refresh.Error;
        }

        // Orphans only: referenced films were just refreshed, and the RESTRICT foreign keys would reject them anyway.
        var cutoff = time.GetUtcNow().AddDays(-settings.MaxAgeDays);
        var referenced = ReferencedFilmIds();
        var purged = await db.Films.Where(f => f.SyncedAt < cutoff && !referenced.Contains(f.Id)).ExecuteDeleteAsync(ct);

        // Cached trailers are TMDB data too; the trailer service never serves them past MaxAge either.
        var trailerCutoff = time.GetUtcNow() - FilmTrailer.MaxAge;
        var trailersPurged = await db.FilmTrailers.Where(t => t.FetchedAt < trailerCutoff).ExecuteDeleteAsync(ct);

        // After the purge, so no batch is spent on films about to go. A Wikidata failure fails the run; TMDB work is kept.
        var enrichment = await facts.RunAsync(ct);
        if (!enrichment.IsSuccess)
        {
            return enrichment.Error;
        }

        var embedded = await embedder.RunAsync(ct);
        if (!embedded.IsSuccess)
        {
            return embedded.Error;
        }

        return new CatalogSyncReport(
            pages, added, updated, skipped, embedded.Value, purged, enrichment.Value.Enriched, enrichment.Value.Unmatched,
            refresh.Value.Refreshed, refresh.Value.Unavailable, trailersPurged);
    }

    /// <summary>
    /// The films user data points at: the one definition of "referenced" for the refresh and the purge (ADR-0019). Tasks
    /// that add references to films (deck items, votes, dismissals, a room's recommended films) extend it.
    /// </summary>
    private IQueryable<Guid> ReferencedFilmIds() =>
        db.UserFilms.Select(u => u.FilmId)
            .Union(db.DeckItems.Select(i => i.FilmId))
            .Union(db.TasteDismissals.Select(d => d.FilmId))
            .Union(db.Rooms.SelectMany(r => r.ResultRecommendations)); // ADR-0034: no FK, so the purge must skip them

    /// <summary>
    /// Re-fetches by TMDB id every referenced film this run hasn't refreshed (it may have left TMDB's popular pages), in
    /// TMDB-id order, saving every <see cref="RefreshBatchSize"/>. A 404 (or a reply without a valid title) keeps the row
    /// but clears its TMDB display fields.
    /// </summary>
    private async Task<Result<(int Refreshed, int Unavailable)>> RefreshReferencedAsync(DateTimeOffset runStartedAt, CancellationToken ct)
    {
        var referenced = ReferencedFilmIds();
        int refreshed = 0, unavailable = 0, lastTmdbId = 0;
        while (true)
        {
            var afterTmdbId = lastTmdbId;
            var films = await db.Films
                .Where(f => f.TmdbId > afterTmdbId && f.SyncedAt < runStartedAt && referenced.Contains(f.Id))
                .OrderBy(f => f.TmdbId)
                .Take(RefreshBatchSize)
                .ToListAsync(ct);
            if (films.Count == 0)
            {
                return (refreshed, unavailable);
            }

            foreach (var film in films)
            {
                var details = await tmdb.GetFilmDetailsAsync(film.TmdbId, ct);
                if (!details.IsSuccess)
                {
                    return details.Error;
                }

                // Gone from TMDB, or served without a usable title: either way we can't refresh it, and keeping its old TMDB
                // data past MaxAgeDays is what ADR-0019 rules out.
                var now = time.GetUtcNow();
                if (details.Value is { } d && writer.Write(film, d, now) is not null)
                {
                    refreshed++;
                }
                else
                {
                    film.MarkUnavailable(now);
                    unavailable++;
                }
            }

            await db.SaveChangesAsync(ct);
            lastTmdbId = films[^1].TmdbId;
        }
    }
}
