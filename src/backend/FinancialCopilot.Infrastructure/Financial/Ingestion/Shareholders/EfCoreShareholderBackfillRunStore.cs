using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>
/// Change 181 «history-backfill»: backfill runs in the run history. The partial unique index
/// <see cref="MajorShareholderSyncRunRowConfiguration.ActiveBackfillIndex"/> keeps one queued or running backfill, even
/// with two processes. Every status change names the status it expects, so the worker never overwrites a stop.
/// </summary>
public sealed class EfCoreShareholderBackfillRunStore(FinancialIngestionDbContext db, TimeProvider timeProvider) : IShareholderBackfillRunStore
{
    private static readonly string Backfill = nameof(ShareholderSyncScope.Backfill);
    private static readonly string Queued = nameof(ShareholderSyncStatus.Queued);
    private static readonly string Running = nameof(ShareholderSyncStatus.Running);
    private static readonly string Aborted = nameof(ShareholderSyncStatus.Aborted);
    private static readonly string Abandoned = nameof(ShareholderSyncStatus.Abandoned);

    public async Task<ShareholderBackfillRun?> GetActiveAsync(CancellationToken cancellationToken) =>
        ToBackfill(await Backfills()
            .Where(run => run.Status == Queued || run.Status == Running)
            .OrderBy(run => run.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken));

    public async Task<ShareholderBackfillRun?> GetLatestAsync(CancellationToken cancellationToken) =>
        ToBackfill(await Backfills().OrderByDescending(run => run.RequestedAt).FirstOrDefaultAsync(cancellationToken));

    public async Task<ShareholderBackfillRun?> FindAsync(Guid runId, CancellationToken cancellationToken) =>
        ToBackfill(await Backfills().FirstOrDefaultAsync(run => run.Id == runId, cancellationToken));

    public async Task<ShareholderBackfillRun?> QueueAsync(
        DateOnly from, long? instrumentCode, string requestedBy, CancellationToken cancellationToken)
    {
        var row = new MajorShareholderSyncRunRow
        {
            Id = Guid.NewGuid(),
            Trigger = nameof(ShareholderSyncTrigger.Manual),
            Scope = Backfill,
            InstrumentCode = instrumentCode,
            RequestedBy = requestedBy.Length <= 200 ? requestedBy : requestedBy[..200],
            Status = Queued,
            RequestedAt = timeProvider.GetUtcNow(),
            BackfillFrom = from
        };
        db.MajorShareholderSyncRuns.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToBackfill(row);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return null;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<ShareholderBackfillRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken)
    {
        var id = await Backfills()
            .Where(run => run.Status == Queued)
            .OrderBy(run => run.RequestedAt)
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (id is null) return null;

        var now = timeProvider.GetUtcNow();
        var claimed = await db.MajorShareholderSyncRuns
            .Where(run => run.Id == id && run.Status == Queued)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, Running)
                // The first start stays: a run that was paused or resumed keeps its beginning.
                .SetProperty(run => run.StartedAt, run => run.StartedAt ?? now)
                .SetProperty(run => run.LeaseOwner, owner)
                .SetProperty(run => run.LeaseExpiresAt, now + lease), cancellationToken);
        return claimed == 0 ? null : await FindAsync(id.Value, cancellationToken);
    }

    public async Task<bool> SaveProgressAsync(
        Guid runId, ShareholderBackfillProgress progress, TimeSpan lease, CancellationToken cancellationToken)
    {
        var expires = timeProvider.GetUtcNow() + lease;
        return await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId && run.Status == Running)
            .ExecuteUpdateAsync(set =>
            {
                SetProgress(set, progress);
                set.SetProperty(run => run.LeaseExpiresAt, expires);
            }, cancellationToken) > 0;
    }

    public Task RequeueAsync(Guid runId, ShareholderBackfillProgress progress, CancellationToken cancellationToken) =>
        db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId && run.Status == Running)
            .ExecuteUpdateAsync(set =>
            {
                SetProgress(set, progress);
                set.SetProperty(run => run.Status, Queued)
                    .SetProperty(run => run.LeaseOwner, (string?)null)
                    .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null);
            }, cancellationToken);

    public async Task<bool> CompleteAsync(
        Guid runId, ShareholderSyncStatus status, ShareholderBackfillProgress progress, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var statusText = status.ToString();
        return await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId && run.Status == Running)
            .ExecuteUpdateAsync(set =>
            {
                SetProgress(set, progress);
                set.SetProperty(run => run.Status, statusText)
                    .SetProperty(run => run.CompletedAt, now)
                    .SetProperty(run => run.LeaseOwner, (string?)null)
                    .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null);
            }, cancellationToken) > 0;
    }

    public async Task<bool> StopAsync(Guid runId, string stoppedBy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var reason = EfCoreShareholderSyncRunStore.Truncate($"Stopped by {stoppedBy}.");
        return await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId && run.Scope == Backfill && (run.Status == Queued || run.Status == Running))
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, Aborted)
                .SetProperty(run => run.CompletedAt, now)
                .SetProperty(run => run.LastError, reason)
                .SetProperty(run => run.LeaseOwner, (string?)null)
                .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null), cancellationToken) > 0;
    }

    public async Task<bool> ResumeAsync(Guid runId, CancellationToken cancellationToken)
    {
        try
        {
            return await db.MajorShareholderSyncRuns
                .Where(run => run.Id == runId && run.Scope == Backfill && (run.Status == Aborted || run.Status == Abandoned))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(run => run.Status, Queued)
                    .SetProperty(run => run.Attempts, 0)
                    .SetProperty(run => run.CompletedAt, (DateTimeOffset?)null)
                    .SetProperty(run => run.LastError, (string?)null), cancellationToken) > 0;
        }
        catch (Exception exception) when ((exception as PostgresException ?? exception.InnerException as PostgresException)
                                          is { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another backfill is queued or running.
            return false;
        }
    }

    private IQueryable<MajorShareholderSyncRunRow> Backfills() =>
        db.MajorShareholderSyncRuns.AsNoTracking().Where(run => run.Scope == Backfill);

    private static void SetProgress(UpdateSettersBuilder<MajorShareholderSyncRunRow> set, ShareholderBackfillProgress progress)
    {
        var error = EfCoreShareholderSyncRunStore.Truncate(progress.LastError);
        set.SetProperty(run => run.Planned, progress.Counts.Planned)
            .SetProperty(run => run.Processed, progress.Counts.Processed)
            .SetProperty(run => run.Changed, progress.Counts.Changed)
            .SetProperty(run => run.Unchanged, progress.Counts.Unchanged)
            .SetProperty(run => run.Empty, progress.Counts.Empty)
            .SetProperty(run => run.Failed, progress.Counts.Failed)
            .SetProperty(run => run.Refused, progress.Counts.Refused)
            .SetProperty(run => run.RowsDropped, progress.Counts.RowsDropped)
            .SetProperty(run => run.LastInstrumentCode, progress.LastInstrumentCode)
            .SetProperty(run => run.SnapshotsStored, progress.SnapshotsStored)
            .SetProperty(run => run.LastError, error);
    }

    private static ShareholderBackfillRun? ToBackfill(MajorShareholderSyncRunRow? row) =>
        row is null
            ? null
            : new ShareholderBackfillRun(
                EfCoreShareholderSyncRunStore.ToRun(row),
                // A backfill row always has its first day; the fallback only guards a hand-edited row.
                row.BackfillFrom ?? DateOnly.FromDateTime(row.RequestedAt.UtcDateTime),
                row.LastInstrumentCode,
                row.Attempts,
                row.SnapshotsStored);
}
