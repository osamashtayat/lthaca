using Ithaca.Application.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Ithaca.Infrastructure.Jobs;

/// <summary>
/// Deletes anonymous users (ADR-0039) idle for 30 days, and those moved to an account an hour ago, after a last sweep into
/// it (ADR-0008: a job only schedules). Every <see cref="Interval"/>, starting one <see cref="Interval"/> after startup; a
/// full round is repeated at once until it deletes less than a batch. A failed round is logged and tried next time.
/// Logs carry counts only. Single instance: ADR-0016.
/// </summary>
internal sealed partial class AnonymousPurgeJob(IServiceScopeFactory scopes, TimeProvider time, ILogger<AnonymousPurgeJob> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Interval, time, stoppingToken);
            try
            {
                int deleted;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    deleted = await scope.ServiceProvider.GetRequiredService<AnonymousService>().PurgeAsync(stoppingToken);
                    if (deleted > 0)
                    {
                        LogPurged(logger, deleted);
                    }
                }
                while (deleted >= AnonymousService.PurgeBatchSize && !stoppingToken.IsCancellationRequested);
            }
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogRoundFailed(logger, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Count} anonymous users")]
    private static partial void LogPurged(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Anonymous user purge failed; trying again next round")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
