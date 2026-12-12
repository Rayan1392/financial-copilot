using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.DataTools;

public sealed record DataToolDescriptor(string Name, string Title, string Description, DataSourceClass DataSource);

/// <summary>The one owner of Data Tool names and descriptions (design §6). Hosts read them; they never restate them.</summary>
public static class DataToolCatalog
{
    public const string ScreenMarket = "screen_market";
    public const string GetDailyBars = "get_daily_bars";
    public const string GetMarketDay = "get_market_day";
    public const string SearchSymbols = "search_symbols";
    public const string DescribeFilterLanguage = "describe_filter_language";

    public static IReadOnlyList<DataToolDescriptor> Phase1 { get; } =
    [
        new(ScreenMarket, "Screen the Tehran market",
            "Runs a Market Filter Expression over Tehran Stock Exchange / Iran Fara Bourse instruments on one trading day, " +
            "using Sapio's stored end-of-day data. Example: volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 " +
            "and value > 5e9. x[1] is the previous trading day; avg/max/min/sum/std/median(x, n) cover the n days before the evaluated day (today excluded). close_pct uses the closing price (قیمت پایانی), last_pct the " +
            "last trade. Money is in rials. Every answer states the as-of trading day and why it was chosen. Call " +
            "describe_filter_language for fields and functions.",
            DataSourceClass.PublicMarket),
        new(GetDailyBars, "Daily bars of one instrument",
            "Raw end-of-day bars (close, last, open, high, low, volume, value in rials, trades) of one symbol or InsCode, " +
            "by date range (Gregorian or Jalali) or the last n bars (≤ 500), with the price-adjustment events in range.",
            DataSourceClass.PublicMarket),
        new(GetMarketDay, "Whole market on one day",
            "All instruments' end-of-day bars of one trading day (default: latest stored), sorted by traded value, paged.",
            DataSourceClass.PublicMarket),
        new(SearchSymbols, "Find a symbol",
            "Finds instruments by Persian symbol, company name or InsCode; returns kind (share, etf, right, option…), market " +
            "and the last stored bar date.",
            DataSourceClass.PublicMarket),
        new(DescribeFilterLanguage, "Filter language reference",
            "Fields, functions, limits, units and examples of the Market Filter Expression used by screen_market.",
            DataSourceClass.SapioDerived)
    ];
}

public sealed record FilterLanguageReference(
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlyDictionary<string, string> Functions,
    IReadOnlyList<string> Operators,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlyList<string> Rules,
    IReadOnlyList<FilterExample> Examples,
    IReadOnlyList<string> Universes,
    MoneyUnits Units);

public sealed record FilterExample(string Question, string Expression);

/// <summary>The <c>describe_filter_language</c> Data Tool (also served as the MCP resource <c>sapio://filter-language</c>).</summary>
public sealed class DescribeFilterLanguageTool(DataToolsOptions options)
{
    public FilterLanguageReference Execute()
    {
        var limits = options.Limits;
        return new FilterLanguageReference(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["close"] = "closing price «قیمت پایانی» (official, volume-weighted), rials",
                ["last"] = "last trade price «آخرین قیمت», rials",
                ["open"] = "first trade price, rials (may be missing on old days)",
                ["high"] = "highest trade price, rials",
                ["low"] = "lowest trade price, rials",
                ["yclose"] = "reference price of the day (previous close, exchange-adjusted), rials",
                ["close_pct"] = "% change of close vs yclose",
                ["last_pct"] = "% change of last vs yclose",
                ["volume"] = "number of shares traded",
                ["value"] = "traded value «ارزش معاملات», rials",
                ["trades"] = "number of trades"
            },
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["avg(x, n)"] = "mean of x over the n trading days BEFORE the evaluated day (today excluded)",
                ["sum(x, n)"] = "sum over the n previous days, today excluded (unknown if any day is unknown)",
                ["min(x, n)"] = "minimum over the n previous days, today excluded",
                ["max(x, n)"] = "maximum over the n previous days, today excluded",
                ["std(x, n)"] = "sample standard deviation over the n previous days, today excluded",
                ["median(x, n)"] = "median over the n previous days, today excluded",
                ["count(condition, n)"] = "number of the last n days, today included, where the condition holds",
                ["abs(x)"] = "absolute value",
                ["x[n]"] = "x on the n-th previous trading day (works on any field, function or sub-expression)"
            },
            ["and", "or", "not", "&&", "||", "!", "<", "<=", ">", ">=", "==", "!=", "+", "-", "*", "/", "( )"],
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["maxLength"] = limits.MaxLength,
                ["maxNodes"] = limits.MaxNodes,
                ["maxWindow"] = limits.MaxWindow,
                ["maxLag"] = limits.MaxLag,
                ["maxLookbackBars"] = limits.MaxLookbackBars
            },
            [
                "Window statistics avg/sum/min/max/std/median never include the evaluated day: avg(volume,20) is the 20 days before today; add [n] to shift further back.",
                "Trading days are market days (Saturday–Wednesday, holidays excluded, learned from stored data).",
                "On a market day an instrument did not trade, volume/value/trades are 0 and prices are unknown.",
                "A window with more than 20% unknown values is unknown; unknown never matches and is counted in 'excluded'.",
                "Comparing prices across days (e.g. close > max(high, 20)) excludes instruments with a capital increase or dividend inside the span (prices are not adjusted yet).",
                "Without asOf, the latest trading day with stored end-of-day data is used; the answer always says which day and why.",
                "asOf.sessionState is today's Tehran session at the time of the call, not the state of the as-of day; asOf.tradingDateFinal says whether the as-of day's bars are final.",
                "'price', 'change' and 'pct' are refused as ambiguous: choose close/last or close_pct/last_pct.",
                "Numbers: 5e9, 5_000_000_000 and Persian digits are accepted. Money is rials; 5 billion rials = 500 million tomans."
            ],
            [
                new("حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز مثبت، ارزش بالای ۵ میلیارد ریال",
                    "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9"),
                new("سه روز پیاپی مثبت با ارزش معاملات بالای ۱۰ میلیارد ریال",
                    "count(close_pct > 0, 3) == 3 and value > 1e10"),
                new("سقف ۲۰ روزه شکسته شده (قیمت پایانی)", "close > max(high, 20)"),
                new("ارزش معاملات امروز سه برابر میانگین ۵ روز قبل", "value > 3*avg(value, 5)"),
                new("نوسان روزانه بیش از ۵٪", "(high - low) / yclose * 100 > 5")
            ],
            MarketUniversePolicy.Codes.Keys.ToList(),
            new MoneyUnits());
    }
}
