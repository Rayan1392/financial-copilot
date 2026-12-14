namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

public enum MaKind
{
    Sma,
    Ema
}

public enum CrossDirection
{
    /// <summary>The first line moved above the second («عبور به بالا»).</summary>
    Up,

    /// <summary>The first line moved below the second.</summary>
    Down
}

/// <summary>What crossed what: the price, or a moving average, against a moving average.</summary>
/// <param name="FastPeriod">Null when the first line is the price.</param>
public sealed record CrossPair(MaKind? FastKind, int? FastPeriod, MaKind SlowKind, int SlowPeriod)
{
    public static CrossPair PriceOver(MaKind kind, int period) => new(null, null, kind, period);

    public static CrossPair Golden { get; } = new(MaKind.Sma, 50, MaKind.Sma, 200);

    public string Code => FastPeriod is null ? $"PRICE_X_{SlowKind}{SlowPeriod}".ToUpperInvariant() : $"{FastKind}{FastPeriod}_X_{SlowKind}{SlowPeriod}".ToUpperInvariant();
}

/// <param name="OccurredOn">First bar whose close is beyond («رخ داده»).</param>
/// <param name="ConfirmedOn">Bar on which the confirmation rule was met (OQ-488), or null while waiting or after it failed.</param>
/// <param name="Failed">The lines crossed back before the confirmation.</param>
/// <param name="DistancePercent">(first − second) / second × 100 on the occurrence bar.</param>
public sealed record CrossEvent(CrossPair Pair, CrossDirection Direction, DateOnly OccurredOn, DateOnly? ConfirmedOn, bool Failed, double DistancePercent);

/// <summary>OQ-488 (answered 2026-12-14): confirmed after <see cref="ClosesBeyond"/> closes beyond, or at once when the gap is at least <see cref="MinimumGapPercent"/>.</summary>
public sealed record CrossConfirmation(int ClosesBeyond = 2, double MinimumGapPercent = 1.0)
{
    public static readonly CrossConfirmation Default = new();
}

/// <summary>Feature 199 phase 1 A6 (design §6): price × MA and MA × MA crossings with occurred/confirmed states and % distance.</summary>
public static class MaCrossovers
{
    public static readonly int[] StandardPeriods = [5, 10, 20, 30, 50, 100, 200];

    public const int MinimumPeriod = 2;
    public const int MaximumPeriod = 250;

    public static double?[] Average(TechnicalSeries series, MaKind kind, int period)
    {
        if (period is < MinimumPeriod or > MaximumPeriod)
            throw new ArgumentOutOfRangeException(nameof(period), period, $"Period must be between {MinimumPeriod} and {MaximumPeriod}.");
        var close = Ta.Of(series.Close);
        return kind == MaKind.Sma ? Ta.Sma(close, period) : Ta.Ema(close, period);
    }

    /// <summary>% distance of the close from the average on the bar at <paramref name="index"/> (default newest).</summary>
    public static double? DistancePercent(TechnicalSeries series, MaKind kind, int period, int? index = null)
    {
        var at = index ?? series.Count - 1;
        var average = Average(series, kind, period)[at];
        return average is { } value && value != 0 ? (series.Close[at] - value) / value * 100 : null;
    }

    /// <summary>All crossings of <paramref name="pair"/> whose occurrence lies in the last <paramref name="withinBars"/> bars, oldest first.</summary>
    public static IReadOnlyList<CrossEvent> Find(TechnicalSeries series, CrossPair pair, int withinBars, CrossConfirmation? confirmation = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(pair);
        confirmation ??= CrossConfirmation.Default;
        var fast = pair.FastPeriod is { } period ? Average(series, pair.FastKind!.Value, period) : Ta.Of(series.Close);
        var slow = Average(series, pair.SlowKind, pair.SlowPeriod);
        var events = new List<CrossEvent>();
        var start = Math.Max(1, series.Count - withinBars);
        for (var i = start; i < series.Count; i++)
        {
            if (fast[i] is not { } a || slow[i] is not { } b || fast[i - 1] is not { } a0 || slow[i - 1] is not { } b0)
                continue;
            CrossDirection? direction = a > b && a0 <= b0 ? CrossDirection.Up : a < b && a0 >= b0 ? CrossDirection.Down : null;
            if (direction is not { } dir)
                continue;

            var sign = dir == CrossDirection.Up ? 1 : -1;
            var gap = (a - b) / b * 100;
            DateOnly? confirmed = null;
            var failed = false;
            if (sign * gap >= confirmation.MinimumGapPercent)
                confirmed = series.Dates[i];
            else
            {
                var beyond = 1;
                for (var j = i + 1; j < series.Count && confirmed is null; j++)
                {
                    if (fast[j] is not { } x || slow[j] is not { } y)
                        break;
                    if (sign * (x - y) <= 0)
                    {
                        failed = true;
                        break;
                    }

                    beyond++;
                    if (beyond >= confirmation.ClosesBeyond || sign * (x - y) / y * 100 >= confirmation.MinimumGapPercent)
                        confirmed = series.Dates[j];
                }
            }

            events.Add(new CrossEvent(pair, dir, series.Dates[i], confirmed, failed, gap));
        }

        return events;
    }

    /// <summary>The standard pairs of the snapshot: price × SMA/EMA of every standard period and the golden/death cross.</summary>
    public static IReadOnlyList<CrossPair> StandardPairs { get; } =
        StandardPeriods.SelectMany(period => new[] { CrossPair.PriceOver(MaKind.Sma, period), CrossPair.PriceOver(MaKind.Ema, period) })
            .Append(CrossPair.Golden)
            .ToList();
}
