using System;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>One contract's implied volatility in the daily snapshot of one trading date (Feature 172).</summary>
/// <param name="Backfilled">The snapshot row was computed from the day's closing prices, not from the order book.</param>
public sealed record ImpliedVolatilityObservation(
    DateOnly TradingDate,
    DateOnly ExpiryDate,
    decimal StrikePrice,
    decimal UnderlyingPrice,
    decimal ImpliedVolatility,
    string ContractSymbol,
    bool Backfilled);

/// <summary>The series value of one trading date and the contract it came from.</summary>
public sealed record DailyImpliedVolatility(
    DateOnly TradingDate,
    decimal ImpliedVolatility,
    string ContractSymbol,
    DateOnly ExpiryDate,
    decimal StrikePrice,
    bool Backfilled);

/// <summary>Why IV rank or percentile has no figure. A missing figure is never shown as zero.</summary>
public enum ImpliedVolatilityHistoryGap
{
    None,

    /// <summary>The window has no value at all.</summary>
    NoHistory,

    /// <summary>Fewer values than <see cref="ImpliedVolatilityHistory.MinimumObservations"/> (OQ-212).</summary>
    InsufficientHistory,

    /// <summary>Every value of the window is the same: the range has no width, so a rank is undefined.</summary>
    FlatRange
}

/// <summary>
/// Today's implied volatility of an underlying against its own past (Feature 172; OQ-212, OQ-221).
/// </summary>
/// <param name="Latest">The most recent value of the window; null when the window has none.</param>
/// <param name="Rank">(latest − min) ÷ (max − min), 0–1.</param>
/// <param name="Percentile">Share of the window's values strictly below the latest one, 0–1.</param>
/// <param name="WindowFrom">First snapshot trading date of the window.</param>
/// <param name="WindowTo">Last snapshot trading date of the window.</param>
/// <param name="BackfilledThrough">Latest date whose value was computed from closing prices; null when none was.</param>
public sealed record ImpliedVolatilityHistorySummary(
    DailyImpliedVolatility? Latest,
    decimal? Minimum,
    decimal? Maximum,
    decimal? Rank,
    ImpliedVolatilityHistoryGap RankGap,
    decimal? Percentile,
    ImpliedVolatilityHistoryGap PercentileGap,
    int Observations,
    DateOnly? WindowFrom,
    DateOnly? WindowTo,
    int BackfilledObservations,
    DateOnly? BackfilledThrough);

/// <summary>
/// Builds the daily implied volatility series of one underlying and side from snapshot rows, and ranks the latest
/// value inside its window. Calls and puts are kept apart by the caller: they can carry different volatilities and
/// one is never corrected with the other. Pure and deterministic.
/// </summary>
public static class ImpliedVolatilityHistory
{
    /// <summary>The series contract's expiry is at least this many calendar days after the trading date (OQ-221).</summary>
    public const int MinimumDaysToExpiry = 14;

    /// <summary>The series contract's strike is within this share of the underlying price (OQ-221).</summary>
    public const decimal MaximumStrikeDistance = 0.10m;

    /// <summary>Snapshot trading days in the window (OQ-212).</summary>
    public const int WindowTradingDays = 240;

    /// <summary>Values needed before rank and percentile are shown (OQ-212).</summary>
    public const int MinimumObservations = 60;

    /// <summary>A contract can carry the day's value: enough days left and a strike near the price.</summary>
    public static bool IsEligible(DateOnly tradingDate, DateOnly expiryDate, decimal strikePrice, decimal underlyingPrice) =>
        underlyingPrice > 0 && strikePrice > 0 &&
        expiryDate.DayNumber - tradingDate.DayNumber >= MinimumDaysToExpiry &&
        Math.Abs(strikePrice - underlyingPrice) <= MaximumStrikeDistance * underlyingPrice;

    /// <summary>
    /// One value per trading date, oldest first: among the eligible contracts that have an implied volatility, the
    /// nearest expiry, then the strike nearest the underlying price; on a tie the lower strike, then the symbol, so
    /// the choice is stable. A date without such a contract has no value.
    /// </summary>
    public static IReadOnlyList<DailyImpliedVolatility> DailySeries(IEnumerable<ImpliedVolatilityObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        return observations
            .Where(item => item.ImpliedVolatility > 0 &&
                           IsEligible(item.TradingDate, item.ExpiryDate, item.StrikePrice, item.UnderlyingPrice))
            .GroupBy(item => item.TradingDate)
            .OrderBy(group => group.Key)
            .Select(group => group
                .OrderBy(item => item.ExpiryDate)
                .ThenBy(item => Math.Abs(item.StrikePrice - item.UnderlyingPrice))
                .ThenBy(item => item.StrikePrice)
                .ThenBy(item => item.ContractSymbol, StringComparer.Ordinal)
                .First())
            .Select(item => new DailyImpliedVolatility(
                item.TradingDate, item.ImpliedVolatility, item.ContractSymbol, item.ExpiryDate, item.StrikePrice, item.Backfilled))
            .ToArray();
    }

    /// <summary>
    /// Ranks the latest value of <paramref name="series"/> (oldest first, at most one value per date, all inside the
    /// window). The window's dates are those of the snapshot, which may be wider than the dates that have a value.
    /// </summary>
    public static ImpliedVolatilityHistorySummary Summarize(
        IReadOnlyList<DailyImpliedVolatility> series, DateOnly? windowFrom, DateOnly? windowTo)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Count == 0)
            return new ImpliedVolatilityHistorySummary(
                null, null, null, null, ImpliedVolatilityHistoryGap.NoHistory, null, ImpliedVolatilityHistoryGap.NoHistory,
                0, windowFrom, windowTo, 0, null);

        var latest = series[^1];
        var minimum = series.Min(item => item.ImpliedVolatility);
        var maximum = series.Max(item => item.ImpliedVolatility);
        var backfilled = series.Where(item => item.Backfilled).ToArray();
        var enough = series.Count >= MinimumObservations;

        decimal? rank = null;
        var rankGap = ImpliedVolatilityHistoryGap.InsufficientHistory;
        decimal? percentile = null;
        var percentileGap = ImpliedVolatilityHistoryGap.InsufficientHistory;
        if (enough)
        {
            percentile = (decimal)series.Count(item => item.ImpliedVolatility < latest.ImpliedVolatility) / series.Count;
            percentileGap = ImpliedVolatilityHistoryGap.None;
            if (maximum > minimum)
            {
                rank = (latest.ImpliedVolatility - minimum) / (maximum - minimum);
                rankGap = ImpliedVolatilityHistoryGap.None;
            }
            else
            {
                rankGap = ImpliedVolatilityHistoryGap.FlatRange;
            }
        }

        return new ImpliedVolatilityHistorySummary(
            latest,
            minimum,
            maximum,
            rank,
            rankGap,
            percentile,
            percentileGap,
            series.Count,
            windowFrom,
            windowTo,
            backfilled.Length,
            backfilled.Length == 0 ? null : backfilled.Max(item => item.TradingDate));
    }
}
