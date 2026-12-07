using Ithaca.Application.Catalog;
using Ithaca.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Ithaca.Tests.Jobs;

public sealed class CatalogSyncJobTests
{
    [Theory]
    [InlineData("2026-11-12T01:00:00Z", 2)]
    [InlineData("2026-11-12T03:00:00Z", 24)]
    [InlineData("2026-11-12T04:00:00Z", 23)]
    public void DelayUntilNextRun_PicksTheNextThreeAm(string now, int expectedHours) =>
        CatalogSyncJob.DelayUntilNextRun(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), new TimeOnly(3, 0))
            .ShouldBe(TimeSpan.FromHours(expectedHours));

    /// <summary>An unexpected fault in a run must not stop the host (and the API with it): the job waits for the next night.</summary>
    [Fact]
    public async Task A_run_that_throws_keeps_the_job_alive_for_the_next_night()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 12, 2, 0, 0, TimeSpan.Zero));
        var attempts = new SemaphoreSlim(0);
        var services = new ServiceCollection();
        services.AddScoped<CatalogSyncService>(_ =>
        {
            attempts.Release();
            throw new InvalidOperationException("database down");
        });
        await using var provider = services.BuildServiceProvider();
        var job = new CatalogSyncJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new CatalogSyncOptions { Enabled = true, RunAtUtc = new TimeOnly(3, 0) }),
            time,
            NullLogger<CatalogSyncJob>.Instance);

        await job.StartAsync(ct);
        try
        {
            (await NextRunAsync(job, time, attempts, ct)).ShouldBeTrue(); // the first run throws
            (await NextRunAsync(job, time, attempts, ct)).ShouldBeTrue(); // the job survived and runs the next night
            job.ExecuteTask!.IsCompleted.ShouldBeFalse();
        }
        finally
        {
            await job.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Steps the fake clock a day at a time until the job starts a run. The job arms its delay on a background thread, so a
    /// single step could land before the timer exists. False if the job stopped (it crashed) or never ran.
    /// </summary>
    private static async Task<bool> NextRunAsync(CatalogSyncJob job, FakeTimeProvider time, SemaphoreSlim attempts, CancellationToken ct)
    {
        for (var night = 0; night < 40; night++)
        {
            if (job.ExecuteTask is { IsCompleted: true })
            {
                return false;
            }

            time.Advance(TimeSpan.FromDays(1));
            if (await attempts.WaitAsync(TimeSpan.FromMilliseconds(250), ct))
            {
                return true;
            }
        }

        return false;
    }
}
