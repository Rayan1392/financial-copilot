using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record PoleEvidence(Swing Start, double Retracement, double? ConsolidationVolumeRatio);

public static class FlagEngine
{
    private static bool Valid(TechnicalSeries s, int i) =>
        StructureEngine.Usable(s, i) && s.Low[i] > 0 && s.High[i] >= s.Low[i] && s.Close[i] > 0;

    public static TriangleScan? Scan(TechnicalSeries s, IReadOnlySet<string> enabled, CancellationToken token)
    {
        if (!enabled.Contains("Flag") && !enabled.Contains("Pennant")) return null;
        // ATR warmup, shortest pole, five alternating contacts and confirmation.
        var run = 0;
        var enough = false;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) run = 0;
            run = Valid(s, i) ? run + 1 : 0;
            if (run >= 30) { enough = true; break; }
        }
        return enough ? Evaluate(s, StructureEngine.ConfirmedSwings(s), enabled, token) : null;
    }

    internal static TriangleScan Evaluate(TechnicalSeries s, IReadOnlyList<Swing> swings,
        IReadOnlySet<string> enabled, CancellationToken token = default)
    {
        var atr = Ta.Rma(Ta.TrueRange(s.High, s.Low, s.Close), 14);
        var events = new List<TriangleEvent>();
        for (var i = 1; i + 4 < swings.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var start = swings[i - 1];
            var top = swings[i];
            var a = start.Index;
            var b = top.Index;
            var sign = top.High ? 1 : -1;
            var height = sign * (top.Price - start.Price);
            if (start.High == top.High || b - a is < 3 or > 20 || atr[a] is not > 0 ||
                height < 3 * atr[a]!.Value) continue;
            var path = 0d;
            for (var j = a + 1; j <= b; j++) path += Math.Abs(s.Close[j] - s.Close[j - 1]);
            if (path <= 0 || sign * (s.Close[b] - s.Close[a]) < .65 * path) continue;

            var points = new List<Swing> { top };
            for (var k = i + 1; k < swings.Count; k++)
            {
                var point = swings[k];
                if (point.Index - b > 30) break;
                if (point.High == points[^1].High) continue;
                points.Add(point);
                if (points.Count < 5 || point.Index - b < 10) continue;
                var known = point.Index;
                while (known < s.Count && s.Dates[known] < point.Confirmed) known++;
                if (known >= s.Count || s.Dates[known] != point.Confirmed || known - b > 30) break;
                var item = Match(s, atr, start, points.ToArray(), known, sign, height, enabled);
                if (item == null) continue;
                events.Add(item);
                break;
            }
        }
        return new("flags-1", s.Dates[^1], events.OrderBy(t => t.Available).ToArray(),
            s.Dates, s.High, s.Low, s.Close);
    }

    private static TriangleEvent? Match(TechnicalSeries s, IReadOnlyList<double?> atr, Swing start,
        Swing[] points, int known, int sign, double height, IReadOnlySet<string> enabled)
    {
        var pole = points[0];
        var b = pole.Index;
        var span = points[^1].Index - b;
        TriangleLine Line(bool high)
        {
            var first = points.First(x => x.High == high);
            var last = points.Last(x => x.High == high);
            var slope = (last.Price - first.Price) / (last.Index - first.Index);
            return new(first.Price - slope * (first.Index - b), slope);
        }
        var u = Line(true);
        var l = Line(false);
        var width = u.Start - l.Start;
        var contraction = (l.Slope - u.Slope) * span;
        if (width <= 0 || u.At(known - b) <= l.At(known - b)) return null;
        var kind = sign * u.Slope < 0 && sign * l.Slope < 0 && Math.Abs(contraction) <= .15 * width
            ? "Flag" : u.Slope < 0 && l.Slope > 0 && contraction >= .25 * width ? "Pennant" : null;
        if (kind == null || !enabled.Contains(kind)) return null;
        // Parallel channels have no projected apex. Clip their drawing at the breakout.
        var apex = kind == "Pennant" ? width * span / contraction : double.PositiveInfinity;
        var depth = 0d;
        for (var j = start.Index; j <= known; j++)
        {
            if (!Valid(s, j) || s.Facts[j].HasFlag(BarFactFlags.PostHalt) || atr[j] is not > 0) return null;
            if (j < b) continue;
            var tolerance = atr[j]!.Value / 2;
            if (s.Close[j] > u.At(j-b) + tolerance || s.Close[j] < l.At(j-b) - tolerance) return null;
            if (j > b) depth = Math.Max(depth, sign * (pole.Price - (sign > 0 ? s.Low[j] : s.High[j])));
        }
        if (depth > height / 2) return null;
        foreach (var p in points)
            if (Math.Abs((p.High ? u : l).At(p.Index - b) - p.Price) > atr[p.Index]!.Value / 2) return null;

        double? Mean(int first, int last)
        {
            if (!s.HasVolume || last < first) return null;
            double sum = 0;
            for (var j = first; j <= last; j++)
            {
                if (!(s.Volume[j] > 0) || !double.IsFinite(s.Volume[j])) return null;
                sum += s.Volume[j];
            }
            return sum / (last - first + 1);
        }

        var changes = new List<PatternChange> { new(s.Dates[known], "Forming") };
        var margin = atr[known]!.Value / 2;
        var end = known;
        var breakout = -1;
        double? level = null, target = null;
        DateOnly? retest = null;
        var state = "Forming";
        for (var j = known + 1; j < s.Count; j++)
        {
            end = j;
            var price = s.Close[j];
            if (!Valid(s,j) || s.Facts[j].HasFlag(BarFactFlags.PostHalt)) state = "Interrupted";
            else if (breakout < 0)
            {
                var offset = j - b;
                var boundary = (sign > 0 ? u : l).At(offset);
                var opposite = (sign > 0 ? l : u).At(offset);
                if (offset >= apex || offset > 30) state = "Expired";
                else if (sign * (price - opposite) < -margin) state = "Invalidated";
                else if (sign * (price - boundary) > margin)
                {
                    breakout = j;
                    level = boundary;
                    var projected = boundary + sign * height;
                    if (projected > 0) target = projected;
                    state = "Confirmed";
                }
                else
                {
                    depth = Math.Max(depth, sign * (pole.Price - (sign > 0 ? s.Low[j] : s.High[j])));
                    if (depth > height / 2) state = "Invalidated";
                }
            }
            else if (sign * (price - level!.Value) < -margin) state = "Invalidated";
            else if (target is double t && sign * (price - t) >= 0) state = "Target";
            else if (j - breakout >= 20) state = "Expired";
            else if (retest == null && s.Low[j] <= level + margin && s.High[j] >= level - margin &&
                sign * (price - level) > 0)
            {
                retest = s.Dates[j];
                changes.Add(new(s.Dates[j], "Retest"));
            }
            if ((state != "Confirmed" && changes[^1].State != state) || j == breakout)
                changes.Add(new(s.Dates[j], state));
            if (state is "Expired" or "Invalidated" or "Target" or "Interrupted") break;
        }
        var mean = Mean(b + 1, breakout >= 0 ? breakout - 1 : state == "Interrupted" ? end - 1 : end);
        var id = kind + "-" + start.Date.DayNumber + "-" + string.Join("-", points.Select(p => p.Date.DayNumber));
        return new(id, kind, points, s.Dates[known], u, l,
            kind == "Flag" ? (breakout >= 0 ? breakout : end) - b : apex, s.Dates[end], state,
            breakout < 0 ? null : new(s.Dates[breakout], (decimal)s.Close[breakout]),
            sign > 0 ? "Up" : "Down", level, target, level - sign * margin,
            breakout < 0 ? null : Mean(breakout, breakout) / mean, retest, changes,
            new(start, depth / height, mean / Mean(start.Index, b)));
    }
}
