using Ithaca.Application.Rooms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ithaca.Infrastructure.Jobs;

/// <summary>
/// Every <see cref="RoomPresenceOptions.SweepInterval"/>, makes members who stayed away leave their room (ADR-0042; ADR-0008:
/// a job only schedules): <see cref="RoomPresenceService"/> finds them, and each leaves in its own scope, so one failure
/// doesn't stop the others; a failed leave is logged and tried next round. Logs carry counts only. Single instance: ADR-0016.
/// </summary>
internal sealed partial class RoomPresenceJob(
    IServiceScopeFactory scopes, IOptions<RoomPresenceOptions> options, TimeProvider time, ILogger<RoomPresenceJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SweepEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(options.Value.SweepInterval, time, stoppingToken);
            try
            {
                var left = await SweepAsync(scopes, stoppingToken, e => LogLeaveFailed(logger, e));
                if (left > 0)
                {
                    LogLeft(logger, left);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogRoundFailed(logger, e);
            }
        }
    }

    /// <summary>One round: finds the away members, then each leaves in its own scope. Answers how many left.</summary>
    internal static async Task<int> SweepAsync(IServiceScopeFactory scopes, CancellationToken ct, Action<Exception>? onLeaveFailed = null)
    {
        IReadOnlyList<RoomHubMembership> away;
        await using (var scope = scopes.CreateAsyncScope())
        {
            away = await scope.ServiceProvider.GetRequiredService<RoomPresenceService>().FindAwayAsync(ct);
        }

        var left = 0;
        foreach (var member in away)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<RoomPresenceService>().LeaveAwayAsync(member, ct))
                {
                    left++;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException && onLeaveFailed is not null)
            {
                onLeaveFailed(e);
            }
        }

        return left;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An away room member couldn't leave; trying again next round")]
    private static partial void LogLeaveFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} away room members left their rooms")]
    private static partial void LogLeft(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Room presence sweep failed; trying again next round")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
