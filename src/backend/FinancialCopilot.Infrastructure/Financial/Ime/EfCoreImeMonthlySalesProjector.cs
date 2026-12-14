using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// Writes <c>ImeCompanyMonthlySales</c> (Feature 205 FR-6). Reads only the linked trades' few columns, aggregates in
/// memory with <see cref="ImeMonthlySalesAggregator"/> and replaces the covered rows in one transaction. A month is
/// about 5,000 physical and 1,000 export rows, so one month or one company's history fits comfortably in memory.
/// </summary>
public sealed class EfCoreImeMonthlySalesProjector(FinancialIngestionDbContext db, TimeProvider timeProvider) : IImeMonthlySalesProjector
{
    public async Task<int> RecomputeMonthsAsync(ImeDateRange range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(range);
        var written = 0;
        for (var month = ImeShamsiDate.YearMonthOf(range.From);
             month <= ImeShamsiDate.YearMonthOf(range.To);
             month = ImeSalesPreviewCalculator.AddMonths(month, 1))
        {
            var bounds = ImeShamsiDate.MonthRange(month);
            var facts = await FactsAsync(db.ImeTrades.Where(trade => trade.TradeDate >= bounds.From && trade.TradeDate <= bounds.To), cancellationToken);
            var target = month;
            written += await ReplaceAsync(db.ImeCompanyMonthlySales.Where(row => row.YearMonth == target), facts, cancellationToken);
        }

        return written;
    }

    public async Task<int> RecomputeCompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(companyIds);
        var written = 0;
        foreach (var companyId in companyIds.Distinct())
        {
            var id = companyId;
            var facts = await FactsAsync(db.ImeTrades.Where(trade => trade.ResolvedCompanyId == id), cancellationToken);
            written += await ReplaceAsync(db.ImeCompanyMonthlySales.Where(row => row.CompanyId == id), facts, cancellationToken);
        }

        return written;
    }

    public async Task<int> RebuildAllAsync(CancellationToken cancellationToken)
    {
        var first = await db.ImeTrades.AsNoTracking().OrderBy(trade => trade.TradeDate).Select(trade => (DateOnly?)trade.TradeDate).FirstOrDefaultAsync(cancellationToken);
        var last = await db.ImeTrades.AsNoTracking().OrderByDescending(trade => trade.TradeDate).Select(trade => (DateOnly?)trade.TradeDate).FirstOrDefaultAsync(cancellationToken);
        if (first is null || last is null) return 0;

        var months = 0;
        for (var month = ImeShamsiDate.YearMonthOf(first.Value);
             month <= ImeShamsiDate.YearMonthOf(last.Value);
             month = ImeSalesPreviewCalculator.AddMonths(month, 1))
        {
            await RecomputeMonthsAsync(ImeShamsiDate.MonthRange(month), cancellationToken);
            months++;
        }

        // Rows of companies or months that no longer have linked trades.
        var firstMonth = ImeShamsiDate.YearMonthOf(first.Value);
        var lastMonth = ImeShamsiDate.YearMonthOf(last.Value);
        await db.ImeCompanyMonthlySales.Where(row => row.YearMonth < firstMonth || row.YearMonth > lastMonth).ExecuteDeleteAsync(cancellationToken);
        return months;
    }

    private async Task<List<ImeTradeFact>> FactsAsync(IQueryable<ImeTradeRow> trades, CancellationToken cancellationToken)
    {
        var rows = await trades.AsNoTracking()
            .Where(trade => trade.ResolvedCompanyId != null)
            .Select(trade => new
            {
                CompanyId = trade.ResolvedCompanyId!.Value,
                trade.TradeDate,
                trade.Market,
                trade.ContractType,
                Quantity = trade.Quantity ?? 0,
                trade.ValueThousandRial,
                Offered = trade.Arze ?? 0,
                trade.Unit
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ImeTradeFact(
            row.CompanyId, row.TradeDate, Enum.Parse<ImeMarket>(row.Market), row.ContractType, row.Quantity, row.ValueThousandRial, row.Offered, row.Unit)).ToList();
    }

    private async Task<int> ReplaceAsync(IQueryable<ImeCompanyMonthlySalesRow> covered, IReadOnlyList<ImeTradeFact> facts, CancellationToken cancellationToken)
    {
        var months = ImeMonthlySalesAggregator.Aggregate(facts);
        var now = timeProvider.GetUtcNow();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await covered.ExecuteDeleteAsync(cancellationToken);
            // Rows of this table a caller read with tracking would clash with the new ones of the same key.
            foreach (var entry in db.ChangeTracker.Entries<ImeCompanyMonthlySalesRow>().ToList())
                entry.State = EntityState.Detached;
            db.ImeCompanyMonthlySales.AddRange(months.Select(month => new ImeCompanyMonthlySalesRow
            {
                CompanyId = month.CompanyId,
                YearMonth = month.YearMonth,
                SalesGroup = month.Group.ToString(),
                ValueThousandRial = month.ValueThousandRial,
                MatchingValueThousandRial = month.MatchingValueThousandRial,
                Quantity = month.Quantity,
                Unit = month.Unit is { Length: > 128 } unit ? unit[..128] : month.Unit,
                AveragePriceThousandRial = month.AveragePriceThousandRial,
                TradingDays = month.TradingDays,
                Trades = month.Trades,
                OfferedQuantity = month.OfferedQuantity,
                FirstTradeDate = month.FirstTradeDate,
                LastTradeDate = month.LastTradeDate,
                ComputedAtUtc = now
            }));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return months.Count;
        });
    }
}
