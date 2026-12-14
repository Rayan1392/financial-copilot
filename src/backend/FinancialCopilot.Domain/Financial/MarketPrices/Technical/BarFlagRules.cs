namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>Tunable thresholds of the bar flag rules. All are hypotheses until calibrated (design §12).</summary>
/// <param name="PostHaltMinimumMissedDays">Market trading days an instrument must miss before its next bar is «پس از توقف».</param>
/// <param name="BandTolerancePercent">
/// Percentage points by which a change may fall short of a configured band percent and still count as at the limit
/// (limits are rounded to the price tick).
/// </param>
public sealed record BarFlagSettings(int PostHaltMinimumMissedDays = 5, decimal BandTolerancePercent = 0.15m)
{
    public static readonly BarFlagSettings Default = new();
}

/// <summary>
/// Feature 199 (design §4.2–§4.3): fact and defect flags of one raw bar, as pure functions. Adjustment-related defects
/// (<see cref="BarDefectFlags.VolumeUnadjusted"/>, <see cref="BarDefectFlags.ProvisionalAdjustment"/>) come from
/// <see cref="TechnicalBarBuilder"/>, which knows the events.
/// </summary>
public static class BarFlagRules
{
    public static (BarFactFlags Facts, BarDefectFlags Defects) Evaluate(
        RawDailyBar bar,
        BandOnDay band,
        int missedMarketTradingDays,
        BarFlagSettings settings)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(band);
        ArgumentNullException.ThrowIfNull(settings);

        var facts = BarFactFlags.None;
        var defects = BarDefectFlags.None;

        if (bar.Volume == 0 || bar.Trades == 0)
            facts |= BarFactFlags.ZeroTradeDay;
        if (missedMarketTradingDays >= settings.PostHaltMinimumMissedDays)
            facts |= BarFactFlags.PostHalt;

        if (!bar.HasOhlc)
            defects |= BarDefectFlags.MissingOhlc;
        else if (bar.Close > bar.High || bar.Close < bar.Low)
            defects |= BarDefectFlags.CloseOutsideRange;
        if (bar.Last is null)
            defects |= BarDefectFlags.MissingLast;

        if (!facts.HasFlag(BarFactFlags.ZeroTradeDay))
        {
            switch (AtLimit(bar, band, settings))
            {
                case true:
                    facts |= BarFactFlags.LimitClose;
                    break;
                case null:
                    defects |= BarDefectFlags.LimitUnknown;
                    break;
            }
        }

        return (facts, defects);
    }

    /// <summary>
    /// Whether the session ended at the band limit: true, false, or null when the band of that day is unknown.
    /// The session's end is the last trade (the closing price is a weighted average and can sit below the limit on a
    /// limit day); without a last trade the closing price is used.
    /// <list type="bullet">
    /// <item>Stored band: end price at or beyond the upper or lower limit.</item>
    /// <item>Configured percent only: |end ÷ yesterday − 1| within the tolerance of the percent, and the end is the
    /// day's high (up) or low (down) when those are known — nothing trades beyond a limit.</item>
    /// </list>
    /// </summary>
    public static bool? AtLimit(RawDailyBar bar, BandOnDay band, BarFlagSettings settings)
    {
        var end = bar.Last ?? bar.Close;
        if (band.Stored is { } stored)
            return end >= stored.UpperLimit || end <= stored.LowerLimit;
        if (band.Percent is not { } percent || bar.Yesterday is not { } yesterday)
            return null;

        var changePercent = (end / yesterday - 1) * 100;
        var threshold = percent - settings.BandTolerancePercent;
        if (changePercent >= threshold)
            return bar.High is null || end >= bar.High;
        if (changePercent <= -threshold)
            return bar.Low is null || end <= bar.Low;
        return false;
    }
}
