using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record TriangleLine(double Start, double Slope)
{
    public double At(double offset) => Start + Slope * offset;
}

public sealed record TriangleEvent(string Id, string Kind, Swing[] Contacts, DateOnly Available,
    TriangleLine Upper, TriangleLine Lower, double ApexOffset, DateOnly End, string State,
    PatternPoint? Breakout, string? Direction, double? Boundary, double? Target, double? Invalidation,
    double? VolumeRatio, DateOnly? Retest, IReadOnlyList<PatternChange> Changes, PoleEvidence? Pole = null, RangeEvidence? Range = null,
    ShoulderEvidence? Shoulders = null, WedgeEvidence? Wedge = null);
public sealed record TriangleScan(string Algorithm, DateOnly AsOf, IReadOnlyList<TriangleEvent> Events,
    IReadOnlyList<DateOnly> Dates, double[] High, double[] Low, double[] Close);

public static class TriangleEngine
{
    public const string Version = "triangle-1";
    private sealed record Fit(string Kind, Swing[] Points, TriangleLine Upper, TriangleLine Lower,
        double Apex, double Error);

    public static TriangleScan? Scan(TechnicalSeries s, IReadOnlySet<string> enabled, CancellationToken token)
    {
        if (enabled.Count == 0 || s.Count < 27) return null;
        token.ThrowIfCancellationRequested();
        return Evaluate(s, StructureEngine.ConfirmedSwings(s), enabled, token);
    }

    public static TriangleScan Evaluate(TechnicalSeries s, IReadOnlyList<Swing> swings,
        IReadOnlySet<string> enabled, CancellationToken token = default) =>
        EvaluateConvergence(s, swings, enabled, token, wedges: false);

    internal static TriangleScan EvaluateConvergence(TechnicalSeries s, IReadOnlyList<Swing> swings,
        IReadOnlySet<string> enabled, CancellationToken token, bool wedges)
    {
        var atr = Ta.Rma(Ta.TrueRange(s.High, s.Low, s.Close), 14);
        var events = new List<TriangleEvent>();
        var recent = new List<Swing>();
        var seen = new HashSet<string>();
        var cursor = 0;
        var start = 0;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) start = i;
            if (!Valid(s, i)) start = i + 1;
            while (cursor < swings.Count && swings[cursor].Confirmed <= s.Dates[i])
            {
                var point = swings[cursor++];
                recent.RemoveAll(x => x.Index < start || point.Index - x.Index > 120);
                if (point.Index < start) continue;
                recent.Add(point);
                if (recent.Count < 5 || atr[i] is not > 0) continue;
                // Longest alternating suffix first. Never refit an already published event.
                Fit? best = null;
                var alternating = new List<Swing>();
                for (var k = recent.Count - 1; k >= 0; k--)
                {
                    if (alternating.Count > 0 && alternating[^1].High == recent[k].High) continue;
                    alternating.Add(recent[k]);
                    if (alternating.Count < 5 || point.Index - recent[k].Index < 10) continue;
                    var fit = Match(s, atr, alternating.AsEnumerable().Reverse().ToArray(), i, wedges);
                    if (fit == null || !enabled.Contains(fit.Kind)) continue;
                    if (best == null || fit.Points.Length > best.Points.Length ||
                        (fit.Points.Length == best.Points.Length && fit.Error < best.Error)) best = fit;
                }
                if (best == null) continue;
                var id = best.Kind + "-" + string.Join("-", best.Points.Select(x => x.Date.DayNumber));
                if (seen.Add(id)) events.Add(Track(s, atr, best, i, id, wedges));
            }
        }
        return new(wedges ? WedgeEngine.Version : Version, s.Dates[^1], events, s.Dates, s.High, s.Low, s.Close);
    }

    private static bool Valid(TechnicalSeries s, int i) => StructureEngine.Usable(s, i) &&
        s.Low[i] > 0 && s.Close[i] > 0 && s.High[i] >= s.Low[i];

    private static Fit? Match(TechnicalSeries s, IReadOnlyList<double?> atr, Swing[] pts, int known, bool wedges)
    {
        var origin = pts[0].Index;
        var span = pts[^1].Index - origin;
        TriangleLine Line(bool high)
        {
            var a = pts.First(x => x.High == high);
            var b = pts.Last(x => x.High == high);
            var slope = (b.Price - a.Price) / (b.Index - a.Index);
            return new(a.Price - slope * (a.Index - origin), slope);
        }
        var u = Line(true);
        var l = Line(false);
        var height = u.Start - l.Start;
        var contraction = l.Slope - u.Slope;
        if (height <= 0 || contraction * span < height * .25 || l.Start <= 0) return null;
        var apex = height / contraction;
        if (apex <= known - origin) return null;
        var flat = atr[known]!.Value / 2 / span;
        var kind = wedges ? WedgeEngine.Classify(u, l, flat, apex) : (u.Slope, l.Slope) switch
        {
            var (a,b) when Math.Abs(a) <= flat && b > flat => "Ascending",
            var (a,b) when a < -flat && Math.Abs(b) <= flat => "Descending",
            var (a,b) when a < -flat && b > flat => "Symmetrical",
            _ => null
        };
        if (kind == null) return null;
        var error = 0d;
        foreach (var p in pts)
        {
            if (atr[p.Index] is not > 0) return null;
            var delta = Math.Abs((p.High ? u : l).At(p.Index - origin) - p.Price) / atr[p.Index]!.Value;
            if (delta > .5) return null;
            error += delta;
        }
        for (var j = origin; j < known; j++)
        {
            if (atr[j] is not > 0) return null;
            var tolerance = atr[j]!.Value / 2;
            if (s.Close[j] > u.At(j-origin) + tolerance || s.Close[j] < l.At(j-origin) - tolerance) return null;
        }
        return new(kind, pts, u, l, apex, error);
    }

    private static TriangleEvent Track(TechnicalSeries s, IReadOnlyList<double?> atr, Fit f, int known, string id, bool wedges)
    {
        var changes = new List<PatternChange>();
        var origin = f.Points[0].Index;
        var end = known;
        var breakout = -1;
        double level = 0, margin = 0;
        int sign = 0;
        double? ratio = null, target = null;
        DateOnly? retest = null;
        string state = "";
        for (var j = known; j < s.Count; j++)
        {
            end = j;
            var price = s.Close[j];
            if (!Valid(s,j) || s.Facts[j].HasFlag(BarFactFlags.PostHalt)) state = "Interrupted";
            else if (breakout < 0)
            {
                var offset = j - origin;
                var u = f.Upper.At(offset);
                var l = f.Lower.At(offset);
                margin = atr[wedges ? known : j]!.Value / 2;
                if (offset >= f.Apex || j - known >= 60) state = "Expired";
                else if (price > u + margin || price < l - margin)
                {
                    sign = price > u ? 1 : -1;
                    level = sign == 1 ? u : l;
                    breakout = j;
                    var projection = level + sign * (f.Upper.Start - f.Lower.Start);
                    if (projection > 0) target = projection;
                    if (s.HasVolume && j >= 20 && s.Volume[j] > 0)
                    {
                        var prior = s.Volume.AsSpan(j - 20, 20).ToArray();
                        if (prior.All(v => v > 0)) ratio = s.Volume[j] / prior.Average();
                    }
                    state = "Confirmed";
                }
                else state = (wedges || (price >= l && price <= u)) && Math.Min(u-price, price-l) <= margin ? "Near" : "Forming";
            }
            else if (wedges ? sign * price < sign * level - margin : sign * (price-level) < -margin) state = "Invalidated";
            else if (target is double t && sign * (price-t) >= 0) state = "Target";
            else if (j-breakout >= 20) state = "Expired";
            else if (retest == null && s.Low[j] <= level + margin && s.High[j] >= level - margin && sign * (price-level) > 0)
            {
                retest = s.Dates[j];
                changes.Add(new(s.Dates[j], "Retest"));
            }
            if (changes.Count == 0 || (changes[^1].State != state && changes[^1].State != "Retest") ||
                (changes[^1].State == "Retest" && state != "Confirmed")) changes.Add(new(s.Dates[j], state));
            if (state is "Expired" or "Invalidated" or "Target" or "Interrupted") break;
        }
        return new(id, f.Kind, f.Points, s.Dates[known], f.Upper, f.Lower, f.Apex, s.Dates[end], state,
            breakout < 0 ? null : new(s.Dates[breakout], (decimal)s.Close[breakout]),
            sign == 0 ? null : sign > 0 ? "Up" : "Down", sign == 0 ? null : level, target,
            sign == 0 ? null : level - sign * margin, ratio, retest, changes,
            Wedge: wedges ? new WedgeEvidence(margin, (f.Points[^1].Index - origin) / f.Apex,
                (breakout >= 0 ? breakout : state is "Interrupted" or "Expired" ? end-1 : end) - origin) : null);
    }
}
