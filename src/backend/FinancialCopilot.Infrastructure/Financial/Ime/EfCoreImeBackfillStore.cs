using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

public sealed class EfCoreImeBackfillStore(FinancialIngestionDbContext db) : IImeBackfillStore
{
    private static readonly string[] ActiveStatuses = [nameof(ImeBackfillRunStatus.Running), nameof(ImeBackfillRunStatus.CancelRequested)];

    public async Task<ImeBackfillRunView?> ActiveRunAsync(CancellationToken cancellationToken)
    {
        var row = await db.ImeBackfillRuns.AsNoTracking()
            .Where(run => ActiveStatuses.Contains(run.Status))
            .OrderBy(run => run.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : await ViewAsync(row, cancellationToken);
    }

    public async Task<ImeBackfillRunView> CreateRunAsync(
        ImeMarket market, int fromYearMonth, int toYearMonth, string requestedBy, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var marketName = market.ToString();
        var row = new ImeBackfillRunRow
        {
            Id = Guid.NewGuid(),
            Market = marketName,
            Status = nameof(ImeBackfillRunStatus.Running),
            FromYearMonth = fromYearMonth,
            ToYearMonth = toYearMonth,
            RequestedBy = EfCoreImeTradeStore.Truncate(requestedBy, 256) ?? "unknown",
            RequestedAt = at
        };
        db.ImeBackfillRuns.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(row).State = EntityState.Detached;
        // Attempts count per run: a new run retries the months an earlier run gave up on. Done months stay done.
        await db.ImeBackfillMonths
            .Where(month => month.Market == marketName && month.Status == nameof(ImeBackfillMonthStatus.Failed) && month.YearMonth <= fromYearMonth && month.YearMonth >= toYearMonth)
            .ExecuteUpdateAsync(setters => setters.SetProperty(month => month.Attempts, 0), cancellationToken);
        return await ViewAsync(row, cancellationToken);
    }

    public async Task<IReadOnlyList<ImeBackfillRunView>> ListRunsAsync(int limit, CancellationToken cancellationToken)
    {
        var rows = await db.ImeBackfillRuns.AsNoTracking().OrderByDescending(run => run.RequestedAt).Take(Math.Clamp(limit, 1, 50)).ToListAsync(cancellationToken);
        var views = new List<ImeBackfillRunView>(rows.Count);
        foreach (var row in rows) views.Add(await ViewAsync(row, cancellationToken));
        return views;
    }

    public async Task<IReadOnlyList<ImeBackfillMonthView>> MonthsAsync(
        ImeMarket market, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken)
    {
        var marketName = market.ToString();
        var rows = await db.ImeBackfillMonths.AsNoTracking()
            .Where(month => month.Market == marketName && month.YearMonth <= fromYearMonth && month.YearMonth >= toYearMonth)
            .OrderByDescending(month => month.YearMonth)
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ImeBackfillMonthView(
            market, row.YearMonth, Enum.Parse<ImeBackfillMonthStatus>(row.Status), row.Attempts, row.RowsReceived, row.RowsInserted, row.FinishedAt, row.Error)).ToList();
    }

    public async Task<bool> RequestCancelAsync(Guid runId, CancellationToken cancellationToken)
    {
        var running = nameof(ImeBackfillRunStatus.Running);
        var changed = await db.ImeBackfillRuns.Where(run => run.Id == runId && run.Status == running)
            .ExecuteUpdateAsync(setters => setters.SetProperty(run => run.Status, nameof(ImeBackfillRunStatus.CancelRequested)), cancellationToken);
        return changed > 0;
    }

    public async Task RecordMonthAsync(
        Guid runId, ImeMarket market, int yearMonth, ImeImportResult result, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var marketName = market.ToString();
        var month = await db.ImeBackfillMonths.SingleOrDefaultAsync(row => row.Market == marketName && row.YearMonth == yearMonth, cancellationToken);
        if (month is null)
        {
            month = new ImeBackfillMonthRow { Market = marketName, YearMonth = yearMonth };
            db.ImeBackfillMonths.Add(month);
        }

        var succeeded = result.Status == ImeImportStatus.Succeeded;
        month.Status = succeeded ? nameof(ImeBackfillMonthStatus.Done) : nameof(ImeBackfillMonthStatus.Failed);
        month.Attempts++;
        month.LastRunId = runId;
        month.LastImportRequestId = result.RequestId;
        month.RowsReceived = result.Counts.RowsReceived;
        month.RowsInserted = result.Counts.RowsInserted;
        month.FinishedAt = at;
        month.Error = EfCoreImeTradeStore.Truncate(result.Error, 2000);

        var run = await db.ImeBackfillRuns.SingleAsync(row => row.Id == runId, cancellationToken);
        run.RowsInserted += result.Counts.RowsInserted;
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task FinishRunAsync(Guid runId, ImeBackfillRunStatus status, string? error, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await db.ImeBackfillRuns.Where(run => run.Id == runId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.Status, status.ToString())
                .SetProperty(run => run.FinishedAt, at)
                .SetProperty(run => run.RetryAfter, (DateTimeOffset?)null)
                .SetProperty(run => run.Error, EfCoreImeTradeStore.Truncate(error, 2000)), cancellationToken);
    }

    public async Task SetRetryAfterAsync(Guid runId, DateTimeOffset? retryAfter, CancellationToken cancellationToken)
    {
        await db.ImeBackfillRuns.Where(run => run.Id == runId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(run => run.RetryAfter, retryAfter), cancellationToken);
    }

    private async Task<ImeBackfillRunView> ViewAsync(ImeBackfillRunRow row, CancellationToken cancellationToken)
    {
        var months = await db.ImeBackfillMonths.AsNoTracking()
            .Where(month => month.Market == row.Market && month.YearMonth <= row.FromYearMonth && month.YearMonth >= row.ToYearMonth)
            .Select(month => month.Status)
            .ToListAsync(cancellationToken);
        var total = CountMonths(row.FromYearMonth, row.ToYearMonth);
        var done = months.Count(status => status == nameof(ImeBackfillMonthStatus.Done));
        var failed = months.Count(status => status == nameof(ImeBackfillMonthStatus.Failed));
        return new ImeBackfillRunView(
            row.Id, Enum.Parse<ImeMarket>(row.Market), Enum.Parse<ImeBackfillRunStatus>(row.Status), row.FromYearMonth, row.ToYearMonth, row.RequestedBy, row.RequestedAt,
            row.FinishedAt, done, failed, Math.Max(0, total - done), row.RowsInserted, row.RetryAfter, row.Error);
    }

    internal static int CountMonths(int from, int to) => (from / 100 - to / 100) * 12 + from % 100 - to % 100 + 1;
}
