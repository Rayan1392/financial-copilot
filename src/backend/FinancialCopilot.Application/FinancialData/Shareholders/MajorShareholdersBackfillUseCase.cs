using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

public enum ShareholderBackfillEnd
{
    Completed,

    /// <summary>Too many failed instruments in a row; «ادامه» reads them again.</summary>
    Aborted,

    /// <summary>Nothing could be read (no instrument, or the one asked for failed).</summary>
    Failed,

    /// <summary>Queued again because daily work waits or the worker stops; the progress is kept.</summary>
    Paused,

    /// <summary>The run was stopped by the admin (or taken over) while it ran; its status was left as it is.</summary>
    Stopped
}

public sealed record ShareholderBackfillResult(
    ShareholderBackfillRun Run,
    ShareholderBackfillEnd End,
    ShareholderBackfillProgress Progress,
    IReadOnlyList<ShareholderInstrumentFailure> Failures,
    TimeSpan Duration);

/// <summary>
/// Change 181 «history-backfill»: reads the major-shareholder lists of earlier days through the provider's dated
/// service and stores them before each instrument's oldest snapshot. One request at a time with the configured pause.
/// An instrument is stored whole or not at all; the cursor is saved after each instrument, so a run that is paused,
/// stopped or loses its worker continues where it was. Daily runs come first: before each instrument the run steps
/// aside when a scheduled moment is due or an all-symbols run is waiting.
/// </summary>
public sealed class MajorShareholdersBackfillUseCase(
    IShareholderDatedListSource source,
    IShareholderInstrumentCatalog catalog,
    IShareholdingHistoryStore history,
    IShareholderBackfillRunStore backfills,
    IShareholderSyncRunStore runs,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    private const int MaximumFailuresKept = 50;

    /// <summary>A scheduled moment is due and not yet handled, or an all-symbols run is queued or running.</summary>
    public async Task<bool> DailyWorkWaitsAsync(CancellationToken cancellationToken)
    {
        if (settings.ScheduleEnabled &&
            settings.Schedule.DueSlot(timeProvider.GetUtcNow(), ShareholderSyncSettings.CatchUpWindow) is { } slot &&
            !await runs.IsSlotRecordedAsync(slot, cancellationToken))
            return true;
        return await runs.GetActiveAllSymbolsRunAsync(cancellationToken) is not null;
    }

    /// <summary>Continues a backfill that is already Running (claimed by the caller) after its cursor.</summary>
    public async Task<ShareholderBackfillResult> RunAsync(ShareholderBackfillRun run, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var failures = new List<ShareholderInstrumentFailure>();
        var single = run.Run.InstrumentCode is not null;
        var instruments = await LoadInstrumentsAsync(run, cancellationToken);
        var counts = run.Run.Counts.Planned > 0 ? run.Run.Counts : run.Run.Counts with { Planned = instruments.Count };
        var progress = new ShareholderBackfillProgress(counts, run.LastInstrumentCode, run.SnapshotsStored, run.Run.LastError);
        ShareholderBackfillResult End(ShareholderBackfillEnd end) =>
            new(run, end, progress, failures, timeProvider.GetUtcNow() - started);

        if (instruments.Count == 0)
        {
            progress = progress with
            {
                LastError = single ? "The instrument is no longer an active ordinary share." : "The market catalog has no active ordinary share."
            };
            await backfills.CompleteAsync(run.Id, ShareholderSyncStatus.Failed, progress, CancellationToken.None);
            return End(ShareholderBackfillEnd.Failed);
        }

        var pace = new Pace(settings.DelayBetweenInstruments, timeProvider);
        var beforeStreak = progress;
        var inARow = 0;
        try
        {
            foreach (var instrument in instruments.Where(item => run.LastInstrumentCode is not { } cursor || item.InstrumentCode > cursor))
            {
                if (await DailyWorkWaitsAsync(cancellationToken))
                {
                    await backfills.RequeueAsync(run.Id, progress, CancellationToken.None);
                    return End(ShareholderBackfillEnd.Paused);
                }

                var read = await ReadAndStoreAsync(instrument, run, progress, pace, cancellationToken);
                if (read.Stopped) return End(ShareholderBackfillEnd.Stopped);

                if (read.Outcome == ShareholderReadOutcome.Failed)
                {
                    if (inARow == 0) beforeStreak = progress;
                    inARow++;
                    if (failures.Count < MaximumFailuresKept)
                        failures.Add(new ShareholderInstrumentFailure(instrument.InstrumentCode, instrument.Symbol, read.Error ?? ""));
                }
                else
                {
                    inARow = 0;
                }

                progress = Count(progress, instrument, read);
                if (inARow >= settings.MaxConsecutiveFailures)
                {
                    // The failed instruments are taken off the progress, so «ادامه» reads them again.
                    progress = beforeStreak with
                    {
                        LastError = $"Stopped after {inARow} failed instruments in a row. Last: {progress.LastError}"
                    };
                    await backfills.CompleteAsync(run.Id, ShareholderSyncStatus.Aborted, progress, CancellationToken.None);
                    return End(ShareholderBackfillEnd.Aborted);
                }

                if (!await backfills.SaveProgressAsync(run.Id, progress, ShareholderSyncSettings.Lease, cancellationToken))
                    return End(ShareholderBackfillEnd.Stopped);
                pace.LeaseRenewed();
            }
        }
        catch (OperationCanceledException)
        {
            await backfills.RequeueAsync(run.Id, progress, CancellationToken.None);
            throw;
        }

        var failedAlone = single && progress.Counts.Failed > 0;
        var saved = await backfills.CompleteAsync(
            run.Id, failedAlone ? ShareholderSyncStatus.Failed : ShareholderSyncStatus.Completed, progress, CancellationToken.None);
        return End(!saved ? ShareholderBackfillEnd.Stopped : failedAlone ? ShareholderBackfillEnd.Failed : ShareholderBackfillEnd.Completed);
    }

    private async Task<IReadOnlyList<ShareholderInstrument>> LoadInstrumentsAsync(ShareholderBackfillRun run, CancellationToken cancellationToken)
    {
        if (run.Run.InstrumentCode is { } code)
            return await catalog.FindOrdinaryShareAsync(code, cancellationToken) is { } one ? [one] : [];
        return (await catalog.ListOrdinarySharesAsync(cancellationToken)).OrderBy(item => item.InstrumentCode).ToArray();
    }

    private sealed record InstrumentBackfill(
        ShareholderReadOutcome Outcome, int Stored, int RefusedLists, int RowsDropped, string? Error, bool Stopped = false);

    private async Task<InstrumentBackfill> ReadAndStoreAsync(
        ShareholderInstrument instrument,
        ShareholderBackfillRun run,
        ShareholderBackfillProgress progress,
        Pace pace,
        CancellationToken cancellationToken)
    {
        var oldest = await history.GetOldestAsync(instrument.InstrumentCode, cancellationToken);
        var until = oldest?.ObservedOn ?? MajorShareholdersSyncUseCase.TehranDay(timeProvider.GetUtcNow());
        // The instrument's history already reaches back to the asked day.
        if (run.From >= until) return new InstrumentBackfill(ShareholderReadOutcome.Unchanged, 0, 0, 0, null);

        var walk = new ShareholderHistoryWalk(run.From, until);
        while (walk.NextRequest is { } date)
        {
            await pace.BeforeRequestAsync(cancellationToken);
            var answer = await source.GetDatedListsAsync(instrument.InstrumentCode, date, cancellationToken);
            if (answer.Lists is null)
                return new InstrumentBackfill(ShareholderReadOutcome.Failed, 0, 0, 0, answer.Error ?? "No answer.");
            walk.Accept(answer.Lists);

            if (pace.LeaseIsDue())
            {
                if (!await backfills.SaveProgressAsync(run.Id, progress, ShareholderSyncSettings.Lease, cancellationToken))
                    return new InstrumentBackfill(ShareholderReadOutcome.Failed, 0, 0, 0, null, Stopped: true);
                pace.LeaseRenewed();
            }
        }

        if (walk.State == ShareholderHistoryWalkState.BudgetUsed)
            return new InstrumentBackfill(ShareholderReadOutcome.Failed, 0, 0, 0,
                $"The provider's answers did not advance within {walk.Requests} requests.");

        var plan = ShareholdingHistoryRule.Reduce(walk.Lists, until, oldest);
        if (plan.Insert.Count == 0)
            return new InstrumentBackfill(ShareholderReadOutcome.Empty, 0, plan.RefusedLists, plan.DroppedRows, null);

        try
        {
            await history.ApplyHistoryAsync(
                new ShareholdingHistoryWrite(
                    instrument, plan.Insert, plan.RemoveOldestStored ? oldest!.ObservedOn : null, timeProvider.GetUtcNow(), run.Id),
                cancellationToken);
        }
        catch (ShareholdingWriteConflictException exception)
        {
            return new InstrumentBackfill(ShareholderReadOutcome.Failed, 0, plan.RefusedLists, plan.DroppedRows, exception.Message);
        }

        return new InstrumentBackfill(ShareholderReadOutcome.Changed, plan.Insert.Count, plan.RefusedLists, plan.DroppedRows, null);
    }

    private static ShareholderBackfillProgress Count(
        ShareholderBackfillProgress progress, ShareholderInstrument instrument, InstrumentBackfill read)
    {
        var counts = (read.Outcome switch
        {
            ShareholderReadOutcome.Changed => progress.Counts with { Changed = progress.Counts.Changed + 1 },
            ShareholderReadOutcome.Unchanged => progress.Counts with { Unchanged = progress.Counts.Unchanged + 1 },
            ShareholderReadOutcome.Empty => progress.Counts with { Empty = progress.Counts.Empty + 1 },
            _ => progress.Counts with { Failed = progress.Counts.Failed + 1 }
        }) with
        {
            Processed = progress.Counts.Processed + 1,
            Refused = progress.Counts.Refused + read.RefusedLists,
            RowsDropped = progress.Counts.RowsDropped + read.RowsDropped
        };
        return new ShareholderBackfillProgress(
            counts,
            instrument.InstrumentCode,
            progress.SnapshotsStored + read.Stored,
            read.Outcome == ShareholderReadOutcome.Failed
                ? $"{instrument.Symbol} ({instrument.InstrumentCode}): {read.Error}"
                : progress.LastError);
    }

    /// <summary>The pause between any two requests of a run, and when the lease was last renewed.</summary>
    private sealed class Pace(TimeSpan delay, TimeProvider timeProvider)
    {
        private bool _asked;
        private DateTimeOffset _renewedAt = timeProvider.GetUtcNow();

        public async Task BeforeRequestAsync(CancellationToken cancellationToken)
        {
            if (_asked && delay > TimeSpan.Zero) await Task.Delay(delay, timeProvider, cancellationToken);
            _asked = true;
        }

        public bool LeaseIsDue() => timeProvider.GetUtcNow() - _renewedAt >= ShareholderBackfillRules.RenewLeaseEvery;

        public void LeaseRenewed() => _renewedAt = timeProvider.GetUtcNow();
    }
}

/// <summary>The backfill step of the worker cycle, after the queued all-symbols run and the due scheduled moment.</summary>
public sealed class ShareholderBackfillCycle(
    MajorShareholdersBackfillUseCase backfill,
    IShareholderBackfillRunStore backfills,
    ShareholderSyncSettings settings)
{
    /// <summary>Null when there was nothing to do: switched off, no queued backfill, or daily work waits.</summary>
    public async Task<ShareholderBackfillResult?> RunAsync(string owner, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return null;
        if (await backfills.GetActiveAsync(cancellationToken) is not { Run.Status: ShareholderSyncStatus.Queued }) return null;
        if (await backfill.DailyWorkWaitsAsync(cancellationToken)) return null;
        var run = await backfills.ClaimQueuedAsync(owner, ShareholderSyncSettings.Lease, cancellationToken);
        return run is null ? null : await backfill.RunAsync(run, cancellationToken);
    }
}

public enum StartBackfillOutcome
{
    Queued,
    AlreadyActive,
    SwitchedOff,
    DaysOutOfRange,
    NotAnOrdinaryShare
}

public enum StopBackfillOutcome
{
    Stopped,
    NotFound,
    AlreadyFinished
}

public enum ResumeBackfillOutcome
{
    Queued,
    NotFound,
    NotResumable,
    AnotherActive
}

/// <param name="Run">The active backfill, else the one asked for last; null when there was none.</param>
/// <param name="OrdinaryShares">How many shares an all-symbols backfill reads (for the page's estimate).</param>
public sealed record ShareholderBackfillStatusView(
    ShareholderBackfillRun? Run,
    int OrdinaryShares,
    TimeSpan DelayBetweenRequests,
    int MaxDays);

/// <summary>Change 181 «history-backfill»: what the admin page asks for.</summary>
public sealed class ShareholderBackfillQueries(
    IShareholderInstrumentCatalog catalog,
    IShareholderBackfillRunStore backfills,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    public async Task<(StartBackfillOutcome Outcome, ShareholderBackfillRun? Run)> StartAsync(
        int days, long? instrumentCode, string requestedBy, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return (StartBackfillOutcome.SwitchedOff, null);
        if (days < 1 || days > settings.BackfillMaxDays) return (StartBackfillOutcome.DaysOutOfRange, null);
        if (instrumentCode is { } code && await catalog.FindOrdinaryShareAsync(code, cancellationToken) is null)
            return (StartBackfillOutcome.NotAnOrdinaryShare, null);

        var from = MajorShareholdersSyncUseCase.TehranDay(timeProvider.GetUtcNow()).AddDays(-days);
        var queued = await backfills.QueueAsync(from, instrumentCode, requestedBy, cancellationToken);
        return queued is not null
            ? (StartBackfillOutcome.Queued, queued)
            : (StartBackfillOutcome.AlreadyActive, await backfills.GetActiveAsync(cancellationToken));
    }

    public async Task<(StopBackfillOutcome Outcome, ShareholderBackfillRun? Run)> StopAsync(
        Guid runId, string stoppedBy, CancellationToken cancellationToken)
    {
        if (await backfills.FindAsync(runId, cancellationToken) is null) return (StopBackfillOutcome.NotFound, null);
        var stopped = await backfills.StopAsync(runId, stoppedBy, cancellationToken);
        return (stopped ? StopBackfillOutcome.Stopped : StopBackfillOutcome.AlreadyFinished, await backfills.FindAsync(runId, cancellationToken));
    }

    public async Task<(ResumeBackfillOutcome Outcome, ShareholderBackfillRun? Run)> ResumeAsync(Guid runId, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return (ResumeBackfillOutcome.NotResumable, null);
        var run = await backfills.FindAsync(runId, cancellationToken);
        if (run is null) return (ResumeBackfillOutcome.NotFound, null);
        if (run.Run.Status is not (ShareholderSyncStatus.Aborted or ShareholderSyncStatus.Abandoned))
            return (ResumeBackfillOutcome.NotResumable, run);
        return await backfills.ResumeAsync(runId, cancellationToken)
            ? (ResumeBackfillOutcome.Queued, await backfills.FindAsync(runId, cancellationToken))
            : (ResumeBackfillOutcome.AnotherActive, await backfills.GetActiveAsync(cancellationToken));
    }

    public async Task<ShareholderBackfillStatusView> GetStatusAsync(CancellationToken cancellationToken)
    {
        var active = await backfills.GetActiveAsync(cancellationToken);
        var run = active ?? await backfills.GetLatestAsync(cancellationToken);
        // The count feeds the estimate shown before a start; a running backfill shows its own planned count.
        var shares = active is null ? (await catalog.ListOrdinarySharesAsync(cancellationToken)).Count : active.Run.Counts.Planned;
        return new ShareholderBackfillStatusView(run, shares, settings.DelayBetweenInstruments, settings.BackfillMaxDays);
    }
}
