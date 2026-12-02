using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: the market catalog (TradingInstruments, Companies) as the fund import sees it. Read only. The active
/// instruments are loaded once and kept for ten minutes; names are compared after <see cref="FundSecurityName.Normalize"/>.
/// A name that fits more than one instrument is not matched: the admin chooses.
/// </summary>
public sealed class EfCoreFundSecurityCatalog(FinancialIngestionDbContext db, IMemoryCache cache) : IFundSecurityCatalog
{
    private const string CacheKey = "fund-portfolio-179:security-catalog";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyDictionary<string, FundInstrumentRef>> MatchExactAsync(
        IReadOnlyCollection<string> normalizedNames,
        CancellationToken cancellationToken)
    {
        var index = await LoadAsync(cancellationToken);
        var result = new Dictionary<string, FundInstrumentRef>(StringComparer.Ordinal);
        foreach (var name in normalizedNames.Distinct(StringComparer.Ordinal))
            if (index.ByName.TryGetValue(name, out var candidates) && candidates.Count == 1)
                result[name] = candidates[0];
        return result;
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

    private sealed record CatalogIndex(IReadOnlyList<CatalogItem> All, IReadOnlyDictionary<string, List<FundInstrumentRef>> ByName);

    private async Task<CatalogIndex> LoadAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out CatalogIndex? cached) && cached is not null) return cached;

        var rows = await (
                from instrument in db.TradingInstruments.AsNoTracking()
                where instrument.IsActive
                join company in db.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id into companies
                from company in companies.DefaultIfEmpty()
                select new { instrument.Id, instrument.Symbol, instrument.Name, instrument.InstrumentIsin, CompanyName = company == null ? null : company.Name })
            .ToListAsync(cancellationToken);

        var items = rows
            .GroupBy(row => row.Id)
            .Select(group => group.First())
            .Select(row => new CatalogItem(
                new FundInstrumentRef(row.Id, row.Symbol, row.Name, row.InstrumentIsin),
                FundSecurityName.Normalize(row.Symbol), FundSecurityName.Normalize(row.Name), FundSecurityName.Normalize(row.CompanyName)))
            .ToArray();

        var byName = new Dictionary<string, List<FundInstrumentRef>>(StringComparer.Ordinal);
        void Add(string key, FundInstrumentRef instrument)
        {
            if (key.Length == 0) return;
            if (!byName.TryGetValue(key, out var list)) byName[key] = list = [];
            if (!list.Contains(instrument)) list.Add(instrument);
        }

        foreach (var item in items)
        {
            Add(item.Name, item.Instrument);
            // A company name stands for its ordinary share only (ISIN IRO…), never for its rights or other lines.
            if (item.Instrument.Isin.StartsWith("IRO", StringComparison.OrdinalIgnoreCase) && !string.Equals(item.CompanyName, item.Name, StringComparison.Ordinal))
                Add(item.CompanyName, item.Instrument);
        }

        var index = new CatalogIndex(items, byName);
        cache.Set(CacheKey, index, CacheLifetime);
        return index;
    }
}
