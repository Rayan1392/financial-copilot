using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FinancialCopilot.Infrastructure.Conversations;

public sealed record LayoutRequest(string Action, Guid Id = default, long Revision = 0, Guid Mutation = default,
    string? Kind = null, string? Context = null, string? Name = null, JsonElement? Document = null,
    string? Owner = null, int Offset = 0, int ClientVersion = 1);
public sealed record LayoutPoint(DateOnly Date, decimal Price);
public sealed record LayoutDrawing(string Id, string Tool, LayoutPoint[] Points, string Color, int Width, bool Dashed, bool Locked,
    string? Text = null, decimal? Opacity = null);
public sealed record LayoutIndicator(string Uid, string Id, Dictionary<string, decimal> Params, bool Visible);
public sealed record ChartDocument(int Version, LayoutIndicator[] Indicators, LayoutDrawing[]? Items = null, bool? Hidden = null, string[]? HiddenLayers = null)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static int Limit(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        null or "" or "free" => 1, "plus" => 10, "pro" => 20, "max" => 50, _ => 0
    };

    public static bool ValidContext(string? value) => value is { Length: <= 64 } &&
        Regex.IsMatch(value, @"^[1-9][0-9]{0,18}/(Daily|Weekly|Monthly)/(Raw|Adjusted)\z") &&
        long.TryParse(value.Split('/')[0], out _);

    public bool Valid(bool template)
    {
        if (Version is not (1 or 2) || Indicators.Length > 15 || Indicators.Any(x => x is null || !ValidIndicator(x)) ||
            Indicators.Select(x => x.Uid).Distinct().Count() != Indicators.Length) return false;
        if (template) return Version == 1 && Items is null && Hidden is null && HiddenLayers is null;
        if (HiddenLayers is not null && (HiddenLayers.Length > 3 ||
            HiddenLayers.Any(x => x is not ("Zone" or "Line" or "Channel")) ||
            HiddenLayers.Distinct().Count() != HiddenLayers.Length)) return false;
        return Hidden.HasValue && Items is { Length: <= 200 } && Items.All(x => x is not null && ValidDrawing(x)) &&
               Items.Select(x => x.Id).Distinct().Count() == Items.Length;
    }

    internal bool ValidDrawing(LayoutDrawing d)
    {
        var count = d.Tool switch
        {
            "segment" or "rayLine" or "fibonacciLine" => 2,
            "horizontalStraightLine" or "verticalStraightLine" => 1,
            "parallelStraightLine" => 3,
            "note" when Version == 2 => 1,
            "rectangle" or "dateRange" or "priceRange" or "fibExtension" when Version == 2 => 2,
            "longPosition" or "shortPosition" when Version == 2 => 3,
            _ => -1
        };
        if (d.Points.Length != count || d.Width is < 1 or > 5 || !Regex.IsMatch(d.Color, @"^#[0-9a-fA-F]{6}\z") ||
            !Regex.IsMatch(d.Id, @"^manual_(?:[0-9]{1,12}|[a-fA-F0-9]{8}(?:-[a-fA-F0-9]{4}){3}-[a-fA-F0-9]{12})\z") ||
            d.Points.Any(p => p is null || p.Date.Year < 1900 || Math.Abs(p.Price) > 1e18m)) return false;
        if (d.Tool == "rectangle" ? d.Opacity is null or < 0 or > 1 : d.Opacity.HasValue) return false;
        if (d.Tool == "note")
            return d.Text is { Length: > 0 and <= 400 } text && text.Trim() == text &&
                text.EnumerateRunes().Count() <= 200 && text.Count(c => c == '\n') <= 3 &&
                !text.Any(c => (char.IsControl(c) && c != '\n') || c is '\u2028' or '\u2029');
        if (d.Text is not null) return false;
        if (count == 1) return true;
        var (a, b) = (d.Points[0], d.Points[1]);
        if (d.Tool is "longPosition" or "shortPosition")
        {
            var target = d.Points[2];
            if (b.Date <= a.Date && target.Date <= a.Date) return false;
            return d.Tool == "longPosition"
                ? b.Price > 0 && b.Price < a.Price && a.Price < target.Price
                : target.Price > 0 && target.Price < a.Price && a.Price < b.Price;
        }
        if (d.Tool is "rectangle" or "fibExtension") return a.Date != b.Date && a.Price != b.Price;
        if (d.Tool == "dateRange") return a.Date != b.Date;
        if (d.Tool == "priceRange") return a.Price > 0 && a != b;
        return a != b && (d.Tool != "fibonacciLine" || a.Price != b.Price);
    }

    private static bool ValidIndicator(LayoutIndicator i)
    {
        if (string.IsNullOrWhiteSpace(i.Uid) || i.Uid.Length > 100) return false;
        bool Range(string key, int max, decimal min = 1, decimal step = 1) =>
            i.Params.TryGetValue(key, out var value) && value >= min && value <= max && value % step == 0;
        var n = i.Params.Count;
        return i.Id switch
        {
            "volume" or "obv" or "pivotsDaily" or "pivotsWeekly" or "pivotsMonthly" => n == 0,
            "sma" or "ema" or "wma" or "vwma" or "hma" => n == 1 && Range("period", 500, i.Id == "hma" ? 2 : 1),
            "bollinger" => n == 2 && Range("period", 500) && Range("multiplier", 5, .5m, .1m),
            "ichimoku" => n == 4 && Range("conversion",100) && Range("base",200) && Range("spanB",300) && Range("displacement",100),
            "supertrend" => n == 2 && Range("atrPeriod",100) && Range("factor",10,.5m,.1m),
            "macd" => n == 3 && Range("fast",200) && Range("slow",300) && Range("signal",100),
            "ao" => n == 2 && Range("fast",100) && Range("slow",200),
            "stochastic" => n == 3 && Range("period",200) && Range("smoothK",50) && Range("smoothD",50),
            "stochRsi" => n == 4 && Range("rsiPeriod",200) && Range("stochPeriod",200) && Range("smoothK",50) && Range("smoothD",50),
            "adx" => n == 1 && Range("period",100),
            "rsi" or "cci" or "williamsR" or "mfi" or "atr" or "momentum" or "rvol" => n == 1 && Range("period",200),
            _ => false
        };
    }
}
