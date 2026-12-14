namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>Families of consumers that need the same bar fields (design §4.3).</summary>
public enum IndicatorFamily
{
    /// <summary>SMA, EMA, Hull, MACD, Momentum, RSI, Stoch RSI, price × MA crosses.</summary>
    CloseBased,

    /// <summary>Stochastic, CCI, Williams %R, ADX, AO, BBP, UO, ATR, Supertrend, Ichimoku, pivots.</summary>
    HighLowClose,

    /// <summary>VWMA, OBV, RVOL, volume confirmations.</summary>
    Volume,

    /// <summary>MFI: volume and high/low/close.</summary>
    MoneyFlow,

    /// <summary>Swings, trend lines, zones, patterns.</summary>
    Structure,

    /// <summary>A breakout confirmed on the last price.</summary>
    LastConfirmation
}

[Flags]
public enum BarField
{
    None = 0,
    Close = 1 << 0,
    HighLow = 1 << 1,
    Volume = 1 << 2,
    Last = 1 << 3
}

public enum DataValidity
{
    Ok,
    Degraded,
    Unreliable
}

/// <param name="InvalidatingDefects">Defects that make a bar unusable for this family.</param>
public sealed record IndicatorDataRequirement(IndicatorFamily Family, BarField Fields, BarDefectFlags InvalidatingDefects);

/// <summary>How many unusable bars a consumer may skip in its window (hypotheses, config; design §4.3).</summary>
/// <param name="OkMaxDefectiveBars">At most this many: ok.</param>
/// <param name="DegradedMaxDefectiveBars">At most this many (or <paramref name="DegradedMaxShare"/> of the window, whichever is larger): degraded; more: unreliable.</param>
public sealed record DefectTolerance(int OkMaxDefectiveBars = 0, int DegradedMaxDefectiveBars = 1, decimal DegradedMaxShare = 0.02m)
{
    public static readonly DefectTolerance Default = new();
}

public sealed record DataValidityResult(DataValidity Validity, int DefectiveBars, int WindowBars, BarDefectFlags Reasons);

/// <summary>
/// Feature 199 B7: which bar fields each consumer family needs and which defects invalidate it. Fact flags
/// (<see cref="BarFactFlags"/>) never reduce validity: a limit close is the market, not missing data.
/// </summary>
public static class IndicatorDataRequirements
{
    private const BarDefectFlags HighLowDefects = BarDefectFlags.MissingOhlc | BarDefectFlags.CloseOutsideRange;

    public static readonly IReadOnlyDictionary<IndicatorFamily, IndicatorDataRequirement> All =
        new Dictionary<IndicatorFamily, IndicatorDataRequirement>
        {
            [IndicatorFamily.CloseBased] = new(IndicatorFamily.CloseBased, BarField.Close, BarDefectFlags.None),
            [IndicatorFamily.HighLowClose] = new(IndicatorFamily.HighLowClose, BarField.Close | BarField.HighLow, HighLowDefects),
            [IndicatorFamily.Volume] = new(IndicatorFamily.Volume, BarField.Close | BarField.Volume, BarDefectFlags.VolumeUnadjusted),
            [IndicatorFamily.MoneyFlow] = new(IndicatorFamily.MoneyFlow, BarField.Close | BarField.HighLow | BarField.Volume,
                HighLowDefects | BarDefectFlags.VolumeUnadjusted),
            [IndicatorFamily.Structure] = new(IndicatorFamily.Structure, BarField.Close | BarField.HighLow, BarDefectFlags.MissingOhlc),
            [IndicatorFamily.LastConfirmation] = new(IndicatorFamily.LastConfirmation, BarField.Close | BarField.Last, BarDefectFlags.MissingLast)
        };

    /// <summary>
    /// Validity of one value computed over <paramref name="window"/> (the bars it used). A provisional factor only
    /// matters when it splits the window (some bars under it, some not); a window wholly under it is scaled evenly.
    /// </summary>
    public static DataValidityResult Evaluate(
        IndicatorFamily family,
        IReadOnlyList<BarDefectFlags> window,
        DefectTolerance tolerance)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(tolerance);
        var requirement = All[family];

        var defective = 0;
        var reasons = BarDefectFlags.None;
        foreach (var flags in window)
        {
            var hit = flags & requirement.InvalidatingDefects;
            if (hit == BarDefectFlags.None)
                continue;
            defective++;
            reasons |= hit;
        }

        var provisional = window.Count(flags => flags.HasFlag(BarDefectFlags.ProvisionalAdjustment));
        if (provisional > 0 && provisional < window.Count)
            return new DataValidityResult(DataValidity.Unreliable, defective, window.Count, reasons | BarDefectFlags.ProvisionalAdjustment);

        var degradedLimit = Math.Max(tolerance.DegradedMaxDefectiveBars, (int)Math.Floor(tolerance.DegradedMaxShare * window.Count));
        var validity = defective <= tolerance.OkMaxDefectiveBars
            ? DataValidity.Ok
            : defective <= degradedLimit ? DataValidity.Degraded : DataValidity.Unreliable;
        return new DataValidityResult(validity, defective, window.Count, reasons);
    }
}
