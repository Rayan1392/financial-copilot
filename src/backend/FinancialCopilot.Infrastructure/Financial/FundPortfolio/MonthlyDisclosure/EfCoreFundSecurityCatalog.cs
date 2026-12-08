using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: the market catalog (TradingInstruments, Companies) as the fund import sees it. Read only. The rows are
/// loaded once and kept for ten minutes. Matching follows <see cref="FundSecurityMatchIndex"/> (BUG-092, BUG-095): a name
/// that fits more than one security is not matched, and the admin chooses. The picker searches the rows the matcher may
/// use (<see cref="FundSecurityMatchIndex.IsMatchableRow"/>), so a symbol the admin finds by a company name is one the
/// preview can find too.
/// </summary>
public sealed class EfCoreFundSecurityCatalog(FinancialIngestionDbContext db, IMemoryCache cache)
    : IFundSecurityCatalog, FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.ICodalFundUnitCatalog
{
    private const string CacheKey = "fund-portfolio-179:security-catalog";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    public async Task<FundSecurityResolver> GetResolverAsync(
        IReadOnlyList<FundIdentity> funds,
        CancellationToken cancellationToken)
    {
        var index = await LoadAsync(cancellationToken);
        return new FundSecurityResolver(index.Matcher, funds);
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

    /// <summary>BUG-127: every fund unit (ISIN «IRT…») of the cached catalog, for the sub-funds of an umbrella letter.</summary>
    public async Task<IReadOnlyList<FundInstrumentRef>> GetFundUnitsAsync(CancellationToken cancellationToken) =>
        (await LoadAsync(cancellationToken)).All.Select(item => item.Instrument).Where(IsFund).ToArray();

    public async Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(
        IReadOnlyCollection<Guid> tradingInstrumentIds,
        CancellationToken cancellationToken)
    {
        if (tradingInstrumentIds.Count == 0) return new Dictionary<Guid, FundInstrumentRef>();
        var ids = tradingInstrumentIds.Distinct().ToArray();
        // Read through to the table: an id chosen by the admin must exist now, not ten minutes ago.
        var rows = await (
                from instrument in db.TradingInstruments.AsNoTracking()
                where ids.Contains(instrument.Id)
                join company in db.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id into companies
                from company in companies.DefaultIfEmpty()
                select new { instrument.Id, instrument.Symbol, instrument.Name, instrument.InstrumentIsin, CompanyName = company == null ? null : company.Name })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.Id).Select(group => group.First())
            .ToDictionary(
                row => row.Id,
                row => new FundInstrumentRef(row.Id, row.Symbol, DisplayName(row.Name, row.CompanyName), row.InstrumentIsin ?? string.Empty));
    }

    /// <summary>Many share rows have no instrument name; they are shown with the company name (BUG-095).</summary>
    private static string DisplayName(string? name, string? companyName) =>
        string.IsNullOrWhiteSpace(name) ? companyName ?? string.Empty : name;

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

        // Every row with its company (BUG-095): a symbol in parentheses may name any row, and a company's share rows
        // need no ISIN. The match index and the picker decide which rows they use.
        var rows = await (
                from instrument in db.TradingInstruments.AsNoTracking()
                join company in db.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id into companies
                from company in companies.DefaultIfEmpty()
                select new
                {
                    instrument.Id, instrument.Symbol, instrument.Name, instrument.InstrumentIsin, instrument.MarketCode, instrument.IsActive,
                    instrument.NormalizedCompanyId, CompanyName = company == null ? null : company.Name
                })
            .ToListAsync(cancellationToken);

        var entries = rows
            .GroupBy(row => row.Id)
            .Select(group => group.First())
            .Select(row => new FundCatalogEntry(
                new FundInstrumentRef(row.Id, row.Symbol, DisplayName(row.Name, row.CompanyName), row.InstrumentIsin ?? string.Empty),
                row.CompanyName, row.MarketCode, row.IsActive, row.NormalizedCompanyId))
            .ToArray();

        // The picker offers the rows the matcher may use (BUG-095 requirement 5).
        var items = entries
            .Where(FundSecurityMatchIndex.IsMatchableRow)
            .Select(entry => new CatalogItem(
                entry.Instrument, FundSecurityName.Normalize(entry.Instrument.Symbol), FundSecurityName.Normalize(entry.Instrument.Name),
                FundSecurityName.Normalize(entry.CompanyName)))
            .ToArray();

        var index = new CatalogIndex(items, new FundSecurityMatchIndex(entries));
        cache.Set(CacheKey, index, CacheLifetime);
        return index;
    }
}
