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
/// Change «dated-daily-read» (BUG, خزامیا 1405/09/14): a run with a publication reads each share's list of the published
/// date from the dated service. The "latest" service lags behind it, so reading that one stored the previous session's
/// list as the new session's. A share whose dated list is not out yet is Waiting: not stored, not confirmed.
/// </summary>
public sealed class MajorShareholdersSyncUseCase(
    IMajorShareholdersSource source,
    IShareholderDatedListSource datedSource,
    IShareholderInstrumentCatalog catalog,
    IShareholdingSnapshotStore snapshots,
    IShareholderSyncRunStore runs,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    private const int MaximumFailuresKept = 50;
    private const int ProgressEveryInstruments = 25;
    private static readonly TimeSpan ProgressEvery = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Reads every ordinary share for a run that is already Running (claimed or added by the caller). With
    /// <paramref name="onlyWaiting"/> (change «dated-daily-read») only the shares not yet stored or confirmed for the
    /// run's session are read: the follow-up of a run that left shares waiting.
    /// </summary>
    public async Task<ShareholderRunResult> RunAllAsync(
        ShareholderSyncRun run, CancellationToken cancellationToken, bool onlyWaiting = false)
    {
        var started = timeProvider.GetUtcNow();
        var instruments = await catalog.ListOrdinarySharesAsync(cancellationToken);
        var failures = new List<ShareholderInstrumentFailure>();
        if (onlyWaiting && instruments.Count > 0 && run.Publication?.AfterSession is { } waitingFor)
        {
            var held = await snapshots.ListHeldThroughAsync(waitingFor, cancellationToken);
            instruments = instruments.Where(instrument => !held.Contains(instrument.InstrumentCode)).ToArray();
            if (instruments.Count == 0)
            {
                await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Completed, ShareholderRunCounts.None, run.Publication, null,
                    CancellationToken.None);
                return new ShareholderRunResult(run, ShareholderSyncStatus.Completed, ShareholderRunCounts.None, failures,
                    timeProvider.GetUtcNow() - started);
            }
        }

        var counts = ShareholderRunCounts.None with { Planned = instruments.Count };
        if (instruments.Count == 0)
        {
            const string reason = "The market catalog has no active ordinary share.";
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Failed, counts, run.Publication, reason, CancellationToken.None);
            return new ShareholderRunResult(run, ShareholderSyncStatus.Failed, counts, failures, timeProvider.GetUtcNow() - started);
        }

        // Change «dated-daily-read» (owner, 2026-12-05): a list read for a publication is stored under the session it
        // follows, however late it is read (after midnight, or Wednesday's on Thursday); without one, the day of the read.
        var day = run.Publication?.AfterSession ?? TehranDay(started);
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
                var read = await ReadAndStoreAsync(instrument, day, run.Id, run.Publication, cancellationToken);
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
        var read = await ReadAndStoreAsync(instrument, day, run.Id, null, cancellationToken);   // the latest service
        var counts = Count(ShareholderRunCounts.None with { Planned = 1 }, read);
        var status = read.Outcome == ShareholderReadOutcome.Failed ? ShareholderSyncStatus.Failed : ShareholderSyncStatus.Completed;
        await runs.CompleteAsync(run.Id, status, counts, null, read.Error, CancellationToken.None);

        var view = await ShareholdersQueries.BuildViewAsync(snapshots, instrument, cancellationToken);
        return new SingleSymbolSyncResult(SingleSymbolSyncOutcome.Done, instrument, read.Outcome, read.Error, day,
            run with { Status = status, Counts = counts, CompletedAt = timeProvider.GetUtcNow(), LastError = read.Error }, view);
    }

    private sealed record InstrumentRead(ShareholderReadOutcome Outcome, int RowsDropped, string? Error);

    /// <param name="publication">
    /// The run's publication: its list is read from the dated service; null reads the latest service (single symbol, or a
    /// manual run whose publication check failed).
    /// </param>
    private async Task<InstrumentRead> ReadAndStoreAsync(
        ShareholderInstrument instrument, DateOnly day, Guid runId, ShareholderPublication? publication,
        CancellationToken cancellationToken)
    {
        var session = publication?.AfterSession;
        var (rows, error) = publication is null
            ? await ReadLatestAsync(instrument.InstrumentCode, cancellationToken)
            : await ReadPublishedAsync(instrument.InstrumentCode, publication.PublishedFor, cancellationToken);
        if (error is not null)
            return new InstrumentRead(ShareholderReadOutcome.Failed, 0, error);
        if (rows is null)
            return new InstrumentRead(ShareholderReadOutcome.Waiting, 0, null);

        var list = ShareholderList.From(rows);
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

    private async Task<(IReadOnlyList<ShareholderSourceRow>? Rows, string? Error)> ReadLatestAsync(
        long instrumentCode, CancellationToken cancellationToken)
    {
        var answer = await source.GetLatestAsync(instrumentCode, cancellationToken);
        return answer.Rows is null ? (null, answer.Error ?? "No answer.") : (answer.Rows, null);
    }

    /// <summary>
    /// The rows of the list dated <paramref name="publishedFor"/>. No list at all is an empty list (the share has no major
    /// shareholder); only older lists mean the published date is not out for this share yet (null rows, no error).
    /// </summary>
    private async Task<(IReadOnlyList<ShareholderSourceRow>? Rows, string? Error)> ReadPublishedAsync(
        long instrumentCode, DateOnly publishedFor, CancellationToken cancellationToken)
    {
        var answer = await datedSource.GetDatedListsAsync(instrumentCode, publishedFor, cancellationToken);
        if (answer.Lists is null) return (null, answer.Error ?? "No answer.");
        if (answer.Lists.Count == 0) return ([], null);
        return answer.Lists.FirstOrDefault(list => list.ProviderDate == publishedFor) is { } published
            ? (published.Rows, null)
            : (null, null);
    }

    private static ShareholderRunCounts Count(ShareholderRunCounts counts, InstrumentRead read) => (read.Outcome switch
    {
        ShareholderReadOutcome.Waiting => counts with { Waiting = counts.Waiting + 1 },
        ShareholderReadOutcome.Changed => counts with { Changed = counts.Changed + 1 },
        ShareholderReadOutcome.Unchanged => counts with { Unchanged = counts.Unchanged + 1 },
        ShareholderReadOutcome.Empty => counts with { Empty = counts.Empty + 1 },
        ShareholderReadOutcome.Refused => counts with { Refused = counts.Refused + 1 },
        _ => counts with { Failed = counts.Failed + 1 }
    }) with { Processed = counts.Processed + 1, RowsDropped = counts.RowsDropped + read.RowsDropped };

    internal static DateOnly TehranDay(DateTimeOffset utc) =>
        DateOnly.FromDateTime(utc.ToOffset(ShareholderAttemptSchedule.TehranOffset).DateTime);
}
