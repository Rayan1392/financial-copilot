using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record PatternPoint(DateOnly Date, decimal Price);
public sealed record PatternChange(DateOnly Date, string State);
public sealed record DoublePattern(string Id, string Kind, PatternPoint First, PatternPoint Neck,
    PatternPoint Second, DateOnly Available, decimal Invalidation, PatternPoint? Breakout,
    IReadOnlyList<PatternChange> Changes)
{
    public string State => Changes[^1].State;
}
public sealed record PatternScan(string Algorithm, DateOnly AsOf, IReadOnlyList<DoublePattern> Events,
    IReadOnlyList<DateOnly> Dates, double[] High, double[] Low, double[] Close);

public static class DoublePatternEngine
{
    public const string Version = "double-1";
    public static PatternScan? Scan(TechnicalSeries series, bool tops, bool bottoms, string revision,
        CancellationToken token)
    {
        // ATR warmup, two extremes ten bars apart and final pivot confirmation.
        if ((!tops && !bottoms) || series.Basis is not (PriceBasis.Close or PriceBasis.Last) || series.Count < 27) return null;
        var swings = StructureEngine.ConfirmedSwings(series);
        return Evaluate(series, swings, tops, bottoms, revision, token);
    }

    public static PatternScan? Evaluate(TechnicalSeries s, IReadOnlyList<Swing> swings,
        bool tops, bool bottoms, string revision, CancellationToken token = default)
    {
        var events = new List<DoublePattern>();
        var recent = new List<Swing>();
        var start = 0;
        var cursor = 0;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) start = i;
            if (!StructureEngine.Usable(s,i) || s.Low[i] <= 0 || s.Close[i] <= 0) start = i+1;
            while (cursor < swings.Count && swings[cursor].Confirmed <= s.Dates[i])
            {
                var b = swings[cursor++];
                recent.RemoveAll(x => x.Index < Math.Max(start,b.Index-120));
                if (b.Index < start) continue;
                if (b.High ? tops : bottoms)
                {
                    var found = Match(s, recent, b, i, revision);
                    if (found != null) events.Add(found);
                }
                recent.Add(b);
            }
        }
        if (s.Count-start < 27 || (!tops && !bottoms)) return null;
        events.Reverse();
        return new(Version,s.Dates[^1],events,s.Dates,s.High,s.Low,s.Close);
    }

    private static DoublePattern? Match(TechnicalSeries s, List<Swing> recent, Swing b, int available, string revision)
    {
        Swing? neck = null;
        var top = b.High;
        var second = (decimal)b.Price;
        for (var j = recent.Count-1; j >= 0; j--)
        {
            var a = recent[j];
            if (a.High != top)
            {
                if (neck == null || (top ? a.Price <= neck.Price : a.Price >= neck.Price)) neck = a;
                continue;
            }
            if (neck == null || b.Index-a.Index < 10) continue;
            var first = (decimal)a.Price;
            if (first <= 0 || second <= 0 || Math.Abs(first-second) > .03m*first) continue;
            var lower = Math.Min(first,second);
            var upper = Math.Max(first,second);
            var line = (decimal)neck.Price;
            if (top ? line > .92m*lower : line < 1.08m*upper) continue;
            if (Enumerable.Range(a.Index+1,b.Index-a.Index-1).Any(i =>
                top ? (decimal)s.High[i] > upper : (decimal)s.Low[i] < lower)) continue;
            var stop = top ? upper*1.03m : lower*.97m;
            bool Invalid(decimal price) => top ? price >= stop : price <= stop;
            if (Enumerable.Range(b.Index+1,available-b.Index).Any(i=>Invalid((decimal)s.Close[i]))) continue;
            var changes = new List<PatternChange>();
            PatternPoint? breakout = null;
            var expiry = available+60;
            for (int i=available; i<s.Count && i<=expiry; i++)
            {
                var price = (decimal)s.Close[i];
                string state;
                if (!StructureEngine.Usable(s,i) || s.Facts[i].HasFlag(BarFactFlags.PostHalt) ||
                    price <= 0 || s.Low[i] <= 0) state = "Interrupted";
                else if (Invalid(price)) state = "Invalidated";
                else if (breakout == null && (top ? price < line : price > line))
                {
                    breakout = new(s.Dates[i], price);
                    expiry = i+20;
                    state = "Confirmed";
                }
                else if (i == expiry) state = "Expired";
                else if (breakout != null) state = "Confirmed";
                else state = Math.Abs(price-line) <= line*.02m ? "Near" : "Forming";
                if (changes.Count == 0 || changes[^1].State != state) changes.Add(new(s.Dates[i],state));
                if (state is "Invalidated" or "Expired" or "Interrupted") break;
            }
            var kind = top ? "Top" : "Bottom";
            return new($"{revision}-{s.Timeframe}-{Version}-{kind}-{a.Date.DayNumber}-{b.Date.DayNumber}",
                kind,new(a.Date,first),new(neck.Date,line),new(b.Date,second),s.Dates[available],stop,breakout,changes);
        }
        return null;
    }
}
