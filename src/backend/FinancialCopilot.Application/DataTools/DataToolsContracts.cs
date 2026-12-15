using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.DataTools;

/// <summary>Feature 204 settings (section <c>DataTools</c>).</summary>
public sealed class DataToolsOptions
{
    public const string SectionName = "DataTools";

    /// <summary>A date with fewer stored trade rows than this is not treated as a market trading day.</summary>
    public int MinimumRowsForTradingDay { get; set; } = 300;

    public int MaxLength { get; set; } = 1_000;
    public int MaxNodes { get; set; } = 64;
    public int MaxWindow { get; set; } = 250;
    public int MaxLag { get; set; } = 250;
    public int MaxLookbackBars { get; set; } = 260;

    /// <summary>Most rows one screen or market-day page returns.</summary>
    public int MaxRows { get; set; } = 100;

    /// <summary>Most bars one daily-bars call returns.</summary>
    public int MaxBars { get; set; } = 500;

    public FilterLanguageLimits Limits => new(MaxLength, MaxNodes, MaxWindow, MaxLag, MaxLookbackBars);
}

/// <summary>Which data licence a tool's output falls under (design §9).</summary>
public enum DataSourceClass
{
    /// <summary>TSETMC-derived market data.</summary>
    PublicMarket,

    /// <summary>Noavaran Amin data licensed to Sapio (statements, monthly activity, fund portfolios).</summary>
    LicensedNoavaran,

    /// <summary>Computed by Sapio from the above.</summary>
    SapioDerived
}

/// <summary>An instrument as the Data Tools see it.</summary>
public sealed record MarketInstrument(
    Guid Id,
    long InsCode,
    string Isin,
    string Symbol,
    string Name,
    string MarketCode,
    string InstrumentKind,
    bool IsActive,
    bool IsOptionContract);

/// <summary>One stored end-of-day bar, raw (not adjusted). Money in rials.</summary>
public sealed record DailyBar(
    Guid InstrumentId,
    DateOnly Date,
    decimal Close,
    decimal Last,
    decimal YesterdayClose,
    decimal? Open,
    decimal? High,
    decimal? Low,
    decimal Volume,
    decimal Value,
    decimal Trades);

/// <summary>A price adjustment (capital increase, dividend…) of an instrument, by the first day it affects.</summary>
public sealed record PriceAdjustmentMark(Guid InstrumentId, DateOnly EffectiveDate, decimal? Factor);

/// <summary>
/// The stored backward factor of one instrument-day in the current adjusted-bar generation (Feature 199 B5): adjusted
/// price = published price × factor.
/// </summary>
public sealed record AdjustmentFactorMark(long InsCode, DateOnly Date, decimal Factor);

/// <summary>
/// Feature 199 F1: one stored technical snapshot value (<c>TA_*</c> code of <c>TechnicalMetricCatalog</c>) of one
/// instrument, dated by the snapshot's market day. Only current, eligible, close-basis snapshots give values.
/// </summary>
public sealed record TechnicalValueMark(long InsCode, string Code, DateOnly Date, double Value);

/// <summary>Read port over stored market data (Infrastructure implements it; read-only, bounded, with time limits).</summary>
public interface IMarketDataReader
{
    /// <summary>Market trading days on or before <paramref name="onOrBefore"/>, newest first, at most <paramref name="count"/>.</summary>
    Task<IReadOnlyList<DateOnly>> GetTradingDaysAsync(DateOnly onOrBefore, int count, CancellationToken cancellationToken);

    /// <summary>Market trading days in [from, to], oldest first.</summary>
    Task<IReadOnlyList<DateOnly>> GetTradingDaysBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<MarketInstrument>> GetInstrumentsAsync(CancellationToken cancellationToken);

    /// <summary>Bars with dates in [from, to]; all instruments when <paramref name="instrumentIds"/> is null.</summary>
    Task<IReadOnlyList<DailyBar>> GetBarsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<Guid>? instrumentIds,
        CancellationToken cancellationToken);

    /// <summary>The newest <paramref name="count"/> bars of one instrument on or before <paramref name="onOrBefore"/>, newest first.</summary>
    Task<IReadOnlyList<DailyBar>> GetLatestBarsAsync(
        Guid instrumentId,
        DateOnly onOrBefore,
        int count,
        CancellationToken cancellationToken);

    /// <summary>
    /// Backward factors of the current adjusted-bar generation with dates in [from, to]; all instruments when
    /// <paramref name="insCodes"/> is null. An instrument without adjusted bars has no rows.
    /// </summary>
    Task<IReadOnlyList<AdjustmentFactorMark>> GetAdjustmentFactorsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<long>? insCodes,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PriceAdjustmentMark>> GetAdjustmentsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<Guid>? instrumentIds,
        CancellationToken cancellationToken);

    /// <summary>The newest bar date per instrument for the given ids.</summary>
    Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(
        IReadOnlyCollection<Guid> instrumentIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Feature 199 F1: technical snapshot values of <paramref name="codes"/>. Daily codes come only from snapshots dated
    /// on one of <paramref name="days"/>; weekly codes (<c>_W</c>) from weekly snapshots dated up to
    /// <see cref="TechnicalValueSeries.WeeklyStalenessDays"/> before the oldest day, so each day can take the newest one on
    /// or before it. All instruments when <paramref name="insCodes"/> is null. A reader without snapshots returns none.
    /// </summary>
    Task<IReadOnlyList<TechnicalValueMark>> GetTechnicalValuesAsync(
        IReadOnlyCollection<DateOnly> days,
        IReadOnlyCollection<long>? insCodes,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TechnicalValueMark>>([]);
}

/// <summary>A tool failure the caller can act on (bad input, nothing found); not an infrastructure error.</summary>
public sealed record DataToolError(string Code, string Message, int? Position = null);

public sealed record MoneyUnits(string Money = "IRR", string Note = "All money values are rials (ریال). 1 toman = 10 rials.");
