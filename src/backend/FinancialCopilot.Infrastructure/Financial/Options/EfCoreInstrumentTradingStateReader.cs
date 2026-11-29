using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Options;

/// <summary>
/// Reads the stored price band and trading status of instruments (<c>InstrumentTradingStates</c>, Feature 169) for
/// the option analytics (Feature 170). Read-only; one query per call, bounded by the ids or the date range.
/// </summary>
public sealed class EfCoreInstrumentTradingStateReader(FinancialIngestionDbContext dbContext) : IInstrumentTradingStateReader
{
    /// <summary>Longest date range one band query may cover (the HV window needs about 130 calendar days).</summary>
    public const int MaxBandRangeDays = 400;

    public async Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
        IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instrumentIds);
        if (instrumentIds.Count == 0) return new Dictionary<Guid, InstrumentStateOnDate>();

        var ids = instrumentIds.Distinct().ToArray();
        var rows = await dbContext.InstrumentTradingStates.AsNoTracking()
            .Where(row => row.TradingDate == tradingDate && ids.Contains(row.TradingInstrumentId))
            .Select(row => new { row.TradingInstrumentId, row.Status, row.LowerLimit, row.UpperLimit })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.TradingInstrumentId,
            row => new InstrumentStateOnDate(ParseStatus(row.Status), DailyPriceBand.TryCreate(row.LowerLimit, row.UpperLimit)));
    }

    public async Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
        Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from) return new Dictionary<DateOnly, DailyPriceBand>();
        if (to.DayNumber - from.DayNumber > MaxBandRangeDays) from = to.AddDays(-MaxBandRangeDays);

        var rows = await dbContext.InstrumentTradingStates.AsNoTracking()
            .Where(row => row.TradingInstrumentId == instrumentId && row.TradingDate >= from && row.TradingDate <= to)
            .Select(row => new { row.TradingDate, row.LowerLimit, row.UpperLimit })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => (row.TradingDate, Band: DailyPriceBand.TryCreate(row.LowerLimit, row.UpperLimit)))
            .Where(row => row.Band is not null)
            .ToDictionary(row => row.TradingDate, row => row.Band!);
    }

    /// <summary>The stored name of the status; a row without one (band only) has an unknown status.</summary>
    private static InstrumentTradingStatus? ParseStatus(string? status) =>
        Enum.TryParse<InstrumentTradingStatus>(status, ignoreCase: false, out var parsed) ? parsed : null;
}
