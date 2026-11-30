using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Options;

/// <summary>
/// Stored market history behind the daily option snapshot and its backfill (Feature 172). Read-only; a fixed number
/// of queries per call. Daily prices are read by instrument code across catalog rows, never by provider (spec 054).
/// </summary>
public sealed class EfCoreOptionAnalyticsHistoryReader(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider) : IOptionAnalyticsHistoryReader
{
    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);

    public async Task<DateOnly?> GetLatestUnderlyingTradingDateAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(MarketOffset).DateTime);
        return await (
                from quote in dbContext.LatestMarketQuotes.AsNoTracking()
                where dbContext.OptionContracts.Any(contract =>
                    contract.UnderlyingInstrumentId == quote.TradingInstrumentId && contract.ExpiryDate >= today)
                select (DateOnly?)quote.TradingDate)
            .MaxAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, OptionDailyTrade>> GetDailyTradesAsync(
        IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instrumentIds);
        if (instrumentIds.Count == 0) return new Dictionary<Guid, OptionDailyTrade>();
        var ids = instrumentIds.Distinct().ToArray();
        var rows = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => row.TradingDate == tradingDate && ids.Contains(row.TradingInstrumentId))
            .Select(row => new { row.TradingInstrumentId, row.ClosingPrice, row.Volume, row.TotalCapital, row.SourceInsertedAt })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.TradingInstrumentId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = group.OrderByDescending(row => row.SourceInsertedAt).First();
                    return new OptionDailyTrade(latest.ClosingPrice, latest.Volume, latest.TotalCapital);
                });
    }

    public async Task<IReadOnlyList<DateOnly>> ListOptionTradingDatesAsync(DateOnly? from, DateOnly to, CancellationToken cancellationToken)
    {
        var query =
            from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
            where trade.TradingDate <= to && trade.Volume > 0 &&
                  dbContext.OptionContracts.Any(contract => contract.TradingInstrumentId == trade.TradingInstrumentId)
            select trade.TradingDate;
        if (from is { } first) query = query.Where(date => date >= first);
        return await query.Distinct().OrderBy(date => date).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OptionHistoricalUnderlying>> GetTradedContractsAsync(
        DateOnly tradingDate, string? underlyingSymbol, CancellationToken cancellationToken)
    {
        var underlyings = await OptionUnderlyingCatalog.ListAsync(dbContext, cancellationToken);
        var wanted = underlyingSymbol is null
            ? null
            : OptionUnderlyingCatalog.Matching(underlyings, underlyingSymbol).Select(entry => entry.InstrumentId).ToHashSet();
        if (wanted is { Count: 0 }) return [];

        var query =
            from contract in dbContext.OptionContracts.AsNoTracking()
            join instrument in dbContext.TradingInstruments.AsNoTracking() on contract.TradingInstrumentId equals instrument.Id
            join trade in dbContext.DailyInstrumentTrades.AsNoTracking() on contract.TradingInstrumentId equals trade.TradingInstrumentId
            where trade.TradingDate == tradingDate && trade.Volume > 0 && trade.ClosingPrice > 0 &&
                  contract.BeginDate <= tradingDate && contract.ExpiryDate >= tradingDate
            select new
            {
                contract.TradingInstrumentId,
                contract.UnderlyingInstrumentId,
                instrument.Symbol,
                contract.Side,
                contract.StrikePrice,
                contract.ContractSize,
                contract.ExpiryDate,
                contract.BeginDate,
                trade.ClosingPrice,
                trade.Volume,
                trade.TotalCapital,
                trade.SourceInsertedAt
            };
        var rows = (await query.ToListAsync(cancellationToken))
            .Where(row => wanted is null || wanted.Contains(row.UnderlyingInstrumentId))
            // One row per contract: the latest stored trade of the day when several sources hold one.
            .GroupBy(row => row.TradingInstrumentId)
            .Select(group => group.OrderByDescending(row => row.SourceInsertedAt).First())
            .ToArray();
        if (rows.Length == 0) return [];

        var contractIds = rows.Select(row => row.TradingInstrumentId).ToArray();
        var termChanges = (await dbContext.OptionContractTermChanges.AsNoTracking()
                .Where(change => contractIds.Contains(change.TradingInstrumentId))
                .Select(change => new { change.TradingInstrumentId, change.ObservedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(change => change.TradingInstrumentId)
            .ToDictionary(group => group.Key, group => group.Max(change => change.ObservedAt));

        var underlyingById = underlyings.GroupBy(entry => entry.InstrumentId).ToDictionary(group => group.Key, group => group.First());
        var usedUnderlyings = rows.Select(row => row.UnderlyingInstrumentId).Distinct()
            .Select(id => underlyingById.GetValueOrDefault(id))
            .OfType<OptionUnderlyingCatalog.Entry>()
            .ToArray();
        var underlyingTrades = await UnderlyingTradesAsync(usedUnderlyings, tradingDate, cancellationToken);

        return rows
            .Where(row => underlyingById.ContainsKey(row.UnderlyingInstrumentId))
            .GroupBy(row => row.UnderlyingInstrumentId)
            .Select(group =>
            {
                var underlying = underlyingById[group.Key];
                return new OptionHistoricalUnderlying(
                    group.Key,
                    underlying.DisplaySymbol,
                    underlying.Isin,
                    underlyingTrades.GetValueOrDefault(underlying.InstrumentCode),
                    group
                        .OrderBy(row => row.Symbol, StringComparer.Ordinal)
                        .Select(row => new OptionHistoricalContract(
                            row.TradingInstrumentId,
                            row.Symbol,
                            Enum.Parse<OptionSide>(row.Side),
                            row.StrikePrice,
                            row.ContractSize,
                            row.ExpiryDate,
                            row.BeginDate,
                            new OptionDailyTrade(row.ClosingPrice, row.Volume, row.TotalCapital),
                            termChanges.TryGetValue(row.TradingInstrumentId, out var changedAt) ? changedAt : null))
                        .ToArray());
            })
            .OrderBy(group => group.UnderlyingSymbol, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The underlyings' own trades of the date, by instrument code across catalog rows.</summary>
    private async Task<Dictionary<long, OptionDailyTrade>> UnderlyingTradesAsync(
        IReadOnlyCollection<OptionUnderlyingCatalog.Entry> underlyings, DateOnly tradingDate, CancellationToken cancellationToken)
    {
        var codes = underlyings.Select(entry => entry.InstrumentCode).Distinct().ToArray();
        if (codes.Length == 0) return new Dictionary<long, OptionDailyTrade>();
        var rows = await (
                from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                where trade.TradingDate == tradingDate && trade.ClosingPrice > 0 && codes.Contains(instrument.InstrumentCode)
                select new { instrument.InstrumentCode, trade.ClosingPrice, trade.Volume, trade.TotalCapital, trade.SourceInsertedAt })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = group.OrderByDescending(row => row.SourceInsertedAt).First();
                    return new OptionDailyTrade(latest.ClosingPrice, latest.Volume, latest.TotalCapital);
                });
    }

    public async Task<RiskFreeRate?> GetFirstRiskFreeRateAsync(CancellationToken cancellationToken)
    {
        var row = await dbContext.RiskFreeRates.AsNoTracking()
            .OrderBy(rate => rate.EffectiveFrom)
            .ThenByDescending(rate => rate.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : RiskFreeRate.FromStored(row.AnnualEffectiveRate, row.EffectiveFrom, row.Source, row.Note);
    }
}
