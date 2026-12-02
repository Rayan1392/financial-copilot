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
            .Select(fund => new { fund.Id, fund.FundName, fund.FundSymbol, fund.OfficialName, fund.AliasesJson })
            .ToListAsync(cancellationToken);

        var entries = rows.Select(row =>
        {
            var names = new List<string?> { row.FundSymbol, row.OfficialName };
            names.AddRange(ReadAliases(row.AliasesJson));
            var aliases = names.Select(FundSecurityName.Normalize).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToArray();
            return new FundAliasEntry(row.Id, row.FundSymbol ?? row.OfficialName ?? row.FundName, row.FundSymbol, aliases);
        }).Where(entry => entry.Aliases.Count > 0).ToArray();

        cache.Set(MemoryCacheFundPortfolioChangeNotifier.FundAliasCacheKey, (IReadOnlyList<FundAliasEntry>)entries, CacheDuration);
        return entries;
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
