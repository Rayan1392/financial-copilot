using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Text.Json;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>
/// Feature 181: run history. The partial unique index <see cref="MajorShareholderSyncRunRowConfiguration.ActiveAllSymbolsIndex"/>
/// keeps one queued or running all-symbols run, and the unique scheduled moment keeps one row per moment, even with two
/// processes; a write that would break either returns null. A running run holds a lease it renews while it reports.
/// </summary>
public sealed class EfCoreShareholderSyncRunStore(FinancialIngestionDbContext db, TimeProvider timeProvider) : IShareholderSyncRunStore
{
    private static readonly string AllSymbols = nameof(ShareholderSyncScope.AllSymbols);
    private static readonly string Backfill = nameof(ShareholderSyncScope.Backfill);
    private static readonly string Queued = nameof(ShareholderSyncStatus.Queued);
    private static readonly string Running = nameof(ShareholderSyncStatus.Running);
    private static readonly string Completed = nameof(ShareholderSyncStatus.Completed);
    private static readonly string Abandoned = nameof(ShareholderSyncStatus.Abandoned);
    private static readonly string Scheduled = nameof(ShareholderSyncTrigger.Scheduled);
    private static readonly string Verify = nameof(ShareholderSyncTrigger.Verify);
    private static readonly string Settling = nameof(ShareholderSyncStatus.Settling);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ShareholderSyncRun?> GetActiveAllSymbolsRunAsync(CancellationToken cancellationToken)
    {
        var row = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => run.Scope == AllSymbols && (run.Status == Queued || run.Status == Running))
            .OrderBy(run => run.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToRun(row);
    }

    public async Task<ShareholderSyncRun?> QueueAllSymbolsAsync(string requestedBy, CancellationToken cancellationToken)
    {
        if (await GetActiveAllSymbolsRunAsync(cancellationToken) is not null) return null;
        var row = NewRow(ShareholderSyncTrigger.Manual, ShareholderSyncScope.AllSymbols, null, null, requestedBy,
            ShareholderSyncStatus.Queued, null, null);
        return await InsertAsync(row, cancellationToken);
    }

    public async Task<ShareholderSyncRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken)
    {
        // A queued backfill is claimed by its own store, after the daily work.
        var id = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => run.Status == Queued && run.Scope == AllSymbols)
            .OrderBy(run => run.RequestedAt)
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (id is null) return null;

        var now = timeProvider.GetUtcNow();
        var claimed = await db.MajorShareholderSyncRuns
            .Where(run => run.Id == id && run.Status == Queued)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, Running)
                .SetProperty(run => run.StartedAt, now)
                .SetProperty(run => run.LeaseOwner, owner)
                .SetProperty(run => run.LeaseExpiresAt, now + lease), cancellationToken);
        if (claimed == 0) return null;
        return ToRun(await db.MajorShareholderSyncRuns.AsNoTracking().SingleAsync(run => run.Id == id, cancellationToken));
    }

    public Task<ShareholderSyncRun?> AddAsync(
        NewShareholderSyncRun run, string? owner, TimeSpan lease, CancellationToken cancellationToken)
    {
        var row = NewRow(run.Trigger, run.Scope, run.InstrumentCode, run.Slot, run.RequestedBy, run.Status, run.Publication, run.LastError);
        var now = row.RequestedAt;
        if (run.Status == ShareholderSyncStatus.Running)
        {
            row.StartedAt = now;
            row.LeaseOwner = owner;
            row.LeaseExpiresAt = now + lease;
        }
        else if (run.Status != ShareholderSyncStatus.Queued)
        {
            row.StartedAt = now;
            row.CompletedAt = now;
        }

        return InsertAsync(row, cancellationToken);
    }

    public Task<bool> IsSlotRecordedAsync(DateTimeOffset slot, CancellationToken cancellationToken)
    {
        var at = slot.ToUniversalTime();
        return db.MajorShareholderSyncRuns.AsNoTracking().AnyAsync(run => run.SlotAt == at, cancellationToken);
    }

    public Task<bool> HasCompletedScheduledRunSinceAsync(DateTimeOffset slot, CancellationToken cancellationToken)
    {
        var at = slot.ToUniversalTime();
        return db.MajorShareholderSyncRuns.AsNoTracking().AnyAsync(
            run => (run.Trigger == Scheduled || run.Trigger == Verify) && run.Scope == AllSymbols && run.Status == Completed &&
                   run.SlotAt >= at &&
                   run.Waiting == 0,
            cancellationToken);
    }

    public async Task ReportProgressAsync(
        Guid runId, ShareholderRunCounts counts, string? lastError, TimeSpan lease, CancellationToken cancellationToken)
    {
        var expires = timeProvider.GetUtcNow() + lease;
        var error = Truncate(lastError);
        await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId && run.Status == Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Planned, counts.Planned)
                .SetProperty(run => run.Processed, counts.Processed)
                .SetProperty(run => run.Changed, counts.Changed)
                .SetProperty(run => run.Unchanged, counts.Unchanged)
                .SetProperty(run => run.Empty, counts.Empty)
                .SetProperty(run => run.Failed, counts.Failed)
                .SetProperty(run => run.Refused, counts.Refused)
                .SetProperty(run => run.RowsDropped, counts.RowsDropped)
                .SetProperty(run => run.Waiting, counts.Waiting)
                .SetProperty(run => run.LastError, error)
                .SetProperty(run => run.LeaseExpiresAt, expires), cancellationToken);
    }

    public async Task CompleteAsync(
        Guid runId,
        ShareholderSyncStatus status,
        ShareholderRunCounts counts,
        ShareholderPublication? publication,
        string? lastError,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var statusText = status.ToString();
        var error = Truncate(lastError);
        DateOnly? publishedFor = publication?.PublishedFor;
        DateOnly? afterSession = publication?.AfterSession;
        await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, statusText)
                .SetProperty(run => run.Planned, counts.Planned)
                .SetProperty(run => run.Processed, counts.Processed)
                .SetProperty(run => run.Changed, counts.Changed)
                .SetProperty(run => run.Unchanged, counts.Unchanged)
                .SetProperty(run => run.Empty, counts.Empty)
                .SetProperty(run => run.Failed, counts.Failed)
                .SetProperty(run => run.Refused, counts.Refused)
                .SetProperty(run => run.RowsDropped, counts.RowsDropped)
                .SetProperty(run => run.Waiting, counts.Waiting)
                .SetProperty(run => run.PublishedFor, publishedFor)
                .SetProperty(run => run.AfterSession, afterSession)
                .SetProperty(run => run.LastError, error)
                .SetProperty(run => run.CompletedAt, now)
                .SetProperty(run => run.LeaseOwner, (string?)null)
                .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null), cancellationToken);
    }

    public async Task<int> AbandonExpiredAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        // Change «history-backfill»: a backfill takes hours, so one whose worker vanished is queued again and continues
        // after its cursor; only after too many such attempts is it abandoned with the others below.
        await db.MajorShareholderSyncRuns
            .Where(run => run.Status == Running && run.Scope == Backfill &&
                          (run.LeaseExpiresAt == null || run.LeaseExpiresAt < now) &&
                          run.Attempts + 1 < ShareholderBackfillRules.MaxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, Queued)
                .SetProperty(run => run.Attempts, run => run.Attempts + 1)
                .SetProperty(run => run.LeaseOwner, (string?)null)
                .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null), cancellationToken);
        return await db.MajorShareholderSyncRuns
            .Where(run => run.Status == Running && (run.LeaseExpiresAt == null || run.LeaseExpiresAt < now))
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.Status, Abandoned)
                .SetProperty(run => run.CompletedAt, now)
                .SetProperty(run => run.LastError, "The run stopped reporting (its process ended or hung).")
                .SetProperty(run => run.LeaseOwner, (string?)null)
                .SetProperty(run => run.LeaseExpiresAt, (DateTimeOffset?)null), cancellationToken);
    }

    public async Task<ShareholderSyncRun?> GetLastCompletedAllSymbolsRunAsync(CancellationToken cancellationToken)
    {
        var row = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => run.Scope == AllSymbols && run.Status == Completed && run.PublishedFor != null)
            .OrderByDescending(run => run.PublishedFor)
            .ThenByDescending(run => run.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToRun(row);
    }

    public async Task<ShareholderPublication?> GetLastCompletedPublicationAsync(CancellationToken cancellationToken)
    {
        var row = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => run.Scope == AllSymbols && run.Status == Completed && run.PublishedFor != null)
            .OrderByDescending(run => run.PublishedFor)
            .ThenByDescending(run => run.CompletedAt)
            .Select(run => new { run.PublishedFor, run.AfterSession })
            .FirstOrDefaultAsync(cancellationToken);
        return row?.PublishedFor is { } published ? new ShareholderPublication(published, row.AfterSession) : null;
    }

    public async Task<IReadOnlyList<ShareholderSyncRun>> ListRecentAsync(int count, CancellationToken cancellationToken)
    {
        var rows = await db.MajorShareholderSyncRuns.AsNoTracking()
            .OrderByDescending(run => run.RequestedAt)
            .Take(count)
            .ToListAsync(cancellationToken);
        return rows.Select(ToRun).ToArray();
    }

    public async Task<DateTimeOffset?> GetFirstSightingAsync(DateOnly publishedFor, CancellationToken cancellationToken) =>
        await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => run.Status == Settling && run.PublishedFor == publishedFor)
            .OrderBy(run => run.RequestedAt)
            .Select(run => (DateTimeOffset?)run.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasCompletedVerifyRunAsync(DateOnly publishedFor, CancellationToken cancellationToken) =>
        db.MajorShareholderSyncRuns.AsNoTracking().AnyAsync(
            run => run.Trigger == Verify && run.Status == Completed && run.PublishedFor == publishedFor, cancellationToken);

    public async Task<ShareholderSyncRun?> QueueRepairAsync(
        string requestedBy, ShareholderRepairRequest request, CancellationToken cancellationToken)
    {
        if (await GetActiveAllSymbolsRunAsync(cancellationToken) is not null) return null;
        var row = NewRow(ShareholderSyncTrigger.Repair, ShareholderSyncScope.AllSymbols, null, null, requestedBy,
            ShareholderSyncStatus.Queued, null, null);
        row.RepairRequest = JsonSerializer.Serialize(request, Json);
        return await InsertAsync(row, cancellationToken);
    }

    public async Task RecordRepairResultsAsync(
        Guid runId, IReadOnlyList<ShareholderRepairSessionResult> results, CancellationToken cancellationToken)
    {
        var text = JsonSerializer.Serialize(results, Json);
        await db.MajorShareholderSyncRuns
            .Where(run => run.Id == runId)
            .ExecuteUpdateAsync(set => set.SetProperty(run => run.RepairResults, text), cancellationToken);
    }

    private MajorShareholderSyncRunRow NewRow(
        ShareholderSyncTrigger trigger, ShareholderSyncScope scope, long? instrumentCode, DateTimeOffset? slot, string requestedBy,
        ShareholderSyncStatus status, ShareholderPublication? publication, string? lastError) => new()
    {
        Id = Guid.NewGuid(),
        Trigger = trigger.ToString(),
        Scope = scope.ToString(),
        InstrumentCode = instrumentCode,
        SlotAt = slot?.ToUniversalTime(),
        RequestedBy = requestedBy.Length <= 200 ? requestedBy : requestedBy[..200],
        Status = status.ToString(),
        PublishedFor = publication?.PublishedFor,
        AfterSession = publication?.AfterSession,
        RequestedAt = timeProvider.GetUtcNow(),
        LastError = Truncate(lastError)
    };

    private async Task<ShareholderSyncRun?> InsertAsync(MajorShareholderSyncRunRow row, CancellationToken cancellationToken)
    {
        db.MajorShareholderSyncRuns.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToRun(row);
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

    internal static ShareholderSyncRun ToRun(MajorShareholderSyncRunRow row) => new(
        row.Id,
        Enum.Parse<ShareholderSyncTrigger>(row.Trigger),
        Enum.Parse<ShareholderSyncScope>(row.Scope),
        row.InstrumentCode,
        row.SlotAt,
        row.RequestedBy,
        Enum.Parse<ShareholderSyncStatus>(row.Status),
        row.PublishedFor is { } published ? new ShareholderPublication(published, row.AfterSession) : null,
        new ShareholderRunCounts(row.Planned, row.Processed, row.Changed, row.Unchanged, row.Empty, row.Failed, row.Refused, row.RowsDropped)
        {
            Waiting = row.Waiting
        },
        row.RequestedAt,
        row.StartedAt,
        row.CompletedAt,
        row.LastError)
    {
        Repair = row.RepairRequest is { } request ? JsonSerializer.Deserialize<ShareholderRepairRequest>(request, Json) : null,
        RepairResults = row.RepairResults is { } results
            ? JsonSerializer.Deserialize<ShareholderRepairSessionResult[]>(results, Json)
            : null
    };

    internal static string? Truncate(string? value) => value is null || value.Length <= 2000 ? value : value[..1999] + "…";
}
