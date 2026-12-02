using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: the market catalog (TradingInstruments, Companies) as the fund import sees it. Read only. The rows are
/// loaded once and kept for ten minutes. Matching follows <see cref="FundSecurityMatchIndex"/> (BUG-092): a name that fits
/// more than one security is not matched, and the admin chooses. The picker searches the active rows only.
/// </summary>
public sealed class EfCoreFundSecurityCatalog(FinancialIngestionDbContext db, IMemoryCache cache) : IFundSecurityCatalog
{
    private const string CacheKey = "fund-portfolio-179:security-catalog";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyDictionary<string, FundInstrumentRef>> MatchAsync(
        IReadOnlyCollection<string> normalizedNames,
        CancellationToken cancellationToken)
    {
        var index = await LoadAsync(cancellationToken);
        return index.Matcher.Match(normalizedNames);
    }

    public async Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(
        string query,
        FundInstrumentSearchKind kind,
        int limit,
        CancellationToken cancellationToken)
    {
        var text = FundSecurityName.Normalize(query);
        if (text.Length == 0) return [];
        var index = await LoadAsync(cancellationToken);
        return index.All
            .Where(item => IsFund(item.Instrument) == (kind == FundInstrumentSearchKind.Fund))
            .Select(item => (item.Instrument, Rank: Rank(item, text)))
            .Where(item => item.Rank < 4)
            .OrderBy(item => item.Rank).ThenBy(item => item.Instrument.Symbol.Length).ThenBy(item => item.Instrument.Symbol, StringComparer.Ordinal)
            .Take(limit)
            .Select(item => item.Instrument)
            .ToArray();
    }

    public async Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(
        IReadOnlyCollection<Guid> tradingInstrumentIds,
        CancellationToken cancellationToken)
    {
        if (tradingInstrumentIds.Count == 0) return new Dictionary<Guid, FundInstrumentRef>();
        var ids = tradingInstrumentIds.Distinct().ToArray();
        // Read through to the table: an id chosen by the admin must exist now, not ten minutes ago.
        return await db.TradingInstruments.AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .Select(row => new FundInstrumentRef(row.Id, row.Symbol, row.Name, row.InstrumentIsin))
            .ToDictionaryAsync(row => row.TradingInstrumentId, cancellationToken);
    }

    private static bool IsFund(FundInstrumentRef instrument) =>
        instrument.Isin.StartsWith("IRT", StringComparison.OrdinalIgnoreCase);

    private static int Rank(CatalogItem item, string text) =>
        item.Symbol == text ? 0
        : item.Symbol.StartsWith(text, StringComparison.Ordinal) ? 1
        : item.Name.StartsWith(text, StringComparison.Ordinal) || item.CompanyName.StartsWith(text, StringComparison.Ordinal) ? 2
        : item.Name.Contains(text, StringComparison.Ordinal) || item.CompanyName.Contains(text, StringComparison.Ordinal) ? 3
        : 4;

    private sealed record CatalogItem(FundInstrumentRef Instrument, string Symbol, string Name, string CompanyName);

    private sealed record CatalogIndex(IReadOnlyList<CatalogItem> All, FundSecurityMatchIndex Matcher);

    private async Task<CatalogIndex> LoadAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out CatalogIndex? cached) && cached is not null) return cached;

        // Active rows, plus the inactive ordinary-share rows (ISIN IRO...) that BUG-092 matches as a last step.
        var rows = await (
                from instrument in db.TradingInstruments.AsNoTracking()
                where instrument.IsActive || instrument.InstrumentIsin.StartsWith("IRO")
                join company in db.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id into companies
                from company in companies.DefaultIfEmpty()
                select new
                {
                    instrument.Id, instrument.Symbol, instrument.Name, instrument.InstrumentIsin, instrument.MarketCode, instrument.IsActive,
                    CompanyName = company == null ? null : company.Name
                })
            .ToListAsync(cancellationToken);

        var entries = rows
            .GroupBy(row => row.Id)
            .Select(group => group.First())
            .Select(row => new FundCatalogEntry(
                new FundInstrumentRef(row.Id, row.Symbol, row.Name, row.InstrumentIsin), row.CompanyName, row.MarketCode, row.IsActive))
            .ToArray();

        var items = entries
            .Where(entry => entry.IsActive)
            .Select(entry => new CatalogItem(
                entry.Instrument, FundSecurityName.Normalize(entry.Instrument.Symbol), FundSecurityName.Normalize(entry.Instrument.Name),
                FundSecurityName.Normalize(entry.CompanyName)))
            .ToArray();

        var index = new CatalogIndex(items, new FundSecurityMatchIndex(entries));
        cache.Set(CacheKey, index, CacheLifetime);
        return index;
    }
}
