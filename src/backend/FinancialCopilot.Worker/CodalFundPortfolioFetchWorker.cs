using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

namespace FinancialCopilot.Worker;

/// <summary>
/// Change 179 «codal-fetch»: every <see cref="CycleInterval"/> marks runs whose lease ran out as abandoned and queues the
/// scheduled daily run when it is due (change «codal-fetch-schedule») and executes the oldest queued run (queued by
/// «دریافت از کدال» on the admin page or by the schedule). It runs apart from the other workers, so a slow Codal
/// cannot delay them. Without <c>CodalFundPortfolio:Enabled</c> it does nothing.
/// Imports made here drop the fund name cache of this process only; API instances refresh theirs within five minutes.
/// </summary>
public sealed class CodalFundPortfolioFetchWorker(
    IServiceScopeFactory scopeFactory,
    CodalFetchSettings settings,
    ILogger<CodalFundPortfolioFetchWorker> logger) : BackgroundService
{
    public static readonly TimeSpan CycleInterval = TimeSpan.FromSeconds(10);

    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
        {
            logger.LogInformation("Codal fund portfolio fetch is switched off (CodalFundPortfolio:Enabled).");
            return;
        }

        logger.LogInformation("Codal fund portfolio fetch started (max {Months} months, {Attachments} files per run; schedule {Schedule}).",
            settings.MaxMonthsBack, settings.MaxAttachmentsPerRun,
            settings.Schedule.Enabled
                ? $"Jalali days {settings.Schedule.FirstDay}-{settings.Schedule.LastDay} from {settings.Schedule.HourTehran}:00 Tehran"
                : "off");
        using var timer = new PeriodicTimer(CycleInterval);
        do
        {
            await RunCycleAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RunCycleAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var cycle = scope.ServiceProvider.GetRequiredService<CodalFetchCycle>();
            var abandoned = await cycle.RecoverAsync(stoppingToken);
            if (abandoned > 0) logger.LogWarning("Codal fund portfolio fetch: {Count} run(s) stopped reporting and were marked abandoned.", abandoned);

            if (await cycle.QueueScheduledIfDueAsync(stoppingToken) is { } scheduled)
                logger.LogInformation("Codal fund portfolio fetch: scheduled run {RunId} queued.", scheduled.Id);

            if (await cycle.RunQueuedAsync(_owner, stoppingToken) is { } ran)
            {
                var view = await scope.ServiceProvider.GetRequiredService<ICodalFetchStore>().GetRunAsync(ran.Run.Id, stoppingToken);
                var counts = view?.Items.GroupBy(item => item.Outcome).ToDictionary(group => group.Key.ToString(), group => group.Count());
                logger.Log(ran.Status == CodalFetchRunStatus.Succeeded ? LogLevel.Information : LogLevel.Warning,
                    "Codal fund portfolio fetch {RunId} ended {Status}: letters {Letters}, files {Files}, outcomes {@Outcomes}, reason {Reason}.",
                    ran.Run.Id, ran.Status, view?.Run.LettersSeen, view?.Run.AttachmentsSeen, counts, view?.Run.FailureMessage);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; a running run is marked abandoned when its lease runs out.
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Codal fund portfolio fetch cycle failed; the next cycle tries again.");
        }
    }
}
