using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

/// <summary>
/// Change 181 «history-backfill»: the provider's dated service. An answer holds the list dated on or before the asked
/// date and the next one, each with its own date; before an instrument's first list it holds none.
/// </summary>
public interface IShareholderDatedListSource
{
    Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken);
}

/// <param name="Lists">Oldest first; null when <paramref name="Error"/> is set.</param>
public sealed record ShareholderDatedListsResult(IReadOnlyList<DatedShareholderRows>? Lists, string? Error)
{
    public static ShareholderDatedListsResult Ok(IReadOnlyList<DatedShareholderRows> lists) => new(lists, null);
    public static ShareholderDatedListsResult Failed(string error) => new(null, error);
}

/// <summary>The snapshots of earlier days of one instrument, written together.</summary>
/// <param name="RemoveStoredDay">
/// The day of the stored snapshot the newest of <paramref name="Snapshots"/> repeats and so makes redundant; null when
/// none. It is removed only while it still holds that list.
/// </param>
public sealed record ShareholdingHistoryWrite(
    ShareholderInstrument Instrument,
    IReadOnlyList<BackfilledSnapshot> Snapshots,
    DateOnly? RemoveStoredDay,
    DateTimeOffset FetchedAt,
    Guid SyncRunId);

public interface IShareholdingHistoryStore
{
    /// <summary>The instrument's oldest stored snapshot; null when it has none.</summary>
    Task<StoredShareholdingSnapshot?> GetOldestAsync(long instrumentCode, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the snapshots and the removal in one transaction. A conflicting concurrent write throws
    /// <see cref="ShareholdingWriteConflictException"/> and nothing is written.
    /// </summary>
    Task ApplyHistoryAsync(ShareholdingHistoryWrite write, CancellationToken cancellationToken);
}

public static class ShareholderBackfillRules
{
    /// <summary>A backfill whose worker vanished is queued again; at this many such attempts it is abandoned.</summary>
    public const int MaxAttempts = 10;

    /// <summary>The lease is renewed at least this often during the reads of one instrument.</summary>
    public static readonly TimeSpan RenewLeaseEvery = TimeSpan.FromSeconds(60);
}

/// <summary>A backfill run: the run row and what only a backfill has.</summary>
/// <param name="From">The first day asked for.</param>
/// <param name="LastInstrumentCode">The cursor: instruments up to this code are done.</param>
/// <param name="Attempts">How often the run was queued again after its worker vanished.</param>
public sealed record ShareholderBackfillRun(
    ShareholderSyncRun Run,
    DateOnly From,
    long? LastInstrumentCode,
    int Attempts,
    int SnapshotsStored)
{
    public Guid Id => Run.Id;
}

/// <summary>What a backfill saves after each instrument.</summary>
public sealed record ShareholderBackfillProgress(
    ShareholderRunCounts Counts,
    long? LastInstrumentCode,
    int SnapshotsStored,
    string? LastError);

/// <summary>
/// Backfill runs in the run history. The database holds at most one queued or running backfill. A status is changed
/// only from the status the caller expects, so a stop by the admin is never overwritten by the worker.
/// </summary>
public interface IShareholderBackfillRunStore
{
    /// <summary>The queued or running backfill, if any.</summary>
    Task<ShareholderBackfillRun?> GetActiveAsync(CancellationToken cancellationToken);

    /// <summary>The backfill asked for last, whatever its status.</summary>
    Task<ShareholderBackfillRun?> GetLatestAsync(CancellationToken cancellationToken);

    /// <summary>Null when the run does not exist or is not a backfill.</summary>
    Task<ShareholderBackfillRun?> FindAsync(Guid runId, CancellationToken cancellationToken);

    /// <summary>Queues a backfill; null when one is already queued or running.</summary>
    Task<ShareholderBackfillRun?> QueueAsync(DateOnly from, long? instrumentCode, string requestedBy, CancellationToken cancellationToken);

    /// <summary>Claims the queued backfill for <paramref name="owner"/> (status Running); null when none.</summary>
    Task<ShareholderBackfillRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Saves the progress and renews the lease. False when the run is no longer running (stopped, or taken over).</summary>
    Task<bool> SaveProgressAsync(Guid runId, ShareholderBackfillProgress progress, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Running → Queued with the progress kept; the attempts are not counted (a pause, not a failure).</summary>
    Task RequeueAsync(Guid runId, ShareholderBackfillProgress progress, CancellationToken cancellationToken);

    /// <summary>Running → <paramref name="status"/>. False when the run was no longer running.</summary>
    Task<bool> CompleteAsync(Guid runId, ShareholderSyncStatus status, ShareholderBackfillProgress progress, CancellationToken cancellationToken);

    /// <summary>Queued or Running → Aborted. False when the run was already finished.</summary>
    Task<bool> StopAsync(Guid runId, string stoppedBy, CancellationToken cancellationToken);

    /// <summary>Aborted or Abandoned → Queued with the attempts back to zero. False when another backfill is active or the status differs.</summary>
    Task<bool> ResumeAsync(Guid runId, CancellationToken cancellationToken);
}
