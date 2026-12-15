using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 B5 inputs over the ingestion tables. A day stored by several sources becomes one raw bar: the closing
/// price and base price follow the Feature 169 reader (the higher value), so the adjusted close equals
/// <c>AdjustedPriceService</c>'s; open/high/low/last/volume come from the direct TSETMC row when there is one,
/// otherwise from a row with open/high/low, otherwise the newest row.
/// </summary>
public sealed class EfCoreAdjustedBarInputs(
    FinancialIngestionDbContext dbContext,
    IPriceAdjustmentEventStore events,
    IFundClassificationStore? fundClassifications = null) : IAdjustedBarInputs
{
    private IReadOnlyList<DateOnly>? _marketDays;
    private IReadOnlyDictionary<string, IReadOnlyList<PriceBandPeriod>>? _bandPeriods;
    private IReadOnlyDictionary<Guid, FundCategory>? _fundCategories;

    public async Task<AdjustedBarInputs> LoadAsync(long insCode, DateOnly asOf, CancellationToken cancellationToken)
    {
        var instrumentIds = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => row.InstrumentCode == insCode)
            .Select(row => row.Id)
            .ToListAsync(cancellationToken);

        var rows = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => instrumentIds.Contains(row.TradingInstrumentId) && row.TradingDate <= asOf && row.ClosingPrice > 0)
            .Select(row => new
            {
                row.TradingDate, row.ProviderName, row.ClosingPrice, row.LastTradedPrice, row.PriceYesterday,
                row.PriceFirst, row.PriceMin, row.PriceMax, row.Volume, row.TotalTransactions, row.SourceInsertedAt
            })
            .ToListAsync(cancellationToken);

        // Change "index gauges": an index has no trade rows; its bars come from the stored index values.
        if (rows.Count == 0)
        {
            var indexBars = await IndexBarsAsync(instrumentIds, asOf, cancellationToken);
            if (indexBars.Count > 0)
            {
                _marketDays ??= await MarketDaysAsync(cancellationToken);
                return new AdjustedBarInputs(insCode, indexBars, [], new Dictionary<DateOnly, DailyPriceBand>(),
                    _marketDays.Where(date => date <= asOf).ToArray(), new HashSet<DateOnly>(),
                    Source: AdjustedBarInputs.IndexValuesSource);
            }
        }

        var bars = rows
            .GroupBy(row => row.TradingDate)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var preferred = group
                    .OrderByDescending(row => row.ProviderName == ProviderSources.TsetmcWebServiceName)
                    .ThenByDescending(row => row.PriceFirst > 0 && row.PriceMin > 0 && row.PriceMax > 0)
                    .ThenByDescending(row => row.SourceInsertedAt)
                    .First();
                return new RawDailyBar(
                    group.Key,
                    preferred.PriceFirst,
                    preferred.PriceMax,
                    preferred.PriceMin,
                    group.Max(row => row.ClosingPrice),
                    preferred.LastTradedPrice,
                    group.Max(row => row.PriceYesterday),
                    (long)Math.Round(Math.Max(0, preferred.Volume)),
                    (long)Math.Round(Math.Max(0, preferred.TotalTransactions)));
            })
            .ToArray();

        var bands = (await dbContext.InstrumentTradingStates.AsNoTracking()
                .Where(row => instrumentIds.Contains(row.TradingInstrumentId) && row.TradingDate <= asOf &&
                              row.LowerLimit > 0 && row.UpperLimit > 0)
                .Select(row => new { row.TradingDate, row.LowerLimit, row.UpperLimit })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.TradingDate)
            .Select(group => (group.Key, Band: DailyPriceBand.TryCreate(group.First().LowerLimit, group.First().UpperLimit)))
            .Where(item => item.Band is not null)
            .ToDictionary(item => item.Key, item => item.Band!);

        var applied = await events.GetAppliedAsync(insCode, asOf, cancellationToken);
        _marketDays ??= await MarketDaysAsync(cancellationToken);

        // No share-count history exists before Feature 177's single current value, so no event adjusts volume yet.
        // Few rows per code; ordered in memory (SQLite cannot order by DateTimeOffset).
        var baseVolume = (await dbContext.TradingInstruments.AsNoTracking()
                .Where(row => row.InstrumentCode == insCode && row.BaseVolume > 0)
                .Select(row => new { row.BaseVolume, row.IsActive, row.BaseVolumeObservedAt })
                .ToListAsync(cancellationToken))
            .OrderByDescending(row => row.IsActive).ThenByDescending(row => row.BaseVolumeObservedAt)
            .Select(row => row.BaseVolume)
            .FirstOrDefault();
        // B13: band periods applied for the market of the instrument's normal-board row (ISIN prefix).
        _bandPeriods ??= (await dbContext.TechnicalBandPeriods.AsNoTracking().Where(row => row.SupersededAt == null).ToListAsync(cancellationToken))
            .GroupBy(row => row.Market, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => (IReadOnlyList<PriceBandPeriod>)group.OrderBy(row => row.From).Select(row => new PriceBandPeriod(row.From, row.To, row.Percent)).ToList(),
                StringComparer.Ordinal);
        IReadOnlyList<PriceBandPeriod> marketPeriods = [];
        if (_bandPeriods.Count > 0)
        {
            var isin = await dbContext.TradingInstruments.AsNoTracking()
                .Where(row => row.InstrumentCode == insCode && row.MarketCode == TechnicalUniverseRules.NormalBoard)
                .Select(row => row.InstrumentIsin)
                .FirstOrDefaultAsync(cancellationToken);
            if (isin is not null)
            {
                var prefix = TechnicalUniverseRules.IsinPrefix(isin);
                // ETF band groups: a fund's own type (leveraged, equity, commodity) wins over its market.
                var group = BandGroupRules.GroupedMarkets.Contains(prefix)
                    ? BandGroupRules.GroupKey(prefix, await FundCategoryAsync(instrumentIds, cancellationToken))
                    : null;
                if (group is not null && _bandPeriods.TryGetValue(group, out var byGroup))
                    marketPeriods = byGroup;
                else if (_bandPeriods.TryGetValue(prefix, out var found))
                    marketPeriods = found;
            }
        }

        return new AdjustedBarInputs(
            insCode, bars, applied, bands, _marketDays.Where(date => date <= asOf).ToArray(), new HashSet<DateOnly>(), baseVolume,
            marketPeriods);
    }

    public async Task<IReadOnlyList<long>> ListInstrumentCodesAsync(int minimumBars, CancellationToken cancellationToken)
    {
        var traded = await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                            join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                            where trade.ClosingPrice > 0
                            group trade.TradingDate by instrument.InstrumentCode into byCode
                            where byCode.Distinct().Count() >= minimumBars
                            select byCode.Key)
            .ToListAsync(cancellationToken);
        // Indices: codes with enough stored index values (change "index gauges").
        var indices = await (from value in dbContext.DailyIndexSnapshots.AsNoTracking()
                             join instrument in dbContext.TradingInstruments.AsNoTracking() on value.TradingInstrumentId equals instrument.Id
                             where value.Value > 0
                             group value.TradingDate by instrument.InstrumentCode into byCode
                             where byCode.Distinct().Count() >= minimumBars
                             select byCode.Key)
            .ToListAsync(cancellationToken);
        return traded.Concat(indices).Distinct().Order().ToList();
    }

    /// <summary>
    /// One bar per stored index day: close and last = the index value, high/low as stored, base = the previous stored
    /// value. TSETMC publishes no open and no volume for an index; open is taken as the previous value (the index starts
    /// the session there), volume 0. A day stored by several sources prefers the direct TSETMC row, then the newest.
    /// </summary>
    private async Task<IReadOnlyList<RawDailyBar>> IndexBarsAsync(IReadOnlyCollection<Guid> instrumentIds, DateOnly asOf, CancellationToken cancellationToken)
    {
        var rows = await dbContext.DailyIndexSnapshots.AsNoTracking()
            .Where(row => instrumentIds.Contains(row.TradingInstrumentId) && row.TradingDate <= asOf && row.Value > 0)
            .Select(row => new { row.TradingDate, row.ProviderName, row.Value, row.High, row.Low, row.ObservedAt })
            .ToListAsync(cancellationToken);
        var days = rows
            .GroupBy(row => row.TradingDate)
            .OrderBy(group => group.Key)
            .Select(group => group
                .OrderByDescending(row => row.ProviderName == ProviderSources.TsetmcWebServiceName)
                .ThenByDescending(row => row.ObservedAt)
                .First())
            .ToList();
        var bars = new List<RawDailyBar>(days.Count);
        decimal? previous = null;
        foreach (var day in days)
        {
            var value = day.Value!.Value;
            bars.Add(new RawDailyBar(day.TradingDate, previous, day.High, day.Low, value, value, previous, 0, null));
            previous = value;
        }

        return bars;
    }

    /// <summary>The Feature 187 category on any provider row of the code (a known one first); null without one.</summary>
    private async Task<FundCategory?> FundCategoryAsync(IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken)
    {
        if (fundClassifications is null)
            return null;
        _fundCategories ??= (await fundClassifications.LoadAllAsync(cancellationToken))
            .Where(item => item.Key.TradingInstrumentId is not null)
            .GroupBy(item => item.Key.TradingInstrumentId!.Value)
            .ToDictionary(group => group.Key, group => group.First().Category);
        var categories = instrumentIds.Select(id => _fundCategories.TryGetValue(id, out var category) ? category : (FundCategory?)null).ToList();
        return categories.FirstOrDefault(category => category is not null and not FundCategory.Unknown) ?? categories.FirstOrDefault(category => category is not null);
    }

    private async Task<IReadOnlyList<DateOnly>> MarketDaysAsync(CancellationToken cancellationToken) =>
        await dbContext.DailyIndexSnapshots.AsNoTracking()
            .Select(row => row.TradingDate)
            .Distinct()
            .OrderBy(date => date)
            .ToListAsync(cancellationToken);
}

/// <summary>Feature 199 B5 store: generations of adjusted bars; a superseded generation is never changed.</summary>
public sealed class EfCoreAdjustedBarStore(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider) : IAdjustedBarStore
{
    public async Task<StoredBarGeneration?> GetCurrentAsync(long insCode, CancellationToken cancellationToken)
    {
        var generation = await dbContext.AdjustedBarGenerations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.InsCode == insCode && row.SupersededAt == null, cancellationToken);
        if (generation is null)
            return null;

        var bars = await dbContext.AdjustedDailyBars.AsNoTracking()
            .Where(row => row.InsCode == insCode && row.Generation == generation.Generation)
            .OrderBy(row => row.TradingDate)
            .Select(row => new StoredBarKey(
                row.TradingDate, row.RawOpen, row.RawHigh, row.RawLow, row.RawClose, row.RawLast, row.RawYesterday,
                row.RawVolume, row.Factor, row.VolumeFactor))
            .ToListAsync(cancellationToken);
        return new StoredBarGeneration(generation.Generation, generation.DataVersion, generation.AsOf, bars);
    }

    public async Task AppendAsync(
        long insCode,
        int generation,
        DateOnly asOf,
        IReadOnlyList<AdjustedDailyBar> bars,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.AdjustedBarGenerations
            .SingleAsync(item => item.InsCode == insCode && item.Generation == generation && item.SupersededAt == null, cancellationToken);
        dbContext.AdjustedDailyBars.AddRange(bars.Select(bar => ToRow(insCode, generation, bar)));
        row.Bars += bars.Count;
        row.LastDate = bars.Max(bar => bar.TradingDate) is var last && last > row.LastDate ? last : row.LastDate;
        row.AsOf = asOf;
        row.UpdatedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    public async Task<int> SaveGenerationAsync(
        long insCode,
        string dataVersion,
        DateOnly asOf,
        string? reason,
        IReadOnlyList<AdjustedDailyBar> bars,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var previous = await dbContext.AdjustedBarGenerations
            .Where(row => row.InsCode == insCode)
            .OrderByDescending(row => row.Generation)
            .ToListAsync(cancellationToken);
        foreach (var row in previous.Where(row => row.SupersededAt is null))
            row.SupersededAt = now;
        // The filtered unique index allows one current row; clear the old one before inserting the new one.
        await dbContext.SaveChangesAsync(cancellationToken);

        var generation = previous.Count == 0 ? 1 : previous[0].Generation + 1;
        dbContext.AdjustedBarGenerations.Add(new AdjustedBarGenerationRow
        {
            InsCode = insCode,
            Generation = generation,
            DataVersion = dataVersion,
            AsOf = asOf,
            Bars = bars.Count,
            FirstDate = bars[0].TradingDate,
            LastDate = bars[^1].TradingDate,
            Reason = reason is { Length: > 200 } ? reason[..200] : reason,
            BuiltAt = now,
            UpdatedAt = now
        });
        dbContext.AdjustedDailyBars.AddRange(bars.Select(bar => ToRow(insCode, generation, bar)));
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return generation;
    }

    public async Task<IReadOnlyList<AdjustedDailyBarView>> ReadCurrentAsync(long insCode, int days, CancellationToken cancellationToken)
    {
        var generation = await dbContext.AdjustedBarGenerations.AsNoTracking()
            .Where(row => row.InsCode == insCode && row.SupersededAt == null)
            .Select(row => (int?)row.Generation)
            .SingleOrDefaultAsync(cancellationToken);
        if (generation is null)
            return [];

        var rows = await dbContext.AdjustedDailyBars.AsNoTracking()
            .Where(row => row.InsCode == insCode && row.Generation == generation)
            .OrderByDescending(row => row.TradingDate)
            .Take(Math.Clamp(days, 1, 5000))
            .ToListAsync(cancellationToken);
        return rows
            .OrderBy(row => row.TradingDate)
            .Select(row => new AdjustedDailyBarView(
                row.TradingDate, row.Generation, row.Open, row.High, row.Low, row.Close, row.Last, row.Volume, row.Factor,
                row.RawOpen, row.RawHigh, row.RawLow, row.RawClose, row.RawLast, row.RawVolume,
                ((BarFactFlags)row.FactFlags).ToString(), ((BarDefectFlags)row.DefectFlags).ToString()))
            .ToArray();
    }

    public async Task<AdjustedBarStoreSummary> SummaryAsync(CancellationToken cancellationToken)
    {
        // One small row per generation; aggregated here because SQLite cannot take the maximum of a DateTimeOffset.
        var generationRows = await dbContext.AdjustedBarGenerations.AsNoTracking()
            .Select(row => new { row.SupersededAt, row.Bars, row.UpdatedAt })
            .ToListAsync(cancellationToken);
        var current = generationRows.Where(row => row.SupersededAt is null).ToArray();

        var flagGroups = await (from bar in dbContext.AdjustedDailyBars.AsNoTracking()
                                join generation in dbContext.AdjustedBarGenerations.AsNoTracking()
                                    on new { bar.InsCode, bar.Generation } equals new { generation.InsCode, generation.Generation }
                                where generation.SupersededAt == null
                                group bar by new { bar.FactFlags, bar.DefectFlags } into byFlags
                                select new { byFlags.Key.FactFlags, byFlags.Key.DefectFlags, Count = byFlags.LongCount() })
            .ToListAsync(cancellationToken);

        return new AdjustedBarStoreSummary(
            current.Length,
            current.Sum(row => (long)row.Bars),
            generationRows.Count,
            generationRows.Count - current.Length,
            generationRows.Count == 0 ? null : generationRows.Max(row => row.UpdatedAt),
            Expand<BarDefectFlags>(flagGroups.Select(group => (group.DefectFlags, group.Count))),
            Expand<BarFactFlags>(flagGroups.Select(group => (group.FactFlags, group.Count))));
    }

    private static Dictionary<string, long> Expand<TFlags>(IEnumerable<(int Value, long Count)> groups) where TFlags : struct, Enum
    {
        var result = new Dictionary<string, long>();
        var list = groups.ToArray();
        foreach (var flag in Enum.GetValues<TFlags>().Where(flag => Convert.ToInt32(flag) != 0))
        {
            var bit = Convert.ToInt32(flag);
            result[flag.ToString()] = list.Where(group => (group.Value & bit) != 0).Sum(group => group.Count);
        }

        return result;
    }

    private static AdjustedDailyBarRow ToRow(long insCode, int generation, AdjustedDailyBar bar) => new()
    {
        InsCode = insCode,
        Generation = generation,
        TradingDate = bar.TradingDate,
        RawOpen = bar.Raw.Open,
        RawHigh = bar.Raw.High,
        RawLow = bar.Raw.Low,
        RawClose = bar.Raw.Close,
        RawLast = bar.Raw.Last,
        RawYesterday = bar.Raw.Yesterday,
        RawVolume = bar.Raw.Volume,
        RawTrades = bar.Raw.Trades,
        Factor = bar.Factor,
        VolumeFactor = bar.VolumeFactor,
        Open = bar.Open,
        High = bar.High,
        Low = bar.Low,
        Close = bar.Close,
        Last = bar.Last,
        Volume = bar.Volume,
        FactFlags = (int)bar.Facts,
        DefectFlags = (int)bar.Defects
    };
}
