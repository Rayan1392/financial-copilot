using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Every Persian label, flag text and sentence of the option analytics text answer (Feature 170). One owner, so the
/// rule "measure, never recommend" can be checked: none of these strings may contain «بهترین», «مناسب», «پیشنهاد» or
/// «فرصت». The web cards have their own wording module with the same rule.
/// </summary>
public static class OptionAnalyticsWording
{
    public const string ContractTitle = "تحلیل قرارداد";
    public const string VolatilityTitle = "نوسان";
    public const string Disclaimer = "این ارقام با مدل بلک–شولز از دادهٔ بازار محاسبه شده‌اند؛ ارزش نظری قیمت هدف نیست و پیش‌بینی قطعی یا توصیهٔ سرمایه‌گذاری نیست.";

    public static readonly IReadOnlyDictionary<string, string> Flags = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["underlying_halted"] = "نماد پایه در روز محاسبه متوقف است؛ ارقام بر پایهٔ آخرین قیمت است.",
        ["underlying_status_unknown"] = "وضعیت معاملاتی نماد پایه برای این روز ثبت نشده است.",
        ["contract_halted"] = "قرارداد در روز محاسبه متوقف است.",
        ["contract_status_unknown"] = "وضعیت معاملاتی قرارداد برای این روز ثبت نشده است.",
        ["underlying_at_upper_limit"] = "سهم پایه در سقف دامنهٔ نوسان است (احتمال صف خرید).",
        ["underlying_at_lower_limit"] = "سهم پایه در کف دامنهٔ نوسان است (احتمال صف فروش).",
        ["order_book_not_current"] = "عمق سفارش به‌روز نیست.",
        ["one_sided_book"] = "سفارش فقط در یک سمت هست؛ قیمت میانی ساخته نشد.",
        ["no_orders"] = "سفارشی در عمق بازار نیست.",
        ["wide_spread"] = "فاصلهٔ سرخط خرید و فروش بیش از ۱۰٪ است.",
        ["not_traded_today"] = "قرارداد امروز معامله نشده است.",
        ["historical_window_incomplete"] = "تاریخچهٔ قیمت برای همهٔ بازه‌های نوسان تاریخی کافی نیست."
    };

    public static readonly IReadOnlyDictionary<string, string> Missing = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["no_risk_free_rate"] = "نرخ بدون ریسک برای این روز ثبت نشده است",
        ["no_historical_volatility"] = "نوسان تاریخی کافی نیست",
        ["no_market_price"] = "قیمت بازار امروز وجود ندارد",
        ["at_expiry"] = "قرارداد امروز سررسید می‌شود",
        ["no_two_sided_book"] = "دو سمت سفارش موجود نیست",
        ["implied_volatility_not_solved"] = "نوسان ضمنی برای این قیمت یافت نشد",
        ["no_price"] = "قیمتی برای محاسبه نیست",
        ["insufficient_history"] = "تاریخچه کافی نیست",
        ["non_positive_close"] = "قیمت پایانی نامعتبر در تاریخچه",
        ["invalid_input"] = "ورودی نامعتبر"
    };

    public static readonly IReadOnlyDictionary<string, string> SolverFailures = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["below_intrinsic"] = "قیمت زیر ارزش ذاتی تنزیل‌شده است",
        ["above_upper_bound"] = "قیمت از سقف مدل بالاتر است",
        ["expiry_too_near"] = "کمتر از یک روز تا سررسید مانده است",
        ["below_volatility_range"] = "نوسان ضمنی کمتر از ۱٪ است",
        ["above_volatility_range"] = "نوسان ضمنی بیش از ۵۰۰٪ است",
        ["no_convergence"] = "محاسبه به جواب نرسید",
        ["invalid_input"] = "ورودی نامعتبر"
    };

    public static readonly IReadOnlyDictionary<string, string> Basis = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["mid"] = "میانگین سرخط خرید و فروش",
        ["last_trade"] = "آخرین معاملهٔ امروز",
        ["close"] = "قیمت پایانی",
        ["none"] = "قیمت بازار ندارد"
    };

    public static readonly IReadOnlyDictionary<string, string> Moneyness = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["in_the_money"] = "در سود",
        ["at_the_money"] = "در حوالی قیمت اعمال",
        ["out_of_the_money"] = "در زیان"
    };

    public static readonly IReadOnlyDictionary<OptionAnalyticsFailure, string> Failures = new Dictionary<OptionAnalyticsFailure, string>
    {
        [OptionAnalyticsFailure.UnknownContract] = "{0} قرارداد اختیار معاملهٔ فعالی نیست.",
        [OptionAnalyticsFailure.ContractExpired] = "قرارداد {0} سررسید شده است.",
        [OptionAnalyticsFailure.NoOptionContracts] = "برای {0} قرارداد اختیار معاملهٔ فعالی ثبت نشده است.",
        [OptionAnalyticsFailure.ExpiryNotListed] = "این سررسید برای {0} فهرست نشده است.",
        [OptionAnalyticsFailure.NoUnderlyingPrice] = "قیمت سهم پایهٔ {0} ثبت نشده است؛ ارقام اختیار محاسبه نشد."
    };

    // ── Feature 171: scenarios ──────────────────────────────────────────────

    public const string ScenarioTitle = "سناریوی سود و زیان";
    public const string ScenarioNote = "این جدول نتیجهٔ حرکت‌های فرضی قیمت، زمان و نوسان است، نه احتمال رخ دادن آن‌ها؛ ارزش پیش از سررسید با مدل حساب شده و در بازار کم‌عمق شاید بستن موقعیت به همین قیمت ممکن نباشد.";
    /// <summary>Exercise is not automatic: the assumption behind every figure at expiry (OQ-237).</summary>
    public const string ScenarioExerciseAssumption = "نتیجهٔ سررسید با این فرض حساب شده است: تسویه فیزیکی است و دارنده هر جا که اعمال پس از کارمزد به سود او باشد درخواست اعمال می‌دهد. اعمال خودکار نیست؛ بدون درخواست، قرارداد در سود هم ممکن است بدون اعمال منقضی شود. نتیجهٔ تسویهٔ نقدی می‌تواند فرق کند.";
    public const string ShareLegWithoutFees = "سهمِ کاورد کال بدون کارمزد خرید و فروش سهم حساب شده است.";
    public const string ScenarioLimits = "سناریو در این حدود محاسبه می‌شود: تغییر قیمت سهم تا ۵۰٪ بالا یا پایین (حداکثر ۲۱ نقطه)، حداکثر ۳ تعداد روز دلخواه پیش از سررسید، و تغییر نوسان تا ۵۰ واحد (حداکثر ۵ مقدار).";

    public static readonly IReadOnlyDictionary<string, string> Positions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["long_call"] = "خرید اختیار خرید",
        ["short_call"] = "فروش اختیار خرید",
        ["long_put"] = "خرید اختیار فروش",
        ["short_put"] = "فروش اختیار فروش",
        ["covered_call"] = "کاورد کال (سهم و فروش اختیار خرید)"
    };

    public static readonly IReadOnlyDictionary<string, string> EntrySources = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["user"] = "قیمتی که نوشتید",
        ["ask_fill"] = "سرخط فروش بازار",
        ["bid_fill"] = "سرخط خرید بازار",
        ["market_basis"] = "قیمت بازار"
    };

    // ── Change 171 scenario-direct-answer-and-feasibility ───────────────────

    /// <summary>{0} underlying, {1} change, {2} price.</summary>
    public const string HeadlineUp = "اگر {0} {1} بالا برود ({2} ریال)";
    public const string HeadlineDown = "اگر {0} {1} پایین بیاید ({2} ریال)";
    public const string HeadlineNoChange = "اگر قیمت {0} تا سررسید تغییر نکند ({1} ریال)";

    /// <summary>{0} quantity, {1} contract, {2} shares, {3} capital.</summary>
    public static readonly IReadOnlyDictionary<string, string> HeadlinePosition = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["total_paid"] = "{0} قرارداد {1} ({2} سهم) با {3} ریال هزینه",
        ["net_capital"] = "{0} قرارداد {1} ({2} سهم) با {3} ریال سرمایهٔ خالص",
        ["premium_received"] = "{0} قرارداد {1} ({2} سهم) با {3} ریال پریمیوم دریافتی"
    };

    public const string AtExpiry = "در سررسید";
    public const string Today = "اگر امروز برسد";

    /// <summary>{0} Jalali date.</summary>
    public const string ByDate = "اگر تا {0} برسد";

    public const string Profit = "سود";
    public const string Loss = "زیان";
    public const string NoProfitLoss = "بدون سود و زیان";
    public const string OnPremiumReceived = "نسبت به پریمیوم دریافتی";
    public const string NotFeasibleByDate = "با دامنهٔ نوسان تا این روز شدنی نیست";

    /// <summary>{0} sessions.</summary>
    public const string MinimumSessions = "رسیدن به این قیمت دست‌کم {0} جلسهٔ معاملاتی طول می‌کشد";
    public const string NotFeasibleToday = "پس امروز شدنی نیست";
    public const string FeasibleToday = "این قیمت امروز در دامنهٔ نوسان است.";
    public const string FeasibilityUnknown = "دامنهٔ نوسان سهم پایه ثبت نشده است؛ شدنی بودن هر حرکت معلوم نیست.";
    public const string BandFromEarlierDay = "دامنهٔ نوسان امروز ثبت نشده است؛ دامنهٔ آخرین روز ثبت‌شده به کار رفت.";
    public const string SessionsNote = "جلسه‌های معاملاتی شنبه تا چهارشنبه شمرده شده‌اند، بدون احتساب تعطیلات رسمی.";
    public const string InfeasibleMark = "* با دامنهٔ نوسان تا آن روز شدنی نیست.";

    /// <summary>{0} price, {1} distance; then the outcome sentence.</summary>
    public const string ThresholdAtOrBelow = "اگر قیمت سهم در سررسید {0} ریال یا کمتر باشد ({1})";
    public const string ThresholdAtOrAbove = "اگر قیمت سهم در سررسید {0} ریال یا بیشتر باشد ({1})";

    /// <summary>{0} capital.</summary>
    public static readonly IReadOnlyDictionary<string, string> ThresholdOutcomes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["full_loss"] = "زیان کامل در سررسید: کل {0} ریال پرداختی از دست می‌رود.",
        ["premium_kept"] = "اعمال برای دارنده سودی ندارد؛ اگر اعمال نکند، کل پریمیوم برای شما می‌ماند.",
        ["not_exercised"] = "اعمال برای دارنده سودی ندارد؛ اگر اعمال نکند، سهم نزد شما می‌ماند."
    };

    public static readonly IReadOnlyDictionary<string, string> VolatilitySources = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["implied_at_basis"] = "نوسان ضمنی قرارداد",
        ["historical"] = "نوسان تاریخی سهم پایه",
        ["not_needed"] = "لازم نیست (فقط سررسید)"
    };

    public static readonly IReadOnlyDictionary<OptionScenarioFailure, string> ScenarioFailures = new Dictionary<OptionScenarioFailure, string>
    {
        [OptionScenarioFailure.UnknownContract] = "{0} قرارداد اختیار معاملهٔ فعالی نیست.",
        [OptionScenarioFailure.ContractExpired] = "قرارداد {0} سررسید شده است.",
        [OptionScenarioFailure.NoUnderlyingPrice] = "قیمت سهم پایهٔ {0} ثبت نشده است؛ سناریو محاسبه نشد.",
        [OptionScenarioFailure.NoEntryPrice] = "قرارداد {0} امروز قیمت بازار ندارد؛ قیمت ورود خود را هم بنویسید، مثلاً «{0} را با قیمت ۸۰۰ خریدم، در سررسید چه می‌شود؟».",
        [OptionScenarioFailure.NoVolatility] = "برای {0} نوسان ضمنی یا تاریخی کافی نیست؛ سناریوی پیش از سررسید محاسبه نشد.",
        [OptionScenarioFailure.NoRiskFreeRate] = "نرخ بدون ریسک ثبت نشده است؛ سناریوی {0} محاسبه نشد.",
        [OptionScenarioFailure.PositionNotForContract] = "{0} اختیار فروش است؛ کاورد کال فقط با اختیار خرید ساخته می‌شود.",
        [OptionScenarioFailure.AxesRejected] = ScenarioLimits
    };

    // ── Feature 172: IV history ─────────────────────────────────────────────

    public const string HistoryTitle = "نوسان ضمنی در برابر گذشتهٔ خودش";

    /// <summary>{0} side, {1} latest IV, {2} date, {3} contract.</summary>
    public const string HistoryLatest = "{0}: نوسان ضمنی آخرین روز {1} ({2}، قرارداد {3})";

    /// <summary>{0} minimum, {1} maximum, {2} position in the range.</summary>
    public const string HistoryRank = "کمینه و بیشینهٔ بازه {0} تا {1}؛ جایگاه آخرین مقدار میان این دو {2} است (۰٪ یعنی کمینه، ۱۰۰٪ یعنی بیشینه)";

    /// <summary>{0} share of days.</summary>
    public const string HistoryPercentile = "در {0} روزهای بازه نوسان ضمنی کمتر از آخرین مقدار بوده است";

    public const string HistoryFlatRange = "کمینه و بیشینهٔ بازه برابرند؛ جایگاه در بازه معنا ندارد";

    /// <summary>{0} count, {1} from, {2} to, {3} window.</summary>
    public const string HistoryWindow = "{0} روز داده از {1} تا {2} (بازهٔ حداکثر {3} روز معاملاتی)";

    /// <summary>{0} count, {1} minimum.</summary>
    public const string HistoryInsufficient = "تنها {0} روز داده هست؛ برای مقایسه با گذشته دست‌کم {1} روز لازم است";

    public const string HistoryNone = "هنوز تاریخچه‌ای از نوسان ضمنی ثبت نشده است";

    /// <summary>{0} count, {1} date.</summary>
    public const string HistoryBackfilled = "{0} روز از این داده‌ها تا {1} از قیمت پایانی همان روز بازسازی شده است";

    public const string HistoryBasis = "مقدار هر روز: نوسان ضمنی قرارداد نزدیک به قیمت سهم در نزدیک‌ترین سررسیدِ دست‌کم ۱۴ روزه.";

    // ── Feature 172: screen ─────────────────────────────────────────────────

    public const string ScreenTitle = "غربال اختیار معامله";
    public const string ScreenWholeMarket = "همهٔ بازار";
    public const string ScreenNoFilters = "بدون فیلتر";
    public const string ScreenNote = "این فهرست فقط نتیجهٔ فیلتر و ترتیبی است که خواستید؛ نشانهٔ خرید یا فروش نیست.";

    /// <summary>{0} total matches, {1} universe size.</summary>
    public const string ScreenCounts = "{0} قرارداد از {1} قرارداد قابل معامله با فیلترها جور است.";

    /// <summary>{0} rows shown, {1} total.</summary>
    public const string ScreenFirstRows = "{0} ردیف نخست از {1} ردیف:";

    /// <summary>{0} Jalali date, {1} computed at.</summary>
    public const string ScreenSnapshotTime = "قیمت، ارزش نظری، نوسان و یونانی‌ها: پایان روز {0} (محاسبه {1})";

    /// <summary>{0} observed at.</summary>
    public const string ScreenBookTime = "سرخط، اسپرد و عمق: {0}";

    public const string ScreenBookNotCurrent = "سرخط، اسپرد و عمق: به‌روز نیست";

    /// <summary>{0} observed at.</summary>
    public const string ScreenOpenInterestTime = "موقعیت باز: {0}";

    public const string ScreenDefaultSort = " (پیش‌فرض)";

    public static readonly IReadOnlyDictionary<string, string> ScreenFields = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["side"] = "نوع",
        ["days_to_expiry"] = "روز تا سررسید",
        ["moneyness"] = "وضعیت",
        ["delta"] = "قدر مطلق دلتا",
        ["open_interest"] = "موقعیت باز",
        ["trade_value"] = "ارزش معاملات (ریال)",
        ["relative_spread"] = "اسپرد نسبی",
        ["depth"] = "حجم سرخط هر دو سمت",
        ["implied_volatility"] = "نوسان ضمنی",
        ["implied_to_historical"] = "نسبت نوسان ضمنی به تاریخی ۹۰ روزه",
        ["difference"] = "اختلاف ارزش نظری با بازار"
    };

    public static readonly IReadOnlyDictionary<string, string> ScreenSortKeys = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["open_interest"] = "موقعیت باز",
        ["difference"] = "اختلاف ارزش نظری با بازار",
        ["implied_to_historical"] = "نسبت نوسان ضمنی به تاریخی",
        ["effective_leverage"] = "اهرم مؤثر",
        ["theta_to_price"] = "نسبت تتا به قیمت",
        ["relative_spread"] = "اسپرد نسبی",
        ["days_to_expiry"] = "روز تا سررسید"
    };

    public static readonly IReadOnlyDictionary<string, string> ScreenDirections = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["descending"] = "از زیاد به کم",
        ["ascending"] = "از کم به زیاد"
    };

    public static readonly IReadOnlyDictionary<string, string> Sides = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["call"] = "اختیار خرید",
        ["put"] = "اختیار فروش"
    };

    public const string ScreenCatalogue =
        "فیلترهای قابل استفاده: نوع (خرید یا فروش)، روز تا سررسید، در سود یا زیان یا حوالی قیمت اعمال، قدر مطلق دلتا (۰ تا ۱)، " +
        "حداقل موقعیت باز، حداقل ارزش معاملات، حداکثر اسپرد (درصد)، حداقل حجم سرخط، بازهٔ نوسان ضمنی (درصد)، " +
        "بازهٔ نسبت نوسان ضمنی به تاریخی و بازهٔ اختلاف ارزش نظری با بازار (درصد). ترتیب: موقعیت باز، اختلاف ارزش نظری، " +
        "نسبت نوسان ضمنی به تاریخی، اهرم مؤثر، نسبت تتا به قیمت، اسپرد یا روز تا سررسید. " +
        "مثال: «اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵».";

    public static readonly IReadOnlyDictionary<OptionScreenUnavailableReason, string> ScreenFailures = new Dictionary<OptionScreenUnavailableReason, string>
    {
        [OptionScreenUnavailableReason.NoSnapshot] = "محاسبهٔ روزانهٔ اختیارها هنوز انجام نشده است؛ غربال پس از نخستین محاسبهٔ پایان روز در دسترس است.",
        [OptionScreenUnavailableReason.NoOptionContracts] = "برای {0} قرارداد اختیار معاملهٔ فعالی ثبت نشده است.",
        [OptionScreenUnavailableReason.NoMatches] = "هیچ قراردادی با این فیلترها جور نیست. فیلترها را بازتر کنید، مثلاً اسپرد یا روز تا سررسید را بیشتر بگیرید.",
        [OptionScreenUnavailableReason.InvalidFilters] = "این فیلتر یا ترتیب را نمی‌توانم بخوانم یا مقدارش خارج از بازهٔ مجاز است."
    };

    public static IEnumerable<string> All =>
        new[]
            {
                ContractTitle, VolatilityTitle, Disclaimer, ScenarioTitle, ScenarioNote, ScenarioExerciseAssumption, ShareLegWithoutFees, ScenarioLimits,
                HeadlineUp, HeadlineDown, HeadlineNoChange, AtExpiry, Today, ByDate, Profit, Loss, NoProfitLoss,
                OnPremiumReceived, NotFeasibleByDate, MinimumSessions, NotFeasibleToday, FeasibleToday, FeasibilityUnknown,
                BandFromEarlierDay, SessionsNote, InfeasibleMark, ThresholdAtOrBelow, ThresholdAtOrAbove,
                HistoryTitle, HistoryLatest, HistoryRank, HistoryPercentile, HistoryFlatRange, HistoryWindow,
                HistoryInsufficient, HistoryNone, HistoryBackfilled, HistoryBasis,
                ScreenTitle, ScreenWholeMarket, ScreenNoFilters, ScreenNote, ScreenCounts, ScreenFirstRows,
                ScreenSnapshotTime, ScreenBookTime, ScreenBookNotCurrent, ScreenOpenInterestTime, ScreenDefaultSort,
                ScreenCatalogue
            }
            .Concat(Flags.Values).Concat(Missing.Values).Concat(SolverFailures.Values)
            .Concat(Basis.Values).Concat(Moneyness.Values).Concat(Failures.Values)
            .Concat(Positions.Values).Concat(EntrySources.Values).Concat(VolatilitySources.Values).Concat(ScenarioFailures.Values)
            .Concat(HeadlinePosition.Values).Concat(ThresholdOutcomes.Values)
            .Concat(ScreenFields.Values).Concat(ScreenSortKeys.Values).Concat(ScreenDirections.Values).Concat(Sides.Values)
            .Concat(ScreenFailures.Values);

    public static string Flag(string code) => Flags.GetValueOrDefault(code, code);

    public static string Reason(OptionFigure figure) =>
        figure.SolverFailure is { } solver && SolverFailures.TryGetValue(solver, out var solverText)
            ? solverText
            : figure.Missing is { } missing ? Missing.GetValueOrDefault(missing, missing) : string.Empty;
}

/// <summary>Feature 188 part A: Persian text of the underlyings list. Neutral (OQ-193): no ranking or advice words.</summary>
public static class OptionUnderlyingsWording
{
    public static readonly IReadOnlyDictionary<OptionUnderlyingsSide, string> Titles = new Dictionary<OptionUnderlyingsSide, string>
    {
        [OptionUnderlyingsSide.Any] = "نمادهای دارای اختیار معامله: {0} نماد",
        [OptionUnderlyingsSide.Puts] = "نمادهای دارای اختیار فروش: {0} نماد (از {1} نماد دارای اختیار معامله)",
        [OptionUnderlyingsSide.Calls] = "نمادهای دارای اختیار خرید: {0} نماد (از {1} نماد دارای اختیار معامله)"
    };

    public static readonly IReadOnlyDictionary<OptionUnderlyingClass, string> Classes = new Dictionary<OptionUnderlyingClass, string>
    {
        [OptionUnderlyingClass.Share] = "سهم",
        [OptionUnderlyingClass.FundUnit] = "واحد صندوق",
        [OptionUnderlyingClass.Unknown] = "نوع نامعلوم"
    };

    public const string Order = "ترتیب: موقعیت باز اختیار فروش، از بیشتر به کمتر. فقط قراردادهای سررسیدنشده شمرده شده‌اند.";
    public const string MoreRows = "و {0} نماد دیگر در کارت.";
    public const string SymbolHas = "{0} اختیار معامله دارد: {1} اختیار فروش و {2} اختیار خرید سررسیدنشده.";
    public const string NoPutsButCalls = "{0} اکنون اختیار فروش سررسیدنشده‌ای ندارد؛ {2} اختیار خرید دارد.";
    public const string NoCallsButPuts = "{0} اکنون اختیار خرید سررسیدنشده‌ای ندارد؛ {1} اختیار فروش دارد.";
    public const string SymbolHasNone = "{0} اختیار معامله ندارد؛ هیچ قرارداد اختیار سررسیدنشده‌ای برای این نماد ثبت نشده است.";
    public const string NoneListed = "اکنون هیچ قرارداد اختیار معاملهٔ سررسیدنشده‌ای ثبت نشده است.";
    public const string BookTime = "اختیارهای فروش با سفارش فروش از دفتر سفارش {0} شمرده شده‌اند.";
    public const string BookNotCurrent = "دفتر سفارش جلسهٔ جاری در دست نیست؛ شمار اختیارهای فروش با سفارش فروش نشان داده نشده است.";

    public static IEnumerable<string> All =>
        Titles.Values.Concat(Classes.Values).Concat(
        [
            Order, MoreRows, SymbolHas, NoPutsButCalls, NoCallsButPuts, SymbolHasNone, NoneListed, BookTime, BookNotCurrent
        ]);
}

/// <summary>
/// The one text rendering of <see cref="OptionAnalytics"/>: the persisted message text, the text fallback and the
/// Telegram reply all come from here. Deterministic: the same payload gives the same text.
/// </summary>
public static class OptionAnalyticsTextComposer
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static string Compose(OptionAnalytics analytics) => analytics switch
    {
        { Kind: OptionAnalyticsKind.ContractAnalysis, Contract: { } contract } => Contract(contract),
        { Kind: OptionAnalyticsKind.Volatility, Volatility: { } volatility } => Volatility(volatility),
        { Kind: OptionAnalyticsKind.Scenario, Scenario: { } scenario } => Scenario(scenario),
        { Kind: OptionAnalyticsKind.Screen, Screen: { } screen } => Screen(screen),
        { Kind: OptionAnalyticsKind.Underlyings, Underlyings: { } underlyings } => Underlyings(underlyings),
        { Kind: OptionAnalyticsKind.Hedge, Hedge: { } hedge } => OptionHedgeTextComposer.Compose(hedge),
        { Kind: OptionAnalyticsKind.Selection, Selection: { } selection } => OptionSelectionTextComposer.Compose(selection),
        _ => OptionAnalyticsWording.Disclaimer
    };

    /// <summary>Rows listed in the text answer and Telegram; the card shows all.</summary>
    public const int UnderlyingsTextRows = 40;

    /// <summary>Feature 188 part A: the list, or the facts of one symbol. No model figure, so no Black–Scholes note.</summary>
    private static string Underlyings(OptionUnderlyingsAnalysis a)
    {
        var builder = new StringBuilder();
        if (a.RequestedSymbol is { } symbol && a.Rows.Count == 1)
        {
            var row = a.Rows[0];
            var sentence = a.Side switch
            {
                OptionUnderlyingsSide.Puts when row.ActivePuts == 0 => OptionUnderlyingsWording.NoPutsButCalls,
                OptionUnderlyingsSide.Calls when row.ActiveCalls == 0 => OptionUnderlyingsWording.NoCallsButPuts,
                _ => OptionUnderlyingsWording.SymbolHas
            };
            builder.AppendLine(string.Format(Invariant, sentence, row.Symbol,
                row.ActivePuts.ToString("N0", Invariant), row.ActiveCalls.ToString("N0", Invariant)));
            AppendUnderlyingRow(builder, row, null);
        }
        else
        {
            builder.AppendLine(string.Format(Invariant, OptionUnderlyingsWording.Titles[a.Side],
                a.Rows.Count.ToString("N0", Invariant), a.TotalUnderlyings.ToString("N0", Invariant)));
            builder.AppendLine(OptionUnderlyingsWording.Order);
            var number = 0;
            foreach (var row in a.Rows.Take(UnderlyingsTextRows))
                AppendUnderlyingRow(builder, row, ++number);
            if (a.Rows.Count > UnderlyingsTextRows)
                builder.AppendLine(string.Format(Invariant, OptionUnderlyingsWording.MoreRows, (a.Rows.Count - UnderlyingsTextRows).ToString("N0", Invariant)));
        }

        builder.Append(a.OrderBookObservedAt is { } book && a.Rows.Any(row => row.PutsWithAsk is not null)
            ? string.Format(Invariant, OptionUnderlyingsWording.BookTime, JalaliDateTime(book))
            : OptionUnderlyingsWording.BookNotCurrent);
        return builder.ToString();
    }

    private static void AppendUnderlyingRow(StringBuilder builder, OptionUnderlyingsRow row, int? number)
    {
        if (number is { } index)
            builder.Append(index.ToString(Invariant)).Append(". ").Append(row.Symbol)
                .Append(" (").Append(OptionUnderlyingsWording.Classes[row.UnderlyingClass]).AppendLine(")");
        var indent = number is null ? string.Empty : "   ";
        builder.Append(indent)
            .Append("اختیار خرید ").Append(row.ActiveCalls.ToString("N0", Invariant))
            .Append(" | اختیار فروش ").Append(row.ActivePuts.ToString("N0", Invariant))
            .Append(" | نزدیک‌ترین سررسید ").Append(JalaliDate(row.NearestExpiry))
            .Append(" | دورترین سررسید ").Append(JalaliDate(row.FarthestExpiry))
            .AppendLine();
        builder.Append(indent)
            .Append("موقعیت باز اختیار فروش ").Append(row.PutOpenInterest.ToString("N0", Invariant))
            .Append(" | اختیار فروش با سفارش فروش در دفتر جاری ")
            .Append(row.PutsWithAsk is { } withAsk ? withAsk.ToString("N0", Invariant) : "—")
            .AppendLine();
    }

    /// <summary>Rows listed in the text answer and Telegram (requirement 22); the card shows more.</summary>
    public const int ScreenTextRows = 10;

    public static string Unavailable(OptionScreenUnavailable unavailable)
    {
        var builder = new StringBuilder();
        builder.Append(string.Format(Invariant,
            OptionAnalyticsWording.ScreenFailures.GetValueOrDefault(unavailable.Reason, OptionAnalyticsWording.ScreenFailures[OptionScreenUnavailableReason.InvalidFilters]),
            unavailable.Underlying ?? string.Empty));
        if (unavailable.Reason == OptionScreenUnavailableReason.NoMatches && unavailable.Analysis is { } analysis)
            builder.AppendLine().Append("فیلترها: ").Append(FilterLine(analysis.Filters));
        if (unavailable.Reason == OptionScreenUnavailableReason.InvalidFilters)
            builder.AppendLine().Append(OptionAnalyticsWording.ScreenCatalogue);
        return builder.ToString();
    }

    private static string Screen(OptionScreenAnalysis s)
    {
        var builder = new StringBuilder();
        builder.Append(OptionAnalyticsWording.ScreenTitle).Append(" — ").Append(s.UnderlyingSymbol ?? OptionAnalyticsWording.ScreenWholeMarket).AppendLine();
        builder.Append("فیلترها: ").AppendLine(FilterLine(s.Filters));
        builder.Append("ترتیب: ").Append(OptionAnalyticsWording.ScreenSortKeys.GetValueOrDefault(s.SortKey, s.SortKey))
            .Append("، ").Append(OptionAnalyticsWording.ScreenDirections.GetValueOrDefault(s.SortDirection, s.SortDirection))
            .AppendLine(s.SortIsDefault ? OptionAnalyticsWording.ScreenDefaultSort : string.Empty);
        builder.AppendLine(string.Format(Invariant, OptionAnalyticsWording.ScreenCounts, s.TotalMatches.ToString("N0", Invariant), s.UniverseSize.ToString("N0", Invariant)));
        builder.AppendLine(string.Format(Invariant, OptionAnalyticsWording.ScreenSnapshotTime, JalaliDate(s.SnapshotDate), JalaliDateTime(s.SnapshotComputedAt)));
        builder.AppendLine(s.OrderBookIsCurrent && s.OrderBookObservedAt is { } book
            ? string.Format(Invariant, OptionAnalyticsWording.ScreenBookTime, JalaliDateTime(book))
            : OptionAnalyticsWording.ScreenBookNotCurrent);
        if (s.OpenInterestObservedAt is { } openInterest)
            builder.AppendLine(string.Format(Invariant, OptionAnalyticsWording.ScreenOpenInterestTime, JalaliDateTime(openInterest)));

        var rows = s.Rows.Take(ScreenTextRows).ToArray();
        builder.AppendLine(string.Format(Invariant, OptionAnalyticsWording.ScreenFirstRows, rows.Length.ToString(Invariant), s.Rows.Count.ToString(Invariant)));
        var number = 0;
        foreach (var row in rows)
        {
            number++;
            builder.Append(number.ToString(Invariant)).Append(". ").Append(row.ContractSymbol)
                .Append(" (").Append(row.Side == OptionSide.Put ? "فروش " : "خرید ").Append(row.UnderlyingSymbol)
                .Append("، اعمال ").Append(Money(row.StrikePrice)).Append("، ").Append(row.DaysToExpiry.ToString(Invariant)).Append(" روز")
                .Append("، ").Append(OptionAnalyticsWording.Moneyness.GetValueOrDefault(row.Moneyness, row.Moneyness)).Append(')')
                .AppendLine();
            builder.Append("   قیمت ").Append(Figure(row.MarketPrice, Money))
                .Append(" | ارزش نظری ").Append(Figure(row.TheoreticalValue, Money))
                .Append(" | اختلاف ").Append(Figure(row.DifferenceFromMarket, SignedPercent))
                .Append(" | نوسان ضمنی ").Append(Figure(row.ImpliedVolatility, value => Percent(value)))
                .Append(" | ضمنی به تاریخی ").Append(Figure(row.ImpliedToHistorical, value => Number(value, "0.00")))
                .Append(" | دلتا ").Append(row.Greeks is { } greeks ? Number(greeks.Delta, "0.00") : "—")
                .AppendLine();
            builder.Append("   اسپرد ").Append(Figure(row.RelativeSpread, value => Percent(value)))
                .Append(" | سرخط ").Append(row.Bid is { } bid ? Money(bid) : "—").Append(" / ").Append(row.Ask is { } ask ? Money(ask) : "—")
                .Append(" | موقعیت باز ").Append(row.OpenInterest is { } open ? open.ToString("N0", Invariant) : "—")
                .Append(" | ارزش معاملات ").Append(row.TradeValue is { } value2 ? Money(value2) : "—")
                .AppendLine();
        }

        builder.AppendLine(OptionAnalyticsWording.ScreenNote);
        builder.Append(OptionAnalyticsWording.Disclaimer);
        return builder.ToString();
    }

    private static string FilterLine(IReadOnlyList<OptionScreenFilterView> filters) =>
        filters.Count == 0
            ? OptionAnalyticsWording.ScreenNoFilters
            : string.Join("، ", filters.Select(FilterText));

    private static string FilterText(OptionScreenFilterView filter)
    {
        var label = OptionAnalyticsWording.ScreenFields.GetValueOrDefault(filter.Field, filter.Field);
        if (filter.Values is { Count: > 0 } values)
            return label + " " + string.Join(" یا ", values.Select(value =>
                OptionAnalyticsWording.Sides.GetValueOrDefault(value) ?? OptionAnalyticsWording.Moneyness.GetValueOrDefault(value, value)));
        Func<decimal, string> format = filter.Field switch
        {
            "relative_spread" or "implied_volatility" or "difference" => value => Percent(value),
            "delta" or "implied_to_historical" => value => Number(value, "0.##"),
            _ => value => value.ToString("N0", Invariant)
        };
        return (filter.Minimum, filter.Maximum) switch
        {
            ({ } low, { } high) => label + " " + format(low) + " تا " + format(high),
            ({ } low, null) => label + " دست‌کم " + format(low),
            (null, { } high) => label + " حداکثر " + format(high),
            _ => label
        };
    }

    private static void AppendHistory(StringBuilder builder, IReadOnlyList<OptionImpliedVolatilityHistoryView>? history)
    {
        if (history is not { Count: > 0 }) return;
        builder.AppendLine(OptionAnalyticsWording.HistoryTitle + ":");
        foreach (var side in history)
        {
            var sideName = side.Side == OptionSide.Put ? "اختیار فروش" : "اختیار خرید";
            if (side.Observations == 0)
            {
                builder.Append("- ").Append(sideName).Append(": ").AppendLine(OptionAnalyticsWording.HistoryNone);
                continue;
            }

            builder.Append("- ");
            if (side.Latest is { } latest && side.LatestDate is { } date)
                builder.Append(string.Format(Invariant, OptionAnalyticsWording.HistoryLatest, sideName, Percent(latest), JalaliDate(date), side.LatestContractSymbol ?? "—"));
            else
                builder.Append(sideName);
            builder.AppendLine();

            if (side.Observations < side.MinimumObservations)
            {
                builder.Append("  ").AppendLine(string.Format(Invariant, OptionAnalyticsWording.HistoryInsufficient,
                    side.Observations.ToString(Invariant), side.MinimumObservations.ToString(Invariant)));
            }
            else
            {
                if (side.Rank.Value is { } rank && side.Minimum is { } minimum && side.Maximum is { } maximum)
                    builder.Append("  ").AppendLine(string.Format(Invariant, OptionAnalyticsWording.HistoryRank,
                        Percent(minimum), Percent(maximum), Percent(rank, 0)));
                else
                    builder.Append("  ").AppendLine(OptionAnalyticsWording.HistoryFlatRange);
                if (side.Percentile.Value is { } percentile)
                    builder.Append("  ").AppendLine(string.Format(Invariant, OptionAnalyticsWording.HistoryPercentile, Percent(percentile, 0)));
            }

            if (side.WindowFrom is { } from && side.WindowTo is { } to)
                builder.Append("  ").AppendLine(string.Format(Invariant, OptionAnalyticsWording.HistoryWindow,
                    side.Observations.ToString(Invariant), JalaliDate(from), JalaliDate(to), side.WindowTradingDays.ToString(Invariant)));
            if (side.BackfilledObservations > 0 && side.BackfilledThrough is { } through)
                builder.Append("  ").AppendLine(string.Format(Invariant, OptionAnalyticsWording.HistoryBackfilled,
                    side.BackfilledObservations.ToString(Invariant), JalaliDate(through)));
        }

        builder.AppendLine(OptionAnalyticsWording.HistoryBasis);
    }

    public static string Unavailable(OptionScenarioUnavailable unavailable) =>
        string.Format(Invariant,
            OptionAnalyticsWording.ScenarioFailures.GetValueOrDefault(unavailable.Failure, OptionAnalyticsWording.ScenarioFailures[OptionScenarioFailure.UnknownContract]),
            unavailable.Subject);

    /// <summary>The price points of the text answer: −20%, −10%, 0, +10%, +20% and the requested changes.</summary>
    public static readonly IReadOnlyList<decimal> TextMoves = [-0.20m, -0.10m, 0m, 0.10m, 0.20m];

    private static readonly decimal[] DefaultReachMoves = [0.10m, -0.10m, 0.30m, -0.30m];

    private static string Scenario(OptionScenarioAnalysis s)
    {
        var builder = new StringBuilder();
        AppendHeadline(builder, s);
        builder.Append(OptionAnalyticsWording.ScenarioTitle).Append(' ').Append(s.ContractSymbol)
            .Append(" (").Append(OptionAnalyticsWording.Positions.GetValueOrDefault(s.Position, s.Position))
            .Append(' ').Append(s.UnderlyingSymbol)
            .Append("، ").Append(s.Quantity.ToString("N0", Invariant)).Append(" قرارداد")
            .Append("، قیمت اعمال ").Append(Money(s.StrikePrice))
            .Append("، سررسید ").Append(JalaliDate(s.ExpiryDate)).Append("، ").Append(s.DaysToExpiry.ToString(Invariant)).Append(" روز)")
            .AppendLine();
        builder.Append("قیمت سهم پایه: ").Append(Money(s.UnderlyingPrice)).Append(" (").Append(JalaliDateTime(s.UnderlyingObservedAt)).Append(')')
            .Append(" | قیمت ورود: ").Append(Price(s.EntryPrice))
            .Append(" (").Append(OptionAnalyticsWording.EntrySources.GetValueOrDefault(s.EntryPriceSource, s.EntryPriceSource)).Append(')')
            .AppendLine();

        var feasibilityKnown = s.BandStatus is "current" or "earlier_day";
        var extremeLabel = feasibilityKnown ? "نتیجهٔ شدنی در جدول" : "نتیجه در جدول";
        builder.Append("سربه‌سر در سررسید: ")
            .Append(s.BreakEvens.Count == 0 ? "—" : string.Join(" و ", s.BreakEvens.Select(Money)))
            .Append(" | کمترین ").Append(extremeLabel).Append(": ").Append(SignedMoney(s.Minimum.ProfitLoss)).Append(" ریال (").Append(NodeLabel(s, s.Minimum)).Append(')')
            .Append(" | بیشترین ").Append(extremeLabel).Append(": ").Append(SignedMoney(s.Maximum.ProfitLoss)).Append(" ریال (").Append(NodeLabel(s, s.Maximum)).Append(')')
            .AppendLine();
        if (s.Threshold is { } threshold)
            builder.AppendLine(ThresholdSentence(threshold, s.Capital));

        var reachMoves = s.RequestedMoves.Count > 0 ? s.RequestedMoves.ToArray() : DefaultReachMoves;
        if (s.DaysToReachMissing is null)
        {
            var reach = s.DaysToReach.Where(item => reachMoves.Contains(item.Move)).ToArray();
            if (reach.Length > 0)
                builder.Append("کمترین جلسهٔ معاملاتی لازم پس از امروز با دامنهٔ نوسان: ")
                    .AppendJoin(" | ", reach.Select(item => MoveLabel(item.Move) + " " +
                        (item.TradingDays == 0 ? "امروز" : item.TradingDays.ToString(Invariant) + " جلسه")))
                    .AppendLine();
            if (s.BandStatus == "earlier_day")
                builder.AppendLine(OptionAnalyticsWording.BandFromEarlierDay);
        }
        else
        {
            builder.AppendLine(OptionAnalyticsWording.FeasibilityUnknown);
        }

        var expiryOffset = s.DayOffsets[^1];
        var columns = s.DayOffsets.Where(offset => offset == 0 || offset == expiryOffset || s.RequestedDays.Contains(offset)).Distinct().ToArray();
        var moves = TextMoves.Concat(s.RequestedMoves).Distinct().Order().Where(move => s.Moves.Contains(move)).ToArray();
        builder.AppendLine("سود و زیان (ریال، پس از کارمزد، با نوسان امروز):");
        foreach (var move in moves)
        {
            var price = s.Nodes.First(node => node.Move == move).UnderlyingPrice;
            builder.Append("- قیمت ").Append(Money(price)).Append(" (").Append(MoveLabel(move)).Append("): ");
            builder.AppendJoin("، ", columns.Select(offset =>
                ColumnLabel(offset, expiryOffset) + " " + GridValue(NodeAt(s, move, offset, 0m))));
            builder.AppendLine();
        }

        foreach (var shift in s.RequestedVolatilityShifts.Where(shift => shift != 0 && s.VolatilityShifts.Contains(shift)))
        {
            builder.Append("با نوسان ").Append(ShiftLabel(shift)).Append("، امروز: ");
            builder.AppendJoin("، ", moves.Select(move => MoveLabel(move) + " " + GridValue(NodeAt(s, move, 0, shift))));
            builder.AppendLine();
        }

        if (s.Nodes.Any(node => !node.Feasible))
            builder.AppendLine(OptionAnalyticsWording.InfeasibleMark);
        if (feasibilityKnown)
            builder.AppendLine(OptionAnalyticsWording.SessionsNote);
        if (s.Stance == "covered")
            builder.AppendLine(OptionAnalyticsWording.ShareLegWithoutFees);
        AppendFlags(builder, s.Flags);
        builder.Append("نوسان سناریو: ").Append(Percent(s.Volatility)).Append(" (")
            .Append(OptionAnalyticsWording.VolatilitySources.GetValueOrDefault(s.VolatilitySource, s.VolatilitySource)).Append(')')
            .Append("، کارمزد معامله ").Append(Percent(s.Inputs.Fees.Trade, 3))
            .Append("، کارمزد اعمال ").Append(Percent(s.Inputs.Fees.Exercise, 3))
            .Append("، مالیات نقل‌وانتقال ").Append(Percent(s.Inputs.Fees.TransferTaxFor(s.Inputs.UnderlyingClass), 2))
            .AppendLine();
        // Design D4: a scenario is valued with its own volatility, so the 90-day historical line is left out.
        AppendInputs(builder, s.Inputs, includeModelVolatility: false);
        builder.AppendLine(OptionAnalyticsWording.ScenarioExerciseAssumption);
        builder.AppendLine(OptionAnalyticsWording.ScenarioNote);
        builder.Append(OptionAnalyticsWording.Disclaimer);
        return builder.ToString();
    }

    /// <summary>The direct answer (design D5): one block per headline line, before the rest of the scenario text.</summary>
    private static void AppendHeadline(StringBuilder builder, OptionScenarioAnalysis s)
    {
        if (s.Headline is not { Count: > 0 } headline || s.Capital is not { } capital) return;
        var position = string.Format(Invariant,
            OptionAnalyticsWording.HeadlinePosition.GetValueOrDefault(capital.Basis, OptionAnalyticsWording.HeadlinePosition["total_paid"]),
            s.Quantity.ToString("N0", Invariant), s.ContractSymbol, ((long)s.Quantity * s.ContractSize).ToString("N0", Invariant), Money(capital.Amount));
        var percentSuffix = capital.Basis == "premium_received" ? " " + OptionAnalyticsWording.OnPremiumReceived : string.Empty;
        var expiryOffset = s.DayOffsets[^1];

        foreach (var line in headline)
        {
            var condition = line.Kind == "no_change"
                ? string.Format(Invariant, OptionAnalyticsWording.HeadlineNoChange, s.UnderlyingSymbol, Money(line.UnderlyingPrice))
                : string.Format(Invariant, line.Move >= 0 ? OptionAnalyticsWording.HeadlineUp : OptionAnalyticsWording.HeadlineDown,
                    s.UnderlyingSymbol, MovePercent(line.Move), Money(line.UnderlyingPrice));
            builder.Append(condition).Append("، ").Append(position).AppendLine(":");

            // Expiry first, then the earlier dates in order.
            var entries = line.Entries.OrderBy(entry => entry.DayOffset == expiryOffset ? -1 : entry.DayOffset);
            builder.AppendJoin(" · ", entries.Select(entry =>
            {
                var when = entry.DayOffset == expiryOffset
                    ? OptionAnalyticsWording.AtExpiry
                    : entry.DayOffset == 0
                        ? OptionAnalyticsWording.Today
                        : string.Format(Invariant, OptionAnalyticsWording.ByDate, JalaliDate(entry.Date));
                var text = when + " " + ProfitLossWords(entry.ProfitLoss, entry.ProfitLossPercent, percentSuffix);
                return entry.Feasible ? text : text + " (" + OptionAnalyticsWording.NotFeasibleByDate + ")";
            }));
            builder.AppendLine();

            if (line.Kind == "requested")
            {
                if (line.MinimumSessions is not { } sessions)
                    builder.AppendLine(OptionAnalyticsWording.FeasibilityUnknown);
                else if (sessions == 0)
                    builder.AppendLine(OptionAnalyticsWording.FeasibleToday);
                else
                    builder.Append(string.Format(Invariant, OptionAnalyticsWording.MinimumSessions, sessions.ToString(Invariant)))
                        .Append("، ").Append(OptionAnalyticsWording.NotFeasibleToday).AppendLine(".");
            }
        }

        builder.AppendLine();
    }

    private static string ThresholdSentence(OptionScenarioThresholdView threshold, OptionScenarioCapitalView? capital)
    {
        var distance = threshold.Move == 0 ? "همان قیمت امروز" : SignedPercent(threshold.Move) + " از امروز";
        var condition = string.Format(Invariant,
            threshold.Direction == "at_or_above" ? OptionAnalyticsWording.ThresholdAtOrAbove : OptionAnalyticsWording.ThresholdAtOrBelow,
            Money(threshold.Price), distance);
        var outcome = string.Format(Invariant,
            OptionAnalyticsWording.ThresholdOutcomes.GetValueOrDefault(threshold.Outcome, OptionAnalyticsWording.ThresholdOutcomes["full_loss"]),
            capital is null ? "—" : Money(capital.Amount));
        return condition + "، " + outcome;
    }

    /// <summary>«۱۰۹٬۳۲۴ ریال سود (۲۹٫۰٪)»: the percent was rounded down in the payload, so it is shown as is.</summary>
    private static string ProfitLossWords(decimal profitLoss, decimal percent, string percentSuffix) =>
        profitLoss == 0
            ? OptionAnalyticsWording.NoProfitLoss
            : Money(Math.Abs(profitLoss)) + " ریال " + (profitLoss > 0 ? OptionAnalyticsWording.Profit : OptionAnalyticsWording.Loss) +
              " (" + ExactPercent(Math.Abs(percent)) + percentSuffix + ")";

    /// <summary>A grid value; an infeasible one carries the «*» of <see cref="OptionAnalyticsWording.InfeasibleMark"/>.</summary>
    private static string GridValue(OptionScenarioNodeView node) => SignedMoney(node.ProfitLoss) + (node.Feasible ? string.Empty : "*");

    private static string MovePercent(decimal move) =>
        Percent(Math.Abs(move), Math.Abs(move) * 100 % 1 == 0 ? 0 : 1);

    /// <summary>A fraction already rounded to 0.001, shown with one decimal of a percent and no further rounding.</summary>
    private static string ExactPercent(decimal fraction) => (fraction * 100).ToString("F1", Invariant) + "٪";

    private static OptionScenarioNodeView NodeAt(OptionScenarioAnalysis s, decimal move, int offset, decimal shift) =>
        s.Nodes.First(node => node.Move == move && node.DayOffset == offset && node.VolatilityShift == shift);

    private static string NodeLabel(OptionScenarioAnalysis s, OptionScenarioNodeView node) =>
        MoveLabel(node.Move) + "، " + ColumnLabel(node.DayOffset, s.DayOffsets[^1]) +
        (node.VolatilityShift == 0 || node.DayOffset == s.DayOffsets[^1] ? string.Empty : "، نوسان " + ShiftLabel(node.VolatilityShift));

    private static string ShiftLabel(decimal shift) =>
        (shift > 0 ? "+" : "−") + Math.Abs(shift).ToString("0.##", Invariant) + " واحد";

    private static string ColumnLabel(int offset, int expiryOffset) =>
        offset == expiryOffset ? "در سررسید" : offset == 0 ? "امروز" : offset.ToString(Invariant) + " روز بعد";

    private static string MoveLabel(decimal move) =>
        move == 0 ? "بدون تغییر" : Percent(Math.Abs(move), Math.Abs(move) * 100 % 1 == 0 ? 0 : 1) + (move > 0 ? " بالا" : " پایین");

    private static string SignedMoney(decimal value) =>
        value > 0 ? "+" + Money(value) : value < 0 ? "−" + Money(Math.Abs(value)) : "0";

    private static string Price(decimal value) => value.ToString(value == decimal.Truncate(value) ? "N0" : "N2", Invariant);

    public static string Unavailable(OptionAnalyticsUnavailable unavailable) =>
        unavailable.Kind == OptionAnalyticsKind.Underlyings
            ? string.IsNullOrWhiteSpace(unavailable.Subject)
                ? OptionUnderlyingsWording.NoneListed
                : string.Format(Invariant, OptionUnderlyingsWording.SymbolHasNone, unavailable.Subject)
            : string.Format(Invariant,
            OptionAnalyticsWording.Failures.GetValueOrDefault(unavailable.Failure, OptionAnalyticsWording.Failures[OptionAnalyticsFailure.NoOptionContracts]),
            unavailable.Subject);

    private static string Contract(OptionContractAnalysis a)
    {
        var builder = new StringBuilder();
        builder.Append(OptionAnalyticsWording.ContractTitle).Append(' ').Append(a.ContractSymbol)
            .Append(" (").Append(a.Side == OptionSide.Put ? "اختیار فروش " : "اختیار خرید ").Append(a.UnderlyingSymbol)
            .Append("، قیمت اعمال ").Append(Money(a.StrikePrice))
            .Append("، سررسید ").Append(JalaliDate(a.ExpiryDate)).Append("، ").Append(a.DaysToExpiry.ToString(Invariant)).Append(" روز)")
            .AppendLine();
        builder.Append("قیمت سهم پایه: ").Append(Money(a.UnderlyingPrice)).Append(" (").Append(JalaliDateTime(a.UnderlyingObservedAt)).Append(')')
            .AppendLine();

        builder.Append("قیمت بازار: ")
            .Append(a.PriceBasis.Price is { } price ? Money(price) : "—")
            .Append(" (").Append(OptionAnalyticsWording.Basis.GetValueOrDefault(a.PriceBasis.Kind, a.PriceBasis.Kind)).Append(')')
            .Append(" | ارزش نظری: ").Append(Figure(a.TheoreticalValue, Money))
            .Append(" | اختلاف ارزش نظری با بازار: ").Append(Figure(a.DifferenceFromMarket, SignedPercent))
            .AppendLine();

        builder.Append("نوسان ضمنی: ").Append(Figure(a.ImpliedVolatility, value => Percent(value)));
        if (a.ImpliedVolatilityAtBid.Value is { } bid && a.ImpliedVolatilityAtAsk.Value is { } ask)
            builder.Append(" (بازهٔ خرید تا فروش ").Append(Percent(bid)).Append(" تا ").Append(Percent(ask)).Append(')');
        builder.Append(" | نوسان تاریخی ").Append(HistoricalLine(a.HistoricalVolatility)).AppendLine();

        if (a.Greeks is { } greeks)
        {
            builder.Append("یونانی‌ها برای هر سهم: دلتا ").Append(Number(greeks.PerShare.Delta, "0.0000"))
                .Append(" | گاما ").Append(Number(greeks.PerShare.Gamma, "0.########"))
                .Append(" | تتا (هر روز) ").Append(Number(greeks.PerShare.ThetaPerDay, "0.####"))
                .Append(" | وگا (هر ۱ واحد نوسان) ").Append(Number(greeks.PerShare.VegaPerPoint, "0.####"))
                .Append(" | رو (هر ۱ واحد نرخ) ").Append(Number(greeks.PerShare.RhoPerPoint, "0.####"))
                .AppendLine();
            builder.Append("برای هر قرارداد (").Append(a.ContractSize.ToString("N0", Invariant)).Append(" سهم): دلتا ")
                .Append(Number(greeks.PerContract.Delta, "N2"))
                .Append(" | تتا (هر روز) ").Append(Number(greeks.PerContract.ThetaPerDay, "N0"))
                .Append(" | وگا ").Append(Number(greeks.PerContract.VegaPerPoint, "N0"))
                .Append(" | رو ").Append(Number(greeks.PerContract.RhoPerPoint, "N0"))
                .Append(" — با نوسان ").Append(greeks.VolatilitySource == "historical" ? "تاریخی " : "ضمنی ")
                .Append(Percent(greeks.Volatility))
                .AppendLine();
        }
        else if (a.GreeksMissing is { } missing)
        {
            builder.Append("یونانی‌ها: — (").Append(OptionAnalyticsWording.Missing.GetValueOrDefault(missing, missing)).Append(')').AppendLine();
        }

        builder.Append("ارزش ذاتی ").Append(Money(a.IntrinsicValue))
            .Append(" | ارزش زمانی ").Append(Figure(a.TimeValueAtMarket, Money))
            .Append(" | سربه‌سر در سررسید ").Append(Figure(a.BreakEven, Money));
        if (a.BreakEvenDistance.Value is { } distance)
            builder.Append(" (").Append(SignedPercent(distance)).Append(')');
        builder.Append(" | اهرم ساده ").Append(Figure(a.SimpleLeverage, value => Number(value, "0.0")))
            .Append(" | اهرم مؤثر ").Append(Figure(a.EffectiveLeverage, value => Number(value, "0.0")))
            .Append(" | ").Append(OptionAnalyticsWording.Moneyness.GetValueOrDefault(a.Moneyness, a.Moneyness))
            .Append(" (نسبت قیمت به اعمال ").Append(Number(a.MoneynessRatio, "0.000")).Append(')')
            .AppendLine();
        if (a.PriceSource == "theoretical")
            builder.AppendLine("سربه‌سر و اهرم با ارزش نظری حساب شده‌اند، چون قیمت بازار امروز نیست.");
        if (a.Quantity > 1 && a.PositionValue.Value is { } position)
            builder.Append(a.Quantity.ToString("N0", Invariant)).Append(" قرارداد: ارزش ").Append(Money(position)).AppendLine(" ریال");

        AppendFlags(builder, a.Flags);
        AppendInputs(builder, a.Inputs);
        builder.Append(OptionAnalyticsWording.Disclaimer);
        return builder.ToString();
    }

    private static string Volatility(OptionVolatilityAnalysis v)
    {
        var builder = new StringBuilder();
        builder.Append(OptionAnalyticsWording.VolatilityTitle).Append(' ').Append(v.UnderlyingSymbol)
            .Append(" (قیمت ").Append(Money(v.UnderlyingPrice)).Append("، ").Append(JalaliDateTime(v.UnderlyingObservedAt)).Append(')')
            .AppendLine();
        builder.Append("نوسان تاریخی ").Append(HistoricalLine(v.HistoricalVolatility)).AppendLine();
        foreach (var window in v.HistoricalVolatility.Where(window => window.LimitHitNote))
            builder.Append("در بازهٔ ").Append(window.WindowReturns.ToString(Invariant)).Append(" روز، ")
                .Append(Percent(window.LimitHitShare ?? 0, 0)).AppendLine(" روزها در سقف یا کف دامنه بوده؛ نوسان تاریخی احتمالاً کمتر از واقع است.");

        if (v.AtTheMoney.Count > 0)
        {
            builder.AppendLine("نوسان ضمنی قراردادِ نزدیک به قیمت سهم در هر سررسید:");
            foreach (var row in v.AtTheMoney)
            {
                builder.Append("- ").Append(JalaliDate(row.ExpiryDate)).Append(" (").Append(row.DaysToExpiry.ToString(Invariant)).Append(" روز) ")
                    .Append(row.Side == OptionSide.Put ? "فروش " : "خرید ").Append(row.ContractSymbol)
                    .Append(" اعمال ").Append(Money(row.StrikePrice)).Append(": ")
                    .Append(Figure(row.ImpliedVolatility, value => Percent(value)))
                    .Append(" (").Append(OptionAnalyticsWording.Basis.GetValueOrDefault(row.BasisKind, row.BasisKind)).Append(')')
                    .AppendLine();
            }
        }

        AppendHistory(builder, v.ImpliedVolatilityHistory);
        AppendFlags(builder, v.Flags);
        AppendInputs(builder, v.Inputs);
        builder.Append(OptionAnalyticsWording.Disclaimer);
        return builder.ToString();
    }

    private static string HistoricalLine(IReadOnlyList<OptionHistoricalVolatilityView> windows) =>
        string.Join(" | ", windows.Select(window =>
            window.WindowReturns.ToString(Invariant) + " روز " +
            (window.Volatility is { } value ? Percent(value) : "— (" + OptionAnalyticsWording.Missing.GetValueOrDefault(window.Missing ?? string.Empty, "تاریخچه کافی نیست") + ")")));

    private static void AppendFlags(StringBuilder builder, IReadOnlyList<string> flags)
    {
        foreach (var flag in flags)
            builder.Append("⚠ ").AppendLine(OptionAnalyticsWording.Flag(flag));
    }

    private static void AppendInputs(StringBuilder builder, OptionAnalyticsInputs inputs, bool includeModelVolatility = true)
    {
        builder.Append("ورودی‌ها: نرخ بدون ریسک ")
            .Append(inputs.RiskFreeAnnualRate is { } rate ? Percent(rate) : "—");
        if (inputs.RiskFreeEffectiveFrom is { } from)
            builder.Append(" (از ").Append(JalaliDate(from)).Append(')');
        if (includeModelVolatility && inputs.ModelVolatilityWindow is { } window && inputs.ModelVolatility is { } sigma)
            builder.Append("، نوسان مدل: تاریخی ").Append(window.ToString(Invariant)).Append(" روز ").Append(Percent(sigma));
        builder.Append("، مدل بلک–شولز بدون سود نقدی، نسخهٔ ").Append(inputs.ModelVersion.ToString(Invariant)).AppendLine();
    }

    private static string Figure(OptionFigure figure, Func<decimal, string> format) =>
        figure.Value is { } value ? format(value) : "— (" + OptionAnalyticsWording.Reason(figure) + ")";

    private static string Money(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("N0", Invariant);

    private static string Number(decimal value, string format) => value.ToString(format, Invariant);

    private static string Percent(decimal fraction) => Percent(fraction, 1);

    private static string Percent(decimal fraction, int decimals) =>
        Math.Round(fraction * 100, decimals, MidpointRounding.AwayFromZero).ToString("F" + decimals, Invariant) + "٪";

    private static string SignedPercent(decimal fraction)
    {
        var text = Percent(Math.Abs(fraction));
        return fraction > 0 ? text + " بالاتر" : fraction < 0 ? text + " پایین‌تر" : text;
    }

    private static string JalaliDate(DateOnly date)
    {
        var calendar = new PersianCalendar();
        var value = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(Invariant, $"{calendar.GetYear(value):0000}/{calendar.GetMonth(value):00}/{calendar.GetDayOfMonth(value):00}");
    }

    private static string JalaliDateTime(DateTimeOffset instant)
    {
        var local = instant.ToOffset(TehranOffset);
        return JalaliDate(DateOnly.FromDateTime(local.DateTime)) + " " + local.ToString("HH:mm", Invariant);
    }
}
