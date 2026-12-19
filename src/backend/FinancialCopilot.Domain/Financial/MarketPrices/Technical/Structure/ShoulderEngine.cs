using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record ShoulderEvidence(double Height, double Margin, double? Trigger);

public static class ShoulderEngine
{
    private static bool Valid(TechnicalSeries s, int i) => StructureEngine.Usable(s, i) &&
        s.Low[i] > 0 && s.High[i] >= s.Low[i] && s.Close[i] > 0;

    public static TriangleScan? Scan(TechnicalSeries s, IReadOnlySet<string> enabled, CancellationToken token)
    {
        if (s.Count < 34 || !(enabled.Contains("HeadShoulders") || enabled.Contains("InverseHeadShoulders")))
            return null;
        token.ThrowIfCancellationRequested();
        var atr = Ta.Rma(Ta.TrueRange(s.High, s.Low, s.Close), 14);
        var swings = StructureEngine.ConfirmedSwings(s);
        var events = new List<TriangleEvent>();
        var start = 0;
        var cursor = 4;
        var enough = false;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) start = i;
            if (!Valid(s,i)) start = i + 1;
            if (i - start >= 33 && atr[i] is > 0) enough = true;
            if (cursor >= swings.Count || swings[cursor].Confirmed > s.Dates[i]) continue;
            var left = swings[cursor-4];
            var n1 = swings[cursor-3];
            var head = swings[cursor-2];
            var n2 = swings[cursor-1];
            var right = swings[cursor++];
            var kind = left.High ? "HeadShoulders" : "InverseHeadShoulders";
            if (!enabled.Contains(kind) || left.Index - 20 < start || atr[left.Index] is not > 0 ||
                atr[i] is not > 0 || left.High != head.High || left.High != right.High ||
                left.High == n1.High || left.High == n2.High) continue;

            // Normalize to the top orientation. A break moves in the opposite direction.
            var side = left.High ? 1 : -1;
            var a = atr[i]!.Value;
            var before = head.Index - left.Index;
            var after = right.Index - head.Index;
            if (before + after is < 10 or > 120 || Math.Max(before,after) > 2 * Math.Min(before,after) ||
                side * (s.Close[left.Index] - s.Close[left.Index-20]) < 2 * atr[left.Index]!.Value ||
                Math.Abs(left.Price - right.Price) > a || Math.Abs(n1.Price - n2.Price) > a ||
                side * (head.Price - left.Price) < a || side * (head.Price - right.Price) < a) continue;

            var slope = (n2.Price - n1.Price) / (n2.Index - n1.Index);
            var neck = new TriangleLine(n1.Price - slope * (n1.Index - left.Index), slope);
            var last = neck.At(before + after);
            var height = side * (head.Price - neck.At(before));
            if (neck.Start <= 0 || neck.At(i-left.Index) <= 0 || height <= 0 ||
                side * (left.Price - neck.Start) < a || side * (right.Price - last) < a) continue;
            var early = false;
            for (var j = n2.Index + 1; j < i; j++)
                if (side * s.Close[j] < side * neck.At(j-left.Index) - a/2) { early = true; break; }
            if (!early)
                events.Add(Track(s, kind, [left,n1,head,n2,right], neck, i, -side, a/2, height));
        }
        return enough ? new("shoulders-1", s.Dates[^1], events, s.Dates, s.High, s.Low, s.Close) : null;
    }

    private static TriangleEvent Track(TechnicalSeries s, string kind, Swing[] points, TriangleLine neck,
        int known, int direction, double margin, double height)
    {
        var changes = new List<PatternChange>();
        var origin = points[0].Index;
        var end = known;
        var breakout = -1;
        double? level = null, target = null, ratio = null;
        DateOnly? retest = null;
        var state = "";
        for (var j = known; j < s.Count; j++)
        {
            end = j;
            var price = s.Close[j];
            if (!Valid(s,j) || s.Facts[j].HasFlag(BarFactFlags.PostHalt)) state = "Interrupted";
            else if (breakout < 0)
            {
                var boundary = neck.At(j-origin);
                var trigger = boundary + direction * margin;
                if (boundary <= 0) state = "Expired";
                else if (direction * (price - points[2].Price) < -margin) state = "Invalidated";
                else if (direction * price > direction * trigger)
                {
                    breakout = j;
                    level = boundary;
                    var projection = boundary + direction * height;
                    if (projection > 0) target = projection;
                    if (s.HasVolume && s.Volume[j] > 0)
                    {
                        var prior = s.Volume.AsSpan(j-20,20).ToArray();
                        if (prior.All(v => v > 0)) ratio = s.Volume[j] / prior.Average();
                    }
                    state = "Confirmed";
                }
                else if (j-known >= 60) state = "Expired";
                else state = direction * price >= direction * boundary - margin ? "Near" : "Forming";
            }
            else if (direction * price < direction * level!.Value - margin) state = "Invalidated";
            else if (target is double t && direction * (price-t) >= 0) state = "Target";
            else if (j-breakout >= 20) state = "Expired";
            else if (retest == null && s.Low[j] <= level + margin && s.High[j] >= level - margin &&
                direction * (price-level) > 0)
            {
                retest = s.Dates[j];
                changes.Add(new(s.Dates[j],"Retest"));
            }
            if (changes.Count == 0 || (changes[^1].State != state &&
                !(changes[^1].State == "Retest" && state == "Confirmed"))) changes.Add(new(s.Dates[j],state));
            if (state is "Expired" or "Target" or "Invalidated" or "Interrupted") break;
        }
        var span = (breakout < 0 ? end : breakout) - origin;
        if (neck.At(span) <= 0) span--;
        var id = kind + "-" + string.Join("-",points.Select(x=>x.Date.DayNumber));
        return new(id, kind, points, s.Dates[known], neck, neck, span, s.Dates[end], state,
            breakout < 0 ? null : new(s.Dates[breakout], (decimal)s.Close[breakout]),
            breakout < 0 ? null : direction > 0 ? "Up" : "Down", level, target, level - direction * margin,
            ratio, retest, changes, Shoulders: new(height, margin,
                state is "Near" or "Forming" ? neck.At(span) + direction * margin : null));
    }
}
