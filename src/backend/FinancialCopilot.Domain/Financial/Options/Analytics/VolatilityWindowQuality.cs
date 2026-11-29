using System;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>One stored trading day of the underlying: its raw close and, when stored, the day's price band.</summary>
public sealed record VolatilityWindowDay(DateOnly TradingDate, decimal RawClose, DailyPriceBand? Band);

/// <summary>
/// Quality of one historical volatility window (design 169 §5.5, Feature 170 requirement 3).
/// </summary>
/// <param name="DaysWithBand">Days of the window whose price band is stored; the limit-hit share is over these days.</param>
/// <param name="LimitHitDays">Days whose close is at or beyond the day's upper or lower limit (a queue truncates the return).</param>
/// <param name="AdjustmentDays">Ex-dates of applied adjustment events inside the window.</param>
/// <param name="HasProvisionalAdjustment">A provisional factor (no stored event yet) falls inside the window.</param>
public sealed record VolatilityWindowQuality(
    int WindowReturns,
    int DaysWithBand,
    int LimitHitDays,
    int AdjustmentDays,
    bool HasProvisionalAdjustment)
{
    /// <summary>Above this share of limit-hit days the window carries a note: HV is likely biased low.</summary>
    public const decimal LimitHitNoteThreshold = 0.20m;

    /// <summary>Limit-hit days ÷ days with a stored band; null when no band is stored for the window.</summary>
    public decimal? LimitHitShare => DaysWithBand == 0 ? null : (decimal)LimitHitDays / DaysWithBand;

    public bool LimitHitAboveThreshold => LimitHitShare is { } share && share > LimitHitNoteThreshold;

    /// <summary>
    /// The quality of the window of the latest <paramref name="windowReturns"/> returns, i.e. the latest
    /// <paramref name="windowReturns"/> + 1 days (fewer when the history is short).
    /// </summary>
    public static VolatilityWindowQuality Of(
        IReadOnlyList<VolatilityWindowDay> daysOldestFirst,
        int windowReturns,
        IReadOnlyCollection<DateOnly> appliedExDates,
        IReadOnlyCollection<DateOnly> provisionalExDates)
    {
        ArgumentNullException.ThrowIfNull(daysOldestFirst);
        ArgumentNullException.ThrowIfNull(appliedExDates);
        ArgumentNullException.ThrowIfNull(provisionalExDates);
        var window = daysOldestFirst.Skip(Math.Max(0, daysOldestFirst.Count - (windowReturns + 1))).ToArray();
        if (window.Length == 0) return new VolatilityWindowQuality(windowReturns, 0, 0, 0, false);

        var withBand = window.Where(day => day.Band is not null).ToArray();
        var limitHit = withBand.Count(day => day.RawClose >= day.Band!.UpperLimit || day.RawClose <= day.Band.LowerLimit);
        // An ex-date inside the window changes a return in it: after the first day, on or before the last.
        var first = window[0].TradingDate;
        var last = window[^1].TradingDate;
        bool Inside(DateOnly exDate) => exDate > first && exDate <= last;
        return new VolatilityWindowQuality(
            windowReturns,
            withBand.Length,
            limitHit,
            appliedExDates.Distinct().Count(Inside),
            provisionalExDates.Any(Inside));
    }
}
