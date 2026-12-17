using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Persian text of the hedge answer (Feature 188, change investor-centric-hedge-answer D9/D10). The verdict words
/// «مؤثر / محدود / مؤثر نیست» are verdicts on stated thresholds (OQ-431); «بهترین»، «مناسب»، «پیشنهاد» and «فرصت» are
/// never used (OQ-410), «تضمین» never, and the text states no solver status, gap or zero-price loss (D9, AC-1).
/// </summary>
public static class OptionHedgeWording
{
    public const string Title = "پوشش ریسک {0} [U] {1} با اختیار فروش";
    public const string Today = "قیمت امروز {0} · ارزش {1}";
    public const string HoldingMarketValue = "داشته: {0} به ارزش روز";
    public const string HoldingAcquisitionCost = "داشته: {0} به بهای خرید";
    public const string BookTime = "دفتر سفارش {0}";

    // Change «hedge-cost-and-wording» D1 (OQ-539): the verdict judges protection; the cost has its own line.
    public const string VerdictEffective = "✓ قدرت پوشش: مؤثر، تا سررسید {0} ({1} روز).";
    public const string VerdictLimited = "◐ قدرت پوشش: محدود، تا سررسید {0} ({1} روز).";
    public const string CostHigh = "هزینهٔ پوشش: بالا (معادل سالانه {0}، آستانه {1}).";
    public const string CostReasonable = "هزینهٔ پوشش: معقول (معادل سالانه {0}، آستانه {1}).";
    // Change «hedge-profiles-and-explainability» (OQ-619).
    public const string CostVeryHigh = "هزینهٔ پوشش: بسیار بالا (معادل سالانه {0}، بیش از {1}).";
    // The implied volatility of the asks beside the 90-day volatility of the fair-price sentence (reference only).
    public const string FairImplied = "نوسان ضمنی قیمت عرضهٔ آن‌ها {0} است.";

    // D2 (OQ-540): reference value only, never a price to trade at.
    public const string FairAbove = "قیمت این اختیارها حدود {0} بالاتر از ارزش نظری با نوسان ۹۰روزهٔ {1} است.";
    public const string FairBelow = "قیمت این اختیارها حدود {0} پایین‌تر از ارزش نظری با نوسان ۹۰روزهٔ {1} است.";
    public const string FairNear = "قیمت این اختیارها نزدیک ارزش نظری با نوسان ۹۰روزهٔ {0} است.";

    // D3 (OQ-541): the floor is at or above today's price, so the upside is given up until expiry.
    public const string PriceLocked = "کف این ترکیب نزدیک یا بالای قیمت امروز است: تا سررسید زیان شما در هیچ ریزشی از {0} بیشتر نمی‌شود و سود فقط بالای قیمت {1} ({2}) شروع می‌شود؛ عملاً قیمت را تا {3} قفل کرده‌اید.";
    // Change «hedge-profiles-and-explainability»: names the exercise floor (not the effective floor) and the uncapped upside.
    public const string ExerciseFloorLocked = "کف اعمال این ترکیب {0} ({1} نسبت به امروز) است: تا {2} نتیجهٔ [US] تحت پوشش در هر قیمتی زیر آن ثابت است و زیان شما از {3} بیشتر نمی‌شود؛ سود از قیمت {4} ({5}) شروع می‌شود و سقفی ندارد.";
    // OQ-618: the three profiles of the shown expiry, from the engine's own plans.
    public const string ProfilesSame = "این ترکیب در این سررسید هم‌زمان {0} است.";
    public const string ProfilesMain = "این ترکیب «{0}» این سررسید است؛ حالت‌های دیگر:";
    public const string ProfileLine = "{0}: {1} · پول لازم امروز {2} · زیان اگر قیمت ثابت بماند {3} ({4}) · حداکثر زیان {5}";
    // OQ-620: a later expiry with many more days for about the same cost; a fact, not a rank.
    public const string LongerExpiry = "سررسید {0} ({1} روز): {2} روز پوشش بیشتر با زیان اگر قیمت ثابت بماند {3} ({4})؛ پول لازم امروز {5}.";
    public static readonly IReadOnlyDictionary<string, string> ProfileNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [OptionHedgeProfiles.MaximumProtection] = "حداکثر محافظت",
        [OptionHedgeProfiles.Balanced] = "متعادل",
        [OptionHedgeProfiles.CostEfficient] = "کم‌هزینه"
    };

    public const string VerdictNone = "✕ در شرایط فعلی پوشش مؤثری برای {0} نیست.";
    public const string Reasons = "دلیل: {0}.";

    public const string Plan = "خرید: {0}";
    public const string Leg = "{0} قرارداد {1} (اعمال {2}، {3})";
    public const string Floor = "کف قیمت مؤثر {0} ({1}) · [US] تحت پوشش {2} (تعداد تحت پوشش، نه حذف زیان)";
    public const string Cash = "پول لازم امروز {0} (با کارمزد) · حداکثر زیان در سررسید {1}";
    public const string MaxLossPartial = " (با قیمت صفر برای [US] بی‌پوشش)";
    public const string CostIfUnchanged = "زیان اگر قیمت ثابت بماند {0} ({1} ارزش؛ معادل سالانه {2}، اگر همین پوشش با همین قیمت تمدید شود)؛ نسبت به قیمت امروز و به شرط اعمال و تسویهٔ موفق.";
    public const string NoMaxLoss = "بدون زیان";
    public const string DropsTitle = "اثر پوشش در ریزش قیمت تا سررسید:";
    public const string Drop = "ریزش {0}: بدون پوشش {1}، با پوشش {2}؛ {3}";
    public const string Reduction = "کاهش زیان {0}";
    public const string Increase = "افزایش زیان {0}";
    public const string NoChange = "بدون تغییر زیان";

    public const string DisplayReasonEffective = "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر و هزینه‌اش معقول است.";
    public const string DisplayReasonLimited = "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر یا محدود است.";
    public const string DisplayReasonNearestEffective = "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر و هزینه‌اش معقول است.";
    public const string DisplayReasonNearestLimited = "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر یا محدود است.";
    public const string DisplayReasonTarget = "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که هدف شما در آن برآورده می‌شود.";
    public const string DisplayReasonTargetNearest = "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که هدف شما در آن برآورده می‌شود.";

    // Change «hedge-targets» (BUG-131) D4: the user's budget and maximum-loss target, from engine results only.
    public const string TargetTitle = "هدف شما: حداکثر زیان {0} نسبت به {1}";
    public const string TargetBudget = " · بودجه {0}";
    public const string BudgetTitle = "بودجهٔ شما: {0}";
    public const string BaselineEntry = "قیمت خرید {0}";
    public const string BaselineCurrent = "قیمت امروز {0}";
    public const string TargetMet = "در این سررسید برآورده می‌شود: پول لازم امروز {0} · حداکثر زیان در سررسید {1}.";
    public const string TargetMetAboveBudget = "با بودجهٔ {0} حداکثر زیان در سررسید {1} می‌شود؛ برای رسیدن به هدف پول لازم امروز {2} است ({3} بیشتر از بودجه).";
    public const string TargetUnreachable = "در این سررسید با هیچ ترکیبی به هدف نمی‌رسد؛ کمترین زیان ممکن {0} با پول لازم امروز {1}.";
    public const string TargetUndetermined = "در زمان محاسبه تعیین نشد که هدف در این سررسید برآورده می‌شود یا نه.";
    public const string TargetNoBudgetPlan = "با بودجهٔ {0} هیچ ترکیبی خریدنی نیست.";
    public const string BudgetPlanLine = "با بودجهٔ {0}: پول لازم امروز {1} · حداکثر زیان در سررسید {2}.";
    public const string TargetNowhere = "در هیچ سررسیدی هدف شما در بودجه برآورده نمی‌شود.";
    public const string ShorterMeetsTarget = " · هدف شما برآورده می‌شود";
    public const string AlreadyBelowEntry = "قیمت امروز {0} زیر قیمت خرید است؛ این زیان پیش از پوشش وجود دارد.";
    public const string Shorter = "سررسید کوتاه‌تر {0} ({1} روز، {2}): پول لازم امروز {3} · حداکثر زیان در سررسید {4}";
    // D4: the puts pay back their cost below this drop; the position itself may still be at a loss.
    public const string Breakeven = "اگر قیمت تا سررسید بیش از {0} پایین بیاید، زیان شما با پوشش کمتر از حالت بدون پوشش است.";
    public const string WideSpread = "فاصلهٔ قیمت خرید و فروش این قرارداد زیاد است؛ قیمت واقعی خرید ممکن است بیشتر باشد.";
    public const string Strongest = "بیشترین کاهش زیان در سررسید {0}: {1} در ریزش {2}، با هزینه اگر قیمت ثابت بماند {3} (معادل سالانه {4}).";

    public const string EntryTitle = "با قیمت خرید {0}:";
    public const string CapitalByMainPlan = "حفظ اصل سرمایه: ممکن است، با همین پوشش.";
    public const string CapitalByOtherPlan = "حفظ اصل سرمایه: ممکن است، با هزینه اگر قیمت ثابت بماند {0} (ترکیب آن در کارت).";
    public const string CapitalPossible = "حفظ اصل سرمایه: ممکن است (ترکیب آن در کارت).";
    public const string CapitalNotPossible = "حفظ اصل سرمایه: در این سررسید ممکن نیست؛ کمترین زیان ممکن نسبت به قیمت خرید {0}.";
    public const string CapitalNotPossibleNoFigure = "حفظ اصل سرمایه: در این سررسید ممکن نیست.";
    public const string CapitalNotDetermined = "حفظ اصل سرمایه: در زمان محاسبه تعیین نشد.";
    public const string ProfitKept = "حفظ سود فعلی ({0}): با همین پوشش در بدترین حالت دست‌کم {1} آن می‌ماند";
    public const string ProfitTitle = "حفظ سود فعلی ({0})";
    public const string ProfitFull = "حفظ کامل آن ممکن است، با هزینه اگر قیمت ثابت بماند {0}";
    public const string ProfitFullNoFigure = "حفظ کامل آن ممکن است";
    public const string ProfitFullNotPossible = "حفظ کامل آن ممکن نیست";
    public const string ProfitFullNotDetermined = "امکان حفظ کامل آن تعیین نشد";
    public const string NoProfit = "قیمت امروز از قیمت خرید بیشتر نیست؛ سودی برای حفظ نیست.";

    public const string OtherExpiries = "سررسیدهای دیگر: {0}";
    public const string Footer = "محاسبه برای روز سررسید و با اعمال موفق است، نه توصیه به خرید یا فروش. جزئیات و نمودارها در کارت.";
    public const string NotAdvice = "این محاسبه است، نه توصیه به خرید یا فروش.";

    public static readonly IReadOnlyDictionary<string, string> Verdicts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["effective"] = "مؤثر",
        ["limited"] = "محدود",
        ["not_effective"] = "مؤثر نیست",
        ["none"] = "بدون پوشش"
    };

    /// <summary>One reason per failed gate, with its figure and threshold (AC-2).</summary>
    public static readonly IReadOnlyDictionary<string, string> ShortfallReasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["illiquid"] = "با دفتر سفارش فعلی فقط {0} [US] پوشش‌پذیر است (آستانه {1})",
        ["far_strike"] = "کف قیمت مؤثر {0} زیر قیمت امروز است (آستانه {1})",
        ["expensive"] = "هزینهٔ پوشش معادل سالانه {0} ارزش [U] است (آستانه {1})",
        ["weak_effect"] = "در ریزش {2} فقط {0} از زیان کم می‌شود (آستانه {1})"
    };

    /// <summary>Short reasons for the other-expiries line.</summary>
    public static readonly IReadOnlyDictionary<string, string> ShortfallTags = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["illiquid"] = "دفتر کم‌عمق",
        ["far_strike"] = "اعمال دور",
        ["expensive"] = "معادل سالانه {0}",
        ["weak_effect"] = "اثر کم"
    };

    public static readonly IReadOnlyDictionary<string, string> Emptiness = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [OptionHedgeCodes.EmptinessNoPut] = "برای این نماد اختیار فروش قابل معامله‌ای نیست.",
        [OptionHedgeCodes.EmptinessNoCurrentBook] = "اختیار فروش هست، ولی دفتر سفارش هیچ‌کدام به‌روز نیست؛ جدول قراردادها فقط برای آگاهی است.",
        [OptionHedgeCodes.EmptinessHoldingBelowOneContract] = "داشتهٔ شما از یک قرارداد کمتر است؛ پوشش بدون پوشش اضافه ممکن نیست.",
        // BUG-143 (OQ-468).
        [OptionHedgeCodes.EmptinessNoPutLowersLoss] =
            "قیمت عرضهٔ همهٔ اختیار فروش‌ها از قیمت اعمال پس از کارمزد بیشتر است؛ خرید هیچ‌کدام کف زیان را پایین نمی‌آورد.",
        [OptionHedgeCodes.EmptinessOnlyImplausibleAsks] =
            "اختیار فروش‌های این نماد الان عرضهٔ قابل استفاده ندارند: تنها عرضه‌ها قیمتی بالاتر از قیمت اعمال دارند («قیمت عرضهٔ غیرعادی») و در محاسبه نیامدند. وقتی عرضهٔ معقولی ثبت شود، پاسخ تغییر می‌کند."
    };

    public static readonly IReadOnlyDictionary<OptionHedgeQuestion, string> Questions = new Dictionary<OptionHedgeQuestion, string>
    {
        [OptionHedgeQuestion.Holding] =
            "برای محاسبهٔ پوشش ریسک {0}، چند سهم {0} دارید؟ تعداد سهم («۱۰۰ هزار سهم») یا ارزش آن («۵۰ میلیون تومان») را بنویسید. قیمت خرید، بودجه و حد زیان اختیاری‌اند.",
        [OptionHedgeQuestion.AmountUnit] =
            "عدد داشتهٔ {0} تعداد سهم است یا مبلغ؟ اگر مبلغ است، تومان یا ریال؟ («سهم»، «تومان» یا «ریال»)",
        [OptionHedgeQuestion.BudgetUnit] = "بودجه به تومان است یا ریال؟",
        [OptionHedgeQuestion.LossUnit] = "حد زیان به تومان است یا ریال؟",
        [OptionHedgeQuestion.EntryForCost] = "برای خواندن مبلغ به بهای خرید، قیمت خرید هر سهم {0} را بنویسید («قیمت خرید ۵۰۰۰ تومان»).",
        [OptionHedgeQuestion.AmountReading] =
            "مبلغ داده‌شده ارزش امروز داشتهٔ {0} است یا بهای خرید آن؟ قیمت خرید با قیمت امروز بیش از ۲٪ فاصله دارد. («ارزش روز» یا «بهای خرید»)",
        [OptionHedgeQuestion.EntryPriceUnit] = "قیمت خرید {0} به تومان است یا ریال؟",
        [OptionHedgeQuestion.Symbol] =
            "پوشش ریسک با اختیار فروش، زیان سهمی را که دارید در روز سررسید محدود می‌کند. نماد و تعداد سهم را بنویسید؛ مثلاً «پوشش ریسک ۲۰۰ هزار سهم وبملت». به‌جای تعداد سهم، ارزش آن («۵۰۰ میلیون تومان») هم خوانده می‌شود؛ قیمت خرید، بودجه و حد زیان اختیاری‌اند. در «پرسش‌هایی که الان پاسخ می‌دهم»، موضوع «پوشش ریسک» فرمی دارد که نماد را از فهرست نمادهای دارای اختیار فروش انتخاب می‌کند. این پرسش اعتباری کسر نمی‌کند؛ هر پاسخ پوشش ریسک که قرارداد دارد ۳ اعتبار است.",
        [OptionHedgeQuestion.SymbolForHolding] =
            "نماد سهمی را که می‌خواهید پوشش دهید بنویسید (مثلاً «وبملت»). تعداد سهم و بقیهٔ پرسش شما یادم می‌ماند. این پرسش اعتباری کسر نمی‌کند.",
        [OptionHedgeQuestion.UnplacedNumber] =
            "همهٔ عددهای پیام خوانده نشد. این‌طور بنویسید: «۱۰۰ هزار سهم {0}»، «قیمت خرید ۵۰۰۰ تومان»، «بودجه ۵ میلیون تومان»، «حداکثر ۱۰٪ زیان»، «سررسید اسفند»."
    };

    public const string NoPuts = "برای {0} اختیار فروش قابل معامله‌ای نیست؛ پوشش ریسک با اختیار فروش برای این نماد ممکن نیست.";
    public const string InvalidInput =
        "داشته یا محدودیت داده‌شده بیرون از بازهٔ قابل محاسبه است: تعداد سهم، قیمت‌ها و بودجه باید مثبت باشند، حد زیان درصدی کمتر از ۱۰۰٪ باشد و حد زیان نسبت به قیمت خرید به خود قیمت خرید نیاز دارد.";
    public const string NoExpiryInHorizon = "در سررسیدهای خواسته‌شده اختیار فروش سررسیدنشده‌ای برای {0} نیست.";

    /// <summary>Every fixed text, for the banned-word tests.</summary>
    public static IEnumerable<string> All =>
        new[]
        {
            Title, Today, HoldingMarketValue, HoldingAcquisitionCost, BookTime, VerdictEffective, VerdictLimited, VerdictNone, Reasons,
            CostHigh, CostReasonable, FairAbove, FairBelow, FairNear, PriceLocked,
            CostVeryHigh, FairImplied, ExerciseFloorLocked, ProfilesSame, ProfilesMain, ProfileLine, LongerExpiry,
            Plan, Leg, Floor, Cash, MaxLossPartial, CostIfUnchanged, NoMaxLoss, DropsTitle, Drop, Reduction, Increase, NoChange,
            DisplayReasonTarget, DisplayReasonTargetNearest, TargetTitle, TargetBudget, BudgetTitle, BaselineEntry, BaselineCurrent,
            TargetMet, TargetMetAboveBudget, TargetUnreachable, TargetUndetermined, TargetNoBudgetPlan, BudgetPlanLine, TargetNowhere,
            AlreadyBelowEntry, ShorterMeetsTarget,
            DisplayReasonEffective, DisplayReasonLimited, DisplayReasonNearestEffective, DisplayReasonNearestLimited, Shorter, Breakeven, WideSpread, Strongest, EntryTitle, CapitalByMainPlan,
            CapitalByOtherPlan, CapitalPossible, CapitalNotPossible, CapitalNotPossibleNoFigure, CapitalNotDetermined, ProfitKept,
            ProfitTitle, ProfitFull, ProfitFullNoFigure, ProfitFullNotPossible, ProfitFullNotDetermined, NoProfit, OtherExpiries,
            Footer, NotAdvice, NoPuts, InvalidInput, NoExpiryInHorizon
        }
        .Concat(Verdicts.Values).Concat(ProfileNames.Values).Concat(ShortfallReasons.Values).Concat(ShortfallTags.Values).Concat(Emptiness.Values)
        .Concat(Questions.Values);
}

/// <summary>
/// The one text rendering of the hedge payload: the persisted message text, the text fallback and the Telegram reply
/// (D9 order: header, verdict, plan, the four facts, drops, entry, other expiries, footer). Deterministic. Totals are
/// toman with a scale word and three significant digits; per-share prices are rial (D10).
/// </summary>
public static class OptionHedgeTextComposer
{
    /// <summary>Other expiries listed in one line; the card shows all.</summary>
    public const int OtherExpiries = 4;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly string[] Months =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    /// <summary>Change «hedge-answer-clarity» D4: «سهم/سهام» for shares, «واحد صندوق/واحدهای صندوق» for fund units.</summary>
    public static string Units(string template, OptionUnderlyingClass underlying) =>
        underlying == OptionUnderlyingClass.FundUnit
            ? template.Replace("[US]", "واحدهای صندوق", StringComparison.Ordinal).Replace("[U]", "واحد صندوق", StringComparison.Ordinal)
            : template.Replace("[US]", "سهام", StringComparison.Ordinal).Replace("[U]", "سهم", StringComparison.Ordinal);

    public static string Compose(OptionHedgeAnalysis a)
    {
        var builder = new StringBuilder();
        AppendHeader(builder, a);
        if (a.Emptiness != OptionHedgeCodes.EmptinessNone || a.Insight is not { } insight)
        {
            builder.AppendLine().AppendLine(OptionHedgeWording.Emptiness.GetValueOrDefault(a.Emptiness, OptionHedgeWording.Emptiness[OptionHedgeCodes.EmptinessNoPut]));
            builder.AppendLine(OptionHedgeWording.NotAdvice);
            return builder.ToString().TrimEnd();
        }

        var shown = insight.Expiries.FirstOrDefault(expiry => expiry.Expiry == insight.DisplayExpiry);
        builder.AppendLine();
        if (shown?.MainPlan is { } main)
        {
            builder.AppendLine(Format(shown.Verdict == OptionHedgeInsightCodes.Effective ? OptionHedgeWording.VerdictEffective : OptionHedgeWording.VerdictLimited,
                LongDate(shown.Expiry), Number(shown.DaysToExpiry)));
            AppendCost(builder, main, insight.Policy);
            if (shown.Verdict != OptionHedgeInsightCodes.Effective)
                AppendReasons(builder, a, (main.Reasons ?? shown.Shortfalls).Where(r => main.CostLevel is null || r.Code != "expensive").ToList(), insight.Policy);
            AppendTargets(builder, insight, shown);
            AppendDisplayReason(builder, insight, shown);
            AppendPlan(builder, a, main, shown.Expiry);
            AppendProfiles(builder, main, shown);
            if (shown.Entry is { } entry && a.Holding.EntryPriceRial is { } entryPrice)
                AppendEntry(builder, a, entry, entryPrice);
        }
        else
        {
            builder.AppendLine(Format(OptionHedgeWording.VerdictNone, a.UnderlyingSymbol));
            var reference = insight.Expiries.FirstOrDefault(expiry => expiry.DaysToExpiry >= 14 && expiry.Strongest is not null)
                            ?? insight.Expiries.FirstOrDefault(expiry => expiry.Strongest is not null);
            if (reference is not null)
            {
                AppendReasons(builder, a, reference.Shortfalls, insight.Policy);
                AppendTargets(builder, insight, reference);
                var strongest = reference.Strongest!;
                builder.AppendLine(Format(OptionHedgeWording.Strongest, LongDate(reference.Expiry), Percent(strongest.StressReduction),
                    Percent(insight.Policy.StressDrop), Toman(strongest.CostIfUnchangedRial), Percent(strongest.AnnualCostRatio)));
            }
        }

        var others = insight.Expiries.Where(expiry => expiry.Expiry != shown?.Expiry && expiry.Verdict != OptionHedgeInsightCodes.None).ToList();
        if (others.Count > 0)
        {
            builder.AppendLine().AppendLine(Format(OptionHedgeWording.OtherExpiries, string.Join(" · ", others.Take(OtherExpiries).Select(ExpiryTag))));
        }

        builder.AppendLine().AppendLine(OptionHedgeWording.Footer);
        return builder.ToString().TrimEnd();
    }

    public static string Unavailable(OptionHedgeUnavailable unavailable) => unavailable.Failure switch
    {
        OptionHedgeFailure.InvalidInput => OptionHedgeWording.InvalidInput,
        OptionHedgeFailure.NoExpiryInHorizon => Format(OptionHedgeWording.NoExpiryInHorizon, unavailable.Underlying),
        _ => Format(OptionHedgeWording.NoPuts, unavailable.Underlying)
    };

    public static string Question(OptionHedgeClarification clarification) =>
        Format(OptionHedgeWording.Questions[clarification.Question], clarification.Underlying);

    private static void AppendHeader(StringBuilder builder, OptionHedgeAnalysis a)
    {
        builder.AppendLine(Format(Units(OptionHedgeWording.Title, a.UnderlyingClass), Number(a.Holding.Shares), a.UnderlyingSymbol));
        if (a.Holding.AmountRial is { } amount)
        {
            builder.AppendLine(Format(a.Holding.Reading == "acquisition_cost" ? OptionHedgeWording.HoldingAcquisitionCost : OptionHedgeWording.HoldingMarketValue,
                Toman(amount)));
        }

        var line = Format(OptionHedgeWording.Today, Rial(a.UnderlyingPrice), Toman(a.Holding.Shares * a.UnderlyingPrice));
        if (a.OrderBookIsCurrent && a.OrderBookObservedAt is { } book)
            line += " · " + Format(OptionHedgeWording.BookTime, DateTimeText(book));
        builder.AppendLine(line);
    }

    private static void AppendReasons(StringBuilder builder, OptionHedgeAnalysis a, IReadOnlyList<OptionHedgeShortfallView> shortfalls, OptionHedgePolicyView policy)
    {
        if (shortfalls.Count == 0) return;
        builder.AppendLine(Format(OptionHedgeWording.Reasons, string.Join("؛ ", shortfalls.Take(3).Select(shortfall => Units(Reason(shortfall, policy), a.UnderlyingClass)))));
    }

    /// <summary>
    /// Change «hedge-cost-and-wording» D1–D2: the cost level against its threshold and, with market inputs, the puts'
    /// price against their reference value (±5% reads «نزدیک»). Saved answers without <c>costLevel</c> show neither.
    /// </summary>
    private static void AppendCost(StringBuilder builder, OptionHedgePlanView plan, OptionHedgePolicyView policy)
    {
        if (plan.CostLevel is null) return;
        // One line with the fair-price sentence, so the text answer keeps its length.
        var line = plan.CostLevel switch
        {
            OptionHedgeInsightCodes.CostVeryHigh => Format(OptionHedgeWording.CostVeryHigh, Percent(plan.AnnualCostRatio),
                Percent(policy.VeryHighAnnualCost ?? policy.MaximumAnnualCost)),
            OptionHedgeInsightCodes.CostHigh => Format(OptionHedgeWording.CostHigh, Percent(plan.AnnualCostRatio), Percent(policy.MaximumAnnualCost)),
            _ => Format(OptionHedgeWording.CostReasonable, Percent(plan.AnnualCostRatio), Percent(policy.MaximumAnnualCost))
        };
        builder.AppendLine(FairLine(plan) is { } fair ? line + " " + fair : line);
    }

    /// <summary>D2: the fair-price sentence, or null without a ratio.</summary>
    public static string? FairLine(OptionHedgePlanView plan)
    {
        if (plan.FairPremiumRatio is not { } ratio || plan.HistoricalVolatility is not { } volatility) return null;
        var gap = ratio - 1;
        var fair = Math.Abs(gap) <= FairBand
            ? Format(OptionHedgeWording.FairNear, Percent(volatility))
            : Format(gap > 0 ? OptionHedgeWording.FairAbove : OptionHedgeWording.FairBelow, Percent(Math.Abs(gap)), Percent(volatility));
        return plan.ImpliedVolatility is { } implied ? fair + " " + Format(OptionHedgeWording.FairImplied, Percent(implied)) : fair;
    }

    /// <summary>D2: within this distance from the reference value the price reads «نزدیک».</summary>
    public const decimal FairBand = 0.05m;

    /// <summary>D1: why this expiry is shown, and each nearer expiry with a plan beside it, as facts (no ranking).</summary>
    private static void AppendDisplayReason(StringBuilder builder, OptionHedgeInsight insight, OptionHedgeExpiryInsight shown)
    {
        var days = Number(insight.MinimumDisplayDays ?? 0);
        var reason = insight.DisplayReason switch
        {
            OptionHedgeDisplayReasons.NearestEffectiveWithMinimumDays => Format(OptionHedgeWording.DisplayReasonEffective, days),
            OptionHedgeDisplayReasons.NearestLimitedWithMinimumDays => Format(OptionHedgeWording.DisplayReasonLimited, days),
            OptionHedgeDisplayReasons.NearestEffective => OptionHedgeWording.DisplayReasonNearestEffective,
            OptionHedgeDisplayReasons.NearestLimited => OptionHedgeWording.DisplayReasonNearestLimited,
            OptionHedgeDisplayReasons.NearestMeetingTarget => insight.Expiries.Any(expiry => expiry.DaysToExpiry >= (insight.MinimumDisplayDays ?? 0))
                ? Format(OptionHedgeWording.DisplayReasonTarget, days)
                : OptionHedgeWording.DisplayReasonTargetNearest,
            _ => null
        };
        if (reason is null) return;
        builder.AppendLine(reason);
        if (insight.LongerExpiry is { } longer && shown.MainPlan is { } shownPlan)
        {
            builder.AppendLine(Format(OptionHedgeWording.LongerExpiry, LongDate(longer.Expiry), Number(longer.DaysToExpiry),
                Number(longer.DaysToExpiry - shown.DaysToExpiry), Toman(longer.CostIfUnchangedRial), Percent(longer.CostIfUnchangedRatio), Toman(longer.CashRial)));
        }

        foreach (var shorter in insight.Expiries.Where(expiry => expiry.Expiry < shown.Expiry && expiry.MainPlan is not null))
        {
            var plan = shorter.MainPlan!;
            builder.AppendLine(Format(OptionHedgeWording.Shorter, LongDate(shorter.Expiry), Number(shorter.DaysToExpiry),
                OptionHedgeWording.Verdicts.GetValueOrDefault(shorter.Verdict, shorter.Verdict), Toman(plan.CashRial), MaxLoss(plan))
                + (shorter.Target?.Status == OptionHedgeTargetStatuses.Met ? OptionHedgeWording.ShorterMeetsTarget : string.Empty));
        }
    }

    /// <summary>Change «hedge-targets» D4: the target, the outcome at the shown expiry, and whether any expiry meets it.</summary>
    private static void AppendTargets(StringBuilder builder, OptionHedgeInsight insight, OptionHedgeExpiryInsight shown)
    {
        if (insight.Targets is not { } targets) return;
        var budget = targets.BudgetRial is { } budgetRial ? Toman(budgetRial) : null;
        if (targets.LossPercent is not null || targets.LossAmountRial is not null)
        {
            var limit = targets.LossPercent is { } percent ? Percent(percent / 100m) : Toman(targets.LossAmountRial!.Value);
            var baseline = Format(targets.LossBaseline == OptionHedgeCodes.Entry ? OptionHedgeWording.BaselineEntry : OptionHedgeWording.BaselineCurrent,
                Rial(targets.BaselinePriceRial ?? 0));
            builder.AppendLine(Format(OptionHedgeWording.TargetTitle, limit, baseline) + (budget is null ? string.Empty : Format(OptionHedgeWording.TargetBudget, budget)));
            if (targets.BaselineLossToday is { } today && today > 0)
                builder.AppendLine(Format(OptionHedgeWording.AlreadyBelowEntry, Percent(today)));
        }
        else if (budget is not null)
        {
            builder.AppendLine(Format(OptionHedgeWording.BudgetTitle, budget));
        }

        if (shown.Target is { } target)
        {
            var line = target.Status switch
            {
                OptionHedgeTargetStatuses.Met when target.TargetPlan is { } met =>
                    Format(OptionHedgeWording.TargetMet, Toman(met.CashRial), TargetLoss(met, targets)),
                OptionHedgeTargetStatuses.MetAboveBudget when target.TargetPlan is { } met && targets.BudgetRial is { } budgetValue =>
                    Format(OptionHedgeWording.TargetMetAboveBudget, budget!,
                        target.BudgetPlan is { } inBudget ? TargetLoss(inBudget, targets) : "—",
                        Toman(met.CashRial), Toman(met.CashRial - budgetValue)),
                OptionHedgeTargetStatuses.Unreachable when target.LowestLossPlan is { } lowest =>
                    Format(OptionHedgeWording.TargetUnreachable, TargetLoss(lowest, targets), Toman(lowest.CashRial)),
                OptionHedgeTargetStatuses.Undetermined => OptionHedgeWording.TargetUndetermined,
                null when budget is not null => target.BudgetPlan is { } inBudget
                    ? Format(OptionHedgeWording.BudgetPlanLine, budget, Toman(inBudget.CashRial), TargetLoss(inBudget, targets))
                    : Format(OptionHedgeWording.TargetNoBudgetPlan, budget),
                _ => null
            };
            if (line is not null) builder.AppendLine(line);
        }

        if (insight.Expiries.Any(expiry => expiry.Target?.Status is not null) &&
            !insight.Expiries.Any(expiry => expiry.Target?.Status == OptionHedgeTargetStatuses.Met))
            builder.AppendLine(OptionHedgeWording.TargetNowhere);
    }

    /// <summary>Change «hedge-targets»: the plan's worst loss at expiry against the target's baseline, with its percent.</summary>
    public static string TargetLoss(OptionHedgePlanView plan, OptionHedgeTargetsView targets)
    {
        var baseline = targets.LossBaseline ?? OptionHedgeCodes.Current;
        var outcome = plan.WorstCase.FirstOrDefault(item => item.Baseline == baseline);
        if (outcome is null) return "—";
        return outcome.MaxNetLossRial > 0
            ? Toman(outcome.MaxNetLossRial) + " (" + Percent(outcome.PercentOfBaseline) + ")"
            : OptionHedgeWording.NoMaxLoss;
    }

    /// <summary>D4: the plan's worst case at expiry against today's price (zero price for uncovered units).</summary>
    public static decimal? MaxLossRial(OptionHedgePlanView plan) =>
        plan.WorstCase.FirstOrDefault(outcome => outcome.Baseline == OptionHedgeCodes.Current)?.MaxNetLossRial;

    private static string MaxLoss(OptionHedgePlanView plan) =>
        MaxLossRial(plan) is { } loss ? loss > 0 ? Toman(loss) : OptionHedgeWording.NoMaxLoss : "—";

    private static string Reason(OptionHedgeShortfallView shortfall, OptionHedgePolicyView policy) => shortfall.Code switch
    {
        // The floor gate is a ratio of today's price; the text states the distance below today.
        "far_strike" => Format(OptionHedgeWording.ShortfallReasons["far_strike"], Percent(1 - shortfall.Value), Percent(1 - shortfall.Threshold)),
        "weak_effect" => Format(OptionHedgeWording.ShortfallReasons["weak_effect"], Percent(shortfall.Value), Percent(shortfall.Threshold), Percent(policy.StressDrop)),
        _ => Format(OptionHedgeWording.ShortfallReasons.GetValueOrDefault(shortfall.Code, "{0}"), Percent(shortfall.Value), Percent(shortfall.Threshold))
    };

    private static void AppendPlan(StringBuilder builder, OptionHedgeAnalysis a, OptionHedgePlanView plan, DateOnly expiry)
    {
        builder.AppendLine(Format(OptionHedgeWording.Plan, string.Join(" + ", plan.Legs
            .GroupBy(leg => (leg.ContractSymbol, leg.StrikeRial))
            .Select(group =>
            {
                var low = group.Min(leg => leg.PriceRial);
                var high = group.Max(leg => leg.PriceRial);
                return Format(OptionHedgeWording.Leg, Number(group.Sum(leg => leg.Contracts)), group.Key.ContractSymbol, Rial(group.Key.StrikeRial),
                    low == high ? Rial(low) : Number(low) + " تا " + Rial(high));
            }))));
        var maxLoss = MaxLoss(plan) + (plan.Coverage < 1 && MaxLossRial(plan) > 0 ? Units(OptionHedgeWording.MaxLossPartial, a.UnderlyingClass) : string.Empty);
        builder.AppendLine(Format(OptionHedgeWording.Cash, Toman(plan.CashRial), maxLoss));
        builder.AppendLine(Format(OptionHedgeWording.CostIfUnchanged, Toman(plan.CostIfUnchangedRial), Percent(plan.CostIfUnchangedRatio),
            Percent(plan.AnnualCostRatio)));
        builder.AppendLine(Format(Units(OptionHedgeWording.Floor, a.UnderlyingClass), Rial(plan.FloorPerShareRial), SignedPercent(plan.FloorRatio - 1), Percent(plan.Coverage)));
        if (plan.Warnings.Contains("wide_spread"))
            builder.AppendLine(OptionHedgeWording.WideSpread);
        if (plan.Scenarios is { Count: > 0 } scenarios)
        {
            builder.AppendLine(OptionHedgeWording.DropsTitle);
            foreach (var s in scenarios)
            {
                builder.AppendLine(Format(OptionHedgeWording.Drop, Percent(s.Drop), LossOrGain(s.UnhedgedProfitLossRial), LossOrGain(s.HedgedProfitLossRial),
                    ReductionText(s.Reduction)));
            }
        }

        if (plan.PriceLocked == true && plan.UpsideBreakevenRial is { } up && plan.UpsideBreakevenRise is { } rise && MaxLossRial(plan) > 0)
            builder.AppendLine(plan.ExerciseFloorRial is { } exerciseFloor && a.UnderlyingPrice > 0
                ? Format(Units(OptionHedgeWording.ExerciseFloorLocked, a.UnderlyingClass), Rial(exerciseFloor),
                    SignedPercent((exerciseFloor / a.UnderlyingPrice) - 1), LongDate(expiry), MaxLoss(plan), Rial(up), SignedPercent(rise))
                : Format(OptionHedgeWording.PriceLocked, MaxLoss(plan), Rial(up), SignedPercent(rise), LongDate(expiry)));
        else if (plan.BreakevenDrop is { } breakeven)
            builder.AppendLine(Format(OptionHedgeWording.Breakeven, Percent(breakeven)));
    }

    /// <summary>
    /// Change «hedge-profiles-and-explainability» (OQ-618): which profile the main plan is, and one line per other distinct
    /// profile plan (at most three lines). Saved answers without profiles show nothing.
    /// </summary>
    private static void AppendProfiles(StringBuilder builder, OptionHedgePlanView main, OptionHedgeExpiryInsight shown)
    {
        if (shown.Profiles is not { Count: > 0 } profiles) return;
        string Names(OptionHedgeProfileView profile) =>
            string.Join("، ", profile.Profiles.Select(code => "«" + OptionHedgeWording.ProfileNames.GetValueOrDefault(code, code) + "»"));
        var own = profiles.FirstOrDefault(profile => SamePlan(profile.Plan, main));
        var others = profiles.Where(profile => !ReferenceEquals(profile, own)).ToList();
        if (others.Count == 0 && own is not null)
        {
            builder.AppendLine(Format(OptionHedgeWording.ProfilesSame, Names(own)));
            return;
        }

        // At most three lines: a header only when the main plan is a profile (then at most two others).
        if (own is not null)
            builder.AppendLine(Format(OptionHedgeWording.ProfilesMain, string.Join("، ", own.Profiles.Select(code => OptionHedgeWording.ProfileNames.GetValueOrDefault(code, code)))));
        foreach (var profile in others.Take(3))
        {
            var plan = profile.Plan;
            var legs = string.Join(" + ", plan.Legs.GroupBy(leg => leg.ContractSymbol)
                .Select(group => Number(group.Sum(leg => leg.Contracts)) + " قرارداد " + group.Key));
            builder.AppendLine(Format(OptionHedgeWording.ProfileLine, Names(profile), legs, Toman(plan.CashRial), Toman(plan.CostIfUnchangedRial),
                Percent(plan.CostIfUnchangedRatio), MaxLoss(plan)));
        }
    }

    /// <summary>The same contracts at the same book levels.</summary>
    public static bool SamePlan(OptionHedgePlanView a, OptionHedgePlanView b) =>
        a.Legs.Count == b.Legs.Count &&
        a.Legs.Zip(b.Legs).All(pair => pair.First.ContractSymbol == pair.Second.ContractSymbol && pair.First.Level == pair.Second.Level &&
                                       pair.First.Contracts == pair.Second.Contracts);

    private static void AppendEntry(StringBuilder builder, OptionHedgeAnalysis a, OptionHedgeEntryInsight entry, long entryPrice)
    {
        builder.AppendLine().AppendLine(Format(OptionHedgeWording.EntryTitle, Rial(entryPrice)));
        var capital = entry.Capital;
        builder.AppendLine(capital switch
        {
            { Possible: true, ByMainPlan: true } => OptionHedgeWording.CapitalByMainPlan,
            { Possible: true, Plan: { } plan } => Format(OptionHedgeWording.CapitalByOtherPlan, Toman(plan.CostIfUnchangedRial)),
            { Possible: true } => OptionHedgeWording.CapitalPossible,
            { Possible: false, MinimumLossRial: { } loss } => Format(OptionHedgeWording.CapitalNotPossible, Toman(loss)),
            { Possible: false } => OptionHedgeWording.CapitalNotPossibleNoFigure,
            _ => OptionHedgeWording.CapitalNotDetermined
        });

        if (entry.Profit is not { } profit)
        {
            builder.AppendLine(OptionHedgeWording.NoProfit);
            return;
        }

        var first = profit.KeptByMainPlan is { } kept
            ? Format(OptionHedgeWording.ProfitKept, Toman(profit.ProfitRial), Percent(kept))
            : Format(OptionHedgeWording.ProfitTitle, Toman(profit.ProfitRial));
        var full = profit switch
        {
            { FullPossible: true, Plan: { } plan } => Format(OptionHedgeWording.ProfitFull, Toman(plan.CostIfUnchangedRial)),
            { FullPossible: true } => OptionHedgeWording.ProfitFullNoFigure,
            { FullPossible: false } => OptionHedgeWording.ProfitFullNotPossible,
            _ => OptionHedgeWording.ProfitFullNotDetermined
        };
        builder.AppendLine(first + (profit.KeptByMainPlan is null ? ": " : "؛ ") + full + ".");
    }

    private static string ExpiryTag(OptionHedgeExpiryInsight expiry)
    {
        var tag = ShortDate(expiry.Expiry) + " " + OptionHedgeWording.Verdicts.GetValueOrDefault(expiry.Verdict, expiry.Verdict);
        if (expiry.Verdict == OptionHedgeInsightCodes.Effective &&
            expiry.MainPlan?.CostLevel is OptionHedgeInsightCodes.CostHigh or OptionHedgeInsightCodes.CostVeryHigh)
            return tag + " (" + Format(OptionHedgeWording.ShortfallTags["expensive"], Percent(expiry.MainPlan.AnnualCostRatio)) + ")";
        if (expiry.Verdict == OptionHedgeInsightCodes.Effective || expiry.Shortfalls.Count == 0) return tag;
        var shortfall = expiry.Shortfalls[0];
        return tag + " (" + Format(OptionHedgeWording.ShortfallTags.GetValueOrDefault(shortfall.Code, shortfall.Code), Percent(shortfall.Value)) + ")";
    }

    /// <summary>D3: a negative reduction is said as a loss increase, never as an unsigned percent.</summary>
    public static string ReductionText(decimal reduction) =>
        reduction > 0 ? Format(OptionHedgeWording.Reduction, Percent(reduction))
        : reduction < 0 ? Format(OptionHedgeWording.Increase, Percent(-reduction))
        : OptionHedgeWording.NoChange;

    private static string Format(string template, params object[] values) => string.Format(Invariant, template, values);

    /// <summary>A loss or a gain at expiry, as a positive amount with its word.</summary>
    private static string LossOrGain(decimal profitLossRial) =>
        profitLossRial < 0 ? "زیان " + Toman(-profitLossRial) : profitLossRial > 0 ? "سود " + Toman(profitLossRial) : "بدون زیان";

    /// <summary>D10: toman with a scale word and three significant digits.</summary>
    public static string Toman(decimal rial)
    {
        var toman = Math.Abs(rial) / 10m;
        (decimal Size, string Word)[] scales = [(1_000_000_000_000m, "هزار میلیارد"), (1_000_000_000m, "میلیارد"), (1_000_000m, "میلیون"), (1_000m, "هزار")];
        foreach (var (size, word) in scales)
        {
            if (toman < size) continue;
            var scaled = ThreeDigits(toman / size);
            // 999.7 thousand rounds to 1000: shown as 1 million by the larger scale.
            if (scaled >= 1_000m && size < scales[0].Size)
                return Persian(ThreeDigits(toman / (size * 1_000m)).ToString("0.##", Invariant)) + " " + scales[Array.FindIndex(scales, s => s.Size == size) - 1].Word + " تومان";
            return Persian(scaled.ToString("0.##", Invariant)) + " " + word + " تومان";
        }

        return Persian(Math.Round(toman, 0, MidpointRounding.AwayFromZero).ToString("0", Invariant)) + " تومان";
    }

    private static decimal ThreeDigits(decimal value) =>
        value >= 100m ? Math.Round(value, 0, MidpointRounding.AwayFromZero)
        : value >= 10m ? Math.Round(value, 1, MidpointRounding.AwayFromZero)
        : Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string Rial(decimal rial) => Number(Math.Round(rial, 0, MidpointRounding.AwayFromZero)) + " ریال";

    private static string Number(decimal value) => Persian(value.ToString("N0", Invariant));

    private static string Number(long value) => Persian(value.ToString("N0", Invariant));

    /// <summary>D10: one decimal below 10%, none above; never «۰٪» for a non-zero value.</summary>
    public static string Percent(decimal fraction)
    {
        var percent = Math.Abs(fraction) * 100m;
        if (percent > 0 && percent < 0.05m) return "کمتر از ۰٫۱٪";
        var rounded = percent < 9.95m ? Math.Round(percent, 1, MidpointRounding.AwayFromZero) : Math.Round(percent, 0, MidpointRounding.AwayFromZero);
        return Persian(rounded.ToString("0.#", Invariant)) + "٪";
    }

    private static string SignedPercent(decimal fraction) => (fraction < 0 ? "−" : fraction > 0 ? "+" : string.Empty) + Percent(fraction);

    private static string Persian(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(c switch
            {
                >= '0' and <= '9' => (char)('۰' + (c - '0')),
                ',' => '٬',
                '.' => '٫',
                _ => c
            });
        }

        return builder.ToString();
    }

    private static string LongDate(DateOnly date)
    {
        var calendar = new PersianCalendar();
        var value = date.ToDateTime(TimeOnly.MinValue);
        return Persian(calendar.GetDayOfMonth(value).ToString(Invariant)) + " " + Months[calendar.GetMonth(value) - 1] + " " +
               Persian(calendar.GetYear(value).ToString(Invariant));
    }

    private static string ShortDate(DateOnly date)
    {
        var calendar = new PersianCalendar();
        var value = date.ToDateTime(TimeOnly.MinValue);
        return Persian(calendar.GetDayOfMonth(value).ToString(Invariant)) + " " + Months[calendar.GetMonth(value) - 1];
    }

    private static string DateTimeText(DateTimeOffset instant)
    {
        var local = instant.ToOffset(TehranOffset);
        return ShortDate(DateOnly.FromDateTime(local.DateTime)) + " " + Persian(local.ToString("HH:mm", Invariant));
    }
}
