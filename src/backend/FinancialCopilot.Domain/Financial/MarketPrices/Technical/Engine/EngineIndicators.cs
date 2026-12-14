namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

/// <summary>An engine indicator's value on the evaluated bar with its data state (design §5.2; never in the rating).</summary>
public sealed record IndicatorValue(string Name, double? Value, VoteState State)
{
    public bool HasValue => Value is not null && State is VoteState.Ok or VoteState.Degraded or VoteState.Converging;
}

/// <param name="Atr">ATR 14 in price units.</param>
/// <param name="AtrPercent">ATR 14 as a percent of the close.</param>
/// <param name="Mfi">Money Flow Index 14.</param>
/// <param name="Obv">On-Balance Volume (cumulative from the first bar; only its direction is meaningful).</param>
/// <param name="ObvSlope20">OBV now minus OBV 20 bars ago (sign = direction).</param>
/// <param name="BollingerMiddle">SMA 20.</param>
/// <param name="BollingerBandwidthPercent">(upper − lower) / middle × 100 (squeeze measure).</param>
/// <param name="Rvol">Volume ÷ median volume of the 20 previous bars.</param>
/// <param name="SupertrendDirection">+1 up (price above the line), −1 down.</param>
/// <param name="SupertrendSince">First bar of the current Supertrend direction.</param>
public sealed record EngineIndicatorSet(
    DateOnly AsOf,
    IndicatorValue Atr,
    IndicatorValue AtrPercent,
    IndicatorValue Mfi,
    IndicatorValue Obv,
    IndicatorValue ObvSlope20,
    IndicatorValue BollingerMiddle,
    IndicatorValue BollingerUpper,
    IndicatorValue BollingerLower,
    IndicatorValue BollingerBandwidthPercent,
    IndicatorValue Rvol,
    IndicatorValue Supertrend,
    IndicatorValue SupertrendDirection,
    DateOnly? SupertrendSince);

/// <summary>Feature 199 phase 1 A3: ATR 14, MFI 14, OBV, Bollinger 20/2, RVOL (20), Supertrend 10/3.</summary>
public static class EngineIndicators
{
    public static EngineIndicatorSet Evaluate(TechnicalSeries series, RatingSettings? settings = null, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        settings ??= RatingSettings.Default;
        var at = index ?? series.Count - 1;
        var close = Ta.Of(series.Close);

        var atr = Ta.Rma(Ta.TrueRange(series.High, series.Low, series.Close), 14);
        var atrState = State(series, settings, at, IndicatorFamily.HighLowClose, 14, atr[at] is not null, 28);

        var mfi = MoneyFlowIndex(series, 14);
        var obv = OnBalanceVolume(series);
        var obvSlope = Ta.Change(obv, 20);

        var middle = Ta.Sma(close, 20);
        var deviation = Ta.Stdev(close, 20);
        double? upper = middle[at] + 2 * deviation[at];
        double? lower = middle[at] - 2 * deviation[at];
        var bbState = State(series, settings, at, IndicatorFamily.CloseBased, 20, middle[at] is not null, 0);
        double? bandwidth = middle[at] is { } mid && mid != 0 ? (upper - lower) / mid * 100 : null;

        var rvol = RelativeVolume(series, 20, at);
        var (line, direction, since) = Supertrend(series, 10, 3, at);
        var stState = State(series, settings, at, IndicatorFamily.HighLowClose, 10, line is not null, 20);

        var volumeFamily = State(series, settings, at, IndicatorFamily.Volume, 20, true, 0);
        return new EngineIndicatorSet(
            series.Dates[at],
            new("ATR14", atr[at], atrState),
            new("ATR14Percent", atr[at] is { } value ? value / series.Close[at] * 100 : null, atrState),
            new("MFI14", mfi[at], State(series, settings, at, IndicatorFamily.MoneyFlow, 15, mfi[at] is not null, 0)),
            new("OBV", obv[at], volumeFamily),
            new("OBVSlope20", obvSlope[at], State(series, settings, at, IndicatorFamily.Volume, 21, obvSlope[at] is not null, 0)),
            new("BB20Middle", middle[at], bbState),
            new("BB20Upper", upper, bbState),
            new("BB20Lower", lower, bbState),
            new("BB20BandwidthPercent", bandwidth, bbState),
            new("RVOL20", rvol, State(series, settings, at, IndicatorFamily.Volume, 21, rvol is not null, 0)),
            new("Supertrend10-3", line, stState),
            new("Supertrend10-3Direction", direction, stState),
            since);
    }

    public static double?[] MoneyFlowIndex(TechnicalSeries series, int length)
    {
        var count = series.Count;
        var positive = new double?[count];
        var negative = new double?[count];
        for (var i = 1; i < count; i++)
        {
            var typical = (series.High[i] + series.Low[i] + series.Close[i]) / 3;
            var previous = (series.High[i - 1] + series.Low[i - 1] + series.Close[i - 1]) / 3;
            var flow = typical * series.Volume[i];
            positive[i] = typical > previous ? flow : 0;
            negative[i] = typical < previous ? flow : 0;
        }

        var up = Ta.Sma(positive, length);
        var down = Ta.Sma(negative, length);
        return Ta.Combine(up, down, (gain, loss) => loss == 0 ? 100 : gain == 0 ? 0 : 100 - 100 / (1 + gain / loss));
    }

    public static double?[] OnBalanceVolume(TechnicalSeries series)
    {
        var result = new double?[series.Count];
        double total = 0;
        for (var i = 0; i < series.Count; i++)
        {
            if (i > 0)
                total += Math.Sign(series.Close[i] - series.Close[i - 1]) * series.Volume[i];
            result[i] = total;
        }

        return result;
    }

    /// <summary>Volume ÷ median of the <paramref name="length"/> bars before <paramref name="at"/> (design §5.2); null when the median is 0.</summary>
    public static double? RelativeVolume(TechnicalSeries series, int length, int at)
    {
        if (at < length)
            return null;
        var window = Enumerable.Range(at - length, length).Select(i => series.Volume[i]).Order().ToList();
        var median = length % 2 == 1 ? window[length / 2] : (window[length / 2 - 1] + window[length / 2]) / 2;
        return median == 0 ? null : series.Volume[at] / median;
    }

    /// <summary>Pine <c>ta.supertrend(factor, atrPeriod)</c>: the line, its direction (+1 up) and the first bar of that direction.</summary>
    public static (double? Line, double? Direction, DateOnly? Since) Supertrend(TechnicalSeries series, int atrPeriod, double factor, int at)
    {
        var atr = Ta.Rma(Ta.TrueRange(series.High, series.Low, series.Close), atrPeriod);
        double? upperPrev = null, lowerPrev = null, linePrev = null;
        var directionPrev = 0;
        int? since = null;
        double? line = null;
        var direction = 0;
        for (var i = 0; i <= at; i++)
        {
            if (atr[i] is not { } range)
                continue;
            var median = (series.High[i] + series.Low[i]) / 2;
            var upper = median + factor * range;
            var lower = median - factor * range;
            var previousClose = i > 0 ? series.Close[i - 1] : series.Close[i];
            if (lowerPrev is { } lp && !(lower > lp || previousClose < lp))
                lower = lp;
            if (upperPrev is { } up && !(upper < up || previousClose > up))
                upper = up;

            if (linePrev is null)
                direction = 1; // Pine starts in the "down" state (+1 in Pine's sign; up here means price above)
            else if (linePrev == upperPrev)
                direction = series.Close[i] > upper ? -1 : 1;
            else
                direction = series.Close[i] < lower ? 1 : -1;

            // Pine: direction −1 = uptrend (line = lower band), +1 = downtrend (line = upper band).
            line = direction == -1 ? lower : upper;
            if (direction != directionPrev)
                since = i;
            directionPrev = direction;
            upperPrev = upper;
            lowerPrev = lower;
            linePrev = line;
        }

        return line is null ? (null, null, null) : (line, -direction, since is { } first ? series.Dates[first] : null);
    }

    private static VoteState State(TechnicalSeries series, RatingSettings settings, int at, IndicatorFamily family, int window, bool hasValue, int convergedAfter)
    {
        if (family is IndicatorFamily.Volume or IndicatorFamily.MoneyFlow && !series.HasVolume)
            return VoteState.NotApplicable;
        if (!hasValue)
            return VoteState.WarmUp;
        var first = Math.Max(0, at - window + 1);
        var defects = Enumerable.Range(first, at - first + 1).Select(i => series.Defects[i]).ToList();
        return IndicatorDataRequirements.Evaluate(family, defects, settings.DefectTolerance).Validity switch
        {
            DataValidity.Unreliable => VoteState.Unreliable,
            DataValidity.Degraded => VoteState.Degraded,
            _ => convergedAfter > 0 && at + 1 < convergedAfter ? VoteState.Converging : VoteState.Ok
        };
    }
}
