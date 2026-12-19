using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    WriteIndented = true,
    Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
};
if (args.Length != 2) throw new ArgumentException("Expected dataset.json and its pre-registered SHA-256");
var bytes = File.ReadAllBytes(args[0]);
string hash = Convert.ToHexString(SHA256.HashData(bytes));
Check(hash.Equals(args[1], StringComparison.OrdinalIgnoreCase), "Input changed after freeze");
var data = JsonSerializer.Deserialize<Dataset>(bytes, json)!;
Check(data.Engine == StructureEngine.Version && !string.IsNullOrWhiteSpace(data.Analyst), "Missing reviewer or wrong engine");
var families = Enum.GetValues<ShapeKind>();
var counts = families.ToDictionary(k => k, _ => new Counts());
var ids = new HashSet<(long,DateOnly)>();
var examples = new List<object>();
var premature = 0;
foreach (var w in data.Windows)
{
    Check(w.InsCode > 0 && !data.Calibration.Contains(w.InsCode) && !string.IsNullOrWhiteSpace(w.Revision),
        "Calibration overlap or missing instrument/revision");
    Check(w.Regime is "rising" or "falling" or "range", "Bad regime");
    Check(w.Bars.Length >= 17 && ids.Add((w.InsCode,w.Bars[^1].Date)), "Short or repeated window");
    var bars = w.Bars.Select((b,i) =>
    {
        Check((i == 0 || w.Bars[i-1].Date < b.Date) && b.Low > 0 && b.Low <= Math.Min(b.Open,b.Close)
            && b.High >= Math.Max(b.Open,b.Close), "Invalid OHLC or date order");
        var raw = new RawDailyBar(b.Date,b.Open,b.High,b.Low,b.Close,b.Close,null,1000);
        return new AdjustedDailyBar(raw,1m,b.Open,b.High,b.Low,b.Close,b.Close,1m,1000,b.Facts,b.Defects);
    }).ToArray();
    var series = TechnicalSeries.Daily(bars, PriceBasis.Close);
    var atr = Ta.Rma(Ta.TrueRange(series.High,series.Low,series.Close),14);
    var shapes = StructureEngine.Evaluate(series).Shapes;
    var dates = bars.Select((b,i) => (b.TradingDate,i)).ToDictionary(x => x.TradingDate,x => x.i);
    foreach (var label in w.Labels)
    {
        Check(dates.ContainsKey(label.Start) && dates.ContainsKey(label.End) && dates.ContainsKey(label.Confirmed)
            && label.Start < label.End && label.Confirmed >= label.End && atr[dates[label.Start]] > 0
            && atr[dates[label.End]] > 0, "Invalid label span or ATR warmup");
        Check(label.BottomStart > 0 && label.BottomEnd > 0 && (label.Kind == ShapeKind.Channel
            ? label.TopStart > label.BottomStart && label.TopEnd > label.BottomEnd
            : label.TopStart == label.BottomStart && label.TopEnd == label.BottomEnd), "Invalid price bounds");
    }
    Check(w.Labels.Distinct().Count() == w.Labels.Length, "Duplicate label");
    foreach (var kind in families)
    {
        var labels = w.Labels.Where(l => l.Kind == kind).ToArray();
        var predictions = shapes.Where(s => s.Kind == kind).ToArray();
        var c = counts[kind];
        if (labels.Length == 0) c.NegativeWindows++;
        bool Fits(Shape s, Label l)
        {
            if (s.Resistance != l.Resistance || s.Touches[0].Date > l.End || s.Touches[^1].Date < l.Start) return false;
            bool At(DateOnly date, double bottom, double top)
            {
                int i = dates[date];
                var epsilon = atr[i]!.Value * .5;
                if (kind == ShapeKind.Zone) return Math.Abs((s.Lower+s.Upper)/2-bottom) <= epsilon;
                return Math.Abs(s.Floor(i)-bottom) <= epsilon && Math.Abs(s.Ceiling(i)-top) <= epsilon;
            }
            return At(l.Start,l.BottomStart,l.TopStart) && At(l.End,l.BottomEnd,l.TopEnd);
        }
        // Maximum cardinality matching, preferring valid confirmations over early ones.
        var matches = Enumerable.Repeat(-1,labels.Length).ToArray();
        bool Match(int p, bool[] visited)
        {
            for (var j=0;j<labels.Length;j++)
            {
                if (visited[j] || predictions[p].Confirmed < labels[j].Confirmed || !Fits(predictions[p],labels[j])) continue;
                visited[j]=true;
                if (matches[j] >= 0 && !Match(matches[j],visited)) continue;
                matches[j]=p;
                return true;
            }
            return false;
        }
        for (int p=0;p<predictions.Length;p++)
        {
            var s=predictions[p];
            var compatible=labels.Where(l=>Fits(s,l)).ToArray();
            if (s.Touches.Any(t => t.Confirmed > s.Confirmed) || s.Events.Any(e=>e.Date<=s.Confirmed)
                || (compatible.Length>0 && compatible.All(l=>s.Confirmed<l.Confirmed)))
            {
                premature++;
                examples.Add(new { w.InsCode, w.Revision, kind, error="early", s.Confirmed });
            }
            if (Match(p,new bool[labels.Length])) c.TP++;
            else
            {
                c.FP++;
                examples.Add(new { w.InsCode, w.Revision, kind, error="extra", s.Confirmed, s.Resistance, s.Lower,s.Upper,s.Slope });
            }
        }
        for (var j=0;j<labels.Length;j++) if(matches[j]<0)
        {
            c.FN++;
            examples.Add(new { w.InsCode, w.Revision, kind, error="miss", label=labels[j] });
        }
    }
}
var balanced = new[]{"rising","falling","range"}.All(r=>data.Windows.Count(w=>w.Regime==r)>=20);
var pass = balanced && premature==0 && counts.Values.All(c=>c.Pass);
Console.WriteLine(JsonSerializer.Serialize(new {data.Engine,hash,windows=ids.Count,balanced,counts,premature,pass,examples},json));
return pass ? 0 : 1;

static void Check(bool valid,string reason)
{
    if(!valid) throw new InvalidDataException(reason);
}

record Dataset(string Engine,string Analyst,long[] Calibration,Window[] Windows);
record Window(long InsCode,string Revision,string Regime,Bar[] Bars,Label[] Labels);
record Bar(DateOnly Date,decimal Open,decimal High,decimal Low,decimal Close,BarFactFlags Facts,BarDefectFlags Defects);
record Label(ShapeKind Kind,bool Resistance,DateOnly Start,DateOnly End,DateOnly Confirmed,
    double BottomStart,double TopStart,double BottomEnd,double TopEnd);
class Counts
{
    public int TP {get;set;}
    public int FP {get;set;}
    public int FN {get;set;}
    public int NegativeWindows {get;set;}
    public double Precision => (double)TP/Math.Max(1,TP+FP);
    public double Recall => (double)TP/Math.Max(1,TP+FN);
    public bool Pass => NegativeWindows>=10 && TP+FN>=30 && Precision>=.8 && Recall>=.7;
}
