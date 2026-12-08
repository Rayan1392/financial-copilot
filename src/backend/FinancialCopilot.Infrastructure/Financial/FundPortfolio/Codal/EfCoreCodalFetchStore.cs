using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

/// <summary>Change 179 «codal-fetch»: runs, their per-attachment rows and the funds' Codal symbols.</summary>
public sealed class EfCoreCodalFetchStore(FinancialProviderDbContext db, ILogger<EfCoreCodalFetchStore> logger) : ICodalFetchStore
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;
    private const int MaxItemsReturned = 1_000;

    public async Task<(CodalFetchRun Run, bool Created)> QueueAsync(CodalFetchRun run, CancellationToken cancellationToken)
    {
        if (await ActiveAsync(cancellationToken) is { } active) return (ToRun(active), false);
        db.FundPortfolioCodalFetchRuns.Add(new FundPortfolioCodalFetchRunRow
        {
            Id = run.Id, Status = CodalFetchRunStatus.Queued, RequestedBy = Truncate(run.RequestedBy, 256), FundId = run.FundId,
            MonthsBack = run.MonthsBack, CreatedAtUtc = run.CreatedAtUtc
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return (run, true);
        }
        catch (DbUpdateException)
        {
            // Another admin queued a run at the same moment (filtered unique index on the active status).
            db.ChangeTracker.Clear();
            if (await ActiveAsync(cancellationToken) is { } other) return (ToRun(other), false);
            throw;
        }
    }

    public async Task<CodalFetchRun?> ClaimQueuedAsync(string owner, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        var row = await db.FundPortfolioCodalFetchRuns.Where(item => item.Status == CodalFetchRunStatus.Queued)
            .OrderBy(item => item.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        // Conditional update: only one worker turns Queued into Running.
        var claimed = await db.FundPortfolioCodalFetchRuns
            .Where(item => item.Id == row.Id && item.Status == CodalFetchRunStatus.Queued)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.Status, CodalFetchRunStatus.Running)
                .SetProperty(item => item.StartedAtUtc, now)
                .SetProperty(item => item.LeaseOwner, owner)
                .SetProperty(item => item.LeaseExpiresAtUtc, now + lease), cancellationToken);
        if (claimed == 0) return null;
        return ToRun(row) with { Status = CodalFetchRunStatus.Running, StartedAtUtc = now, LeaseOwner = owner, LeaseExpiresAtUtc = now + lease };
    }

    public Task RenewLeaseAsync(Guid runId, DateTimeOffset expiresAtUtc, int lettersSeen, int attachmentsSeen, CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns.Where(item => item.Id == runId && item.Status == CodalFetchRunStatus.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.LeaseExpiresAtUtc, expiresAtUtc)
                .SetProperty(item => item.LettersSeen, lettersSeen)
                .SetProperty(item => item.AttachmentsSeen, attachmentsSeen), cancellationToken);

    public Task MarkProgressAsync(Guid runId, CodalFetchProgress progress, CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns.Where(item => item.Id == runId && item.Status == CodalFetchRunStatus.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.CurrentCodalSymbol, progress.CurrentCodalSymbol == null ? null : Truncate(progress.CurrentCodalSymbol, 64))
                .SetProperty(item => item.CurrentPeriodEndJalali, progress.CurrentPeriodEndJalali == null ? null : Truncate(progress.CurrentPeriodEndJalali, 10))
                .SetProperty(item => item.SymbolsTotal, progress.SymbolsTotal)
                .SetProperty(item => item.SymbolsDone, progress.SymbolsDone)
                .SetProperty(item => item.PagesRead, progress.PagesRead), cancellationToken);

    public Task FinishAsync(Guid runId, CodalFetchRunStatus status, string? failureMessage, DateTimeOffset now, int lettersSeen, int attachmentsSeen, CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns.Where(item => item.Id == runId && item.Status == CodalFetchRunStatus.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.Status, status)
                .SetProperty(item => item.FinishedAtUtc, now)
                .SetProperty(item => item.FailureMessage, failureMessage == null ? null : Truncate(failureMessage, 1000))
                .SetProperty(item => item.LeaseExpiresAtUtc, (DateTimeOffset?)null)
                .SetProperty(item => item.CurrentCodalSymbol, (string?)null)
                .SetProperty(item => item.CurrentPeriodEndJalali, (string?)null)
                .SetProperty(item => item.LettersSeen, lettersSeen)
                .SetProperty(item => item.AttachmentsSeen, attachmentsSeen), cancellationToken);

    public Task<int> AbandonExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns
            .Where(item => item.Status == CodalFetchRunStatus.Running && item.LeaseExpiresAtUtc < now)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.Status, CodalFetchRunStatus.Abandoned)
                .SetProperty(item => item.FinishedAtUtc, now)
                .SetProperty(item => item.CurrentCodalSymbol, (string?)null)
                .SetProperty(item => item.CurrentPeriodEndJalali, (string?)null)
                .SetProperty(item => item.FailureMessage, "اجرا بی‌پاسخ ماند (سرویس پس‌زمینه متوقف شد)."), cancellationToken);

    public async Task AddItemAsync(CodalFetchItem item, CancellationToken cancellationToken)
    {
        // BUG-104: every item Codal did not give is also logged, so it can be found and fetched again after a fix.
        if (CodalFetchOutcomes.IsSourceFailure(item.Outcome))
            logger.LogWarning(
                "Codal fetch run {RunId}: {Outcome} for Codal symbol {CodalSymbol}, fund {FundSymbol}, period {PeriodEnd}, letter {TracingNo}, attachment {AttachmentId}: {Reason}",
                item.RunId, item.Outcome, item.CodalSymbol, item.FundSymbol ?? "?", item.PeriodEndJalali, item.TracingNo,
                item.AttachmentId, item.Message);
        db.FundPortfolioCodalFetchItems.Add(new FundPortfolioCodalFetchItemRow
        {
            Id = item.Id, RunId = item.RunId, TracingNo = item.TracingNo, AttachmentId = Truncate(item.AttachmentId, 200),
            CodalSymbol = Truncate(item.CodalSymbol, 64), AttachmentDescription = Truncate(item.AttachmentDescription, 1000),
            PeriodEndJalali = Truncate(item.PeriodEndJalali, 10), IsCorrection = item.IsCorrection, FundId = item.FundId,
            FundSymbol = item.FundSymbol is null ? null : Truncate(item.FundSymbol, 64), Outcome = item.Outcome,
            IsSettled = CodalFetchOutcomes.IsSettled(item.Outcome), Message = item.Message is null ? null : Truncate(item.Message, 1000),
            ReportId = item.ReportId, Revision = item.Revision, UnresolvedCount = item.UnresolvedCount,
            LetterUrl = item.LetterUrl is null ? null : Truncate(item.LetterUrl, 1000), CreatedAtUtc = item.CreatedAtUtc
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<CodalFetchItem?> GetItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var item = await db.FundPortfolioCodalFetchItems.AsNoTracking().FirstOrDefaultAsync(row => row.Id == itemId, cancellationToken);
        return item is null ? null : new CodalFetchItem(item.Id, item.RunId, item.TracingNo, item.AttachmentId, item.CodalSymbol,
            item.AttachmentDescription, item.PeriodEndJalali, item.IsCorrection, item.FundId, item.FundSymbol, item.Outcome, item.Message,
            item.ReportId, item.Revision, item.UnresolvedCount, item.LetterUrl, item.CreatedAtUtc);
    }

    public async Task<bool> UpdateUnsettledItemAsync(CodalFetchItem item, CancellationToken cancellationToken)
    {
        var settled = CodalFetchOutcomes.IsSettled(item.Outcome);
        var fundSymbol = item.FundSymbol is null ? null : Truncate(item.FundSymbol, 64);
        var message = item.Message is null ? null : Truncate(item.Message, 1000);
        var updated = await db.FundPortfolioCodalFetchItems.Where(row => row.Id == item.Id && !row.IsSettled)
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.FundId, item.FundId)
                .SetProperty(row => row.FundSymbol, fundSymbol)
                .SetProperty(row => row.Outcome, item.Outcome)
                .SetProperty(row => row.IsSettled, settled)
                .SetProperty(row => row.Message, message)
                .SetProperty(row => row.ReportId, item.ReportId)
                .SetProperty(row => row.Revision, item.Revision)
                .SetProperty(row => row.UnresolvedCount, item.UnresolvedCount), cancellationToken);
        return updated == 1;
    }

    public async Task<IReadOnlySet<string>> GetSettledKeysAsync(IReadOnlyCollection<long> tracingNos, CancellationToken cancellationToken)
    {
        if (tracingNos.Count == 0) return new HashSet<string>();
        var keys = await db.FundPortfolioCodalFetchItems.AsNoTracking()
            .Where(item => item.IsSettled && tracingNos.Contains(item.TracingNo))
            .Select(item => new { item.TracingNo, item.AttachmentId }).ToListAsync(cancellationToken);
        return keys.Select(key => CodalFetchRunner.Key(key.TracingNo, key.AttachmentId)).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<CodalLetterHistory> GetLetterHistoryAsync(
        IReadOnlyCollection<Guid> fundIds,
        IReadOnlyCollection<DateOnly> periodEnds,
        IReadOnlyCollection<long> tracingNos,
        CancellationToken cancellationToken)
    {
        var active = new HashSet<(Guid, DateOnly)>();
        if (fundIds.Count > 0 && periodEnds.Count > 0)
        {
            var rows = await db.FundPortfolioReports.AsNoTracking()
                .Where(row => row.ProviderName == Provider && row.IsActive && row.PeriodEndDate != null &&
                              fundIds.Contains(row.FundId) && periodEnds.Contains(row.PeriodEndDate!.Value))
                .Select(row => new { row.FundId, PeriodEnd = row.PeriodEndDate!.Value }).ToListAsync(cancellationToken);
            foreach (var row in rows) active.Add((row.FundId, row.PeriodEnd));
        }

        var settled = new HashSet<(long, Guid)>();
        var waiting = new HashSet<long>();
        if (tracingNos.Count > 0)
        {
            var items = await db.FundPortfolioCodalFetchItems.AsNoTracking()
                .Where(item => tracingNos.Contains(item.TracingNo) && (item.IsSettled || item.Outcome == CodalFetchOutcome.FundNotRegistered))
                .Select(item => new { item.TracingNo, item.AttachmentId, item.FundId, item.IsSettled }).ToListAsync(cancellationToken);
            foreach (var item in items.Where(item => item.IsSettled && item.FundId is not null)) settled.Add((item.TracingNo, item.FundId!.Value));
            var settledKeys = items.Where(item => item.IsSettled).Select(item => (item.TracingNo, item.AttachmentId)).ToHashSet();
            foreach (var item in items.Where(item => !item.IsSettled && !settledKeys.Contains((item.TracingNo, item.AttachmentId))))
                waiting.Add(item.TracingNo);
        }

        return new CodalLetterHistory(active, settled, waiting);
    }

    public async Task<CodalStopPoint?> GetStopPointAsync(CancellationToken cancellationToken)
    {
        var row = await db.FundPortfolioCodalFetchRuns.AsNoTracking()
            .Where(item => item.FundId == null && item.StopPointPublishedKey != null && item.StopPointCoversFromMonth != null)
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.StopPointPublishedKey, item.StopPointCoversFromMonth }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : new CodalStopPoint(row.StopPointPublishedKey!, row.StopPointCoversFromMonth!.Value);
    }

    public Task SetStopPointAsync(Guid runId, CodalStopPoint stopPoint, CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns.Where(item => item.Id == runId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(item => item.StopPointPublishedKey, Truncate(stopPoint.PublishedKey, 19))
                .SetProperty(item => item.StopPointCoversFromMonth, stopPoint.CoversFromMonth), cancellationToken);

    public async Task<CodalFetchRunView?> GetRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var row = await db.FundPortfolioCodalFetchRuns.AsNoTracking().FirstOrDefaultAsync(item => item.Id == runId, cancellationToken);
        return row is null ? null : await ViewAsync(row, cancellationToken);
    }

    public async Task<CodalFetchRunView?> GetLatestRunAsync(CancellationToken cancellationToken)
    {
        var row = await db.FundPortfolioCodalFetchRuns.AsNoTracking().OrderByDescending(item => item.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : await ViewAsync(row, cancellationToken);
    }

    public async Task<DateTimeOffset?> GetLastRunCreatedAtAsync(string requestedBy, CancellationToken cancellationToken) =>
        await db.FundPortfolioCodalFetchRuns.AsNoTracking().Where(item => item.RequestedBy == requestedBy)
            .OrderByDescending(item => item.CreatedAtUtc).Select(item => (DateTimeOffset?)item.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CodalFund>> GetFundsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.InvestmentFunds.AsNoTracking().Where(row => row.ProviderName == Provider && row.IsActive)
            .OrderBy(row => row.FundSymbol).ToListAsync(cancellationToken);
        return rows.Select(row => new CodalFund(EfCoreFundPortfolioImportStore.ToIdentity(row), row.CodalSymbol)).ToArray();
    }

    public async Task<bool> SetCodalSymbolAsync(Guid fundId, string? codalSymbol, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.InvestmentFunds.Where(row => row.Id == fundId && row.ProviderName == Provider)
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.CodalSymbol, codalSymbol)
                .SetProperty(row => row.UpdatedAtUtc, now), cancellationToken) > 0;

    private Task<FundPortfolioCodalFetchRunRow?> ActiveAsync(CancellationToken cancellationToken) =>
        db.FundPortfolioCodalFetchRuns.AsNoTracking()
            .Where(item => item.Status == CodalFetchRunStatus.Queued || item.Status == CodalFetchRunStatus.Running)
            .OrderBy(item => item.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);

    private async Task<CodalFetchRunView> ViewAsync(FundPortfolioCodalFetchRunRow row, CancellationToken cancellationToken)
    {
        var items = await db.FundPortfolioCodalFetchItems.AsNoTracking().Where(item => item.RunId == row.Id)
            .OrderBy(item => item.CreatedAtUtc).Take(MaxItemsReturned).ToListAsync(cancellationToken);
        return new CodalFetchRunView(ToRun(row), items.Select(item => new CodalFetchItem(item.Id, item.RunId, item.TracingNo, item.AttachmentId,
            item.CodalSymbol, item.AttachmentDescription, item.PeriodEndJalali, item.IsCorrection, item.FundId, item.FundSymbol, item.Outcome,
            item.Message, item.ReportId, item.Revision, item.UnresolvedCount, item.LetterUrl, item.CreatedAtUtc)).ToArray());
    }

    private static CodalFetchRun ToRun(FundPortfolioCodalFetchRunRow row) => new(row.Id, row.Status, row.RequestedBy, row.FundId, row.MonthsBack,
        row.CreatedAtUtc, row.StartedAtUtc, row.FinishedAtUtc, row.LeaseOwner, row.LeaseExpiresAtUtc, row.FailureMessage, row.LettersSeen, row.AttachmentsSeen,
        row.CurrentCodalSymbol, row.CurrentPeriodEndJalali, row.SymbolsTotal, row.SymbolsDone, row.PagesRead);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
