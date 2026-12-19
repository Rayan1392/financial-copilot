using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record DivergencePoint(DateOnly Date, double Price, double Value);
public sealed record DivergenceEvent(string Id, string Indicator, string Kind, DivergencePoint First,
    DivergencePoint Second, DateOnly? Confirmed, string Status, DateOnly? Ended);
public sealed record DivergenceScan(DateOnly AsOf, string Algorithm, IReadOnlyList<string> Available,
    IReadOnlyList<DivergenceEvent> Events, IReadOnlyList<DateOnly> Dates,
    IReadOnlyDictionary<string, double?[]> Values);

public static class DivergenceEngine
{
    public const string Version = "c41-1";
    public static readonly IReadOnlyList<string> Names = Array.AsReadOnly(new[] { "RSI", "MACD", "Histogram", "MFI" });

    public static DivergenceScan? Scan(TechnicalSeries s, IReadOnlySet<string> allowed, CancellationToken token = default)
    {
        if (s.Count < 25 || s.Basis is not (PriceBasis.Close or PriceBasis.Last)) return null;
        var close = s.Close.Select(x => (double?)x).ToArray();
        var macd = Ta.Combine(Ta.Ema(close, 12), Ta.Ema(close, 26), (a,b) => a-b);
        var values = new Dictionary<string, double?[]>();
        foreach (var name in Names.Where(allowed.Contains))
        {
            token.ThrowIfCancellationRequested();
            if (name == "MFI" && !s.HasVolume) continue;
            var line = name switch
            {
                "RSI" => Ta.Rsi(close, 14),
                "MACD" => macd,
                "Histogram" => Ta.Combine(macd, Ta.Ema(macd, 9), (a,b) => a-b),
                _ => EngineIndicators.MoneyFlowIndex(s, 14)
            };
            var badVolume = -100;
            for (var i = 0; i < s.Count; i++)
            {
                if (!(s.Volume[i] > 0) || s.Defects[i].HasFlag(BarDefectFlags.VolumeUnadjusted)) badVolume = i;
                if (!StructureEngine.Usable(s,i) || (name == "MFI" && i-badVolume <= 14) ||
                    line[i] is double v && !double.IsFinite(v)) line[i] = null;
            }
            if (line.TakeLast(9).All(x => x.HasValue)) values[name] = line;
        }
        if (values.Count == 0) return null;
        var events = new List<DivergenceEvent>();
        var pivots = StructureEngine.ConfirmedSwings(s);
        Swing? high = null, low = null;
        void Pair(Swing b, bool preview)
        {
            var a = b.High ? high : low;
            if (a == null || b.Index-a.Index is < 5 or > 60 || a.Price == b.Price) return;
            var hidden = b.High ? b.Price < a.Price : b.Price > a.Price;
            if (hidden && (high == null || low == null || high.Confirmed >= b.Date || low.Confirmed >= b.Date ||
                (b.High ? high.Label != PivotLabel.LH || low.Label != PivotLabel.LL :
                          high.Label != PivotLabel.HH || low.Label != PivotLabel.HL))) return;
            var confirm = preview ? s.Count-1 : b.Index + StructureEngine.Radius;
            var end = Math.Min(s.Count-1,confirm+20);
            var status = preview ? "Forming" : "Active";
            DateOnly? ended = null;
            for (var i = a.Index+1; i <= end; i++)
            {
                if (!StructureEngine.Usable(s,i) || s.Facts[i].HasFlag(BarFactFlags.PostHalt)) return;
                if (i <= b.Index) continue;
                if (b.High ? s.Close[i] > b.Price : s.Close[i] < b.Price)
                {
                    if (i <= confirm) return;
                    status = "Invalidated"; ended = s.Dates[i]; break;
                }
                if (i == confirm+20) { status = "Expired"; ended = s.Dates[i]; }
            }
            foreach (var (name,line) in values)
            {
                if (line[a.Index] is not double x || line[b.Index] is not double y ||
                    Enumerable.Range(a.Index,b.Index-a.Index+1).Any(i => line[i] == null) ||
                    (b.Price-a.Price)*(y-x) >= 0 ||
                    (!hidden && name == "RSI" && (b.High ? x <= 60 : x >= 40))) continue;
                var kind = (hidden ? "HD" : "RD") + (b.High ? "-" : "+");
                events.Add(new($"{name}-{kind}-{a.Date.DayNumber}-{b.Date.DayNumber}", name, kind,
                    new(a.Date,a.Price,x), new(b.Date,b.Price,y), preview ? null : b.Confirmed, status, ended));
            }
        }
        foreach (var pivot in pivots)
        {
            token.ThrowIfCancellationRequested();
            Pair(pivot,false);
            if (pivot.High) high = pivot; else low = pivot;
        }
        // Only a provisional last-bar extreme, never inserted into confirmed history.
        var last = s.Count-1;
        var up = s.High[last] > s.High[(last-3)..last].Max();
        var down = s.Low[last] < s.Low[(last-3)..last].Min();
        if (up != down) Pair(new(last,s.Dates[last],default,up,up?s.High[last]:s.Low[last],PivotLabel.First),true);
        events.Reverse();
        return new(s.Dates[last],Version,values.Keys.ToArray(),events,s.Dates,values);
    }
}
