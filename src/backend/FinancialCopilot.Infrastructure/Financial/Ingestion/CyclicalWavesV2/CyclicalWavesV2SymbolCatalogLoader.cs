using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWavesV2;

/// <summary>
/// Feature 178 in CyclicalWaves chat mode: the symbol catalog is the active <c>cyclicalwaves."Tickers"</c>, as
/// that mode's entity resolver reads them. The <c>Companies</c> table is never read in this mode.
/// </summary>
public sealed class CyclicalWavesV2SymbolCatalogLoader(IServiceScopeFactory scopeFactory) : ISymbolCatalogLoader
{
    public async Task<IReadOnlyList<SymbolCatalogCompany>> LoadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var tickers = await dbContext.CyclicalWavesV2Tickers.AsNoTracking()
            .Where(row => row.IsActive)
            .ToArrayAsync(cancellationToken);
        // The provider publishes no company names, so the name is the ticker.
        return tickers
            .Select(row => new SymbolCatalogCompany(
                row.Id,
                CyclicalWavesV2CanonicalEntityResolver.ExternalCompanyId(row.Id),
                row.Ticker,
                ProviderTier: 0,
                IsCanonicalProvider: true,
                Ticker: row.Ticker,
                EnTicker: row.Enticker))
            .ToArray();
    }
}
