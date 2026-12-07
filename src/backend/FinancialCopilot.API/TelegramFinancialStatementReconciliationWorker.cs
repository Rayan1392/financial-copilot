using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.API;

/// <summary>Starts due Feature 143 fetches and rechecks incomplete income statements.</summary>
public sealed class TelegramFinancialStatementReconciliationWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    Microsoft.Extensions.Options.IOptions<TelegramChannelFinancialStatementOptions> configured,
    ILogger<TelegramFinancialStatementReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), clock);
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Feature 143 reconciliation scan failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scanScope = scopes.CreateAsyncScope();
        var auth = scanScope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var delay = configured.Value.InitialDelayMinutes;
        var due = await TelegramChannelFinancialStatementReconciliationScan.DueAsync(auth, clock.GetUtcNow(), delay, cancellationToken);

        foreach (var id in due.Scheduled)
            await RunAsync(id, scheduled: true, cancellationToken);
        foreach (var id in due.Partial)
            await RunAsync(id, scheduled: false, cancellationToken);

        var overdue = await TelegramChannelFinancialStatementReconciliationScan.OverdueAsync(auth, clock.GetUtcNow(), delay, cancellationToken);
        if (overdue.Count > 0)
            logger.LogWarning(
                "Feature 143 has {OverdueCount} scheduled financial statement fetches overdue by more than {OverdueMinutes} minutes; oldest received at {OldestReceivedAtUtc}.",
                overdue.Count, (int)TelegramChannelFinancialStatementReconciliationScan.OverdueAfter.TotalMinutes,
                overdue.OldestReceivedAtUtc);
    }

    private async Task RunAsync(Guid checkpointId, bool scheduled, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<TelegramChannelFinancialStatementHandler>();
            if (scheduled)
                await handler.ProcessScheduledAsync(checkpointId, cancellationToken);
            else
                await handler.ReconcilePendingAsync(checkpointId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Feature 143 scheduled processing failed for checkpoint {CheckpointId}.", checkpointId);
        }
    }
}
