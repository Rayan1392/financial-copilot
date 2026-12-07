using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Which Feature 143 checkpoints the reconciliation worker runs next (BUG-122). Scheduled fetches and Partial rechecks
/// are read separately, each bounded: one shared batch ordered by age let 100 old Partial rows that could not be
/// reconciled fill every batch, so no Scheduled fetch ran for a day and nothing was logged.
/// </summary>
public static class TelegramChannelFinancialStatementReconciliationScan
{
    public const string KeyPrefix = "channel-financial-statement:";
    public const string ScheduledStatus = "Feature143:Scheduled";
    public const string PartialStatus = "Feature143:Partial";
    public const int BatchSize = 50;

    /// <summary>A Partial row is rechecked no earlier than this after its last pass.</summary>
    public static readonly TimeSpan PartialRecheckAfter = TimeSpan.FromMinutes(30);

    /// <summary>How long past its due time a Scheduled checkpoint may wait before the scan reports it as overdue.</summary>
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromMinutes(30);

    public sealed record DueCheckpoints(IReadOnlyList<Guid> Scheduled, IReadOnlyList<Guid> Partial);

    public sealed record OverdueScheduled(int Count, DateTimeOffset? OldestReceivedAtUtc);

    public static async Task<DueCheckpoints> DueAsync(
        AuthDbContext auth,
        DateTimeOffset now,
        int initialDelayMinutes,
        CancellationToken cancellationToken)
    {
        var scheduledCutoff = now.AddMinutes(-initialDelayMinutes);
        var partialCutoff = now - PartialRecheckAfter;
        var scheduled = await auth.TelegramProcessedUpdates.AsNoTracking()
            .Where(x => x.IdempotencyKey.StartsWith(KeyPrefix) && x.Status == ScheduledStatus && x.ProcessedAtUtc <= scheduledCutoff)
            .OrderBy(x => x.ProcessedAtUtc).Select(x => x.Id).Take(BatchSize).ToArrayAsync(cancellationToken);
        var partial = await auth.TelegramProcessedUpdates.AsNoTracking()
            .Where(x => x.IdempotencyKey.StartsWith(KeyPrefix) && x.Status == PartialStatus && x.ProcessedAtUtc <= partialCutoff)
            .OrderBy(x => x.ProcessedAtUtc).Select(x => x.Id).Take(BatchSize).ToArrayAsync(cancellationToken);
        return new DueCheckpoints(scheduled, partial);
    }

    public static async Task<OverdueScheduled> OverdueAsync(
        AuthDbContext auth,
        DateTimeOffset now,
        int initialDelayMinutes,
        CancellationToken cancellationToken)
    {
        var cutoff = now.AddMinutes(-initialDelayMinutes) - OverdueAfter;
        var overdue = auth.TelegramProcessedUpdates.AsNoTracking()
            .Where(x => x.IdempotencyKey.StartsWith(KeyPrefix) && x.Status == ScheduledStatus && x.ProcessedAtUtc <= cutoff);
        var count = await overdue.CountAsync(cancellationToken);
        if (count == 0) return new OverdueScheduled(0, null);
        var oldest = await overdue.OrderBy(x => x.ProcessedAtUtc).Select(x => x.ProcessedAtUtc).FirstAsync(cancellationToken);
        return new OverdueScheduled(count, oldest);
    }
}
