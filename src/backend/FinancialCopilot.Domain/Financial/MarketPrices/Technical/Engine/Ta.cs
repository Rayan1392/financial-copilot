namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

/// <summary>
/// Feature 199 phase 1: series primitives with TradingView (Pine) semantics. Every function returns a series as long as
/// its input; a position is null until the function has enough non-null input (warm-up). EMA and RMA are seeded with the
/// SMA of their first <c>length</c> values, as Pine's <c>ta.ema</c> / <c>ta.rma</c> are.
/// </summary>
public static class Ta
{
    public static double?[] Of(IReadOnlyList<double> values) => values.Select(value => (double?)value).ToArray();

    public static double?[] Sma(IReadOnlyList<double?> source, int length)
    {
        Check(length);
        var result = new double?[source.Count];
        for (var index = length - 1; index < source.Count; index++)
        {
            double sum = 0;
            var complete = true;
            for (var offset = 0; offset < length; offset++)
            {
                if (source[index - offset] is not { } value)
                {
                    complete = false;
                    break;
                }

                sum += value;
            }

            if (complete)
                result[index] = sum / length;
        }

        return result;
    }

    public static double?[] Ema(IReadOnlyList<double?> source, int length) => Smoothed(source, length, 2.0 / (length + 1));

    /// <summary>Wilder's moving average (Pine <c>ta.rma</c>).</summary>
    public static double?[] Rma(IReadOnlyList<double?> source, int length) => Smoothed(source, length, 1.0 / length);

    public static double?[] Wma(IReadOnlyList<double?> source, int length)
    {
        Check(length);
        var result = new double?[source.Count];
        var norm = length * (length + 1) / 2.0;
        for (var index = length - 1; index < source.Count; index++)
        {
            double sum = 0;
            var complete = true;
            for (var offset = 0; offset < length; offset++)
            {
                if (source[index - offset] is not { } value)
                {
                    complete = false;
                    break;
                }

                sum += value * (length - offset);
            }

            if (complete)
                result[index] = sum / norm;
        }

        return result;
    }

    /// <summary>Hull MA: WMA(2·WMA(n/2) − WMA(n), floor(√n)).</summary>
    public static double?[] Hma(IReadOnlyList<double?> source, int length)
    {
        var half = Wma(source, length / 2);
        var full = Wma(source, length);
        var diff = Combine(half, full, (a, b) => 2 * a - b);
        return Wma(diff, (int)Math.Floor(Math.Sqrt(length)));
    }

    /// <summary>Volume-weighted MA: SMA(close·volume) / SMA(volume).</summary>
    public static double?[] Vwma(IReadOnlyList<double?> source, IReadOnlyList<double?> volume, int length)
    {
        var weighted = Sma(Combine(source, volume, (price, size) => price * size), length);
        var sizes = Sma(volume, length);
        return Combine(weighted, sizes, (a, b) => b == 0 ? double.NaN : a / b).Select(value => value is double.NaN ? null : value).ToArray();
    }

    /// <summary>Population standard deviation over <paramref name="length"/> values (Pine <c>ta.stdev</c>, biased).</summary>
    public static double?[] Stdev(IReadOnlyList<double?> source, int length)
    {
        var mean = Sma(source, length);
        var result = new double?[source.Count];
        for (var index = length - 1; index < source.Count; index++)
        {
            if (mean[index] is not { } average)
                continue;
            double sum = 0;
            for (var offset = 0; offset < length; offset++)
            {
                var delta = source[index - offset]!.Value - average;
                sum += delta * delta;
            }

            result[index] = Math.Sqrt(sum / length);
        }

        return result;
    }

    /// <summary>Mean absolute deviation from the SMA (Pine <c>ta.dev</c>).</summary>
    public static double?[] Dev(IReadOnlyList<double?> source, int length)
    {
        var mean = Sma(source, length);
        var result = new double?[source.Count];
        for (var index = length - 1; index < source.Count; index++)
        {
            if (mean[index] is not { } average)
                continue;
            double sum = 0;
            for (var offset = 0; offset < length; offset++)
                sum += Math.Abs(source[index - offset]!.Value - average);
            result[index] = sum / length;
        }

        return result;
    }

    public static double?[] Highest(IReadOnlyList<double?> source, int length) => Extreme(source, length, Math.Max);

    public static double?[] Lowest(IReadOnlyList<double?> source, int length) => Extreme(source, length, Math.Min);

    /// <summary><c>source[i] − source[i − bars]</c>.</summary>
    public static double?[] Change(IReadOnlyList<double?> source, int bars = 1)
    {
        var result = new double?[source.Count];
        for (var index = bars; index < source.Count; index++)
            if (source[index] is { } now && source[index - bars] is { } then)
                result[index] = now - then;
        return result;
    }

    /// <summary>Stochastic %K raw value: 100 · (source − lowest low) / (highest high − lowest low).</summary>
    public static double?[] Stoch(IReadOnlyList<double?> source, IReadOnlyList<double?> high, IReadOnlyList<double?> low, int length)
    {
        var highest = Highest(high, length);
        var lowest = Lowest(low, length);
        var result = new double?[source.Count];
        for (var index = 0; index < source.Count; index++)
        {
            if (source[index] is not { } value || highest[index] is not { } top || lowest[index] is not { } bottom)
                continue;
            // Pine divides by zero to na; a flat window has no defined position, so it stays null.
            if (top - bottom != 0)
                result[index] = 100 * (value - bottom) / (top - bottom);
        }

        return result;
    }

    public static double?[] Rsi(IReadOnlyList<double?> source, int length)
    {
        var change = Change(source);
        var up = Rma(change.Select(value => value is { } delta ? Math.Max(delta, 0) : (double?)null).ToArray(), length);
        var down = Rma(change.Select(value => value is { } delta ? Math.Max(-delta, 0) : (double?)null).ToArray(), length);
        return Combine(up, down, (gain, loss) => loss == 0 ? 100 : gain == 0 ? 0 : 100 - 100 / (1 + gain / loss));
    }

    /// <summary>True range; the first bar uses high − low (Pine <c>ta.tr(true)</c> semantics for the first bar).</summary>
    public static double?[] TrueRange(IReadOnlyList<double> high, IReadOnlyList<double> low, IReadOnlyList<double> close)
    {
        var result = new double?[close.Count];
        for (var index = 0; index < close.Count; index++)
        {
            var range = high[index] - low[index];
            result[index] = index == 0
                ? range
                : Math.Max(range, Math.Max(Math.Abs(high[index] - close[index - 1]), Math.Abs(low[index] - close[index - 1])));
        }

        return result;
    }

    public static double?[] Combine(IReadOnlyList<double?> left, IReadOnlyList<double?> right, Func<double, double, double> combine)
    {
        var result = new double?[left.Count];
        for (var index = 0; index < left.Count; index++)
            if (left[index] is { } a && right[index] is { } b)
                result[index] = combine(a, b);
        return result;
    }

    public static double?[] Map(IReadOnlyList<double?> source, Func<double, double> map) =>
        source.Select(value => value is { } x ? map(x) : (double?)null).ToArray();

    /// <summary>EMA/RMA: seeded with the SMA of the first <paramref name="length"/> consecutive values; a null input restarts the seed.</summary>
    private static double?[] Smoothed(IReadOnlyList<double?> source, int length, double alpha)
    {
        Check(length);
        var result = new double?[source.Count];
        double? previous = null;
        double seedSum = 0;
        var seedCount = 0;
        for (var index = 0; index < source.Count; index++)
        {
            if (source[index] is not { } value)
            {
                previous = null;
                seedSum = 0;
                seedCount = 0;
                continue;
            }

            if (previous is { } last)
            {
                previous = alpha * value + (1 - alpha) * last;
                result[index] = previous;
                continue;
            }

            seedSum += value;
            seedCount++;
            if (seedCount == length)
            {
                previous = seedSum / length;
                result[index] = previous;
            }
        }

        return result;
    }

    private static double?[] Extreme(IReadOnlyList<double?> source, int length, Func<double, double, double> pick)
    {
        Check(length);
        var result = new double?[source.Count];
        for (var index = length - 1; index < source.Count; index++)
        {
            double? best = null;
            var complete = true;
            for (var offset = 0; offset < length; offset++)
            {
                if (source[index - offset] is not { } value)
                {
                    complete = false;
                    break;
                }

                best = best is { } current ? pick(current, value) : value;
            }

            if (complete)
                result[index] = best;
        }

        return result;
    }

    private static void Check(int length)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length), length, "Length must be at least 1.");
    }

    /// <summary>+DI, -DI and ADX (Pine <c>ta.dmi</c>).</summary>
    public static (double?[] Plus, double?[] Minus, double?[] Adx) Dmi(TechnicalSeries series, int diLength, int adxSmoothing)
    {
        var count = series.Count;
        var plusDm = new double?[count];
        var minusDm = new double?[count];
        for (var i = 1; i < count; i++)
        {
            var up = series.High[i] - series.High[i - 1];
            var down = series.Low[i - 1] - series.Low[i];
            plusDm[i] = up > down && up > 0 ? up : 0;
            minusDm[i] = down > up && down > 0 ? down : 0;
        }

        var trueRange = Ta.TrueRange(series.High, series.Low, series.Close);
        trueRange[0] = null; // Pine's ta.dmi starts its smoothing from the second bar, like the directional moves.
        var atr = Ta.Rma(trueRange, diLength);
        var plus = Ta.Combine(Ta.Rma(plusDm, diLength), atr, (dm, range) => range == 0 ? 0 : 100 * dm / range);
        var minus = Ta.Combine(Ta.Rma(minusDm, diLength), atr, (dm, range) => range == 0 ? 0 : 100 * dm / range);
        var dx = Ta.Combine(plus, minus, (p, m) => p + m == 0 ? 0 : Math.Abs(p - m) / (p + m));
        var adx = Ta.Map(Ta.Rma(dx, adxSmoothing), value => 100 * value);
        return (plus, minus, adx);
    }
}
