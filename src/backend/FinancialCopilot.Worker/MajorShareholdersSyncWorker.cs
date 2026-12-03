using FinancialCopilot.Application.FinancialData.Shareholders;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 181: major shareholders from TSETMC. Every <see cref="CycleInterval"/>: marks runs whose lease ran out as
/// abandoned, runs a queued manual all-symbols run, then handles the due scheduled moment (Tehran: Saturday–Tuesday 19:00;
/// Wednesday 22:00, Thursday 00:00, 08:00, 20:00 and Friday 20:00 while nothing newer is published). It runs apart from
/// the other TSETMC workers, so a slow provider cannot delay them. Without <c>TsetmcShareholders:Enabled</c> it does nothing.
/// </summary>
public sealed class MajorShareholdersSyncWorker(
    IServiceScopeFactory scopeFactory,
    ShareholderSyncSettings settings,
    ILogger<MajorShareholdersSyncWorker> logger) : BackgroundService
{
    public static readonly TimeSpan CycleInterval = TimeSpan.FromSeconds(15);

    private const int MaximumFailuresLogged = 20;

    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
        {
            logger.LogInformation("Major shareholders sync is switched off (TsetmcShareholders:Enabled).");
            return;
        }

        logger.LogInformation(
            "Major shareholders sync started; schedule {ScheduleEnabled}: {Slots}.",
            settings.ScheduleEnabled ? "on" : "off",
            string.Join(", ", settings.Schedule.Slots.Select(slot => $"{slot.Day} {slot.Time:HH\\:mm}")));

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
            var cycle = scope.ServiceProvider.GetRequiredService<ShareholderWorkerCycle>();
            var abandoned = await cycle.RecoverAsync(stoppingToken);
            if (abandoned > 0)
                logger.LogWarning("Major shareholders: {Count} run(s) stopped reporting and were marked abandoned.", abandoned);

            Report(await cycle.RunQueuedAsync(_owner, stoppingToken));
            Report(await cycle.RunDueSlotAsync(_owner, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Major shareholders cycle failed.");
        }
    }

    private void Report(ShareholderCycleResult result)
    {
        switch (result.Outcome)
        {
            case ShareholderCycleOutcome.NoNewData:
                logger.LogInformation(
                    "Major shareholders: scheduled moment {Slot:O} found no newer list (newest {PublishedFor}).",
                    result.Slot, result.Publication?.PublishedFor);
                break;
            case ShareholderCycleOutcome.CheckFailed:
                logger.LogWarning(
                    "Major shareholders: scheduled moment {Slot:O} could not check for new lists: {Error}",
                    result.Slot, result.Error);
                break;
            case ShareholderCycleOutcome.Deferred:
                logger.LogDebug("Major shareholders: scheduled moment {Slot:O} waits for the active run.", result.Slot);
                break;
            case ShareholderCycleOutcome.Ran when result.Run is { } run:
                var level = run.Status == ShareholderSyncStatus.Completed ? LogLevel.Information : LogLevel.Error;
                logger.Log(level,
                    "Major shareholders run {RunId} ({Trigger}) ended {Status} in {Duration}: planned {Planned}, read {Processed}, " +
                    "changed {Changed}, unchanged {Unchanged}, empty {Empty}, refused {Refused}, failed {Failed}; published for {PublishedFor}.",
                    run.Run.Id, run.Run.Trigger, run.Status, run.Duration, run.Counts.Planned, run.Counts.Processed,
                    run.Counts.Changed, run.Counts.Unchanged, run.Counts.Empty, run.Counts.Refused, run.Counts.Failed,
                    result.Publication?.PublishedFor);
                foreach (var failure in run.Failures.Take(MaximumFailuresLogged))
                    logger.LogWarning("Major shareholders: {Symbol} ({InstrumentCode}) failed: {Reason}",
                        failure.Symbol, failure.InstrumentCode, failure.Reason);
                break;
        }
    }
}
