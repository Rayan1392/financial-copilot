using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177 (D8): stores the share count of the instruments of a full market watch read on
/// <c>TradingInstruments</c>. Option and futures contracts are left out, because the same provider field is their
/// contract size. A row is written only when its value changes; no instrument is created.
/// </summary>
public sealed class InstrumentShareCountWriter(
    FinancialIngestionDbContext dbContext,
    ILogger<InstrumentShareCountWriter> logger)
{
    /// <returns>Number of instrument rows whose share count was set or changed.</returns>
    public async Task<int> WriteAsync(
        IReadOnlyCollection<MarketWatchInstrumentRow> rows, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var counts = rows
            .Where(row => !row.IsDerivativeContract && row.Quantity is > 0 && row.Quantity == decimal.Truncate(row.Quantity.Value))
            .GroupBy(row => row.InsCode)
            .ToDictionary(group => group.Key, group => group.Last().Quantity!.Value);
        if (counts.Count == 0) return 0;

        var codes = counts.Keys.ToList();
        var optionInstrumentIds = (await dbContext.OptionContracts.AsNoTracking()
                .Select(contract => contract.TradingInstrumentId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var instruments = await dbContext.TradingInstruments
            .Where(instrument => codes.Contains(instrument.InstrumentCode))
            .ToListAsync(cancellationToken);

        var changed = 0;
        foreach (var instrument in instruments)
        {
            if (optionInstrumentIds.Contains(instrument.Id)) continue;
            var value = counts[instrument.InstrumentCode];
            if (instrument.TotalShares == value) continue;

            if (instrument.TotalShares is { } previous)
                logger.LogInformation(
                    "Market watch share count changed for {Symbol} ({InsCode}): {Previous} to {Current}.",
                    instrument.Symbol, instrument.InstrumentCode, previous, value);
            instrument.TotalShares = value;
            instrument.TotalSharesObservedAt = now;
            changed++;
        }

        if (changed > 0)
            await dbContext.SaveChangesAsync(cancellationToken);
        return changed;
    }
}
