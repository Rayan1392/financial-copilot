using FinancialCopilot.Application.FinancialData.Options.Selection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.FinancialData.Options;

/// <summary>
/// Feature 196 task 6.3: deletes option selection snapshots past their <c>ExpiresAt</c>
/// (<see cref="OptionSelectionOptions.SnapshotRetentionDays"/> after creation), once an hour after start and then
/// daily. Runs even while the selection switch is off, so turning it off never keeps old snapshots.
/// </summary>
public sealed class OptionSelectionSnapshotRetentionService(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<OptionSelectionSnapshotRetentionService> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRun = TimeSpan.FromHours(1);
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRun, time, stoppingToken);
            using var timer = new PeriodicTimer(Every, time);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IOptionSelectionSnapshotStore>();
            var deleted = await store.DeleteExpiredAsync(time.GetUtcNow(), cancellationToken);
            if (deleted > 0)
                logger.LogInformation("Option selection retention deleted {Deleted} expired snapshots.", deleted);
            return deleted;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Option selection retention run failed; it runs again in {Hours} hours.", Every.TotalHours);
            return 0;
        }
    }
}
