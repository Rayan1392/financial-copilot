using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Options;

/// <summary>
/// The underlyings of the stored option contracts, by display symbol: the linked company's symbol when there is one,
/// otherwise the instrument's. One owner for this lookup, shared by the option readers.
/// </summary>
internal static class OptionUnderlyingCatalog
{
    public sealed record Entry(Guid InstrumentId, long InstrumentCode, string Symbol, string? TseSymbol, string Isin)
    {
        public string DisplaySymbol => string.IsNullOrWhiteSpace(TseSymbol) ? Symbol : TseSymbol!;
    }

    public static async Task<IReadOnlyList<Entry>> ListAsync(FinancialIngestionDbContext dbContext, CancellationToken cancellationToken) =>
        (await (
                from instrument in dbContext.TradingInstruments.AsNoTracking()
                join company in dbContext.Companies.AsNoTracking()
                    on instrument.NormalizedCompanyId equals company.Id into companyRows
                from company in companyRows.DefaultIfEmpty()
                where dbContext.OptionContracts.Any(contract => contract.UnderlyingInstrumentId == instrument.Id)
                select new
                {
                    instrument.Id,
                    instrument.InstrumentCode,
                    instrument.Symbol,
                    TseSymbol = company == null ? null : company.TseSymbol,
                    instrument.InstrumentIsin
                })
            .ToListAsync(cancellationToken))
        .Select(row => new Entry(row.Id, row.InstrumentCode, row.Symbol, row.TseSymbol, row.InstrumentIsin))
        .ToArray();

    /// <summary>The instruments of the underlying named <paramref name="symbol"/> (Persian-normalized match).</summary>
    public static IReadOnlyList<Entry> Matching(IReadOnlyList<Entry> entries, string symbol)
    {
        var wanted = PersianSymbolNormalizer.Normalize(symbol);
        return wanted.Length == 0
            ? []
            : entries
                .Where(entry => PersianSymbolNormalizer.Normalize(entry.Symbol) == wanted ||
                                PersianSymbolNormalizer.Normalize(entry.TseSymbol) == wanted)
                .ToArray();
    }
}

/// <summary>
/// The daily option analytics snapshot in <c>OptionDailyAnalytics</c> (Feature 172). Writes are one transaction per
/// call (one underlying per batch); reads are a fixed number of queries.
/// </summary>
public sealed class EfCoreOptionDailyAnalyticsStore(FinancialIngestionDbContext dbContext) : IOptionDailyAnalyticsStore
{
    private const string OrderBookSyncState =
        TsetmcOptionFeedSyncService.SyncStatePrefix + TsetmcOptionFeedSyncService.OrderBookDataset;

    public Task<OptionSnapshotWriteResult> SaveEndOfDayAsync(
        IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken) =>
        WriteAsync(rows, computedAt, updateExisting: true, cancellationToken);

    public Task<OptionSnapshotWriteResult> InsertMissingAsync(
        IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken) =>
        WriteAsync(rows, computedAt, updateExisting: false, cancellationToken);

    private async Task<OptionSnapshotWriteResult> WriteAsync(
        IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, bool updateExisting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0) return OptionSnapshotWriteResult.None;

        var existing = await ExistingAsync(rows.Select(row => (row.ContractInstrumentId, row.TradingDate)).ToArray(), tracked: updateExisting, cancellationToken);
        int inserted = 0, updated = 0, unchanged = 0;
        var seen = new HashSet<(Guid, DateOnly)>();
        foreach (var snapshot in rows)
        {
            var key = (snapshot.ContractInstrumentId, snapshot.TradingDate);
            if (!seen.Add(key)) continue;
            if (!existing.TryGetValue(key, out var row))
            {
                row = new OptionDailyAnalyticsRow { Id = Guid.NewGuid() };
                Apply(row, snapshot, computedAt);
                dbContext.OptionDailyAnalytics.Add(row);
                inserted++;
            }
            else if (!updateExisting || Same(row, snapshot))
            {
                unchanged++;
            }
            else
            {
                Apply(row, snapshot, computedAt);
                updated++;
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Leave nothing half-applied behind for the next batch of this scope.
            dbContext.ChangeTracker.Clear();
            throw;
        }

        dbContext.ChangeTracker.Clear();
        return new OptionSnapshotWriteResult(inserted, updated, unchanged);
    }

    public async Task<int> CountMissingAsync(
        IReadOnlyCollection<(Guid ContractInstrumentId, DateOnly TradingDate)> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0) return 0;
        var existing = await ExistingAsync(keys, tracked: false, cancellationToken);
        return keys.Distinct().Count(key => !existing.ContainsKey(key));
    }

    private async Task<Dictionary<(Guid, DateOnly), OptionDailyAnalyticsRow>> ExistingAsync(
        IReadOnlyCollection<(Guid ContractInstrumentId, DateOnly TradingDate)> keys, bool tracked, CancellationToken cancellationToken)
    {
        var ids = keys.Select(key => key.ContractInstrumentId).Distinct().ToArray();
        var dates = keys.Select(key => key.TradingDate).Distinct().ToArray();
        var query = dbContext.OptionDailyAnalytics
            .Where(row => ids.Contains(row.TradingInstrumentId) && dates.Contains(row.TradingDate));
        var rows = await (tracked ? query : query.AsNoTracking()).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => (row.TradingInstrumentId, row.TradingDate));
    }

    public Task<DateOnly?> GetLatestEndOfDayDateAsync(CancellationToken cancellationToken) =>
        dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.Source == OptionDailyAnalyticsRow.EndOfDaySource)
            .MaxAsync(row => (DateOnly?)row.TradingDate, cancellationToken);

    public Task<DateOnly?> GetEarliestEndOfDayDateAsync(CancellationToken cancellationToken) =>
        dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.Source == OptionDailyAnalyticsRow.EndOfDaySource)
            .MinAsync(row => (DateOnly?)row.TradingDate, cancellationToken);

    public async Task<OptionScreenSource?> ReadScreenSourceAsync(string? underlyingSymbol, CancellationToken cancellationToken)
    {
        if (await GetLatestEndOfDayDateAsync(cancellationToken) is not { } date) return null;

        var underlyings = await OptionUnderlyingCatalog.ListAsync(dbContext, cancellationToken);
        var displaySymbols = underlyings
            .GroupBy(entry => entry.InstrumentId)
            .ToDictionary(group => group.Key, group => group.First().DisplaySymbol);

        var query = dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.TradingDate == date && row.Source == OptionDailyAnalyticsRow.EndOfDaySource);
        if (underlyingSymbol is not null)
        {
            var underlyingIds = OptionUnderlyingCatalog.Matching(underlyings, underlyingSymbol).Select(entry => entry.InstrumentId).ToArray();
            query = query.Where(row => underlyingIds.Contains(row.UnderlyingInstrumentId));
        }

        // About two thousand rows for the whole market: read once, filtered and ordered in memory by the Domain.
        var rows = await query.ToListAsync(cancellationToken);
        var contractIds = rows.Select(row => row.TradingInstrumentId).ToArray();
        var symbols = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => contractIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Symbol })
            .ToDictionaryAsync(row => row.Id, row => row.Symbol, cancellationToken);
        var level1 = await dbContext.OptionOrderBookLevels.AsNoTracking()
            .Where(row => row.Level == 1 && contractIds.Contains(row.TradingInstrumentId))
            .Select(row => new { row.TradingInstrumentId, row.BidPrice, row.BidVolume, row.AskPrice, row.AskVolume })
            .ToDictionaryAsync(row => row.TradingInstrumentId, cancellationToken);
        var contracts = await dbContext.OptionContracts.AsNoTracking()
            .Where(row => contractIds.Contains(row.TradingInstrumentId))
            .Select(row => new { row.TradingInstrumentId, row.OpenInterest, row.OpenInterestObservedAt })
            .ToDictionaryAsync(row => row.TradingInstrumentId, cancellationToken);
        var orderBookObservedAt = await dbContext.StockMarketSyncStates.AsNoTracking()
            .Where(row => row.Dataset == OrderBookSyncState)
            .Select(row => row.Watermark)
            .SingleOrDefaultAsync(cancellationToken);

        var books = contracts.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var level = level1.GetValueOrDefault(pair.Key);
                return new OptionCurrentBook(level?.BidPrice, level?.BidVolume, level?.AskPrice, level?.AskVolume, pair.Value.OpenInterest);
            });
        return new OptionScreenSource(
            date,
            rows
                .Select(row => new OptionScreenSnapshotRow(
                    ToSnapshot(row),
                    symbols.GetValueOrDefault(row.TradingInstrumentId) ?? string.Empty,
                    displaySymbols.GetValueOrDefault(row.UnderlyingInstrumentId) ?? string.Empty,
                    row.ComputedAt))
                .Where(row => row.ContractSymbol.Length > 0)
                .ToArray(),
            books,
            orderBookObservedAt,
            contracts.Count == 0 ? null : contracts.Values.Max(item => (DateTimeOffset?)item.OpenInterestObservedAt));
    }

    public async Task<OptionImpliedVolatilityWindow> ReadImpliedVolatilityWindowAsync(
        string underlyingSymbol, int windowTradingDays, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(windowTradingDays, 1);
        var underlyings = await OptionUnderlyingCatalog.ListAsync(dbContext, cancellationToken);
        var underlyingIds = OptionUnderlyingCatalog.Matching(underlyings, underlyingSymbol).Select(entry => entry.InstrumentId).ToArray();
        if (underlyingIds.Length == 0) return new OptionImpliedVolatilityWindow(null, null, []);

        var dates = await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => underlyingIds.Contains(row.UnderlyingInstrumentId))
            .Select(row => row.TradingDate)
            .Distinct()
            .OrderByDescending(date => date)
            .Take(windowTradingDays)
            .ToListAsync(cancellationToken);
        if (dates.Count == 0) return new OptionImpliedVolatilityWindow(null, null, []);

        var windowFrom = dates[^1];
        var windowTo = dates[0];
        const int minimumDays = ImpliedVolatilityHistory.MinimumDaysToExpiry;
        const decimal maximumDistance = ImpliedVolatilityHistory.MaximumStrikeDistance;
        // Only rows that can carry a day's value are read: an implied volatility, enough days left, a strike near the
        // price. The Domain rule decides again; this only bounds the read.
        var rows = await (
                from row in dbContext.OptionDailyAnalytics.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking() on row.TradingInstrumentId equals instrument.Id
                where underlyingIds.Contains(row.UnderlyingInstrumentId) &&
                      row.TradingDate >= windowFrom && row.TradingDate <= windowTo &&
                      row.ImpliedVolatility != null &&
                      row.ExpiryDate >= row.TradingDate.AddDays(minimumDays) &&
                      row.StrikePrice >= row.UnderlyingPrice * (1 - maximumDistance) &&
                      row.StrikePrice <= row.UnderlyingPrice * (1 + maximumDistance)
                select new
                {
                    row.TradingDate,
                    row.Side,
                    row.ExpiryDate,
                    row.StrikePrice,
                    row.UnderlyingPrice,
                    row.ImpliedVolatility,
                    instrument.Symbol,
                    row.Source
                })
            .ToListAsync(cancellationToken);

        return new OptionImpliedVolatilityWindow(
            windowFrom,
            windowTo,
            rows
                .Select(row => (
                    Enum.Parse<OptionSide>(row.Side),
                    new ImpliedVolatilityObservation(
                        row.TradingDate, row.ExpiryDate, row.StrikePrice, row.UnderlyingPrice, row.ImpliedVolatility!.Value,
                        row.Symbol, row.Source == OptionDailyAnalyticsRow.BackfillSource)))
                .ToArray());
    }

    public async Task<int> DeleteOlderThanAsync(DateOnly before, int maximumRows, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumRows, 1);
        var ids = await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.TradingDate < before)
            .OrderBy(row => row.TradingDate)
            .Select(row => row.Id)
            .Take(maximumRows)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0) return 0;
        return await dbContext.OptionDailyAnalytics.Where(row => ids.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private static void Apply(OptionDailyAnalyticsRow row, OptionDailySnapshot snapshot, DateTimeOffset computedAt)
    {
        row.TradingInstrumentId = snapshot.ContractInstrumentId;
        row.UnderlyingInstrumentId = snapshot.UnderlyingInstrumentId;
        row.TradingDate = snapshot.TradingDate;
        row.Side = snapshot.Side.ToString();
        row.StrikePrice = snapshot.StrikePrice;
        row.ContractSize = snapshot.ContractSize;
        row.ExpiryDate = snapshot.ExpiryDate;
        row.UnderlyingPrice = snapshot.UnderlyingPrice;
        row.PriceBasisKind = snapshot.PriceBasisKind;
        row.Price = snapshot.Price;
        row.Bid = snapshot.Bid;
        row.Ask = snapshot.Ask;
        row.RelativeSpread = snapshot.RelativeSpread;
        row.BidDepth = snapshot.BidDepth;
        row.AskDepth = snapshot.AskDepth;
        row.OpenInterest = snapshot.OpenInterest;
        row.Volume = snapshot.Volume;
        row.TradeValue = snapshot.TradeValue;
        row.TheoreticalValue = snapshot.TheoreticalValue;
        row.TheoreticalMissing = snapshot.TheoreticalMissing;
        row.DifferenceFromMarket = snapshot.DifferenceFromMarket;
        row.ImpliedVolatility = snapshot.ImpliedVolatility;
        row.ImpliedVolatilityMissing = snapshot.ImpliedVolatilityMissing;
        row.ImpliedVolatilityBid = snapshot.ImpliedVolatilityBid;
        row.ImpliedVolatilityAsk = snapshot.ImpliedVolatilityAsk;
        row.HistoricalVolatility30 = snapshot.HistoricalVolatility30;
        row.HistoricalVolatility60 = snapshot.HistoricalVolatility60;
        row.HistoricalVolatility90 = snapshot.HistoricalVolatility90;
        row.Delta = snapshot.Delta;
        row.Gamma = snapshot.Gamma;
        row.ThetaPerDay = snapshot.ThetaPerDay;
        row.VegaPerPoint = snapshot.VegaPerPoint;
        row.RhoPerPoint = snapshot.RhoPerPoint;
        row.GreeksMissing = snapshot.GreeksMissing;
        row.EffectiveLeverage = snapshot.EffectiveLeverage;
        row.RiskFreeRate = snapshot.RiskFreeRate;
        row.RiskFreeEffectiveFrom = snapshot.RiskFreeEffectiveFrom;
        row.Flags = string.Join(',', snapshot.Flags);
        row.ModelVersion = snapshot.ModelVersion;
        row.Source = snapshot.Source.ToString();
        row.ComputedAt = computedAt;
    }

    /// <summary>Everything but the computation time: an unchanged row is not rewritten.</summary>
    private static bool Same(OptionDailyAnalyticsRow row, OptionDailySnapshot snapshot) =>
        ToSnapshot(row) with { Flags = NoFlags } == snapshot with { Flags = NoFlags } &&
        row.Flags == string.Join(',', snapshot.Flags);

    // Records compare a list by reference, so the flags are compared as text and left out of the record comparison.
    private static readonly IReadOnlyList<string> NoFlags = [];

    private static OptionDailySnapshot ToSnapshot(OptionDailyAnalyticsRow row) => new(
        row.TradingInstrumentId,
        row.UnderlyingInstrumentId,
        row.TradingDate,
        Enum.Parse<OptionSide>(row.Side),
        row.StrikePrice,
        row.ContractSize,
        row.ExpiryDate,
        row.UnderlyingPrice,
        row.PriceBasisKind,
        row.Price,
        row.Bid,
        row.Ask,
        row.RelativeSpread,
        row.BidDepth,
        row.AskDepth,
        row.OpenInterest,
        row.Volume,
        row.TradeValue,
        row.TheoreticalValue,
        row.TheoreticalMissing,
        row.DifferenceFromMarket,
        row.ImpliedVolatility,
        row.ImpliedVolatilityMissing,
        row.ImpliedVolatilityBid,
        row.ImpliedVolatilityAsk,
        row.HistoricalVolatility30,
        row.HistoricalVolatility60,
        row.HistoricalVolatility90,
        row.Delta,
        row.Gamma,
        row.ThetaPerDay,
        row.VegaPerPoint,
        row.RhoPerPoint,
        row.GreeksMissing,
        row.EffectiveLeverage,
        row.RiskFreeRate,
        row.RiskFreeEffectiveFrom,
        row.Flags.Length == 0 ? [] : row.Flags.Split(','),
        row.ModelVersion,
        Enum.Parse<OptionSnapshotSource>(row.Source));
}
