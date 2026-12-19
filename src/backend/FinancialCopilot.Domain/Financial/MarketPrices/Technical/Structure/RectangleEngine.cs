using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record RangeEvidence(double Margin, double LastClose, int Age, Swing[] LaterTouches);

public static class RectangleEngine
{
    private sealed record Box(Swing[] Points, double Floor, double Ceiling, double Margin, double Error);
    private static bool Valid(TechnicalSeries s, int i) => StructureEngine.Usable(s, i) &&
        s.Low[i] > 0 && s.High[i] >= s.Low[i] && s.Close[i] > 0;

    public static TriangleScan? Scan(TechnicalSeries s, CancellationToken token)
    {
        if (s.Count < 27) return null;
        var atr = Ta.Rma(Ta.TrueRange(s.High, s.Low, s.Close), 14);
        var swings = StructureEngine.ConfirmedSwings(s);
        var events = new List<TriangleEvent>();
        var recent = new List<Swing>();
        var occupied = new List<(Box Box, int End)>();
        int cursor = 0, start = 0;
        var enough = false;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) start = i;
            if (!Valid(s, i)) start = i + 1;
            if (i - start >= 26 && atr[i] is > 0) enough = true;
            while (cursor < swings.Count && swings[cursor].Confirmed <= s.Dates[i])
            {
                var point = swings[cursor++];
                recent.RemoveAll(x => x.Index < start || point.Index - x.Index > 120);
                if (point.Index < start || atr[i] is not > 0) continue;
                recent.Add(point);
                occupied.RemoveAll(x => x.End < recent[0].Index);
                var alternating = new List<Swing>();
                Box? best = null;
                for (var k = recent.Count - 1; k >= 0; k--)
                {
                    if (alternating.Count > 0 && alternating[^1].High == recent[k].High) continue;
                    alternating.Add(recent[k]);
                    if (alternating.Count < 4 || point.Index - recent[k].Index < 10) continue;
                    var fit = Fit(s, alternating.AsEnumerable().Reverse().ToArray(), i, atr[i]!.Value);
                    if (fit == null || occupied.Any(x => x.End >= fit.Points[0].Index &&
                        Math.Abs(x.Box.Floor - fit.Floor) <= x.Box.Margin &&
                        Math.Abs(x.Box.Ceiling - fit.Ceiling) <= x.Box.Margin)) continue;
                    if (best == null || fit.Points.Length > best.Points.Length ||
                        (fit.Points.Length == best.Points.Length && (fit.Error < best.Error ||
                        (fit.Error == best.Error && fit.Points[0].Index < best.Points[0].Index)))) best = fit;
                }
                if (best == null) continue;
                var item = Track(s, best, i, swings, cursor, out var end);
                events.Add(item);
                occupied.Add((best, end));
            }
        }
        return enough ? new("rectangle-1", s.Dates[^1], events, s.Dates, s.High, s.Low, s.Close) : null;
    }

    private static Box? Fit(TechnicalSeries s, Swing[] points, int known, double atr)
    {
        static double Median(Swing[] side)
        {
            var prices = side.Select(x => x.Price).Order().ToArray();
            return (prices[(prices.Length - 1) / 2] + prices[prices.Length / 2]) / 2;
        }
        var highs = points.Where(p => p.High).ToArray();
        var lows = points.Where(p => !p.High).ToArray();
        var m = atr / 2;
        if (Math.Abs(highs[^1].Price - highs[0].Price) > m ||
            Math.Abs(lows[^1].Price - lows[0].Price) > m) return null;
        var u = Median(highs);
        var l = Median(lows);
        if (l <= 0 || u - l < 3 * atr) return null;
        var middle = (l + u) / 2;
        var error = 0d;
        for (var k = 0; k < points.Length; k++)
        {
            var p = points[k];
            var deviation = Math.Abs(p.Price - (p.High ? u : l));
            if (deviation > m) return null;
            error += deviation / atr;
            if (k == 0) continue;
            bool from = false, crossed = false;
            for (var j = points[k-1].Index; j <= p.Index; j++)
            {
                var distance = (s.Close[j] - middle) * (p.High ? 1 : -1);
                if (distance < 0) from = true;
                if (from && distance > 0) crossed = true;
            }
            if (!crossed) return null;
        }
        for (var j = points[0].Index; j <= known; j++)
            if (s.Close[j] < l - m || s.Close[j] > u + m) return null;
        return new(points, l, u, m, error);
    }

    public static string Position(double price, double floor, double ceiling, double margin) =>
        price > ceiling + margin ? "Up" : price < floor - margin ? "Down" :
        price > ceiling ? "Above" : price < floor ? "Below" :
        price >= ceiling - margin ? "NearCeiling" : price <= floor + margin ? "NearFloor" : "Inside";

    private static TriangleEvent Track(TechnicalSeries s, Box box, int known, IReadOnlyList<Swing> swings,
        int cursor, out int end)
    {
        var (points, l, u, m, _) = box;
        var origin = points[0].Index;
        var changes = new List<PatternChange>();
        var later = new List<Swing>();
        var state = "";
        int sign = 0, breakout = -1;
        double? level = null, target = null, volume = null;
        DateOnly? retest = null;
        end = known;
        for (int j = known; j < s.Count; j++)
        {
            end = j;
            var price = s.Close[j];
            if (!Valid(s,j) || s.Facts[j].HasFlag(BarFactFlags.PostHalt)) state = "Interrupted";
            else if (breakout < 0)
            {
                while (cursor < swings.Count && swings[cursor].Confirmed <= s.Dates[j])
                {
                    var p = swings[cursor++];
                    if (Math.Abs(p.Price - (p.High ? u : l)) <= m) later.Add(p);
                }
                state = Position(price, l, u, m);
                if (state is "Up" or "Down")
                {
                    sign = state == "Up" ? 1 : -1;
                    level = sign > 0 ? u : l;
                    breakout = j;
                    var projection = level.Value + sign * (u-l);
                    if (projection > 0) target = projection;
                    if (s.HasVolume && j >= 20 && s.Volume[j] > 0)
                    {
                        var prior = s.Volume.AsSpan(j-20,20).ToArray();
                        if (prior.All(v => v > 0)) volume = s.Volume[j] / prior.Average();
                    }
                    state = "Confirmed";
                }
                else if (j - known >= 120) state = "Expired";
            }
            else if (sign * (price - level!.Value) < -m) state = "Invalidated";
            else if (target is double t && sign * (price-t) >= 0) state = "Target";
            else if (j - breakout >= 20) state = "Expired";
            else if (retest == null && s.Low[j] <= level + m && s.High[j] >= level - m &&
                sign * (price - level) > 0)
            {
                retest = s.Dates[j];
                changes.Add(new(s.Dates[j], "Retest"));
            }
            if (changes.Count == 0 || (changes[^1].State != state &&
                !(changes[^1].State == "Retest" && state == "Confirmed"))) changes.Add(new(s.Dates[j], state));
            if (state is "Interrupted" or "Invalidated" or "Target" or "Expired") break;
        }
        var id = "Rectangle-" + string.Join("-", points.Select(p => p.Date.DayNumber));
        return new(id, "Rectangle", points, s.Dates[known], new(u,0), new(l,0),
            (breakout < 0 ? end : breakout) - origin, s.Dates[end], state,
            breakout < 0 ? null : new(s.Dates[breakout], (decimal)s.Close[breakout]),
            sign == 0 ? null : sign > 0 ? "Up" : "Down", level, target, level - sign*m, volume, retest, changes,
            Range: new(m, s.Close[state == "Interrupted" ? end-1 : end], end-origin, later.ToArray()));
    }
}
