using Ithaca.Application.Catalog;
using Ithaca.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Ithaca.Tests.Jobs;

/// <summary>The missed-run (catch-up) check at the job's startup.</summary>
public sealed class CatalogSyncJobCatchUpTests
{
    /// <summary>If the missed-run check can't reach the database at startup, the job keeps its normal schedule.</summary>
    [Fact]
    public async Task A_failed_missed_run_check_keeps_the_job_running()
    {
        var ct = TestContext.Current.CancellationToken;
        var checks = new SemaphoreSlim(0);
        var services = new ServiceCollection();
        services.AddScoped<CatalogSyncService>(_ =>
        {
            checks.Release();
            throw new InvalidOperationException("database starting");
        });
        await using var provider = services.BuildServiceProvider();
        var job = new CatalogSyncJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new CatalogSyncOptions { Enabled = true, RunAtUtc = new TimeOnly(3, 0) }),
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero)),
            NullLogger<CatalogSyncJob>.Instance);

        await job.StartAsync(ct);
        try
        {
            (await checks.WaitAsync(TimeSpan.FromSeconds(10), ct)).ShouldBeTrue();
            await Task.Delay(200, ct);
            job.ExecuteTask!.IsCompleted.ShouldBeFalse("the job is waiting for 03:00, not stopped");
        }
        finally
        {
            await job.StopAsync(CancellationToken.None);
        }
    }
}
