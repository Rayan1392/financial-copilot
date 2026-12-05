using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: funds with an active monthly report and the names users type for them (symbol, official name,
/// aliases). Cached for five minutes; <see cref="MemoryCacheFundPortfolioChangeNotifier"/> drops the entry on confirm.
/// </summary>
public sealed class EfCoreFundAliasCatalog(FinancialProviderDbContext db, IMemoryCache cache) : IFundAliasCatalog
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(MemoryCacheFundPortfolioChangeNotifier.FundAliasCacheKey, out IReadOnlyList<FundAliasEntry>? cached) && cached is not null)
            return cached;

        const string provider = FundMonthlyDisclosureProfile.ProviderName;
        var rows = await db.InvestmentFunds.AsNoTracking()
            .Where(fund => fund.ProviderName == provider && fund.IsActive &&
                           db.FundPortfolioReports.Any(report => report.FundId == fund.Id && report.ProviderName == provider && report.IsActive))
            .Select(fund => new { fund.Id, fund.FundName, fund.FundSymbol, fund.OfficialName, fund.AliasesJson, fund.CodalSymbol })
            .ToListAsync(cancellationToken);

        var entries = rows.Select(row => Entry(row.Id, row.FundName, row.FundSymbol, row.OfficialName, row.CodalSymbol, ReadAliases(row.AliasesJson)))
            .Where(entry => entry.Aliases.Count > 0).ToArray();

        cache.Set(MemoryCacheFundPortfolioChangeNotifier.FundAliasCacheKey, (IReadOnlyList<FundAliasEntry>)entries, CacheDuration);
        return entries;
    }

    /// <summary>
    /// The names chat recognizes for one fund: its symbol, official name and aliases. Change «unlisted-funds»: a fund with no
    /// exchange symbol is also named by its name in reports and its Codal symbol (only such funds, so the routing of listed
    /// funds stays as it is and an umbrella's Codal symbol shared by its sub-funds never names them).
    /// </summary>
    public static FundAliasEntry Entry(Guid fundId, string fundName, string? fundSymbol, string? officialName, string? codalSymbol, IEnumerable<string> aliases)
    {
        var unlisted = string.IsNullOrWhiteSpace(fundSymbol);
        var names = new List<string?> { fundSymbol, officialName };
        if (unlisted) names.AddRange([fundName, codalSymbol]);
        names.AddRange(aliases);
        var normalized = names.Select(FundSecurityName.Normalize).Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        var display = !unlisted ? fundSymbol! : !string.IsNullOrWhiteSpace(officialName) ? officialName : fundName;
        return new FundAliasEntry(fundId, display, unlisted ? null : fundSymbol, normalized);
    }

    private static IEnumerable<string> ReadAliases(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
