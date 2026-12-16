using FinancialCopilot.Domain.Financial.Metrics;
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
    public const string GetMajorShareholders = "get_major_shareholders";
    public const string GetHolderHoldings = "get_holder_holdings";
    public const string GetFundPortfolio = "get_fund_portfolio";
    public const string GetFundHolders = "get_fund_holders";
    public const string GetFinancialStatement = "get_financial_statement";
    public const string GetMonthlyActivity = "get_monthly_activity";
    public const string ListFunds = "list_funds";
    public const string ListDisclosures = "list_disclosures";
    public const string GetImeMonthlySales = "get_ime_monthly_sales";
    public const string GetImeProductPrices = "get_ime_product_prices";
    public const string GetImeCompanyProducts = "get_ime_company_products";

    public static IReadOnlyList<DataToolDescriptor> Phase1 { get; } =
    [
        new(ScreenMarket, "Screen the Tehran market",
            "Runs a Market Filter Expression over Tehran Stock Exchange / Iran Fara Bourse instruments on one trading day, " +
            "using Sapio's stored end-of-day data. Example: volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 " +
            "and value > 5e9. x[1] is the previous trading day; avg/max/min/sum/std/median(x, n) cover the n days before the evaluated day (today excluded). close_pct uses the closing price (قیمت پایانی), last_pct the " +
            "last trade. Money is in rials. priceBasis=adjusted compares prices adjusted for capital increases and dividends " +
            "(default raw). Every answer states the as-of trading day and why it was chosen. Call " +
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

    /// <summary>Phase 2 (Gate B 2026-12-12): Codal / Noavaran data, each a wrapper of the chat card of the same question.</summary>
    public static IReadOnlyList<DataToolDescriptor> Phase2Codal { get; } =
    [
        new(GetMajorShareholders, "Major shareholders of a share",
            "Holders of ≥ 1% of one listed share (Codal lists stored by Sapio): the latest list with shares and percent, and " +
            "changes (entered, left, bought, sold) over the latest session, 7, 30 or 90 days. Values in tomans (IRT). The " +
            "answer states the as-of day of the list.",
            DataSourceClass.LicensedNoavaran),
        new(GetHolderHoldings, "Shares a holder owns",
            "Reverse lookup: the listed shares a major shareholder (named in full or in part, e.g. «صندوق بازنشستگی») holds " +
            "≥ 1% of, with percent, shares and value in tomans (IRT).",
            DataSourceClass.LicensedNoavaran),
        new(GetFundPortfolio, "Portfolio of a fund",
            "A fund's monthly portfolio from its Codal disclosure (Noavaran): asset mix, holdings with weight and value " +
            "(rials), new entries, full exits, top purchases and sales of the month. Latest month by default; month as " +
            "1405/08 or آبان. Holdings are paged.",
            DataSourceClass.LicensedNoavaran),
        new(GetFundHolders, "Funds holding a share",
            "Reverse lookup: the funds that hold one share by their monthly disclosures, or (measure) entered, exited, " +
            "bought or sold it over 1–6 report months; weights are fractions of each fund's assets, amounts in rials. " +
            "Only the measure's list is returned (overview: all five), up to limit funds each (default 20); counts has the totals.",
            DataSourceClass.LicensedNoavaran),
        new(GetFinancialStatement, "Financial statement of a company",
            "One company's statement from its Codal filings (Noavaran): statement=income gives the income statement by " +
            "quarter (1–8 quarters, default 5, with quarter-on-quarter change and EPS), balance the latest balance sheet " +
            "with its sections and totals, cashflow the cash-flow report. Amounts in million rials (IRR_MILLION); EPS in " +
            "rials per share. Each report names its periods and whether they are audited.",
            DataSourceClass.LicensedNoavaran),
        new(GetMonthlyActivity, "Monthly sales of a company",
            "Monthly sales amount of one company from its Codal monthly activity reports (Noavaran): latest month, same " +
            "month last year, 12-month average, year-to-date, growth percents and one point per fiscal month for this " +
            "and last year. Amounts in billion tomans (IRT_BILLION). months (1–24) asks for the last n reported months.",
            DataSourceClass.LicensedNoavaran),
        new(ListFunds, "Funds of a category",
            "The funds of one category (equity-active, equity-index, equity-sector, leveraged, mixed, fixed-income, " +
            "capital-protected, gold, silver, other-commodity, real-estate, venture-capital, private-equity, fund-of-funds, " +
            "project) with symbol, last price, change and market value in rials, largest first, paged.",
            DataSourceClass.LicensedNoavaran),
        new(ListDisclosures, "Codal disclosures",
            "Codal letters Sapio stores (types: monthly, income, balance, cashflow), optionally for one symbol, published " +
            "within a date range of at most 90 days (default: the last 30 days; Gregorian or Jalali dates), newest first, " +
            "paged, with the feed's coverage status.",
            DataSourceClass.LicensedNoavaran)
    ];

    /// <summary>Feature 205 FR-13: the commodity exchange preview, a wrapper of the chat card of the same question.</summary>
    public static IReadOnlyList<DataToolDescriptor> CommodityExchange { get; } =
    [
        new(GetImeMonthlySales, "Commodity exchange sales of a company",
            "One company's sales on the Iran Mercantile Exchange (physical spot and export; forward contracts apart) for " +
            "the current month so far or a named Jalali month (1405/09), compared with the same number of trading days of " +
            "the previous month and of the same month last year, and the estimate of its next Codal monthly sales (range " +
            "and median share of IME in Codal sales over past months), or why no estimate is given. months (1–12) sets the " +
            "past months listed with their Codal sales. Money in thousand rials (IRR_THOUSAND). A preview, not a Codal figure.",
            DataSourceClass.PublicMarket),
        // Feature 208 A6.
        new(GetImeProductPrices, "Commodity exchange prices of a company's product",
            "One company's product on the Iran Mercantile Exchange (e.g. symbol کگهر, product گندله): per day or month the " +
            "volume-weighted sale price, base price, min/max (toman per ton for rial lines), competition % above the base " +
            "price, demand ÷ supply and sold quantity, in separate cash (نقدی), credit (نسیه), forward (سلف) and export " +
            "lines (export in its own currency). Grades of one product are grouped by head word. Without product, the " +
            "company's product list. Default window: last 12 months; from/to are Jalali dates (1405/01/01).",
            DataSourceClass.PublicMarket),
        // Feature 214 A7.
        new(GetImeCompanyProducts, "Commodity exchange products of a company",
            "Every product one company sold or offered on the Iran Mercantile Exchange in the last n days (default 90): " +
            "value (thousand rials and billion toman) and share, sold and offered quantity, last cash price (toman per ton " +
            "for rial lines), last month's price change, competition % above the base price and demand ÷ supply, with " +
            "grades, per segment (All, Cash, Credit, Forward, Export); totals with sold ÷ offered and the change against " +
            "the previous window of equal length. Same numbers as the chat card «محصولات X در بورس کالا».",
            DataSourceClass.PublicMarket)
    ];

    public static IReadOnlyList<DataToolDescriptor> All { get; } = [.. Phase1, .. Phase2Codal, .. CommodityExchange];

    public static DataToolDescriptor? Find(string name) => All.FirstOrDefault(tool => tool.Name == name);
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
    // One list: names from FilterLanguage.TechnicalFields, meaning and unit from the TA_* registry (F199 F1).
    private static IEnumerable<KeyValuePair<string, string>> TechnicalFieldDescriptions() =>
        FilterLanguage.TechnicalFields
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => TechnicalMetricCatalog.Find(pair.Value) is { } entry
                ? new KeyValuePair<string, string>(pair.Key, $"{entry.NameEn} «{entry.NameFa}», {entry.Unit.DisplayLabel} (technical snapshot, lag only)")
                : new KeyValuePair<string, string>(pair.Key, "technical snapshot value (lag only)"));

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
            }.Concat(TechnicalFieldDescriptions()).ToDictionary(StringComparer.Ordinal),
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
                "Numbers: 5e9, 5_000_000_000 and Persian digits are accepted. Money is rials; 5 billion rials = 500 million tomans.",
                "ta.* fields are Sapio's stored technical snapshots (close basis, adjusted for capital increases and dividends): a daily field is that market day's value, a *_w field is the newest weekly value on or before it. They allow a lag such as ta.rsi14[1] but not avg/sum/min/max/std/median/count yet. A symbol without an eligible snapshot that day is unknown (excluded), never 0.",
                "Gauge fields ta.rating_* run from -1 (strong sell) to +1 (strong buy); a gauge without enough indicators has no value."
            ],
            [
                new("حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز مثبت، ارزش بالای ۵ میلیارد ریال",
                    "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9"),
                new("سه روز پیاپی مثبت با ارزش معاملات بالای ۱۰ میلیارد ریال",
                    "count(close_pct > 0, 3) == 3 and value > 1e10"),
                new("سقف ۲۰ روزه شکسته شده (قیمت پایانی)", "close > max(high, 20)"),
                new("ارزش معاملات امروز سه برابر میانگین ۵ روز قبل", "value > 3*avg(value, 5)"),
                new("نوسان روزانه بیش از ۵٪", "(high - low) / yclose * 100 > 5"),
                new("RSI از زیر ۳۰ به بالای ۳۰ برگشته و حجم بالای میانگین ۲۰ روزه", "ta.rsi14[1] < 30 and ta.rsi14 >= 30 and volume > avg(volume, 20)")
            ],
            MarketUniversePolicy.Codes.Keys.ToList(),
            new MoneyUnits());
    }
}
