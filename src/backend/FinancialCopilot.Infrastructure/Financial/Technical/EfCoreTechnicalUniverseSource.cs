using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 199 B11 inputs over the catalogue and the daily trades. Read-only.</summary>
public sealed class EfCoreTechnicalUniverseSource(FinancialIngestionDbContext dbContext) : ITechnicalUniverseSource
{
    /// <summary>Codes per query, to keep the IN list bounded.</summary>
    private const int CodesPerQuery = 500;

    public async Task<IReadOnlyList<UniverseCatalogueRow>> ListCatalogueAsync(CancellationToken cancellationToken) =>
        await dbContext.TradingInstruments.AsNoTracking()
            .Select(row => new UniverseCatalogueRow(
                row.Id, row.InstrumentCode, row.ProviderName, row.Symbol, row.Name, row.InstrumentIsin, row.MarketCode,
                row.InstrumentKind, row.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> MarketDaysAsync(DateOnly asOf, int count, int minimumInstruments, CancellationToken cancellationToken)
    {
        // Calendar days back: enough for `count` trading days with holidays and long closures (war closure 2026).
        var from = asOf.AddDays(-Math.Max(120, count * 4));
        var days = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => row.TradingDate >= from && row.TradingDate <= asOf && row.ClosingPrice > 0)
            .GroupBy(row => row.TradingDate)
            .Select(group => new { Day = group.Key, Instruments = group.Select(row => row.TradingInstrumentId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        return days.Where(day => day.Instruments >= minimumInstruments).Select(day => day.Day).Order().TakeLast(count).ToList();
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>> TradedValuesAsync(
        IReadOnlyCollection<long> insCodes, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken)
    {
        var result = new Dictionary<long, IReadOnlyDictionary<DateOnly, decimal>>();
        foreach (var batch in insCodes.Distinct().Chunk(CodesPerQuery))
        {
            var rows = await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                              join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                              where batch.Contains(instrument.InstrumentCode) && trade.TradingDate >= firstDay && trade.TradingDate <= lastDay
                                    && trade.ClosingPrice > 0
                              select new { instrument.InstrumentCode, trade.TradingDate, trade.TotalCapital, trade.Volume, trade.ClosingPrice })
                .ToListAsync(cancellationToken);
            foreach (var group in rows.GroupBy(row => row.InstrumentCode))
            {
                // Several providers may store a day: the larger value wins (the same rule as F169's higher close).
                result[group.Key] = group
                    .GroupBy(row => row.TradingDate)
                    .ToDictionary(day => day.Key, day => day.Max(row => row.TotalCapital > 0 ? row.TotalCapital : row.Volume * row.ClosingPrice));
            }
        }

        return result;
    }
}

/// <summary>Feature 199 B11 eligibility thresholds, section <c>TechnicalUniverse</c> (design §4.8 hypotheses).</summary>
public sealed class TechnicalUniverseOptions
{
    public const string SectionName = "TechnicalUniverse";

    public int WindowMarketDays { get; set; } = 60;

    public int MinimumTradedDays { get; set; } = 45;

    /// <summary>0 = off until the owner picks a floor from the universe report.</summary>
    public decimal MinimumMedianDailyValueRial { get; set; }

    public int NotTradingAfterMarketDays { get; set; } = 5;

    /// <summary>A run of at least this many untraded market days is a halt and is left out of the traded-day count.</summary>
    public int HaltMarketDays { get; set; } = 5;

    /// <summary>Lowest traded-day minimum after a halt is left out.</summary>
    public int MinimumTradedDaysAfterHalt { get; set; } = 20;

    public TechnicalEligibilitySettings ToSettings() =>
        new(WindowMarketDays, MinimumTradedDays, MinimumMedianDailyValueRial, NotTradingAfterMarketDays, HaltMarketDays, MinimumTradedDaysAfterHalt);
}
