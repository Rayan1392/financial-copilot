using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: drops the cached fund names after an import or an identity change, so chat finds a new fund at once
/// on this instance. Other API instances pick it up when their cache entry expires (five minutes).
/// </summary>
public sealed class MemoryCacheFundPortfolioChangeNotifier(IMemoryCache cache) : IFundPortfolioChangeNotifier
{
    public const string FundAliasCacheKey = "fund-portfolio-179:fund-aliases";

    public void FundsChanged() => cache.Remove(FundAliasCacheKey);
}
