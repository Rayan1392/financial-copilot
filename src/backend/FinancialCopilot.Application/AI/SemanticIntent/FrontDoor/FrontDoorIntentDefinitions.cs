using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;
using static FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorParameterType;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>
/// Feature 217 phase 0 task 1.2: the intents of catalog <see cref="FrontDoorIntentCatalog.Version"/> 1. Examples are
/// written by hand from the capability inventory, never copied from the evaluation corpus (review R8).
/// </summary>
internal static class FrontDoorIntentDefinitions
{
    private static FrontDoorParameterDefinition Symbol(bool required = true, string description = "the symbol as written") =>
        new("symbol", FrontDoorParameterType.Symbol, description, required, Critical: true);

    private static FrontDoorParameterDefinition Symbols(bool required = true) =>
        new("symbols", FrontDoorParameterType.Symbol, "the symbols as written, one field each", required, Critical: true, Multiple: true);

    private static FrontDoorParameterDefinition Period(string description = "the period or date: Jalali month/quarter/year, a date range or relative words") =>
        new("period", FrontDoorParameterType.Period, description, Critical: true);

    private static FrontDoorParameterDefinition Metrics(bool required = false) =>
        new("metrics", Metric, "metric codes from the metric list", required, Critical: true, Multiple: true);

    private static FrontDoorParameterDefinition Choice(string name, string description, params string[] values) =>
        new(name, FrontDoorParameterType.Enum, description, Values: values);

    public static IReadOnlyList<FrontDoorIntentDefinition> All { get; } =
    [
        // Market data
        new("market.screen", "Find shares that meet conditions on fundamentals (P/E, P/S, margins, sales) and/or end-of-day market data (price, change, volume, traded value, averages, technical indicators).",
            [new("conditions", Condition, "one fundamental condition per field: value «metric_code operator», number in the number fields", Critical: true, Multiple: true),
             new("expression", Expression, "one Market Filter Expression joining every market-data condition", Critical: true)],
            ["سهم‌هایی با P/E زیر ۶", "نمادهایی که حجم امروزشان دو برابر میانگین ۲۰ روزه است", "سهام با RSI کمتر از ۳۰"],
            ["stock_screening", TechnicalScreenCapability.Code]),
        new("market.sales_growth_screen", "Find shares by growth of their monthly sales compared with an earlier month (previous month or the same month last year).",
            [new("growth", Number, "the growth threshold: a multiplier («دو برابر») or a percent", Required: true, Critical: true),
             Choice("compared_with", "what the latest month is compared with", "previous_month", "same_month_last_year", "average_12_months"),
             Period("the month to look at, when named")],
            ["شرکت‌هایی که فروش ماهانه‌شان نسبت به ماه قبل ۵۰ درصد رشد کرده", "سهم‌هایی که فروش آذرشان سه برابر آذر پارسال شده"],
            ["stock_screening"]),
        new("market.sales_quality_ranking", "Rank companies by the quality of their monthly sales, optionally in one industry.",
            [new("industry", Name, "the industry as written"), Period(), new("limit", Number, "how many rows")],
            ["رتبه‌بندی کیفیت فروش ماهانه شرکت‌ها", "بهترین فروش ماهانه در صنعت سیمان"],
            ["monthly_sales_quality_ranking"]),
        new("market.technical_radar", "Show the market's technical radar (signals across the market).",
            [],
            ["رادار تکنیکال بازار", "امروز چه سیگنال‌های تکنیکالی در بازار هست؟"],
            [TechnicalRadarCapability.Code]),
        new("market.value", "Read trading data of named symbols: traded value, volume, trades, price or an average over past days (not a screen).",
            [Symbols(),
             new("expression", Expression, "a value expression in the Market Filter language, e.g. avg(volume, 30)", Required: true, Critical: true, ValueExpression: true)],
            ["ارزش معاملات امروز فولاد چقدر بود؟", "میانگین حجم ۲۰ روز اخیر شپنا"],
            [], IntentExecutability.Planned),

        // One symbol
        new("symbol.snapshot", "A short overview card of one symbol (price, change, key ratios) when the user names only the symbol or asks for its summary.",
            [Symbol()],
            ["فولاد", "خلاصهٔ وضعیت شستا"],
            [SymbolSnapshotCapability.Code]),
        new("symbol.metric", "One or more financial metrics of one or more symbols (P/E, EPS, price, monthly sales, …).",
            [Symbols(), Metrics(required: true), Period()],
            ["P/E فولاد چند است؟", "سود هر سهم خودرو و خساپا"],
            ["symbol_metric_lookup"]),
        new("symbol.compare", "Compare several symbols side by side, optionally on chosen metrics or within their industry.",
            [Symbols(), Metrics()],
            ["فولاد و فملی را مقایسه کن", "مقایسهٔ P/E شپنا و شبندر"],
            [SymbolComparisonCapability.Code, "symbol_pair_within_industry"]),
        new("symbol.analysis", "A comprehensive written analysis of one symbol.",
            [Symbol(), new("topic", Name, "the aspect asked about, if any"), Period()],
            ["فولاد را تحلیل کن", "تحلیل جامع شپنا"],
            ["comprehensive_analysis"]),
        new("symbol.technical", "The technical overview of one symbol (trend, indicators, support and resistance).",
            [Symbol()],
            ["وضعیت تکنیکال فولاد", "تحلیل تکنیکال خودرو"],
            [TechnicalOverviewCapability.Code]),
        new("symbol.disclosures", "Codal disclosures of a company, optionally of a type or period.",
            [Symbol(required: false), new("disclosure_type", Name, "the kind of disclosure as written"), Period()],
            ["آخرین اطلاعیه‌های فولاد", "گزارش‌های کدال شپنا در آذر"],
            ["disclosure_listing"]),

        // Valuation
        new("valuation.gauges", "The valuation gauges of one symbol (P/E, P/S and equilibrium price).",
            [Symbol(), Metrics()],
            ["گیج‌های ارزش‌گذاری شاراک", "قیمت تعادلی فولاد"],
            [ValuationGaugeCapability.Code]),
        new("valuation.industry_relative", "Relative valuation of a symbol against its industry, or a ranking or summary of an industry.",
            [Symbol(required: false), new("industry", Name, "the industry as written"), new("limit", Number, "how many rows")],
            ["شگل را با صنعت خودش مقایسه کن", "ارزش‌گذاری نسبی صنعت شوینده"],
            ["symbol_vs_industry_relative_valuation", "industry_relative_valuation_ranking", "industry_relative_valuation_summary"]),
        new("valuation.green_ranking", "The list or ranking of shares whose three valuation gauges are green.",
            [],
            ["کدام سهم‌ها هر سه عقربه‌شان سبز است؟", "رتبه‌بندی سهام سه‌سبز"],
            [GreenValuationRankingCapability.Code]),

        // Company data
        new("company.monthly_activity", "Monthly sales or production-and-sales of one company over time.",
            [Symbol(), Choice("measure", "sales only, or production and sales", "sales", "production_and_sales"), Period()],
            ["روند فروش ماهانه فولاد", "تولید و فروش کگل در شش ماه اخیر"],
            ["monthly_activity_trend", ProductionSalesTrendCapability.Code]),
        new("company.product_sales", "Sales of a company's products: value, trend, comparison between months, or product mix.",
            [Symbol(), new("product", Name, "the product as written"),
             Choice("view", "what to show", "value", "trend", "comparison", "mix"), Period()],
            ["ترکیب فروش محصولات فولاد", "فروش ورق گرم فولاد در آبان چقدر بود؟"],
            ["product_sales_value", "product_sales_trend", "monthly_product_comparison", "product_revenue_mix"]),
        new("company.statement", "A financial statement of a company as a table or an analysis (income, balance sheet, cash flow).",
            [Symbol(), Choice("statement", "which statement", "income", "balance_sheet", "cash_flow", "any"),
             Choice("view", "table or written analysis", "table", "analysis"), Metrics(), Period()],
            ["صورت سود و زیان فولاد", "ترازنامه سال ۱۴۰۳ شپنا را تحلیل کن"],
            ["financial_statement_table", "financial_statement_period_analysis", "registered_financial_source"]),
        // Feature 162 Report Discussion: answered from the report shown in the conversation, not from the registry.
        new("report.discuss", "Interpret a report shown in the chat, or answer a question about it.",
            [Symbol(), Choice("report", "which report", "income_statement", "balance_sheet", "monthly_sales")],
            ["این گزارش را تفسیر کن", "هزینه مالی این فصل بخاطر چیه؟"],
            [ReportDiscussionExecutionRoute.Code]),
        new("company.find_by_value", "Find the company whose financial statement has a given value.",
            [new("numbers", Number, "the values as written", Required: true, Critical: true, Multiple: true), Metrics()],
            ["کدام شرکت درآمدش ۳۳۰۰۵۰۸ بوده؟", "نمادی با سود خالص ۱۲۵۰ میلیارد"],
            ["financial_statement_value_search"]),
        new("company.ime_sales", "A company's sales on the Iran Mercantile Exchange in the current month and the estimate of its monthly report.",
            [Symbol()],
            ["فروش بورس کالای فولاد این ماه", "تخمین گزارش ماهانه کگل از بورس کالا"],
            [ImeSalesPreviewCapability.Code]),
        new("company.ime_price", "The price trend of a company's product on the Iran Mercantile Exchange.",
            [Symbol(), new("product", Name, "the product as written")],
            ["روند قیمت گندله کگهر در بورس کالا", "قیمت میلگرد ذوب در بورس کالا"],
            [ImeProductPriceCapability.Code]),

        // Funds and shareholders
        new("funds.portfolio", "The monthly portfolio of an investment fund.",
            [new("fund", Fund, "the fund as written", Required: true, Critical: true), Period()],
            ["پرتفوی صندوق اهرم", "صندوق آگاس در آبان چه خرید؟"],
            [FundPortfolioCapability.Code]),
        new("funds.holders", "Which funds hold a share, or entered or left it in a period.",
            [Symbol(), Choice("change", "holding now, or entering/leaving", "holding", "entered", "exited"), Period()],
            ["کدام صندوق‌ها فولاد دارند؟", "صندوق‌هایی که در سه ماه اخیر از شپنا خارج شدند"],
            [FundHoldersCapability.Code]),
        new("funds.category_list", "The list of funds of one category (fixed income, equity, leveraged, gold, …).",
            [new("category", Name, "the fund category as written", Required: true)],
            ["فهرست صندوق‌های درآمد ثابت", "صندوق‌های طلا کدامند؟"],
            [FundCategoryListCapability.Code]),
        new("funds.green_buyers", "Funds that bought shares whose three valuation gauges are green.",
            [],
            ["کدام صندوق‌ها سهام سه‌سبز خریدند؟", "خرید صندوق‌ها در سهم‌های ارزان"],
            [GreenValueFundBuyersCapability.Code]),
        new("shareholders.major", "The major shareholders (≥ 1%) of a share and their changes.",
            [Symbol(), Period()],
            ["سهامداران عمده فولاد", "فولاد دست کیه؟"],
            [MajorShareholdersCapability.Code]),
        new("shareholders.holdings", "The shares that a major shareholder holds.",
            [new("holder", Holder, "the shareholder as written", Required: true, Critical: true)],
            ["سازمان تأمین اجتماعی سهامدار چه سهم‌هایی است؟", "پرتفوی بانک ملت در بورس"],
            [ShareholderHoldingsCapability.Code]),
        new("shareholders.green_buyers", "Major shareholders that bought shares whose three valuation gauges are green.",
            [],
            ["کدام سهامداران عمده سهام سه‌سبز خریدند؟", "خرید عمده‌ها در سهم‌های سه‌سبز"],
            [GreenValueMajorHolderBuyersCapability.Code]),

        // Options
        new("options.compare", "The option contracts of an underlying: chain, calls or puts, comparison of contracts.",
            [Symbol(description: "the underlying or contract symbol as written"), Choice("side", "calls or puts", "call", "put", "both"),
             Period("the expiry as written")],
            ["اختیار خریدهای اخابر", "زنجیره اختیار فروش شستا"],
            [OptionComparisonCapability.Code]),
        new("options.contract_analysis", "Analysis of one option contract (Greeks, break-even, value).",
            [Symbol(description: "the contract symbol as written")],
            ["تحلیل ضخود۱۰۰۴", "گریک‌های ضمخا۹۰۲۱"],
            [OptionAnalyticsCapability.ContractAnalysisCode]),
        new("options.volatility", "Implied and historical volatility of an underlying or contract.",
            [Symbol()],
            ["نوسان ضمنی اخابر", "نوسان تاریخی و ضمنی خودرو"],
            [OptionAnalyticsCapability.VolatilityCode]),
        new("options.scenario", "Profit and loss of an option position under price scenarios.",
            [Symbol(description: "the contract symbol as written"), new("quantity", Number, "the number of contracts", Critical: true),
             new("move", Number, "the price move of the underlying", Critical: true)],
            ["سود و زیان ضمخا۹۰۲۱ اگر اخابر ۱۰ درصد بالا برود", "سناریوی سررسید ضخود۱۰۰۴"],
            [OptionAnalyticsCapability.ScenarioCode]),
        new("options.screen", "Find option contracts that meet conditions (spread, leverage, moneyness, volume).",
            [Symbol(required: false, description: "the underlying as written"), new("conditions", Name, "the conditions as written", Multiple: true)],
            ["اختیار خریدهای اخابر با اسپرد کمتر از ۵ درصد", "پرمعامله‌ترین اختیارهای امروز"],
            [OptionAnalyticsCapability.ScreenCode]),
        new("options.hedge", "Protect a share position with put options (protective put).",
            [Symbol(description: "the share to protect as written"), new("quantity", Number, "the number of shares held", Critical: true)],
            ["پوشش ریسک ۱۰۰ هزار سهم شستا", "چطور فولادم را با اختیار فروش بیمه کنم؟"],
            [OptionAnalyticsCapability.HedgeCode]),
        new("options.select", "Choose and size an option contract for a view and a budget.",
            [Symbol(required: false, description: "the underlying as written"), Choice("side", "calls or puts", "call", "put", "both"),
             new("budget", Number, "the money to spend", Critical: true)],
            ["با ۲۰۰ میلیون تومان کدام اختیار خرید اهرم را بخرم؟", "بهترین اختیار خرید خودرو برای یک ماه"],
            [OptionAnalyticsCapability.SelectionCode]),
        new("options.underlyings", "Which symbols have option contracts.",
            [Choice("side", "calls or puts", "call", "put", "both")],
            ["کدام نمادها اختیار معامله دارند؟", "نمادهای دارای اختیار فروش"],
            [OptionAnalyticsCapability.UnderlyingsCode]),

        // Assistant
        new("insight.explain", "Explain an alert or insight the user received from Sapio.",
            [],
            ["این هشدار را توضیح بده", "این پیام یعنی چه؟"],
            ["personalized_insight_explanation"]),
        new("help.guide", "Greeting, what Sapio can do, how to use it, credits and plans.",
            [],
            ["سلام", "چه سؤال‌هایی می‌توانم بپرسم؟"],
            [AssistantHelpCapability.Code]),
        new("advice.personal", "A personal buy/sell/hold recommendation or price prediction for the user.",
            [Symbol(required: false)],
            ["فولاد بخرم یا نه؟", "شستا تا آخر ماه چقدر می‌شود؟"],
            [], IntentExecutability.NotPlanned)
    ];
}
