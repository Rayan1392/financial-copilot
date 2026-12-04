using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

/// <summary>One instrument that could not be read or stored.</summary>
public sealed record ShareholderInstrumentFailure(long InstrumentCode, string Symbol, string Reason);

/// <summary>The end of an all-symbols run.</summary>
public sealed record ShareholderRunResult(
    ShareholderSyncRun Run,
    ShareholderSyncStatus Status,
    ShareholderRunCounts Counts,
    IReadOnlyList<ShareholderInstrumentFailure> Failures,
    TimeSpan Duration);

public enum SingleSymbolSyncOutcome
{
    Done,
    SwitchedOff,
    NotAnOrdinaryShare
}

/// <param name="Read">What the read amounted to; null unless <see cref="Outcome"/> is Done.</param>
/// <param name="Changes">The stored latest list against the snapshot before it; empty when one or none is stored.</param>
public sealed record SingleSymbolSyncResult(
    SingleSymbolSyncOutcome Outcome,
    ShareholderInstrument? Instrument,
    ShareholderReadOutcome? Read,
    string? Error,
    DateOnly ObservedOn,
    ShareholderSyncRun? Run,
    InstrumentShareholdersView? View);

/// <summary>
/// Feature 181: reads major-shareholder lists and stores them under the owner's rule (one whole snapshot per changed
/// day). An instrument that fails does not stop the run; <see cref="ShareholderSyncSettings.MaxConsecutiveFailures"/>
/// failures in a row stop it (the provider is down or refuses this server).
/// </summary>
public sealed class MajorShareholdersSyncUseCase(
    IMajorShareholdersSource source,
    IShareholderInstrumentCatalog catalog,
    IShareholdingSnapshotStore snapshots,
    IShareholderSyncRunStore runs,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    private const int MaximumFailuresKept = 50;
    private const int ProgressEveryInstruments = 25;
    private static readonly TimeSpan ProgressEvery = TimeSpan.FromSeconds(60);

    /// <summary>Reads every ordinary share for a run that is already Running (claimed or added by the caller).</summary>
    public async Task<ShareholderRunResult> RunAllAsync(ShareholderSyncRun run, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var instruments = await catalog.ListOrdinarySharesAsync(cancellationToken);
        var counts = ShareholderRunCounts.None with { Planned = instruments.Count };
        var failures = new List<ShareholderInstrumentFailure>();
        if (instruments.Count == 0)
        {
            const string reason = "The market catalog has no active ordinary share.";
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Failed, counts, run.Publication, reason, CancellationToken.None);
            return new ShareholderRunResult(run, ShareholderSyncStatus.Failed, counts, failures, timeProvider.GetUtcNow() - started);
        }

        var day = TehranDay(started);
        var inARow = 0;
        string? lastError = null;
        var reportedAt = started;
        var reportedCount = 0;
        var status = ShareholderSyncStatus.Completed;
        try
        {
            for (var i = 0; i < instruments.Count; i++)
            {
                if (i > 0 && settings.DelayBetweenInstruments > TimeSpan.Zero)
                    await Task.Delay(settings.DelayBetweenInstruments, timeProvider, cancellationToken);

                var instrument = instruments[i];
                var read = await ReadAndStoreAsync(instrument, day, run.Id, run.Publication?.AfterSession, cancellationToken);
                counts = Count(counts, read);
                if (read.Outcome == ShareholderReadOutcome.Failed)
                {
                    inARow++;
                    lastError = $"{instrument.Symbol} ({instrument.InstrumentCode}): {read.Error}";
                    if (failures.Count < MaximumFailuresKept)
                        failures.Add(new ShareholderInstrumentFailure(instrument.InstrumentCode, instrument.Symbol, read.Error ?? ""));
                    if (inARow >= settings.MaxConsecutiveFailures)
                    {
                        status = ShareholderSyncStatus.Aborted;
                        lastError = $"Stopped after {inARow} failed instruments in a row. Last: {lastError}";
                        break;
                    }
                }
                else
                {
                    inARow = 0;
                }

                var now = timeProvider.GetUtcNow();
                if (counts.Processed - reportedCount >= ProgressEveryInstruments || now - reportedAt >= ProgressEvery)
                {
                    await runs.ReportProgressAsync(run.Id, counts, lastError, ShareholderSyncSettings.Lease, cancellationToken);
                    (reportedAt, reportedCount) = (now, counts.Processed);
                }
            }
        }
        catch (OperationCanceledException)
        {
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Abandoned, counts, run.Publication,
                "The worker stopped during the run.", CancellationToken.None);
            throw;
        }

        await runs.CompleteAsync(run.Id, status, counts, run.Publication, lastError, CancellationToken.None);
        return new ShareholderRunResult(run, status, counts, failures, timeProvider.GetUtcNow() - started);
    }

    /// <summary>Reads one instrument now and records it as a manual single-symbol run.</summary>
    public async Task<SingleSymbolSyncResult> RunOneAsync(long instrumentCode, string requestedBy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var day = TehranDay(now);
        if (!settings.Enabled)
            return new SingleSymbolSyncResult(SingleSymbolSyncOutcome.SwitchedOff, null, null, null, day, null, null);
        var instrument = await catalog.FindOrdinaryShareAsync(instrumentCode, cancellationToken);
        if (instrument is null)
            return new SingleSymbolSyncResult(SingleSymbolSyncOutcome.NotAnOrdinaryShare, null, null, null, day, null, null);

        var run = await runs.AddAsync(
            new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.SingleSymbol, instrumentCode, null,
                requestedBy, ShareholderSyncStatus.Running, null),
            null, ShareholderSyncSettings.Lease, cancellationToken)
            ?? throw new InvalidOperationException("A single-symbol run could not be recorded.");

        // A single-symbol run checks no publication, so it has no session to confirm.
        var read = await ReadAndStoreAsync(instrument, day, run.Id, null, cancellationToken);
        var counts = Count(ShareholderRunCounts.None with { Planned = 1 }, read);
        var status = read.Outcome == ShareholderReadOutcome.Failed ? ShareholderSyncStatus.Failed : ShareholderSyncStatus.Completed;
        await runs.CompleteAsync(run.Id, status, counts, null, read.Error, CancellationToken.None);

        var view = await ShareholdersQueries.BuildViewAsync(snapshots, instrument, cancellationToken);
        return new SingleSymbolSyncResult(SingleSymbolSyncOutcome.Done, instrument, read.Outcome, read.Error, day,
            run with { Status = status, Counts = counts, CompletedAt = timeProvider.GetUtcNow(), LastError = read.Error }, view);
    }

    private sealed record InstrumentRead(ShareholderReadOutcome Outcome, int RowsDropped, string? Error);

    private async Task<InstrumentRead> ReadAndStoreAsync(
        ShareholderInstrument instrument, DateOnly day, Guid runId, DateOnly? session, CancellationToken cancellationToken)
    {
        var answer = await source.GetLatestAsync(instrument.InstrumentCode, cancellationToken);
        if (answer.Rows is null)
            return new InstrumentRead(ShareholderReadOutcome.Failed, 0, answer.Error ?? "No answer.");

        var list = ShareholderList.From(answer.Rows);
        var baseline = await snapshots.GetBaselineAsync(instrument.InstrumentCode, day, cancellationToken);
        var decision = ShareholdingStorageRule.Decide(list, day, baseline.Earlier, baseline.SameDay);
        if (decision.Outcome == ShareholderReadOutcome.Refused)
            return new InstrumentRead(ShareholderReadOutcome.Refused, list.DroppedRows,
                $"Total of {list.TotalPercent}% is above {ShareholderList.MaximumTotalPercent}%.");

        if (decision.Action != ShareholdingSnapshotAction.None)
        {
            try
            {
                await snapshots.ApplyAsync(
                    new ShareholdingWrite(instrument, day, decision.Action, list, timeProvider.GetUtcNow(), runId, session),
                    cancellationToken);
            }
            catch (ShareholdingWriteConflictException exception)
            {
                return new InstrumentRead(ShareholderReadOutcome.Failed, list.DroppedRows, exception.Message);
            }
        }

        // Change 181 «latest-session-date»: the stored list held through this session (the same-day snapshot, else the earlier).
        if (decision.Outcome == ShareholderReadOutcome.Unchanged && session is { } confirmed &&
            (baseline.SameDay ?? baseline.Earlier) is { } matched)
            await snapshots.ConfirmAsync(instrument.InstrumentCode, matched.ObservedOn, confirmed, cancellationToken);

        return new InstrumentRead(decision.Outcome, list.DroppedRows, null);
    }

    private static ShareholderRunCounts Count(ShareholderRunCounts counts, InstrumentRead read) => (read.Outcome switch
    {
        ShareholderReadOutcome.Changed => counts with { Changed = counts.Changed + 1 },
        ShareholderReadOutcome.Unchanged => counts with { Unchanged = counts.Unchanged + 1 },
        ShareholderReadOutcome.Empty => counts with { Empty = counts.Empty + 1 },
        ShareholderReadOutcome.Refused => counts with { Refused = counts.Refused + 1 },
        _ => counts with { Failed = counts.Failed + 1 }
    }) with { Processed = counts.Processed + 1, RowsDropped = counts.RowsDropped + read.RowsDropped };

    internal static DateOnly TehranDay(DateTimeOffset utc) =>
        DateOnly.FromDateTime(utc.ToOffset(ShareholderAttemptSchedule.TehranOffset).DateTime);
}
