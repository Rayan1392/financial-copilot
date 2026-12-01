using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 175: evaluates newly received monthly production and sales reports, queues the alerts and settles
/// their charges. It runs apart from report ingestion and insight generation, so a failure here stops neither.
/// Every pass is idempotent; a failed pass is simply repeated at the next interval.
/// </summary>
public sealed class MonthlyActivityAlertWorker(
    IServiceScopeFactory scopeFactory,
    MonthlyActivityAlertOptions options,
    ILogger<MonthlyActivityAlertWorker> logger) : BackgroundService
{
    private static readonly MonthlyActivityRunResult Idle = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            logger.LogInformation("Monthly activity alerts are disabled.");
            return;
        }

        logger.LogInformation(
            "Monthly activity alerts are enabled (delivery: {DeliveryEnabled}, interval: {IntervalSeconds}s).",
            options.DeliveryEnabled, options.IntervalSeconds);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.IntervalSeconds));
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<IMonthlyActivityAlertRunner>();
            var result = await runner.RunAsync(cancellationToken);
            if (result != Idle)
            {
                logger.LogInformation(
                    "Monthly activity alerts: evaluated {Evaluated} (backfilled {Backfilled}, with signals {WithSignals}); "
                    + "fanned out {FannedOut}, queued {Queued}, cap stops {CapStops}, no-credit stops {NoCreditStops}; "
                    + "charged {Charged}, not delivered {NotDelivered}, unpaid {Unpaid}; "
                    + "inbox written {InboxWritten}, inbox not deliverable {InboxNotDeliverable}.",
                    result.ReportsEvaluated, result.ReportsBackfilled, result.ReportsWithSignals,
                    result.EvaluationsFannedOut, result.MessagesQueued, result.CapStops, result.NoCreditStops,
                    result.Charged, result.NotDelivered, result.Unpaid,
                    result.InboxWritten, result.InboxNotDeliverable);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Monthly activity alert pass failed; the next interval repeats the idempotent pass.");
        }
    }
}
