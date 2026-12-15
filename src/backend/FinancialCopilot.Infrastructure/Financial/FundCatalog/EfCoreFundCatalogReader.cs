using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.FundCatalog;

/// <summary>
/// Feature 187 anticorruption: the provider's fund type title («سهام», «با درآمد ثابت») mapped to a Sapio category by an
/// explicit table, most specific first. A title no entry matches is reported, not guessed.
/// </summary>
public static class FundProviderTypeMapping
{
    private static readonly (string Word, FundCategory Category)[] Table =
    [
        ("صندوق در صندوق", FundCategory.FundOfFunds),
        ("فراصندوق", FundCategory.FundOfFunds),
        ("تضمین", FundCategory.CapitalProtected),
        ("اهرم", FundCategory.Leveraged),
        ("شاخص", FundCategory.EquityIndex),
        ("بخشی", FundCategory.EquitySector),
        ("جسورانه", FundCategory.VentureCapital),
        ("خصوصی", FundCategory.PrivateEquity),
        ("پروژه", FundCategory.Project),
        ("زمین و ساختمان", FundCategory.RealEstate),
        ("املاک", FundCategory.RealEstate),
        ("نقره", FundCategory.Silver),
        ("طلا", FundCategory.Gold),
        ("درآمد ثابت", FundCategory.FixedIncome),
        ("درامد ثابت", FundCategory.FixedIncome),
        ("مختلط", FundCategory.Mixed),
        ("کالا", FundCategory.OtherCommodity),
        ("سهام", FundCategory.EquityActive)
    ];

    public static FundCategory? Map(string? title)
    {
        var text = FundNameCategoryRules.Normalize(title);
        if (text.Length == 0) return null;
        foreach (var (word, category) in Table)
            if (text.Contains(word, StringComparison.Ordinal))
                return category;
        return null;
    }
}

/// <summary>
/// Feature 187: the fund universe (requirement 2) and the classified catalog with quotes (requirement 9). Read only over
/// «TradingInstruments», «Companies», «LatestMarketQuotes», «InvestmentFunds», «FundPortfolioReports» and
/// «FundEquityPositionSnapshots». The chat catalog is kept for <see cref="FundCategoriesOptions.ListCacheSeconds"/>.
/// </summary>
public sealed class EfCoreFundCatalogReader(
    FinancialIngestionDbContext ingestion,
    FinancialProviderDbContext provider,
    IMemoryCache cache,
    IOptions<FundCategoriesOptions> options,
    ILogger<EfCoreFundCatalogReader> logger) : IFundUniverseReader, IFundCategoryCatalogReader, IFundCategoryCatalogCache
{
    private const string CacheKey = "fund-categories-187:catalog";
    private const string MonthlyDisclosureProvider = "MonthlyDisclosure";

    public async Task<IReadOnlyList<FundUniverseEntry>> ReadAsync(CancellationToken cancellationToken) =>
        (await ReadUniverseAsync(cancellationToken)).Select(item => item.Entry).ToList();

    async Task<IReadOnlyList<FundCategoryMember>> IFundCategoryCatalogReader.ReadAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<FundCategoryMember>? cached) && cached is not null) return cached;

        var universe = await ReadUniverseAsync(cancellationToken);
        var classifications = (await provider.FundClassifications.AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(row => row.TradingInstrumentId is { } id ? FundListingKey.ForInstrument(id) : FundListingKey.ForUnlistedFund(row.InvestmentFundId!.Value),
                row => FundCategories.FromCode(row.Category) ?? FundCategory.Unknown);
        var instrumentIds = universe.Select(item => item.Entry.Key.TradingInstrumentId).OfType<Guid>().ToArray();
        var quotes = (await ingestion.LatestMarketQuotes.AsNoTracking()
                .Where(quote => instrumentIds.Contains(quote.TradingInstrumentId))
                .Select(quote => new { quote.TradingInstrumentId, quote.LatestPrice, quote.PriceChangePercentage, quote.TradingDate, quote.AsOf })
                .ToListAsync(cancellationToken))
            .GroupBy(quote => quote.TradingInstrumentId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(quote => quote.AsOf).First());

        var members = new List<FundCategoryMember>(universe.Count);
        foreach (var item in universe)
        {
            if (!classifications.TryGetValue(item.Entry.Key, out var category) || category == FundCategory.Unknown) continue;
            var quote = item.Entry.Key.TradingInstrumentId is { } id && quotes.TryGetValue(id, out var found) ? found : null;
            members.Add(new FundCategoryMember(
                item.Entry.Key, category, item.Entry.Symbol, item.Entry.Name, item.HasPortfolio,
                quote is { LatestPrice: > 0 } ? quote.LatestPrice : null,
                quote?.PriceChangePercentage,
                item.Units,
                quote?.TradingDate)
            {
                TotalAssets = item.TotalAssets,
                TotalAssetsPeriodEnd = item.TotalAssetsPeriodEnd
            });
        }

        cache.Set(CacheKey, (IReadOnlyList<FundCategoryMember>)members,
            TimeSpan.FromSeconds(Math.Clamp(options.Value.ListCacheSeconds, 10, 3600)));
        return members;
    }

    public void Invalidate() => cache.Remove(CacheKey);

    private sealed record UniverseItem(FundUniverseEntry Entry, decimal? Units, bool HasPortfolio)
    {
        /// <summary>Feature 209: total assets of the latest Codal monthly report, rial.</summary>
        public decimal? TotalAssets { get; init; }

        public DateOnly? TotalAssetsPeriodEnd { get; init; }
    }

    private async Task<IReadOnlyList<UniverseItem>> ReadUniverseAsync(CancellationToken cancellationToken)
    {
        var instruments = await (
                from instrument in ingestion.TradingInstruments.AsNoTracking()
                where instrument.IsActive && instrument.InstrumentIsin.StartsWith("IRT")
                join company in ingestion.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id into companies
                from company in companies.DefaultIfEmpty()
                select new
                {
                    instrument.Id, instrument.Symbol, instrument.Name, instrument.TotalShares,
                    CompanyName = company == null ? null : company.Name,
                    FundTypeTitle = company == null ? null : company.FundTypeTitle
                })
            .ToListAsync(cancellationToken);
        var unique = instruments.GroupBy(row => row.Id).Select(group => group.First()).ToList();

        // Board copies («اهرم2», «اهرم4») collapse to the main symbol of the same name.
        var copyToMain = new Dictionary<Guid, Guid>();
        var mains = new List<(Guid Id, string Symbol, string Name, decimal? Units, string? Title)>();
        foreach (var group in unique.GroupBy(row => FundNameCategoryRules.Normalize(Display(row.Name, row.CompanyName))))
        {
            var symbols = group.Select(row => row.Symbol).ToArray();
            var copies = FundBoardCopies.Copies(symbols);
            foreach (var row in group.Where(row => !copies.Contains(row.Symbol)))
                mains.Add((row.Id, row.Symbol, Display(row.Name, row.CompanyName), row.TotalShares, row.FundTypeTitle));
            foreach (var copy in group.Where(row => copies.Contains(row.Symbol)))
            {
                var main = group.FirstOrDefault(row => !copies.Contains(row.Symbol) && FundBoardCopies.IsCopyOf(copy.Symbol, row.Symbol));
                if (main is not null) copyToMain[copy.Id] = main.Id;
            }
        }

        var funds = await provider.InvestmentFunds.AsNoTracking()
            .Where(fund => fund.ProviderName == MonthlyDisclosureProvider && fund.IsActive)
            .Select(fund => new { fund.Id, fund.FundName, fund.OfficialName, fund.FundSymbol, fund.TradingInstrumentId })
            .ToListAsync(cancellationToken);
        var latestReports = (await provider.FundPortfolioReports.AsNoTracking()
                .Where(report => report.ProviderName == MonthlyDisclosureProvider && report.IsActive)
                .Select(report => new { report.Id, report.FundId, report.PeriodEndDate, report.TotalAssetsAmount })
                .ToListAsync(cancellationToken))
            .GroupBy(report => report.FundId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(report => report.PeriodEndDate).First());
        var reportIds = latestReports.Values.Select(report => report.Id).ToArray();
        var equityShares = (await provider.FundEquityPositionSnapshots.AsNoTracking()
                .Where(row => reportIds.Contains(row.ReportId) && row.PositionState == FundPositionState.Ending &&
                              (row.SecurityType == FundEquitySecurityType.OrdinaryEquity ||
                               row.SecurityType == FundEquitySecurityType.PreemptiveRight))
                .GroupBy(row => row.FundId)
                .Select(group => new { FundId = group.Key, Value = group.Sum(row => row.MarketOrNetSaleValue ?? 0m) })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => row.FundId, row =>
                latestReports.TryGetValue(row.FundId, out var report) && report.TotalAssetsAmount is > 0m and var total
                    ? Math.Max(0m, row.Value) / total
                    : (decimal?)null);
        var commodities = (await provider.FundEquityPositionSnapshots.AsNoTracking()
                .Where(row => reportIds.Contains(row.ReportId) && row.PositionState == FundPositionState.Ending &&
                              row.SecurityType == FundEquitySecurityType.CommodityCertificate)
                .Select(row => new { row.FundId, row.NormalizedSecurityName, row.MarketOrNetSaleValue })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.FundId)
            .ToDictionary(group => group.Key, group =>
            {
                var total = group.Sum(row => Math.Max(0m, row.MarketOrNetSaleValue ?? 0m));
                var gold = group.Where(row => IsGold(row.NormalizedSecurityName)).Sum(row => Math.Max(0m, row.MarketOrNetSaleValue ?? 0m));
                var silver = group.Where(row => IsSilver(row.NormalizedSecurityName)).Sum(row => Math.Max(0m, row.MarketOrNetSaleValue ?? 0m));
                return total > 0m ? (Gold: gold / total, Silver: silver / total) : ((decimal Gold, decimal Silver)?)null;
            });

        var fundById = funds.ToDictionary(fund => fund.Id);
        var fundByInstrument = new Dictionary<Guid, Guid>();
        var items = new List<UniverseItem>();
        foreach (var fund in funds)
        {
            if (fund.TradingInstrumentId is not { } instrumentId) continue;
            fundByInstrument[copyToMain.GetValueOrDefault(instrumentId, instrumentId)] = fund.Id;
        }

        var unmappedTitles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var main in mains)
        {
            var fundId = fundByInstrument.TryGetValue(main.Id, out var linked) ? linked : (Guid?)null;
            var providerCategory = FundProviderTypeMapping.Map(main.Title);
            if (providerCategory is null && !string.IsNullOrWhiteSpace(main.Title)) unmappedTitles.Add(main.Title.Trim());
            var shares = fundId is { } id ? commodities.GetValueOrDefault(id) : null;
            var officialName = FundOfficialNames.ForSymbol(main.Symbol) ??
                               (fundId is { } sapioFund ? fundById[sapioFund].OfficialName : null);
            items.Add(new UniverseItem(
                new FundUniverseEntry(FundListingKey.ForInstrument(main.Id), main.Symbol, main.Name,
                    string.IsNullOrWhiteSpace(main.Title) ? null : main.Title.Trim(), providerCategory,
                    shares?.Gold, shares?.Silver, string.IsNullOrWhiteSpace(officialName) ? null : officialName.Trim(),
                    fundId is { } withShares ? equityShares.GetValueOrDefault(withShares) : null),
                main.Units,
                fundId is { } withReport && latestReports.ContainsKey(withReport))
            {
                TotalAssets = fundId is { } assetsFund ? ReportTotal(latestReports.GetValueOrDefault(assetsFund)?.TotalAssetsAmount) : null,
                TotalAssetsPeriodEnd = fundId is { } periodFund && ReportTotal(latestReports.GetValueOrDefault(periodFund)?.TotalAssetsAmount) is not null
                    ? latestReports[periodFund].PeriodEndDate
                    : null
            });
        }

        // Funds with no exchange symbol (change «unlisted-funds») are listed by their Sapio fund id.
        foreach (var fund in funds.Where(fund => fund.TradingInstrumentId is null && string.IsNullOrWhiteSpace(fund.FundSymbol)))
            items.Add(new UniverseItem(
                new FundUniverseEntry(FundListingKey.ForUnlistedFund(fund.Id), null,
                    string.IsNullOrWhiteSpace(fund.OfficialName) ? fund.FundName : fund.OfficialName!, null, null,
                    commodities.GetValueOrDefault(fund.Id)?.Gold, commodities.GetValueOrDefault(fund.Id)?.Silver, null,
                    equityShares.GetValueOrDefault(fund.Id)),
                null,
                latestReports.ContainsKey(fund.Id))
            {
                TotalAssets = ReportTotal(latestReports.GetValueOrDefault(fund.Id)?.TotalAssetsAmount),
                TotalAssetsPeriodEnd = ReportTotal(latestReports.GetValueOrDefault(fund.Id)?.TotalAssetsAmount) is not null
                    ? latestReports[fund.Id].PeriodEndDate
                    : null
            });

        if (unmappedTitles.Count > 0)
            logger.LogInformation("Fund categories: provider fund type titles with no mapping. Titles={Titles}",
                string.Join(" | ", unmappedTitles.Take(20)));
        return items;
    }

    private static decimal? ReportTotal(decimal? amount) => amount is > 0m ? amount : null;

    private static string Display(string? name, string? companyName) =>
        !string.IsNullOrWhiteSpace(name) ? name.Trim() : companyName?.Trim() ?? string.Empty;

    private static bool IsSilver(string name) =>
        FundNameCategoryRules.Normalize(name).Contains("نقره", StringComparison.Ordinal);

    private static bool IsGold(string name)
    {
        var text = FundNameCategoryRules.Normalize(name);
        return text.Contains("طلا", StringComparison.Ordinal) || text.Contains("سکه", StringComparison.Ordinal);
    }
}

/// <summary>The log line of each category answer (requirement: what one answer read; no user text).</summary>
public sealed class FundCategoryListTelemetry(ILogger<FundCategoryListTelemetry> logger) : IFundCategoryListObserver
{
    public void Answered(FundCategoryListAnswerLog answer) =>
        logger.LogInformation(
            "Fund category list answered. Category={Category} View={View} Funds={Funds} FundsWithPrice={FundsWithPrice} FundsInSum={FundsInSum} Outcome={Outcome} DurationMs={DurationMs} CorrelationId={CorrelationId}",
            answer.Category, answer.View, answer.Funds, answer.FundsWithPrice, answer.FundsInSum, answer.Outcome, answer.DurationMs, answer.CorrelationId);
}
