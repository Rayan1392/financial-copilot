using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// Slice B reads: <c>ImeCompanyMonthlySales</c>, market days and daily values from <c>ImeTrades</c>, and Codal monthly
/// sales from <c>CompanyMonthlyActivityTrendSnapshots</c> (million rial, matched by the company row's external id).
/// </summary>
public sealed class EfCoreImeSalesPreviewReader(FinancialIngestionDbContext db) : IImeSalesPreviewReader
{
    public async Task<IReadOnlyList<ImeCompanyMonth>> MonthsAsync(
        IReadOnlyCollection<Guid>? companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken)
    {
        var query = db.ImeCompanyMonthlySales.AsNoTracking().Where(row => row.YearMonth >= fromYearMonth && row.YearMonth <= toYearMonth);
        if (companyIds is not null)
        {
            var ids = companyIds.Distinct().ToList();
            query = query.Where(row => ids.Contains(row.CompanyId));
        }

        var rows = await query.ToListAsync(cancellationToken);
        return rows.Select(row => new ImeCompanyMonth(
            row.CompanyId, row.YearMonth, Enum.Parse<ImeSalesGroup>(row.SalesGroup), row.ValueThousandRial, row.MatchingValueThousandRial,
            row.Quantity, row.Unit, row.AveragePriceThousandRial, row.TradingDays, row.Trades, row.OfferedQuantity, row.FirstTradeDate,
            row.LastTradeDate)).ToList();
    }

    public async Task<IReadOnlyList<DateOnly>> MarketDaysAsync(ImeDateRange range, CancellationToken cancellationToken)
    {
        var physical = nameof(ImeMarket.Physical);
        return await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.Market == physical && trade.TradeDate >= range.From && trade.TradeDate <= range.To && trade.Quantity > 0)
            .Select(trade => trade.TradeDate)
            .Distinct()
            .OrderBy(day => day)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImeDailyValue>> CompanyDailyAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken)
    {
        var rows = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.ResolvedCompanyId == companyId && trade.TradeDate >= range.From && trade.TradeDate <= range.To && trade.Quantity > 0)
            .Select(trade => new { trade.TradeDate, trade.Market, trade.ContractType, Quantity = trade.Quantity ?? 0, Value = trade.ValueThousandRial ?? 0 })
            .ToListAsync(cancellationToken);
        return rows
            .Where(row => ImeMonthlySalesAggregator.GroupOf(Enum.Parse<ImeMarket>(row.Market), row.ContractType) is ImeSalesGroup.Spot or ImeSalesGroup.Export or ImeSalesGroup.Forward)
            .GroupBy(row => row.TradeDate)
            .OrderBy(day => day.Key)
            .Select(day => new ImeDailyValue(day.Key, day.Sum(row => row.Value), day.Sum(row => row.Quantity)))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, decimal>>> CodalSalesAsync(
        IReadOnlyCollection<Guid> companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken)
    {
        var ids = companyIds.Distinct().ToList();
        var companies = await db.Companies.AsNoTracking().Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.ExternalCompanyId }).ToListAsync(cancellationToken);
        var external = companies.Select(company => company.ExternalCompanyId).Distinct().ToList();
        int fromYear = fromYearMonth / 100, toYear = toYearMonth / 100;
        var snapshots = await db.CompanyMonthlyActivityTrendSnapshots.AsNoTracking()
            .Where(row => external.Contains(row.ExternalCompanyId) && row.ReportYear >= fromYear && row.ReportYear <= toYear)
            .Select(row => new { row.ExternalCompanyId, row.ReportYear, row.ReportMonth, row.MonthlySalesAmount })
            .ToListAsync(cancellationToken);

        var byExternal = snapshots
            .Select(row => (row.ExternalCompanyId, YearMonth: row.ReportYear * 100 + row.ReportMonth, row.MonthlySalesAmount))
            .Where(row => row.YearMonth >= fromYearMonth && row.YearMonth <= toYearMonth)
            .ToLookup(row => row.ExternalCompanyId, StringComparer.Ordinal);
        // MonthlySalesAmount is million rial; Slice B works in thousand rial.
        return companies.ToDictionary(
            company => company.Id,
            company => (IReadOnlyDictionary<int, decimal>)byExternal[company.ExternalCompanyId]
                .GroupBy(row => row.YearMonth)
                .ToDictionary(group => group.Key, group => group.First().MonthlySalesAmount * 1000m));
    }

    public async Task<IReadOnlyDictionary<Guid, ImeMappedCompanyView>> CompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken)
    {
        var ids = companyIds.Distinct().ToList();
        return await db.Companies.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(
                row => row.Id,
                row => new ImeMappedCompanyView(row.Id, row.Name, row.CompanySymbol, row.ProviderName, row.ExternalCompanyId),
                cancellationToken);
    }

    public async Task<Guid?> FindCompanyAsync(string symbol, CancellationToken cancellationToken)
    {
        var text = symbol?.Trim() ?? string.Empty;
        if (text.Length == 0) return null;
        // Codal and TSETMC spell «ی» and «ک» in both the Persian and the Arabic form.
        var persian = text.Replace('ي', 'ی').Replace('ك', 'ک');
        var arabic = persian.Replace('ی', 'ي').Replace('ک', 'ك');
        var variants = new[] { text, persian, arabic }.Distinct().ToList();

        var ids = await db.Companies.AsNoTracking()
            .Where(row => (row.CompanySymbol != null && variants.Contains(row.CompanySymbol)) ||
                          (row.TseSymbol != null && variants.Contains(row.TseSymbol)))
            .Where(row => db.ImeProducerCompanyMappings.Any(mapping => mapping.IsActive && mapping.CompanyId == row.Id))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count <= 1) return ids.Count == 0 ? null : ids[0];

        var totals = await db.ImeCompanyMonthlySales.AsNoTracking()
            .Where(row => ids.Contains(row.CompanyId))
            .GroupBy(row => row.CompanyId)
            .Select(group => new { CompanyId = group.Key, Value = group.Sum(row => row.ValueThousandRial) })
            .ToListAsync(cancellationToken);
        return totals.OrderByDescending(total => total.Value).Select(total => (Guid?)total.CompanyId).FirstOrDefault() ?? ids[0];
    }
}
