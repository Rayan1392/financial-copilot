using FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;

namespace FinancialCopilot.Worker;

/// <summary>
/// BUG-133: every <see cref="MonthlyReportCatchUpOptions.IntervalSeconds"/>, reads Codal's list of monthly activity
/// letters and fetches the monthly production/sales reports that the channel posts did not bring. One pass at a time;
/// a failed pass is logged and the next interval repeats it (every step is idempotent).
/// </summary>
public sealed class MonthlyReportCatchUpWorker(
    IServiceScopeFactory scopeFactory,
    MonthlyReportCatchUpOptions options,
    ILogger<MonthlyReportCatchUpWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            logger.LogInformation("Monthly report catch-up is disabled.");
            return;
        }

        logger.LogInformation(
            "Monthly report catch-up is enabled (interval {IntervalSeconds}s, lookback {LookbackDays} d, initial {InitialLookbackDays} d, " +
            "max {MaxFetchesPerPass} fetches a pass).",
            options.IntervalSeconds, options.LookbackDays, options.InitialLookbackDays, options.MaxFetchesPerPass);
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
            var runner = scope.ServiceProvider.GetRequiredService<MonthlyReportCatchUpRunner>();
            var result = await runner.RunAsync(cancellationToken);
            logger.LogInformation(
                "Monthly report catch-up: pages {Pages}, letters seen {Seen}, added {Added} (unresolved {Unresolved}, not eligible {NotEligible}, " +
                "other titles {SkippedTitles}); already stored {AlreadyStored}, fetched {Fetched}, waiting {Waiting}, gave up {GaveUp}, " +
                "provider calls {FetchCalls}; list complete {ListComplete}; open letters {Open}, oldest open {OldestOpenHours:0.#} h.",
                result.PagesRead, result.LettersSeen, result.LettersAdded, result.Unresolved, result.NotEligible, result.SkippedTitles,
                result.AlreadyStored, result.Fetched, result.Waiting, result.GaveUp, result.FetchCalls, result.ListComplete,
                result.OpenLetters, result.OldestOpenAge?.TotalHours);
            if (result.ListError is not null)
            {
                logger.LogWarning("Monthly report catch-up could not read Codal's letter list ({Error}); the stop point is kept and the next pass retries.",
                    result.ListError);
            }
            else if (!result.ListComplete)
            {
                logger.LogWarning("Monthly report catch-up read {Pages} pages without reaching the previous stop point; the next pass reads them again.",
                    result.PagesRead);
            }

            if (result.GaveUp > 0)
            {
                logger.LogWarning("Monthly report catch-up gave up on {GaveUp} letters whose report the provider never returned; see MonthlyReportPublications Status 'GaveUp'.",
                    result.GaveUp);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Monthly report catch-up pass failed; the next interval repeats the idempotent pass.");
        }
    }
}
