using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.DataTools;

/// <summary>Where the reader prefers trade rows from when two providers stored the same instrument-day.</summary>
public sealed record DataToolsReadSettings(string PreferredTradeProvider, int CommandTimeoutSeconds = 5);

/// <summary>
/// Caches the market trading calendar (sorted, oldest first) for a short time. A trading day is a
/// <c>MarketCalendarDays</c> row with trades (F199 backfill and the live EOD sync) or, within the last
/// <see cref="EfMarketDataReader.ObservedDays"/> days, a date with at least <see cref="DataToolsOptions.MinimumRowsForTradingDay"/> stored trades.
/// </summary>
public sealed class MarketCalendarCache(TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateOnly[] days = [];
    private DateTimeOffset loadedAt = DateTimeOffset.MinValue;

    public async Task<DateOnly[]> GetAsync(Func<CancellationToken, Task<DateOnly[]>> load, CancellationToken cancellationToken)
    {
        if (timeProvider.GetUtcNow() - loadedAt < Lifetime)
            return days;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (timeProvider.GetUtcNow() - loadedAt >= Lifetime)
            {
                days = await load(cancellationToken);
                loadedAt = timeProvider.GetUtcNow();
            }

            return days;
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>Read-only EF adapter of <see cref="IMarketDataReader"/> (no tracking, short command timeout).</summary>
public sealed class EfMarketDataReader(
    FinancialIngestionDbContext dbContext,
    MarketCalendarCache calendarCache,
    DataToolsOptions options,
    DataToolsReadSettings settings,
    TimeProvider timeProvider) : IMarketDataReader
{
    /// <summary>Calendar days back from today in which trading days are also derived from stored trades.</summary>
    public const int ObservedDays = 420;

    private static readonly string[] IgnoredAdjustmentStatuses =
    [
        nameof(PriceAdjustmentEventStatus.Rejected),
        nameof(PriceAdjustmentEventStatus.Superseded),
        nameof(PriceAdjustmentEventStatus.MissingFromSource)
    ];

    public async Task<IReadOnlyList<DateOnly>> GetTradingDaysAsync(DateOnly onOrBefore, int count, CancellationToken cancellationToken)
    {
        var calendar = await CalendarAsync(cancellationToken);
        var index = UpperIndex(calendar, onOrBefore);
        var result = new List<DateOnly>(Math.Min(count, index + 1));
        for (var i = index; i >= 0 && result.Count < count; i--)
            result.Add(calendar[i]);
        return result;
    }

    public async Task<IReadOnlyList<DateOnly>> GetTradingDaysBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var calendar = await CalendarAsync(cancellationToken);
        return calendar.Where(day => day >= from && day <= to).ToList();
    }

    public async Task<IReadOnlyList<MarketInstrument>> GetInstrumentsAsync(CancellationToken cancellationToken)
    {
        Prepare();
        var optionIds = await dbContext.OptionContracts.AsNoTracking()
            .Select(contract => contract.TradingInstrumentId)
            .ToListAsync(cancellationToken);
        var optionSet = optionIds.ToHashSet();
        var rows = await dbContext.TradingInstruments.AsNoTracking()
            .Select(row => new { row.Id, row.InstrumentCode, row.InstrumentIsin, row.Symbol, row.Name, row.MarketCode, row.InstrumentKind, row.IsActive })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new MarketInstrument(row.Id, row.InstrumentCode, row.InstrumentIsin,
            DataToolText.PersianLetters(row.Symbol), DataToolText.PersianLetters(row.Name),
            row.MarketCode, row.InstrumentKind, row.IsActive, optionSet.Contains(row.Id))).ToList();
    }

    public async Task<IReadOnlyList<DailyBar>> GetBarsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<Guid>? instrumentIds,
        CancellationToken cancellationToken)
    {
        Prepare();
        var query = dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => row.TradingDate >= from && row.TradingDate <= to);
        if (instrumentIds is not null)
            query = query.Where(row => instrumentIds.Contains(row.TradingInstrumentId));
        return Pick(await Project(query).ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<DailyBar>> GetLatestBarsAsync(
        Guid instrumentId,
        DateOnly onOrBefore,
        int count,
        CancellationToken cancellationToken)
    {
        Prepare();
        // Twice the count covers a second provider's duplicates of the same days.
        var rows = await Project(dbContext.DailyInstrumentTrades.AsNoTracking()
                .Where(row => row.TradingInstrumentId == instrumentId && row.TradingDate <= onOrBefore)
                .OrderByDescending(row => row.TradingDate)
                .Take(count * 2))
            .ToListAsync(cancellationToken);
        return Pick(rows).OrderByDescending(bar => bar.Date).Take(count).ToList();
    }

    public async Task<IReadOnlyList<AdjustmentFactorMark>> GetAdjustmentFactorsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<long>? insCodes,
        CancellationToken cancellationToken)
    {
        Prepare();
        // Two steps: the current generation of each instrument first (one row each), then only that generation's bars
        // through the (InsCode, Generation, TradingDate) index. Joining the tables let PostgreSQL read the bars of every
        // generation (each rebuild keeps the old one), which made a 60-day adjusted screen pass the time limit on prod.
        var generations = dbContext.AdjustedBarGenerations.AsNoTracking().Where(row => row.SupersededAt == null);
        if (insCodes is not null)
            generations = generations.Where(row => insCodes.Contains(row.InsCode));
        var current = await generations.Select(row => new { row.InsCode, row.Generation }).ToListAsync(cancellationToken);
        if (current.Count == 0)
            return [];

        var codes = current.Select(row => row.InsCode).ToArray();
        var numbers = current.Select(row => row.Generation).ToArray();
        var rows = await dbContext.Database.SqlQuery<FactorRow>($"""
                SELECT bar."InsCode", bar."TradingDate", bar."Factor"
                FROM unnest({codes}, {numbers}) AS current_generation("InsCode", "Generation")
                JOIN "AdjustedDailyBars" AS bar
                  ON bar."InsCode" = current_generation."InsCode" AND bar."Generation" = current_generation."Generation"
                WHERE bar."TradingDate" >= {from} AND bar."TradingDate" <= {to}
                """)
            .ToListAsync(cancellationToken);
        return rows.Select(row => new AdjustmentFactorMark(row.InsCode, row.TradingDate, row.Factor)).ToArray();
    }

    private sealed record FactorRow(long InsCode, DateOnly TradingDate, decimal Factor);

    public async Task<IReadOnlyList<PriceAdjustmentMark>> GetAdjustmentsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<Guid>? instrumentIds,
        CancellationToken cancellationToken)
    {
        Prepare();
        var rows = await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .Where(row => !IgnoredAdjustmentStatuses.Contains(row.Status))
            .Where(row => (row.ExDate ?? row.SourceDate) >= from && (row.ExDate ?? row.SourceDate) <= to)
            .Select(row => new { row.TradingInstrumentId, row.InsCode, Date = row.ExDate ?? row.SourceDate, row.Factor })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
            return [];

        var unresolved = rows.Where(row => row.TradingInstrumentId is null).Select(row => row.InsCode).Distinct().ToList();
        var byCode = unresolved.Count == 0
            ? new Dictionary<long, Guid[]>()
            : (await dbContext.TradingInstruments.AsNoTracking()
                    .Where(row => unresolved.Contains(row.InstrumentCode))
                    .Select(row => new { row.InstrumentCode, row.Id })
                    .ToListAsync(cancellationToken))
                .GroupBy(row => row.InstrumentCode)
                .ToDictionary(group => group.Key, group => group.Select(row => row.Id).ToArray());

        var marks = new List<PriceAdjustmentMark>();
        foreach (var row in rows)
        {
            IEnumerable<Guid> ids = row.TradingInstrumentId is { } id
                ? [id]
                : byCode.GetValueOrDefault(row.InsCode, []);
            marks.AddRange(ids
                .Where(instrumentId => instrumentIds is null || instrumentIds.Contains(instrumentId))
                .Select(instrumentId => new PriceAdjustmentMark(instrumentId, row.Date, row.Factor)));
        }

        return marks.Distinct().ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(
        IReadOnlyCollection<Guid> instrumentIds,
        CancellationToken cancellationToken)
    {
        if (instrumentIds.Count == 0)
            return new Dictionary<Guid, DateOnly>();
        Prepare();
        return await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => instrumentIds.Contains(row.TradingInstrumentId))
            .GroupBy(row => row.TradingInstrumentId)
            .Select(group => new { group.Key, Last = group.Max(row => row.TradingDate) })
            .ToDictionaryAsync(item => item.Key, item => item.Last, cancellationToken);
    }

    public async Task<IReadOnlyList<TechnicalValueMark>> GetTechnicalValuesAsync(
        IReadOnlyCollection<DateOnly> days,
        IReadOnlyCollection<long>? insCodes,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken)
    {
        var entries = codes.Select(TechnicalMetricCatalog.Find).OfType<TechnicalMetricCatalog.Entry>()
            .DistinctBy(entry => entry.Code).ToList();
        if (days.Count == 0 || entries.Count == 0)
            return [];

        Prepare();
        const string basis = nameof(PriceBasis.Close);
        var marks = new List<TechnicalValueMark>();
        foreach (var group in entries.GroupBy(entry => entry.Weekly))
        {
            var timeframe = group.Key ? nameof(TechnicalTimeframe.Weekly) : nameof(TechnicalTimeframe.Daily);
            var query = dbContext.TechnicalDailySnapshots.AsNoTracking()
                .Where(row => row.Timeframe == timeframe && row.Basis == basis && row.SupersededAt == null && row.Eligible);
            var list = days.ToList();
            if (group.Key)
            {
                // Weekly: each nightly run writes one weekly snapshot per symbol, so read only the newest snapshot date on
                // or before each asked day (a few dates), not every payload of the staleness window.
                var from = days.Min().AddDays(-TechnicalValueSeries.WeeklyStalenessDays);
                var to = days.Max();
                var stored = await query.Where(row => row.TradingDate >= from && row.TradingDate <= to)
                    .Select(row => row.TradingDate).Distinct().ToListAsync(cancellationToken);
                list = days.Select(day => stored.Where(date => date <= day).DefaultIfEmpty().Max())
                    .Where(date => date != default).Distinct().ToList();
                if (list.Count == 0)
                    continue;
            }

            query = query.Where(row => list.Contains(row.TradingDate));

            if (insCodes is not null)
                query = query.Where(row => insCodes.Contains(row.InsCode));
            var rows = await query.Select(row => new { row.InsCode, row.TradingDate, row.PayloadJson }).ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                // A row of an older payload shape gives no values, as the overview and the screen skip it.
                if (TechnicalSnapshotPayload.TryParse(row.PayloadJson) is not { } payload)
                    continue;
                foreach (var entry in group)
                    if (TechnicalMetricSource.Read(entry.Field, payload) is { } value && double.IsFinite(value))
                        marks.Add(new TechnicalValueMark(row.InsCode, entry.Code, row.TradingDate, Math.Round(value, 4)));
            }
        }

        return marks;
    }

    private sealed record TradeRow(
        Guid InstrumentId,
        DateOnly Date,
        string Provider,
        DateTimeOffset InsertedAt,
        decimal Close,
        decimal Last,
        decimal Yesterday,
        decimal? Open,
        decimal? High,
        decimal? Low,
        decimal Volume,
        decimal Value,
        decimal Trades);

    private static IQueryable<TradeRow> Project(IQueryable<DailyInstrumentTradeRow> query) =>
        query.Select(row => new TradeRow(row.TradingInstrumentId, row.TradingDate, row.ProviderName, row.SourceInsertedAt,
            row.ClosingPrice, row.LastTradedPrice, row.PriceYesterday, row.PriceFirst, row.PriceMax, row.PriceMin,
            row.Volume, row.TotalCapital, row.TotalTransactions));

    /// <summary>One bar per instrument-day: the preferred provider first, then the newest insert.</summary>
    private IReadOnlyList<DailyBar> Pick(IEnumerable<TradeRow> rows) =>
        rows.GroupBy(row => (row.InstrumentId, row.Date))
            .Select(group => group
                .OrderBy(row => string.Equals(row.Provider, settings.PreferredTradeProvider, StringComparison.Ordinal) ? 0 : 1)
                .ThenByDescending(row => row.InsertedAt)
                .First())
            .Select(row => new DailyBar(row.InstrumentId, row.Date, row.Close, row.Last, row.Yesterday, row.Open, row.High,
                row.Low, row.Volume, row.Value, row.Trades))
            .ToList();

    private Task<DateOnly[]> CalendarAsync(CancellationToken cancellationToken) =>
        calendarCache.GetAsync(async token =>
        {
            Prepare();
            var known = await dbContext.MarketCalendarDays.AsNoTracking()
                .Where(day => day.HasTrades)
                .Select(day => day.TradingDate)
                .ToListAsync(token);
            // Recent days also come from the trades themselves, so a gap in the calendar table (e.g. live days before
            // the EOD sync started recording them) never hides a trading day a screen can reach (≤ 260 bars).
            var after = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(-ObservedDays);
            var minimum = options.MinimumRowsForTradingDay;
            var observed = await dbContext.DailyInstrumentTrades.AsNoTracking()
                .Where(row => row.TradingDate > after)
                .GroupBy(row => row.TradingDate)
                .Where(group => group.Count() >= minimum)
                .Select(group => group.Key)
                .ToListAsync(token);
            return known.Concat(observed).Distinct().Order().ToArray();
        }, cancellationToken);

    /// <summary>Index of the newest calendar day on or before <paramref name="date"/>; −1 when none.</summary>
    private static int UpperIndex(DateOnly[] calendar, DateOnly date)
    {
        var index = Array.BinarySearch(calendar, date);
        return index >= 0 ? index : ~index - 1;
    }

    private void Prepare() => dbContext.Database.SetCommandTimeout(settings.CommandTimeoutSeconds);
}
