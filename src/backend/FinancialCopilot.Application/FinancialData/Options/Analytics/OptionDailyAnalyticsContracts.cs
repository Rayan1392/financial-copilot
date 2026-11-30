using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>How a daily snapshot row was computed (Feature 172).</summary>
public enum OptionSnapshotSource
{
    /// <summary>After the end-of-day sync, from the Feature 170 price basis and the order book of that moment.</summary>
    EndOfDay,

    /// <summary>Later, from the day's closing prices: no order book of that day exists (OQ-211).</summary>
    Backfill
}

/// <summary>
/// The figures of one contract on one trading date (Feature 172), as stored: the rounded figures of the Feature 170
/// answer. A missing figure is null with its reason code where the calculator gives one, never zero.
/// </summary>
/// <param name="PriceBasisKind"><c>mid</c>, <c>last_trade</c>, <c>close</c> or <c>none</c>.</param>
/// <param name="EffectiveLeverage">At the market price basis; null without one.</param>
public sealed record OptionDailySnapshot(
    Guid ContractInstrumentId,
    Guid UnderlyingInstrumentId,
    DateOnly TradingDate,
    OptionSide Side,
    decimal StrikePrice,
    int ContractSize,
    DateOnly ExpiryDate,
    decimal UnderlyingPrice,
    string PriceBasisKind,
    decimal? Price,
    decimal? Bid,
    decimal? Ask,
    decimal? RelativeSpread,
    long? BidDepth,
    long? AskDepth,
    long? OpenInterest,
    decimal? Volume,
    decimal? TradeValue,
    decimal? TheoreticalValue,
    string? TheoreticalMissing,
    decimal? DifferenceFromMarket,
    decimal? ImpliedVolatility,
    string? ImpliedVolatilityMissing,
    decimal? ImpliedVolatilityBid,
    decimal? ImpliedVolatilityAsk,
    decimal? HistoricalVolatility30,
    decimal? HistoricalVolatility60,
    decimal? HistoricalVolatility90,
    decimal? Delta,
    decimal? Gamma,
    decimal? ThetaPerDay,
    decimal? VegaPerPoint,
    decimal? RhoPerPoint,
    string? GreeksMissing,
    decimal? EffectiveLeverage,
    decimal? RiskFreeRate,
    DateOnly? RiskFreeEffectiveFrom,
    IReadOnlyList<string> Flags,
    int ModelVersion,
    OptionSnapshotSource Source);

public sealed record OptionSnapshotWriteResult(int Inserted, int Updated, int Unchanged)
{
    public static readonly OptionSnapshotWriteResult None = new(0, 0, 0);

    public OptionSnapshotWriteResult Plus(OptionSnapshotWriteResult other) =>
        new(Inserted + other.Inserted, Updated + other.Updated, Unchanged + other.Unchanged);
}

/// <summary>A stored snapshot row with the symbols the screener shows.</summary>
public sealed record OptionScreenSnapshotRow(OptionDailySnapshot Snapshot, string ContractSymbol, string UnderlyingSymbol, DateTimeOffset ComputedAt);

/// <summary>The current level-1 book and open interest of one contract (latest sync, not the snapshot's).</summary>
public sealed record OptionCurrentBook(decimal? Bid, long? BidDepth, decimal? Ask, long? AskDepth, long OpenInterest);

/// <summary>Everything one screen reads: the rows of the latest end-of-day snapshot and the current books.</summary>
/// <param name="OrderBookObservedAt">Completion time of the last successful order-book sync; null when none has run.</param>
/// <param name="OpenInterestObservedAt">Latest open-interest observation among the contracts.</param>
public sealed record OptionScreenSource(
    DateOnly SnapshotDate,
    IReadOnlyList<OptionScreenSnapshotRow> Rows,
    IReadOnlyDictionary<Guid, OptionCurrentBook> Books,
    DateTimeOffset? OrderBookObservedAt,
    DateTimeOffset? OpenInterestObservedAt);

/// <summary>The implied volatility observations of one underlying inside its snapshot window.</summary>
/// <param name="WindowFrom">First snapshot trading date of the window; null when the underlying has no snapshot.</param>
public sealed record OptionImpliedVolatilityWindow(
    DateOnly? WindowFrom,
    DateOnly? WindowTo,
    IReadOnlyList<(OptionSide Side, FinancialCopilot.Domain.Financial.Options.Analytics.ImpliedVolatilityObservation Observation)> Observations);

/// <summary>Stores and reads the daily option analytics snapshot (Feature 172).</summary>
public interface IOptionDailyAnalyticsStore
{
    /// <summary>
    /// Writes end-of-day rows: a missing row is inserted, a row whose figures changed is updated (also a backfilled
    /// row of the same date), an unchanged row is left alone. One transaction per call.
    /// </summary>
    Task<OptionSnapshotWriteResult> SaveEndOfDayAsync(
        IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken);

    /// <summary>Inserts only the rows whose (contract, date) has no row yet; existing rows are never changed.</summary>
    Task<OptionSnapshotWriteResult> InsertMissingAsync(
        IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken);

    /// <summary>Of the given (contract, date) pairs, how many have no stored row (the dry run's count).</summary>
    Task<int> CountMissingAsync(IReadOnlyCollection<(Guid ContractInstrumentId, DateOnly TradingDate)> keys, CancellationToken cancellationToken);

    Task<DateOnly?> GetLatestEndOfDayDateAsync(CancellationToken cancellationToken);

    Task<DateOnly?> GetEarliestEndOfDayDateAsync(CancellationToken cancellationToken);

    /// <summary>The latest end-of-day snapshot with current books; null when no end-of-day snapshot exists.</summary>
    Task<OptionScreenSource?> ReadScreenSourceAsync(string? underlyingSymbol, CancellationToken cancellationToken);

    /// <summary>
    /// Rows with an implied volatility of one underlying over its last <paramref name="windowTradingDays"/> snapshot
    /// dates, already limited to contracts that can carry the day's value.
    /// </summary>
    Task<OptionImpliedVolatilityWindow> ReadImpliedVolatilityWindowAsync(
        string underlyingSymbol, int windowTradingDays, CancellationToken cancellationToken);

    /// <summary>Deletes at most <paramref name="maximumRows"/> rows dated before <paramref name="before"/>.</summary>
    Task<int> DeleteOlderThanAsync(DateOnly before, int maximumRows, CancellationToken cancellationToken);
}

/// <summary>One stored daily trade of an instrument.</summary>
public sealed record OptionDailyTrade(decimal ClosingPrice, decimal Volume, decimal TradeValue);

/// <summary>A stored contract that traded on a past date, with that day's trade.</summary>
/// <param name="LastTermChangeAt">Latest logged change of its strike, size or expiry; null when none was logged.</param>
public sealed record OptionHistoricalContract(
    Guid InstrumentId,
    string Symbol,
    OptionSide Side,
    decimal StrikePrice,
    int ContractSize,
    DateOnly ExpiryDate,
    DateOnly BeginDate,
    OptionDailyTrade Trade,
    DateTimeOffset? LastTermChangeAt);

/// <summary>An underlying and its stored contracts that traded on one past date.</summary>
/// <param name="UnderlyingTrade">The underlying's own daily trade of that date; null when it did not trade.</param>
public sealed record OptionHistoricalUnderlying(
    Guid UnderlyingInstrumentId,
    string UnderlyingSymbol,
    string UnderlyingIsin,
    OptionDailyTrade? UnderlyingTrade,
    IReadOnlyList<OptionHistoricalContract> Contracts);

/// <summary>Stored market history the snapshot job and the backfill read (Feature 172). Read-only.</summary>
public interface IOptionAnalyticsHistoryReader
{
    /// <summary>The latest trading date among the latest quotes of underlyings that have unexpired contracts.</summary>
    Task<DateOnly?> GetLatestUnderlyingTradingDateAsync(CancellationToken cancellationToken);

    /// <summary>The stored daily trade of each instrument on a date; an instrument without one is absent.</summary>
    Task<IReadOnlyDictionary<Guid, OptionDailyTrade>> GetDailyTradesAsync(
        IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken);

    /// <summary>Dates between the bounds (inclusive) on which at least one stored contract traded, oldest first.</summary>
    Task<IReadOnlyList<DateOnly>> ListOptionTradingDatesAsync(DateOnly? from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Stored contracts that traded on <paramref name="tradingDate"/> and were listed then, grouped by underlying
    /// (ordered by symbol), optionally of one underlying.
    /// </summary>
    Task<IReadOnlyList<OptionHistoricalUnderlying>> GetTradedContractsAsync(
        DateOnly tradingDate, string? underlyingSymbol, CancellationToken cancellationToken);

    /// <summary>The earliest governed risk-free rate; null when the history is empty.</summary>
    Task<RiskFreeRate?> GetFirstRiskFreeRateAsync(CancellationToken cancellationToken);
}

// ── Snapshot job ─────────────────────────────────────────────────────────────

/// <summary>An underlying whose batch failed; the others were still processed.</summary>
public sealed record OptionSnapshotFailure(string UnderlyingSymbol, string Error);

/// <param name="TradingDate">Null when no market data is stored yet.</param>
/// <param name="UnderlyingsSkipped">Underlyings without a price of the trading date or without a listed contract.</param>
/// <param name="ImpliedVolatilityMissing">Rows without an implied volatility (no market price, or no solution).</param>
/// <param name="RowsExpired">Rows deleted by the retention cleanup of this run.</param>
public sealed record OptionSnapshotRunResult(
    DateOnly? TradingDate,
    OptionSnapshotSource Source,
    int Underlyings,
    int UnderlyingsSkipped,
    int UnderlyingsFailed,
    int Contracts,
    int Inserted,
    int Updated,
    int Unchanged,
    int ImpliedVolatilityMissing,
    int RowsExpired,
    TimeSpan Duration)
{
    /// <summary>The first failures, for the log and the admin response (bounded).</summary>
    public IReadOnlyList<OptionSnapshotFailure> Failures { get; init; } = [];

    public static OptionSnapshotRunResult Empty(DateOnly? tradingDate, OptionSnapshotSource source, TimeSpan duration) =>
        new(tradingDate, source, 0, 0, 0, 0, 0, 0, 0, 0, 0, duration);
}

public interface IOptionDailyAnalyticsSnapshotUseCase
{
    /// <summary>
    /// Computes the snapshot of <paramref name="tradingDate"/>, or of the latest trading date when null. The latest
    /// date is an end-of-day run; an earlier date only inserts missing rows from that day's closing prices.
    /// </summary>
    Task<OptionSnapshotRunResult> ExecuteAsync(DateOnly? tradingDate, CancellationToken cancellationToken);
}

// ── Backfill ─────────────────────────────────────────────────────────────────

/// <param name="From">First date; null starts at the first stored option daily trade.</param>
/// <param name="To">Last date; null ends the day before the first end-of-day snapshot (or yesterday when there is none).</param>
/// <param name="DryRun">Compute and report, write nothing.</param>
/// <param name="MaximumDates">Trading dates handled by this call (bounded work); the result names the next date.</param>
public sealed record OptionSnapshotBackfillRequest(
    DateOnly? From = null,
    DateOnly? To = null,
    string? UnderlyingSymbol = null,
    bool DryRun = true,
    int MaximumDates = OptionSnapshotBackfillRequest.DefaultMaximumDates)
{
    public const int DefaultMaximumDates = 10;
    public const int MaximumDatesLimit = 60;
}

/// <summary>What the backfill found for one underlying across the handled dates.</summary>
/// <param name="DaysWithRows">Dates with at least one computed row.</param>
/// <param name="DaysWithCallSeriesValue">Dates that give the call implied volatility series a value (OQ-221).</param>
/// <param name="DaysSkippedForAdjustment">Dates before a price adjustment or term change, whose strike is not known (OQ-220).</param>
public sealed record OptionSnapshotBackfillUnderlying(
    string UnderlyingSymbol,
    int DaysWithRows,
    int DaysWithCallSeriesValue,
    int DaysWithPutSeriesValue,
    int Rows,
    int DaysSkippedForAdjustment,
    int DaysWithoutUnderlyingPrice);

/// <param name="NextFrom">The first date this call did not handle; null when the range is finished.</param>
public sealed record OptionSnapshotBackfillResult(
    bool DryRun,
    DateOnly? From,
    DateOnly? To,
    int DatesHandled,
    DateOnly? NextFrom,
    int RowsComputed,
    int RowsMissing,
    int Inserted,
    int UnderlyingsFailed,
    IReadOnlyList<OptionSnapshotBackfillUnderlying> Underlyings,
    TimeSpan Duration)
{
    public IReadOnlyList<OptionSnapshotFailure> Failures { get; init; } = [];
}

public interface IOptionDailyAnalyticsBackfillUseCase
{
    Task<OptionSnapshotBackfillResult> ExecuteAsync(OptionSnapshotBackfillRequest request, CancellationToken cancellationToken);
}
