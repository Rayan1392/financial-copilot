using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion;

/// <summary>
/// Change «market-value» (symbol card and Feature 212 comparison card): the share count the card multiplies by its last
/// price. Reuses the main-instrument rule of <see cref="EfCoreIssuedShareCountReader"/> (own instrument code and ISIN,
/// never the rights instrument, one positive count only). Registered on its own, so the quarterly report's market
/// share basis switch stays independent.
/// </summary>
public sealed class IssuedShareCountSymbolReader(
    FinancialIngestionDbContext dbContext,
    ILogger<EfCoreIssuedShareCountReader> logger) : ISymbolShareCountReader
{
    public async Task<decimal?> FindAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var count = await new EfCoreIssuedShareCountReader(dbContext, logger).FindAsync(companyId, cancellationToken);
        return count?.TotalShares is > 0m ? count.TotalShares : null;
    }
}
