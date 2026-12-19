using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public enum TrendState { Unknown, Rising, Falling, Range }
public enum PivotLabel { First, HH, HL, LH, LL, Equal }
public enum ShapeKind { Zone, Line, Channel }
public enum EventKind { BreakUp, BreakDown, Retest, RoleChange }

public sealed record Swing(int Index, DateOnly Date, DateOnly Confirmed, bool High, double Price, PivotLabel Label);
public sealed record StructureEvent(DateOnly Date, EventKind Kind);
public sealed record Shape(ShapeKind Kind, bool Resistance, int Origin, double Lower, double Upper,
    double Slope, DateOnly Confirmed, IReadOnlyList<Swing> Touches, IReadOnlyList<StructureEvent> Events)
{
    public double Floor(int index) => Lower + Slope * (index - Origin);
    public double Ceiling(int index) => Upper + Slope * (index - Origin);
    public double Distance(int index, double price) =>
        Math.Max(0, Math.Max(Floor(index) - price, price - Ceiling(index)));
}

public sealed record StructureResult(TrendState Trend, IReadOnlyList<Swing> Swings, IReadOnlyList<Shape> Shapes);

public static class StructureEngine
{
    public const string Version = "c3-daily-1";
    internal const int Radius = 3;

    public static StructureResult Evaluate(TechnicalSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Timeframe != TechnicalTimeframe.Daily || series.Basis != PriceBasis.Close)
            throw new ArgumentException("Expected adjusted daily closes.", nameof(series));
        return Analyze(series, true);
    }

    public static StructureResult EvaluateLastTrade(TechnicalSeries series)
    {
        if (series.Timeframe != TechnicalTimeframe.Daily || series.Basis != PriceBasis.Last)
            throw new ArgumentException("Expected adjusted daily last trades.", nameof(series));
        return Analyze(series, true);
    }

    internal static IReadOnlyList<Swing> ConfirmedSwings(TechnicalSeries series) =>
        Analyze(series, false).Swings;

    private static StructureResult Analyze(TechnicalSeries series, bool includeShapes)
    {
        if (series.Count < 14 + Radius)
            return new(TrendState.Unknown, [], []);

        var atr = Ta.Rma(Ta.TrueRange(series.High, series.Low, series.Close), 14);
        var swings = new List<Swing>();
        var shapes = new List<Shape>();
        var highs = new List<Swing>();
        var lows = new List<Swing>();
        var windowStart = 0;
        for (var today = 0; today < series.Count; today++)
        {
            if (series.Facts[today].HasFlag(BarFactFlags.PostHalt))
                windowStart = today;
            if (!Usable(series, today))
            {
                windowStart = today + 1;
                continue;
            }

            var index = today - Radius;
            if (index - Radius < windowStart || atr[index] is not > 0) continue;
            var high = Extreme(series.High, index, true);
            var low = Extreme(series.Low, index, false);
            // An outside candle gives no reliable ordering of its two extrema.
            if (high == low) continue;

            var same = high ? highs : lows;
            var other = high ? lows : highs;
            var price = high ? series.High[index] : series.Low[index];
            var range = atr[index]!.Value;
            if (other.Count > 0 && (price - other[^1].Price) * (high ? 1 : -1) < 1.5 * range)
                continue;

            var label = same.Count == 0 ? PivotLabel.First : Classify(high, price - same[^1].Price);
            var pivot = new Swing(index, series.Dates[index], series.Dates[today], high, price, label);
            same.Add(pivot);
            swings.Add(pivot);
            if (includeShapes) StructureGeometry.AddCandidates(shapes, same, other, range);
        }

        return new(Trend(series, highs, lows), swings,
            shapes.Select(shape => StructureGeometry.WithEvents(shape, series, atr)).ToArray());
    }

    internal static bool Usable(TechnicalSeries series, int index) =>
        (series.Defects[index] & (BarDefectFlags.MissingOhlc | BarDefectFlags.ProvisionalAdjustment)) == 0 &&
        !series.Facts[index].HasFlag(BarFactFlags.ZeroTradeDay);

    private static bool Extreme(double[] prices, int index, bool high)
    {
        // A plateau belongs to its first bar.
        for (var offset = 1; offset <= Radius; offset++)
        {
            if (high ? prices[index] <= prices[index - offset] || prices[index] < prices[index + offset]
                     : prices[index] >= prices[index - offset] || prices[index] > prices[index + offset])
                return false;
        }
        return true;
    }

    private static PivotLabel Classify(bool high, double delta)
    {
        if (delta == 0) return PivotLabel.Equal;
        if (high) return delta > 0 ? PivotLabel.HH : PivotLabel.LH;
        return delta > 0 ? PivotLabel.HL : PivotLabel.LL;
    }

    private static TrendState Trend(TechnicalSeries series, List<Swing> highs, List<Swing> lows)
    {
        if (series.Count < 201 || highs.Count < 2 || lows.Count < 2 || !Usable(series, series.Count - 1))
            return TrendState.Unknown;
        var adx = Ta.Dmi(series, 14, 14).Adx[^1];
        if (adx is null) return TrendState.Unknown;
        if (adx < 20) return TrendState.Range;
        var prices = Ta.Of(series.Close);
        var fast = Ta.Sma(prices, 50)[^1];
        var slow = Ta.Sma(prices, 200);
        var last = series.Close[^1];
        if (highs[^1].Label == PivotLabel.HH && lows[^1].Label == PivotLabel.HL &&
            last > fast && last > slow[^1] && slow[^1] > slow[^2]) return TrendState.Rising;
        if (highs[^1].Label == PivotLabel.LH && lows[^1].Label == PivotLabel.LL &&
            last < fast && last < slow[^1] && slow[^1] < slow[^2]) return TrendState.Falling;
        return TrendState.Unknown;
    }
}
