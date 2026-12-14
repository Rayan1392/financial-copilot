using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 199 B11 census inputs: the catalogue rows and per-code daily-trade counts. Read-only.</summary>
public sealed class EfCoreInstrumentKindCensusSource(FinancialIngestionDbContext dbContext) : IInstrumentKindCensusSource
{
    public async Task<IReadOnlyList<CensusInstrument>> ListInstrumentsAsync(CancellationToken cancellationToken) =>
        await dbContext.TradingInstruments.AsNoTracking()
            .Select(row => new CensusInstrument(
                row.InstrumentCode, row.ProviderName, row.InstrumentIsin, row.Symbol, row.Name, row.MarketCode,
                row.InstrumentKind, row.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CensusBarStats>> ListBarStatsAsync(CancellationToken cancellationToken)
    {
        var grouped = await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                             join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                             where trade.ClosingPrice > 0
                             group trade.TradingDate by instrument.InstrumentCode into byCode
                             select new { Code = byCode.Key, Bars = byCode.Distinct().Count(), Last = byCode.Max() })
            .ToListAsync(cancellationToken);
        return grouped.Select(item => new CensusBarStats(item.Code, item.Bars, item.Last)).ToList();
    }
}
