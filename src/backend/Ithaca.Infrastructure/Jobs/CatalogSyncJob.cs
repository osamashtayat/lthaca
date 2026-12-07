using Ithaca.Application.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sentry;

namespace Ithaca.Infrastructure.Jobs;

/// <summary>
/// Schedules the nightly catalog sync. A job only schedules and opens a DI scope; the work is in
/// <see cref="CatalogSyncService"/> (same rule as controllers and hubs). Plain BackgroundService, no job framework (ADR-0008).
/// Single-instance assumption: see ADR-0016 before running more than one API replica.
/// <para>Each run sends Sentry cron check-ins (<see cref="MonitorSlug"/>, ADR-0028): in progress, then ok or error, so a sync
/// that fails, hangs or never starts raises an alert. A no-op when Sentry is off.</para>
/// </summary>
internal sealed partial class CatalogSyncJob(
    IServiceScopeFactory scopes, IOptions<CatalogSyncOptions> options, TimeProvider time, ILogger<CatalogSyncJob> logger) : BackgroundService
{
    internal const string MonitorSlug = "catalog-sync";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        // A start after a missed run catches up shortly instead of waiting for the next scheduled time.
        TimeSpan? catchUp = await IsOverdueAsync(stoppingToken) ? CatchUpDelay : null;
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(catchUp ?? DelayUntilNextRun(time.GetUtcNow(), options.Value.RunAtUtc), time, stoppingToken);
            catchUp = null;
            var checkIn = SentrySdk.CaptureCheckIn(MonitorSlug, CheckInStatus.InProgress, configureMonitorOptions: monitor => Describe(monitor, options.Value.RunAtUtc));
            var succeeded = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<CatalogSyncService>().RunAsync(stoppingToken);
                succeeded = result.IsSuccess;
                if (result.IsSuccess)
                {
                    LogFinished(logger, result.Value);
                }
                else
                {
                    LogFailed(logger, result.Error.Code);
                }
            }
#pragma warning disable CA1031 // An unexpected fault (database down, a bug) must not stop the host and with it the API.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                // Pages already saved are kept; the next night's run continues from there.
                LogCrashed(logger, e);
            }
            finally
            {
                // A failure or exception reports an error check-in (an exception is logged above, never rethrown). A shutdown
                // mid-run (a deploy) sends none, so a restart doesn't page anyone; the next run, or MaxRuntime, settles it.
                if (!stoppingToken.IsCancellationRequested)
                {
                    SentrySdk.CaptureCheckIn(MonitorSlug, succeeded ? CheckInStatus.Ok : CheckInStatus.Error, checkIn);
                }
            }
        }
    }

    /// <summary>How long a catch-up run waits after startup, so a deploy settles first.</summary>
    internal static readonly TimeSpan CatchUpDelay = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Asks <see cref="CatalogSyncService.IsOverdueAsync"/> once. If the database can't answer (it may still be starting),
    /// the job doesn't catch up and keeps its normal schedule; it never stops the host.
    /// </summary>
    private async Task<bool> IsOverdueAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CatalogSyncService>().IsOverdueAsync(stoppingToken);
        }
#pragma warning disable CA1031 // A failed check only means no catch-up; the nightly schedule still runs.
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogOverdueCheckFailed(logger, e);
            return false;
        }
    }

    /// <summary>The monitor Sentry creates or updates from the first check-in: daily at the configured UTC time.</summary>
    internal static void Describe(SentryMonitorOptions monitor, TimeOnly runAtUtc)
    {
        monitor.Interval(Crontab(runAtUtc));
        monitor.TimeZone = "Etc/UTC";
        monitor.CheckInMargin = TimeSpan.FromMinutes(30);
        monitor.MaxRuntime = TimeSpan.FromHours(3);
    }

    /// <summary>A daily crontab for <paramref name="runAtUtc"/>, e.g. 03:00 → <c>0 3 * * *</c>.</summary>
    internal static string Crontab(TimeOnly runAtUtc) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{runAtUtc.Minute} {runAtUtc.Hour} * * *");

    internal static TimeSpan DelayUntilNextRun(DateTimeOffset nowUtc, TimeOnly runAtUtc)
    {
        var next = new DateTimeOffset(DateOnly.FromDateTime(nowUtc.UtcDateTime), runAtUtc, TimeSpan.Zero);
        return (next > nowUtc ? next : next.AddDays(1)) - nowUtc;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalog sync job is disabled (CatalogSync:Enabled=false)")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check for a missed catalog sync; waiting for the next scheduled run")]
    private static partial void LogOverdueCheckFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalog sync finished: {Report}")]
    private static partial void LogFinished(ILogger logger, CatalogSyncReport report);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catalog sync stopped with {Code}; pages already saved are kept")]
    private static partial void LogFailed(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Error, Message = "Catalog sync crashed; pages already saved are kept, the next run continues")]
    private static partial void LogCrashed(ILogger logger, Exception exception);
}
