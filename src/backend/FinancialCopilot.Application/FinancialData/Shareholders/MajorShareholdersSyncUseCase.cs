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
    /// run's session are read: the follow-up of a run that left shares waiting. Shares with no stored list are skipped (BUG-138).
    /// </summary>
    public async Task<ShareholderRunResult> RunAllAsync(
        ShareholderSyncRun run, CancellationToken cancellationToken, bool onlyWaiting = false)
    {
        var started = timeProvider.GetUtcNow();
        var instruments = await catalog.ListOrdinarySharesAsync(cancellationToken);
        var failures = new List<ShareholderInstrumentFailure>();
        // BUG-126 follow-up: a waiting-only run needs the session to tell held shares from waiting ones; without it, it
        // reads nothing rather than every share.
        if (onlyWaiting && instruments.Count > 0)
        {
            var held = run.Publication?.AfterSession is { } waitingFor
                ? await snapshots.ListHeldThroughAsync(waitingFor, cancellationToken)
                : null;
            // BUG-138: a share with no stored list at all (Empty on TSETMC) is left to the next full read.
            var listed = held is null ? null : await snapshots.ListListedAsync(cancellationToken);
            instruments = held is null || listed is null
                ? []
                : instruments.Where(instrument => listed.Contains(instrument.InstrumentCode) && !held.Contains(instrument.InstrumentCode))
                    .ToArray();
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
        var pass = new RunPass(counts);
        try
        {
            await ReadEachAsync(run.Id, instruments, pass, failures,
                (instrument, token) => ReadAndStoreAsync(instrument, day, run.Id, run.Publication, token), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Abandoned, pass.Counts, run.Publication,
                "The worker stopped during the run.", CancellationToken.None);
            throw;
        }

        await runs.CompleteAsync(run.Id, pass.Status, pass.Counts, run.Publication, pass.LastError, CancellationToken.None);
        return new ShareholderRunResult(run, pass.Status, pass.Counts, failures, timeProvider.GetUtcNow() - started);
    }

    /// <summary>
    /// Change «partial-publication» (BUG-126): reads again, for each session of the run's repair request (oldest first),
    /// the list TSETMC published after it, and applies the storage rule to the snapshot of that session's day: a part list
    /// stored while TSETMC was still writing is replaced (or removed when the full list equals the earlier day's). A dry
    /// run decides the same and writes nothing. The run is a queued manual all-symbols run with
    /// <see cref="ShareholderSyncTrigger.Repair"/>; it carries no publication, so it never stands for a new session.
    /// </summary>
    public async Task<ShareholderRunResult> RepairSessionsAsync(ShareholderSyncRun run, CancellationToken cancellationToken)
    {
        var request = run.Repair ?? throw new ArgumentException("A repair run carries its request.", nameof(run));
        var started = timeProvider.GetUtcNow();
        var instruments = await catalog.ListOrdinarySharesAsync(cancellationToken);
        var failures = new List<ShareholderInstrumentFailure>();
        var pass = new RunPass(ShareholderRunCounts.None with { Planned = instruments.Count * request.Sessions.Count });
        if (instruments.Count == 0)
        {
            const string reason = "The market catalog has no active ordinary share.";
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Failed, pass.Counts, null, reason, CancellationToken.None);
            return new ShareholderRunResult(run, ShareholderSyncStatus.Failed, pass.Counts, failures, timeProvider.GetUtcNow() - started);
        }

        var results = new List<ShareholderRepairSessionResult>(request.Sessions.Count);
        try
        {
            foreach (var session in request.Sessions)
            {
                var tally = new ShareholderRepairTally(session);
                await ReadEachAsync(run.Id, instruments, pass, failures, async (instrument, token) =>
                {
                    var read = await RepairOneAsync(instrument, session, run.Id, request.DryRun, token);
                    tally.Add(instrument, read.Outcome, read.Action, read.List, request.CheckInstrumentCodes);
                    return read;
                }, cancellationToken);
                results.Add(tally.ToResult());
                await runs.RecordRepairResultsAsync(run.Id, results, CancellationToken.None);
                if (pass.Status != ShareholderSyncStatus.Completed) break;
            }
        }
        catch (OperationCanceledException)
        {
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Abandoned, pass.Counts, null,
                "The worker stopped during the run.", CancellationToken.None);
            throw;
        }

        await runs.CompleteAsync(run.Id, pass.Status, pass.Counts, null, pass.LastError, CancellationToken.None);
        return new ShareholderRunResult(run with { RepairResults = results }, pass.Status, pass.Counts, failures,
            timeProvider.GetUtcNow() - started);
    }

    /// <summary>
    /// BUG-149: rewrites every stored snapshot holding «شخص حقیقی» with the separate rows TSETMC gave for its day, only when
    /// those rows summed give exactly the stored list (<see cref="IndividualsRepairRule"/>). Days, runs and confirmed
    /// sessions stay. One request per snapshot, paced like a run; a dry run writes nothing. The result is one entry:
    /// Replaced = rewritten, Unchanged = already separate, Waiting = no list for the day, Mismatch, Failed.
    /// </summary>
    public async Task<ShareholderRunResult> RepairIndividualsAsync(ShareholderSyncRun run, CancellationToken cancellationToken)
    {
        var request = run.Repair ?? throw new ArgumentException("A repair run carries its request.", nameof(run));
        var started = timeProvider.GetUtcNow();
        var stored = await snapshots.ListIndividualSnapshotsAsync(cancellationToken);
        var known = (await catalog.ListOrdinarySharesAsync(cancellationToken)).ToDictionary(instrument => instrument.InstrumentCode);
        var byInstrument = stored.GroupBy(snapshot => snapshot.InstrumentCode).ToDictionary(group => group.Key, group => group.ToArray());
        var instruments = byInstrument.Keys
            .Select(code => known.TryGetValue(code, out var instrument)
                ? instrument
                : new ShareholderInstrument(Guid.Empty, code, code.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Empty, string.Empty))
            .ToArray();
        var failures = new List<ShareholderInstrumentFailure>();
        var pass = new RunPass(ShareholderRunCounts.None with { Planned = instruments.Length });
        var tally = new IndividualsRepairTally(TehranDay(started));
        try
        {
            await ReadEachAsync(run.Id, instruments, pass, failures, async (instrument, token) =>
            {
                var read = await RepairIndividualsOfAsync(instrument, byInstrument[instrument.InstrumentCode], request.DryRun, tally, token);
                tally.Check(instrument, read, request.CheckInstrumentCodes);
                return read;
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await runs.RecordRepairResultsAsync(run.Id, [tally.ToResult()], CancellationToken.None);
            await runs.CompleteAsync(run.Id, ShareholderSyncStatus.Abandoned, pass.Counts, null,
                "The worker stopped during the run.", CancellationToken.None);
            throw;
        }

        var results = new[] { tally.ToResult() };
        await runs.RecordRepairResultsAsync(run.Id, results, CancellationToken.None);
        await runs.CompleteAsync(run.Id, pass.Status, pass.Counts, null, pass.LastError, CancellationToken.None);
        return new ShareholderRunResult(run with { RepairResults = results }, pass.Status, pass.Counts, failures,
            timeProvider.GetUtcNow() - started);
    }

    /// <summary>The snapshots of one share, oldest first; Failed when a request failed (the rest of the share is skipped).</summary>
    private async Task<InstrumentRead> RepairIndividualsOfAsync(
        ShareholderInstrument instrument, IReadOnlyList<StoredIndividualSnapshot> stored, bool dryRun, IndividualsRepairTally tally,
        CancellationToken cancellationToken)
    {
        var rewritten = 0;
        ShareholderList? last = null;
        for (var i = 0; i < stored.Count; i++)
        {
            if (i > 0 && settings.DelayBetweenInstruments > TimeSpan.Zero)
                await Task.Delay(settings.DelayBetweenInstruments, timeProvider, cancellationToken);

            var snapshot = stored[i];
            var answer = await datedSource.GetDatedListsAsync(instrument.InstrumentCode, snapshot.ObservedOn, cancellationToken);
            if (answer.Lists is null)
            {
                tally.Failed++;
                return new InstrumentRead(ShareholderReadOutcome.Failed, 0, $"{snapshot.ObservedOn:yyyy-MM-dd}: {answer.Error ?? "No answer."}");
            }

            if (answer.Lists.Count == 0)
            {
                tally.Waiting++;
                continue;
            }

            var lists = answer.Lists.Select(list => new DatedShareholderList(list.ProviderDate, ShareholderList.From(list.Rows))).ToArray();
            var choice = IndividualsRepairRule.Choose(snapshot.ObservedOn, snapshot.ProviderDate, snapshot.Fingerprint, lists);
            switch (choice.Outcome)
            {
                case IndividualsRepairOutcome.AlreadySeparate:
                    tally.AlreadySeparate++;
                    break;
                case IndividualsRepairOutcome.Mismatch:
                    tally.Mismatch++;
                    break;
                default:
                    last = choice.List;
                    if (dryRun || await snapshots.RewriteIndividualsAsync(instrument.InstrumentCode, snapshot.ObservedOn, choice.List!, cancellationToken))
                    {
                        tally.Rewritten++;
                        rewritten++;
                    }
                    else
                    {
                        // Another read changed the snapshot in the meantime; it is no longer the merged list.
                        tally.Mismatch++;
                    }

                    break;
            }
        }

        return new InstrumentRead(rewritten > 0 ? ShareholderReadOutcome.Changed : ShareholderReadOutcome.Unchanged, 0, null,
            rewritten > 0 ? ShareholdingSnapshotAction.UpgradeInPlace : ShareholdingSnapshotAction.None, last);
    }

    /// <summary>BUG-149: counts of the individuals repair, as one repair result.</summary>
    private sealed class IndividualsRepairTally(DateOnly day)
    {
        private readonly List<ShareholderRepairCheck> _checks = [];
        public int Rewritten, AlreadySeparate, Waiting, Mismatch, Failed;

        public void Check(ShareholderInstrument instrument, InstrumentRead read, IReadOnlyList<long> checkInstrumentCodes)
        {
            if (!checkInstrumentCodes.Contains(instrument.InstrumentCode)) return;
            _checks.Add(new ShareholderRepairCheck(instrument.InstrumentCode, instrument.Symbol, read.Outcome.ToString(), read.Action.ToString(),
                read.List?.Holdings.Select(holding => new ShareholderRepairCheckHolder(holding.Name.Display, holding.Shares, holding.Percent))
                    .ToArray() ?? []));
        }

        public ShareholderRepairSessionResult ToResult() =>
            new(day, 0, Rewritten, 0, AlreadySeparate, Waiting, 0, Failed, _checks.ToArray(), Mismatch);
    }

    /// <summary>The state of one pass over the instruments: counts, last error, and Aborted after too many failures.</summary>
    private sealed class RunPass(ShareholderRunCounts counts)
    {
        public ShareholderRunCounts Counts { get; set; } = counts;
        public string? LastError { get; set; }
        public ShareholderSyncStatus Status { get; set; } = ShareholderSyncStatus.Completed;
    }

    private async Task ReadEachAsync(
        Guid runId,
        IReadOnlyList<ShareholderInstrument> instruments,
        RunPass pass,
        List<ShareholderInstrumentFailure> failures,
        Func<ShareholderInstrument, CancellationToken, Task<InstrumentRead>> read,
        CancellationToken cancellationToken)
    {
        var inARow = 0;
        var reportedAt = timeProvider.GetUtcNow();
        var reportedCount = pass.Counts.Processed;
        for (var i = 0; i < instruments.Count; i++)
        {
            if (i > 0 && settings.DelayBetweenInstruments > TimeSpan.Zero)
                await Task.Delay(settings.DelayBetweenInstruments, timeProvider, cancellationToken);

            var instrument = instruments[i];
            var result = await read(instrument, cancellationToken);
            pass.Counts = Count(pass.Counts, result);
            if (result.Outcome == ShareholderReadOutcome.Failed)
            {
                inARow++;
                pass.LastError = $"{instrument.Symbol} ({instrument.InstrumentCode}): {result.Error}";
                if (failures.Count < MaximumFailuresKept)
                    failures.Add(new ShareholderInstrumentFailure(instrument.InstrumentCode, instrument.Symbol, result.Error ?? ""));
                if (inARow >= settings.MaxConsecutiveFailures)
                {
                    pass.Status = ShareholderSyncStatus.Aborted;
                    pass.LastError = $"Stopped after {inARow} failed instruments in a row. Last: {pass.LastError}";
                    return;
                }
            }
            else
            {
                inARow = 0;
            }

            var now = timeProvider.GetUtcNow();
            if (pass.Counts.Processed - reportedCount >= ProgressEveryInstruments || now - reportedAt >= ProgressEvery)
            {
                await runs.ReportProgressAsync(runId, pass.Counts, pass.LastError, ShareholderSyncSettings.Lease, cancellationToken);
                (reportedAt, reportedCount) = (now, pass.Counts.Processed);
            }
        }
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

    /// <param name="Action">What was (or, in a dry run, would be) written.</param>
    /// <param name="List">The list read; null when nothing usable was read.</param>
    private sealed record InstrumentRead(
        ShareholderReadOutcome Outcome,
        int RowsDropped,
        string? Error,
        ShareholdingSnapshotAction Action = ShareholdingSnapshotAction.None,
        ShareholderList? List = null);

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

        return await StoreAsync(instrument, day, session, rows, publication is not null, runId, dryRun: false, cancellationToken);
    }

    /// <summary>
    /// Change «partial-publication»: the list published after <paramref name="session"/> (the dated answer's first list
    /// dated later than it), stored or checked against the snapshot of the session's day.
    /// </summary>
    private async Task<InstrumentRead> RepairOneAsync(
        ShareholderInstrument instrument, DateOnly session, Guid runId, bool dryRun, CancellationToken cancellationToken)
    {
        var answer = await datedSource.GetDatedListsAsync(instrument.InstrumentCode, session, cancellationToken);
        if (answer.Lists is null) return new InstrumentRead(ShareholderReadOutcome.Failed, 0, answer.Error ?? "No answer.");
        IReadOnlyList<ShareholderSourceRow>? rows = answer.Lists.Count == 0
            ? []
            : answer.Lists.Where(list => list.ProviderDate > session).MinBy(list => list.ProviderDate)?.Rows;
        if (rows is null) return new InstrumentRead(ShareholderReadOutcome.Waiting, 0, null);
        return await StoreAsync(instrument, session, session, rows, datedRead: true, runId, dryRun, cancellationToken);
    }

    private async Task<InstrumentRead> StoreAsync(
        ShareholderInstrument instrument,
        DateOnly day,
        DateOnly? session,
        IReadOnlyList<ShareholderSourceRow> rows,
        bool datedRead,
        Guid runId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        var list = ShareholderList.From(rows);
        var baseline = await snapshots.GetBaselineAsync(instrument.InstrumentCode, day, cancellationToken);
        var decision = ShareholdingStorageRule.Decide(list, day, baseline.Earlier, baseline.SameDay, datedRead);
        if (decision.Outcome == ShareholderReadOutcome.Refused)
            return new InstrumentRead(ShareholderReadOutcome.Refused, list.DroppedRows,
                $"Total of {list.TotalPercent}% is above {ShareholderList.MaximumTotalPercent}%.", List: list);
        if (dryRun) return new InstrumentRead(decision.Outcome, list.DroppedRows, null, decision.Action, list);

        if (decision is { Action: ShareholdingSnapshotAction.UpgradeInPlace, UpgradeDay: { } upgradeDay })
        {
            // BUG-149: the same list, stored before «شخص حقیقی» rows were kept apart; a lost race only delays the rewrite.
            await snapshots.RewriteIndividualsAsync(instrument.InstrumentCode, upgradeDay, list, cancellationToken);
        }
        else if (decision.Action != ShareholdingSnapshotAction.None)
        {
            try
            {
                await snapshots.ApplyAsync(
                    new ShareholdingWrite(instrument, day, decision.Action, list, timeProvider.GetUtcNow(), runId, session),
                    cancellationToken);
            }
            catch (ShareholdingWriteConflictException exception)
            {
                return new InstrumentRead(ShareholderReadOutcome.Failed, list.DroppedRows, exception.Message, List: list);
            }
        }

        // Change 181 «latest-session-date»: the stored list held through this session (the same-day snapshot, else the earlier).
        if (decision.Outcome == ShareholderReadOutcome.Unchanged && session is { } confirmed &&
            (baseline.SameDay ?? baseline.Earlier) is { } matched)
            await snapshots.ConfirmAsync(instrument.InstrumentCode, matched.ObservedOn, confirmed, cancellationToken);

        return new InstrumentRead(decision.Outcome, list.DroppedRows, null, decision.Action, list);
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
