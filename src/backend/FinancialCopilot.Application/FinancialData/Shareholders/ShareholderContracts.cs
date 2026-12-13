using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

/// <summary>
/// Feature 181: the provider of major-shareholder lists (TSETMC). The adapter retries what is worth retrying; a result
/// with an <c>Error</c> is final for this read.
/// </summary>
public interface IMajorShareholdersSource
{
    /// <summary>The newest list of the instrument. It carries no date.</summary>
    Task<ShareholderSourceResult> GetLatestAsync(long instrumentCode, CancellationToken cancellationToken);

    /// <summary>The dates of the lists the provider returns for <paramref name="date"/> (the session on or before it and the next).</summary>
    Task<ShareholderDatesResult> GetListDatesAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken);
}

/// <param name="Rows">Null when <paramref name="Error"/> is set.</param>
public sealed record ShareholderSourceResult(IReadOnlyList<ShareholderSourceRow>? Rows, string? Error)
{
    public static ShareholderSourceResult Ok(IReadOnlyList<ShareholderSourceRow> rows) => new(rows, null);
    public static ShareholderSourceResult Failed(string error) => new(null, error);
}

public sealed record ShareholderDatesResult(IReadOnlyList<DateOnly>? Dates, string? Error)
{
    public static ShareholderDatesResult Ok(IReadOnlyList<DateOnly> dates) => new(dates, null);
    public static ShareholderDatesResult Failed(string error) => new(null, error);
}

/// <summary>An ordinary share of the market catalog (<see cref="OrdinaryShareIsin"/>).</summary>
public sealed record ShareholderInstrument(Guid TradingInstrumentId, long InstrumentCode, string Symbol, string Name, string Isin);

public interface IShareholderInstrumentCatalog
{
    /// <summary>Every active ordinary share, one per instrument code, ordered by symbol.</summary>
    Task<IReadOnlyList<ShareholderInstrument>> ListOrdinarySharesAsync(CancellationToken cancellationToken);

    /// <summary>The instrument when it is an active ordinary share; null otherwise.</summary>
    Task<ShareholderInstrument?> FindOrdinaryShareAsync(long instrumentCode, CancellationToken cancellationToken);

    /// <summary>Active ordinary shares whose symbol or name contains <paramref name="query"/>; symbols that start with it first.</summary>
    Task<IReadOnlyList<ShareholderInstrument>> SearchOrdinarySharesAsync(string query, int limit, CancellationToken cancellationToken);
}

/// <summary>BUG-149: a stored snapshot holding «شخص حقیقی», as the repair needs it.</summary>
public sealed record StoredIndividualSnapshot(long InstrumentCode, DateOnly ObservedOn, DateOnly? ProviderDate, string Fingerprint);

/// <summary>The snapshots around the day of a read.</summary>
public sealed record ShareholdingBaseline(StoredShareholdingSnapshot? Earlier, StoredShareholdingSnapshot? SameDay);

/// <summary>What to write for one instrument; <see cref="List"/> is used by insert and replace.</summary>
/// <param name="Session">
/// The session the run's lists follow (the run's <c>AfterSession</c>); null for a run without one (a single-symbol run).
/// It is the confirmed session of the snapshot that holds the list after the write (change 181 «latest-session-date»).
/// </param>
public sealed record ShareholdingWrite(
    ShareholderInstrument Instrument,
    DateOnly ObservedOn,
    ShareholdingSnapshotAction Action,
    ShareholderList List,
    DateTimeOffset FetchedAt,
    Guid SyncRunId,
    DateOnly? Session);

/// <summary>A stored snapshot with its holders.</summary>
/// <param name="ProviderDate">Set for a list read by the history backfill.</param>
/// <param name="AfterSession">The session the run that stored the list recorded; null when none.</param>
/// <param name="ConfirmedThrough">The latest session after which the list was read and found the same; null when none.</param>
public sealed record StoredShareholdingList(
    DateOnly ObservedOn,
    DateTimeOffset FetchedAt,
    IReadOnlyList<MajorShareholding> Holdings,
    DateOnly? ProviderDate = null,
    DateOnly? AfterSession = null,
    DateOnly? ConfirmedThrough = null)
{
    /// <summary>The day the list started, the day it is known to hold through, and whether the latest session changed it.</summary>
    public ShareholdingListDates Dates => ShareholdingListDates.Of(ObservedOn, ProviderDate, AfterSession, ConfirmedThrough);
}

public interface IShareholdingSnapshotStore
{
    Task<ShareholdingBaseline> GetBaselineAsync(long instrumentCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// Applies the write in one transaction, with the confirmed session of requirement 2: an inserted or replacing
    /// snapshot gets the write's session; after a removal the earlier snapshot's moves forward to it. A conflicting
    /// concurrent write throws <see cref="ShareholdingWriteConflictException"/>.
    /// </summary>
    Task ApplyAsync(ShareholdingWrite write, CancellationToken cancellationToken);

    /// <summary>
    /// Change 181 «latest-session-date»: an unchanged read after <paramref name="session"/> moves the confirmed session
    /// of the snapshot of <paramref name="observedOn"/> forward, never backward. Best effort: the list itself was read
    /// correctly, so a failed write is logged by the store and not thrown.
    /// </summary>
    Task ConfirmAsync(long instrumentCode, DateOnly observedOn, DateOnly session, CancellationToken cancellationToken);

    /// <summary>
    /// BUG-149: rewrites the holdings, fingerprint, count and total of the snapshot of <paramref name="observedOn"/> with
    /// <paramref name="list"/>, keeping its day, run and confirmed session, only when that snapshot holds the same list in
    /// the old merged form (its fingerprint is <see cref="ShareholderList.LegacyFingerprint"/>). False when nothing was
    /// rewritten (no such snapshot, or it holds another list).
    /// </summary>
    Task<bool> RewriteIndividualsAsync(long instrumentCode, DateOnly observedOn, ShareholderList list, CancellationToken cancellationToken);

    /// <summary>BUG-149: the stored snapshots that hold a «شخص حقیقی» row, by instrument then day.</summary>
    Task<IReadOnlyList<StoredIndividualSnapshot>> ListIndividualSnapshotsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Change «dated-daily-read»: the shares that have a snapshot stored or confirmed for <paramref name="session"/> or a
    /// later one; the others are still to be read for it.
    /// </summary>
    Task<IReadOnlySet<long>> ListHeldThroughAsync(DateOnly session, CancellationToken cancellationToken);

    /// <summary>BUG-138: the shares that have at least one stored snapshot; a waiting-only follow-up reads only these.</summary>
    Task<IReadOnlySet<long>> ListListedAsync(CancellationToken cancellationToken);

    /// <summary>The two newest snapshots, newest first (zero, one or two), and the dates of all snapshots, newest first.</summary>
    Task<(IReadOnlyList<StoredShareholdingList> Latest, IReadOnlyList<DateOnly> Dates)> GetHistoryAsync(
        long instrumentCode, int maximumDates, CancellationToken cancellationToken);
}

public sealed class ShareholdingWriteConflictException(string message, Exception? inner = null) : Exception(message, inner);

public enum ShareholderSyncTrigger
{
    Scheduled,
    Manual,

    /// <summary>
    /// Change «partial-publication» (BUG-126): the morning re-read, at a verify moment, of the session the last run
    /// stored; once per published date.
    /// </summary>
    Verify,

    /// <summary>Change «partial-publication»: an admin's re-read of given sessions (<see cref="ShareholderSyncRun.Repair"/>).</summary>
    Repair
}

public enum ShareholderSyncScope
{
    AllSymbols,
    SingleSymbol,

    /// <summary>Change «history-backfill»: lists of earlier days, for all symbols or the one in <c>InstrumentCode</c>.</summary>
    Backfill
}

public enum ShareholderSyncStatus
{
    /// <summary>A manual all-symbols run waiting for the worker.</summary>
    Queued,
    Running,
    Completed,

    /// <summary>Stopped after too many failed instruments in a row; what it stored stays.</summary>
    Aborted,

    /// <summary>Its worker stopped or vanished before the end; what it stored stays.</summary>
    Abandoned,

    /// <summary>Did not start reading (for example no instrument in the catalog).</summary>
    Failed,

    /// <summary>A scheduled moment that found no newer list; no instrument was read.</summary>
    NoNewData,

    /// <summary>A scheduled moment whose publication check got no answer from any probe instrument.</summary>
    CheckFailed,

    /// <summary>
    /// Change «partial-publication» (BUG-126): a scheduled moment that saw a newer list, published for less than the
    /// settle time; TSETMC may still be writing it, so no instrument was read.
    /// </summary>
    Settling
}

public sealed record ShareholderRunCounts(int Planned, int Processed, int Changed, int Unchanged, int Empty, int Failed, int Refused, int RowsDropped)
{
    public static readonly ShareholderRunCounts None = new(0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Change «dated-daily-read»: shares whose list for the run's published date was not out yet.</summary>
    public int Waiting { get; init; }
}

public sealed record ShareholderSyncRun(
    Guid Id,
    ShareholderSyncTrigger Trigger,
    ShareholderSyncScope Scope,
    long? InstrumentCode,
    DateTimeOffset? Slot,
    string RequestedBy,
    ShareholderSyncStatus Status,
    ShareholderPublication? Publication,
    ShareholderRunCounts Counts,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? LastError)
{
    public bool IsActive => Status is ShareholderSyncStatus.Queued or ShareholderSyncStatus.Running;

    /// <summary>Change «partial-publication»: what a <see cref="ShareholderSyncTrigger.Repair"/> run re-reads.</summary>
    public ShareholderRepairRequest? Repair { get; init; }

    /// <summary>Change «partial-publication»: a repair run's result per session read so far.</summary>
    public IReadOnlyList<ShareholderRepairSessionResult>? RepairResults { get; init; }
}

/// <summary>
/// Change «partial-publication» (BUG-126): sessions to read again, oldest first, and a few shares whose read list the
/// result shows. A dry run writes nothing.
/// </summary>
/// <param name="Individuals">
/// BUG-149: instead of sessions, rewrite every stored snapshot that holds «شخص حقیقی» with the separate rows TSETMC gave
/// for its day (<see cref="IndividualsRepairRule"/>); <paramref name="Sessions"/> is empty.
/// </param>
public sealed record ShareholderRepairRequest(
    IReadOnlyList<DateOnly> Sessions,
    bool DryRun,
    IReadOnlyList<long> CheckInstrumentCodes,
    bool Individuals = false)
{
    public const int MaximumSessions = 5;
    public const int MaximumChecks = 5;

    /// <summary>Null, with the reason, unless 1–5 distinct sessions in ascending order and at most 5 check shares.</summary>
    public static (ShareholderRepairRequest? Request, string? Error) Create(
        IReadOnlyList<DateOnly>? sessions, bool dryRun, IReadOnlyList<long>? checkInstrumentCodes)
    {
        if (sessions is not { Count: > 0 } || sessions.Count > MaximumSessions)
            return (null, $"Give 1 to {MaximumSessions} sessions.");
        for (var i = 1; i < sessions.Count; i++)
            if (sessions[i] <= sessions[i - 1])
                return (null, "Sessions must be distinct and oldest first.");
        var checks = (checkInstrumentCodes ?? []).Distinct().ToArray();
        if (checks.Length > MaximumChecks || checks.Any(code => code <= 0))
            return (null, $"Give at most {MaximumChecks} positive check instrument codes.");
        return (new ShareholderRepairRequest(sessions.ToArray(), dryRun, checks), null);
    }

    /// <summary>BUG-149: the repair of merged «شخص حقیقی» rows; null, with the reason, for bad check codes.</summary>
    public static (ShareholderRepairRequest? Request, string? Error) ForIndividuals(bool dryRun, IReadOnlyList<long>? checkInstrumentCodes)
    {
        var checks = (checkInstrumentCodes ?? []).Distinct().ToArray();
        if (checks.Length > MaximumChecks || checks.Any(code => code <= 0))
            return (null, $"Give at most {MaximumChecks} positive check instrument codes.");
        return (new ShareholderRepairRequest([], dryRun, checks, Individuals: true), null);
    }
}

/// <summary>One share the repair was asked to show: what it read and what it did (or would do) with it.</summary>
public sealed record ShareholderRepairCheck(
    long InstrumentCode,
    string Symbol,
    string Outcome,
    string Action,
    IReadOnlyList<ShareholderRepairCheckHolder> Holders);

public sealed record ShareholderRepairCheckHolder(string Name, decimal Shares, decimal Percent);

/// <summary>Per session: how many snapshots were (or would be) inserted, replaced or removed, and the rest.</summary>
public sealed record ShareholderRepairSessionResult(
    DateOnly Session,
    int Inserted,
    int Replaced,
    int Removed,
    int Unchanged,
    int Waiting,
    int Empty,
    int Failed,
    IReadOnlyList<ShareholderRepairCheck> Checks,
    int Mismatch = 0);

/// <summary>Counts one session of a repair run.</summary>
public sealed class ShareholderRepairTally(DateOnly session)
{
    private readonly Dictionary<ShareholdingSnapshotAction, int> _actions = new();
    private readonly List<ShareholderRepairCheck> _checks = [];
    private int _unchanged, _waiting, _empty, _failed;

    public void Add(
        ShareholderInstrument instrument,
        ShareholderReadOutcome outcome,
        ShareholdingSnapshotAction action,
        ShareholderList? list,
        IReadOnlyList<long> checkInstrumentCodes)
    {
        if (action != ShareholdingSnapshotAction.None) _actions[action] = _actions.GetValueOrDefault(action) + 1;
        else if (outcome == ShareholderReadOutcome.Unchanged) _unchanged++;
        else if (outcome == ShareholderReadOutcome.Waiting) _waiting++;
        else if (outcome == ShareholderReadOutcome.Empty) _empty++;
        else if (outcome is ShareholderReadOutcome.Failed or ShareholderReadOutcome.Refused) _failed++;

        if (checkInstrumentCodes.Contains(instrument.InstrumentCode))
            _checks.Add(new ShareholderRepairCheck(instrument.InstrumentCode, instrument.Symbol, outcome.ToString(), action.ToString(),
                list?.Holdings.Select(holding => new ShareholderRepairCheckHolder(holding.Name.Display, holding.Shares, holding.Percent))
                    .ToArray() ?? []));
    }

    public ShareholderRepairSessionResult ToResult() => new(
        session,
        _actions.GetValueOrDefault(ShareholdingSnapshotAction.Insert),
        _actions.GetValueOrDefault(ShareholdingSnapshotAction.ReplaceDay),
        _actions.GetValueOrDefault(ShareholdingSnapshotAction.RemoveDay),
        _unchanged, _waiting, _empty, _failed, _checks.ToArray());
}

/// <summary>A new run row, written as <see cref="ShareholderSyncStatus.Running"/> or as a finished scheduled moment.</summary>
public sealed record NewShareholderSyncRun(
    ShareholderSyncTrigger Trigger,
    ShareholderSyncScope Scope,
    long? InstrumentCode,
    DateTimeOffset? Slot,
    string RequestedBy,
    ShareholderSyncStatus Status,
    ShareholderPublication? Publication,
    string? LastError = null);

/// <summary>
/// Run history and the lease that keeps one all-symbols run at a time. The database holds at most one queued or running
/// all-symbols run; a write that would add a second returns null.
/// </summary>
public interface IShareholderSyncRunStore
{
    /// <summary>The queued or running all-symbols run, if any.</summary>
    Task<ShareholderSyncRun?> GetActiveAllSymbolsRunAsync(CancellationToken cancellationToken);

    /// <summary>Queues a manual all-symbols run; null when an all-symbols run is already queued or running.</summary>
    Task<ShareholderSyncRun?> QueueAllSymbolsAsync(string requestedBy, CancellationToken cancellationToken);

    /// <summary>Claims the oldest queued run for <paramref name="owner"/> (status Running); null when none.</summary>
    Task<ShareholderSyncRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a new run. A running all-symbols run gets the lease. Null when it would be a second active all-symbols run
    /// or a second row for the same scheduled moment.
    /// </summary>
    Task<ShareholderSyncRun?> AddAsync(NewShareholderSyncRun run, string? owner, TimeSpan lease, CancellationToken cancellationToken);

    Task<bool> IsSlotRecordedAsync(DateTimeOffset slot, CancellationToken cancellationToken);

    /// <summary>
    /// Change «schedule-retry»: a scheduled (or, change «partial-publication», morning re-read) all-symbols run of a moment at or after <paramref name="slot"/> completed with no
    /// share left waiting (change «dated-daily-read»), so the follow-ups of that slot are no longer needed.
    /// </summary>
    Task<bool> HasCompletedScheduledRunSinceAsync(DateTimeOffset slot, CancellationToken cancellationToken);

    /// <summary>Stores the counts and renews the lease of a running run.</summary>
    Task ReportProgressAsync(Guid runId, ShareholderRunCounts counts, string? lastError, TimeSpan lease, CancellationToken cancellationToken);

    Task CompleteAsync(
        Guid runId,
        ShareholderSyncStatus status,
        ShareholderRunCounts counts,
        ShareholderPublication? publication,
        string? lastError,
        CancellationToken cancellationToken);

    /// <summary>Marks running runs whose lease ran out as <see cref="ShareholderSyncStatus.Abandoned"/>; returns how many.</summary>
    Task<int> AbandonExpiredAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Change «dated-daily-read»: the completed all-symbols run with the newest publication (latest completed among them);
    /// null when none recorded one. Its <see cref="ShareholderRunCounts.Waiting"/> says whether shares are still waiting.
    /// </summary>
    Task<ShareholderSyncRun?> GetLastCompletedAllSymbolsRunAsync(CancellationToken cancellationToken);

    /// <summary>The publication the last completed all-symbols run saw; null when none recorded one.</summary>
    Task<ShareholderPublication?> GetLastCompletedPublicationAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ShareholderSyncRun>> ListRecentAsync(int count, CancellationToken cancellationToken);

    /// <summary>
    /// Change «partial-publication» (BUG-126): when a scheduled moment first saw <paramref name="publishedFor"/> as a
    /// newer list (its earliest Settling record); null when none has.
    /// </summary>
    Task<DateTimeOffset?> GetFirstSightingAsync(DateOnly publishedFor, CancellationToken cancellationToken);

    /// <summary>Change «partial-publication»: a morning re-read of <paramref name="publishedFor"/> has completed.</summary>
    Task<bool> HasCompletedVerifyRunAsync(DateOnly publishedFor, CancellationToken cancellationToken);

    /// <summary>
    /// Change «partial-publication»: queues a repair as a manual all-symbols run; null when an all-symbols run is already
    /// queued or running.
    /// </summary>
    Task<ShareholderSyncRun?> QueueRepairAsync(string requestedBy, ShareholderRepairRequest request, CancellationToken cancellationToken);

    /// <summary>Stores a repair run's results so far (they replace the earlier ones).</summary>
    Task RecordRepairResultsAsync(Guid runId, IReadOnlyList<ShareholderRepairSessionResult> results, CancellationToken cancellationToken);
}

/// <summary>Plain settings of the feature; the infrastructure maps its configuration section to this.</summary>
public sealed record ShareholderSyncSettings(
    bool Enabled,
    bool ScheduleEnabled,
    ShareholderAttemptSchedule Schedule,
    IReadOnlyList<long> ProbeInstrumentCodes,
    TimeSpan DelayBetweenInstruments,
    int MaxConsecutiveFailures)
{
    /// <summary>A scheduled moment missed while the worker was down still runs within this time.</summary>
    public static readonly TimeSpan CatchUpWindow = TimeSpan.FromHours(6);

    /// <summary>A running run that has not reported for this long is taken as abandoned.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>Change «history-backfill»: the furthest day back a backfill may ask for.</summary>
    public int BackfillMaxDays { get; init; } = 400;

    /// <summary>
    /// Change «partial-publication» (BUG-126): how long a newly published date must have shown before a scheduled run reads
    /// it; zero reads at once.
    /// </summary>
    public TimeSpan PublicationSettle { get; init; } = ShareholderPublicationSettle.Default;

    /// <summary>
    /// Change «schedule-retry»: the scheduled moment the worker still has to handle now, if any — a due moment not yet
    /// recorded, and for a follow-up only while no run of its slot has completed. Change «no-trading-day-retries»: not when
    /// the stored lists already follow the latest closed session (see <see cref="IsCaughtUpAsync"/>). The worker cycle, the
    /// backfill (which steps aside for it) and the admin status all ask this one place.
    /// </summary>
    public async Task<ShareholderAttempt?> PendingAttemptAsync(
        IShareholderSyncRunStore runs, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!Enabled || !ScheduleEnabled ||
            Schedule.DueAttempt(now, CatchUpWindow) is not { } attempt ||
            await runs.IsSlotRecordedAsync(attempt.Moment, cancellationToken))
            return null;
        if (attempt.IsFollowUp && await runs.HasCompletedScheduledRunSinceAsync(attempt.Slot, cancellationToken))
            return null;
        var last = await runs.GetLastCompletedAllSymbolsRunAsync(cancellationToken);
        return await IsCaughtUpAsync(attempt, last, runs, cancellationToken) ? null : attempt;
    }

    /// <summary>Change «schedule-retry»: the next moment the worker will try: a pending follow-up, else the next slot.</summary>
    public async Task<DateTimeOffset?> NextAttemptAsync(
        IShareholderSyncRunStore runs, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!Enabled || !ScheduleEnabled) return null;
        var last = await runs.GetLastCompletedAllSymbolsRunAsync(cancellationToken);
        var from = now;
        var limit = now.AddDays(8);
        ShareholderAttempt candidate;
        do
        {
            var next = Schedule.NextSlot(from);
            candidate = Schedule.NextFollowUp(from) is { } followUp && followUp.Moment < next &&
                        !await runs.HasCompletedScheduledRunSinceAsync(followUp.Slot, cancellationToken)
                ? followUp
                : new ShareholderAttempt(next, next);
            if (!await IsCaughtUpAsync(candidate, last, runs, cancellationToken)) return candidate.Moment;
            from = candidate.Moment;
        } while (from < limit);

        return candidate.Moment;
    }

    /// <summary>
    /// Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): the stored lists already follow the latest session that
    /// had closed at the moment, so nothing new can be published (Thursday and Friday after Wednesday's lists are stored).
    /// A follow-up that would still re-read waiting shares of its slot's run, and a verify moment until the morning re-read
    /// of the stored publication has completed, still run.
    /// Change «lists-from-1900» (BUG-148, owner 2026-12-13): a session's lists are expected from 19:00 Tehran of its day, not
    /// from its 12:30 close, so the morning re-read's follow-ups do not check again before the evening moment.
    /// </summary>
    private async Task<bool> IsCaughtUpAsync(
        ShareholderAttempt attempt, ShareholderSyncRun? last, IShareholderSyncRunStore runs, CancellationToken cancellationToken)
    {
        if (last?.Publication is not { AfterSession: { } after } stored || after < TehranTradingSession.LatestPublishableAt(attempt.Moment) ||
            ShareholderFollowUpRule.MayReadWaiting(attempt, last))
            return false;
        return !Schedule.IsVerifySlot(attempt.Slot) || await runs.HasCompletedVerifyRunAsync(stored.PublishedFor, cancellationToken);
    }
}

/// <summary>
/// The follow-up rules on the last completed all-symbols run, shared by the worker cycle and the pending-moment check.
/// </summary>
public static class ShareholderFollowUpRule
{
    /// <summary>
    /// BUG-138: the last run was itself a follow-up of this slot (its moment is after the slot) and resolved no share, so the
    /// chain stops; the shares still waiting are left to the next session's read.
    /// </summary>
    public static bool IsIdle(ShareholderAttempt attempt, ShareholderSyncRun? last) =>
        attempt.IsFollowUp && last is { Slot: { } previous } && previous > attempt.Slot &&
        last.Counts.Changed + last.Counts.Unchanged == 0;

    /// <summary>
    /// Change «dated-daily-read»: a follow-up of the moment whose run left shares waiting may re-read only those, unless the
    /// chain is idle.
    /// </summary>
    public static bool MayReadWaiting(ShareholderAttempt attempt, ShareholderSyncRun? last) =>
        !IsIdle(attempt, last) && attempt.IsFollowUp && last is { Counts.Waiting: > 0, Slot: { } lastSlot } && lastSlot >= attempt.Slot;
}
