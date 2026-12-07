using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options.Hedging;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Persian text of the hedge answer (Feature 188 part B). Labels name the objective; «بهترین»، «مناسب»، «پیشنهاد» and
/// «فرصت» are never used (OQ-410), and «کمترین» or «تضمین» never describe a result that is not <c>optimal</c> (B.4.7).
/// </summary>
public static class OptionHedgeWording
{
    public const string Title = "پوشش ریسک {0} سهم {1} با اختیار فروش";
    public const string HoldingShares = "داشته: {0} سهم";
    public const string HoldingMarketValue = "داشته: {0} به ارزش روز، یعنی {1} سهم";
    public const string HoldingAcquisitionCost = "داشته: {0} به بهای خرید، یعنی {1} سهم";
    public const string SharePrice = "قیمت سهم: {0} ({1})";
    public const string EntryPrice = "قیمت خرید: {0}";
    public const string BookTime = "دفتر سفارش: {0}";
    public const string BookNotCurrent = "دفتر سفارش جلسهٔ جاری در دست نیست؛ هیچ قراردادی قابل اجرا شمرده نشده است.";
    public const string Unhedged = "بدون پوشش، اگر قیمت سهم در سررسید به صفر برسد: زیان {0}";
    public const string Qualifier = "همهٔ ارقام برای روز سررسید است، به شرط درخواست اعمال و تسویهٔ موفق.";

    public const string ExpiriesTitle = "خلاصهٔ هر سررسید (به ترتیب تاریخ، بدون مقایسه میان سررسیدها):";
    public const string ExpiryLine = "سررسید {0} ({1} روز): {2} از {3} اختیار فروش قابل اجرا";
    public const string MoreExpiries = "و {0} سررسید دیگر در کارت.";
    public const string OpenExpiryTitle = "جزئیات سررسید {0} ({1} روز؛ نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده):";

    public const string MaximumProtection = "بیشترین حفاظت";
    public const string ZeroLoss = "زیان صفر با کمترین هزینه";
    public const string FrontierTitle = "مرز کارای نمونه‌برداری‌شده (Sampled Pareto Frontier):";
    public const string BudgetResult = "با بودجهٔ {0}";
    public const string LossLimitResult = "با حد زیان داده‌شده";
    public const string BaselineCurrent = "نسبت به قیمت امروز";
    public const string BaselineEntry = "نسبت به قیمت خرید";

    // Statements, by status (B.4.7).
    public const string MinimumLoss = "کمترین زیان ممکن {0}";
    public const string MinimumProfit = "کمترین سود {0}";
    public const string NoLoss = "بدون زیان";
    public const string LossWithinGap = "زیان {0} با این ترکیب؛ کمترین زیان ممکن تا {1} کمتر است";
    public const string ProfitWithinGap = "سود {0} با این ترکیب؛ ممکن است تا {1} بیشتر شود";
    public const string ZeroLossOptimal = "زیان صفر با کمترین هزینهٔ {0}";
    public const string ZeroLossWithinGap = "زیان صفر با هزینهٔ {0} ممکن است؛ کمترین هزینه ممکن است تا {1} کمتر باشد";
    public const string ZeroLossInfeasible = "زیان صفر در این سررسید ممکن نیست؛ کمترین زیان ممکن {0}";
    public const string ZeroLossInfeasibleRange = "زیان صفر ممکن نیست؛ کمترین زیان ممکن بین {0} و {1}";
    public const string ZeroLossNotDetermined = "امکان زیان صفر در زمان محاسبه تعیین نشد";
    public const string NotDetermined = "تعیین نشد";
    public const string WorstLoss = "بیشترین زیان {0}";
    public const string WorstProfit = "کمترین سود {0}";
    public const string Cost = "هزینهٔ لازم {0}";
    public const string Coverage = "پوشش {0} سهم ({1})";
    public const string MarginalCost = "هزینه برای هر ۱٪ زیان کمتر: {0}";
    public const string Certified = "بهینهٔ پارتو (اثبات‌شده)";
    public const string Approximate = "تقریبی: هزینه تا {0} و زیان تا {1} قابل بهبود";
    public const string SampleZeroLoss = "زیان صفر";
    public const string SampleLoss = "زیان تا {0}٪ ارزش امروز";
    public const string SampleMaximum = "بیشترین حفاظت";
    public const string UndeterminedSamples = "{0} نمونه در زمان محاسبه تعیین نشد.";
    public const string BudgetTooSmall = "این بودجه برای خرید یک قرارداد کافی نیست.";
    public const string LossLimitNotAchievable = "این حد زیان در این سررسید با اختیار فروش‌های قابل اجرا ممکن نیست.";
    public const string NoHedgeInExpiry = "در این سررسید پوششی که زیان را کم کند نیست";
    public const string Leg = "{0} قرارداد {1} (اعمال {2}، فروشنده {3}{4})";
    public const string LegLevel = "، سطح {0} دفتر";
    public const string Contracts = "جدول {0} اختیار فروش ارزیابی‌شده ({1} قابل اجرا) در کارت آمده است.";
    public const string Fillability = "تعداد هر قرارداد از سفارش‌های فروش دفتر جاری پر می‌شود و تا لحظهٔ خرید ممکن است تغییر کند.";

    public static readonly IReadOnlyDictionary<string, string> Statuses = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [OptionHedgeCodes.Optimal] = "بهینه",
        [OptionHedgeCodes.WithinGap] = "در محدودهٔ خطای اعلام‌شده",
        [OptionHedgeCodes.Undetermined] = "تعیین نشد",
        [OptionHedgeCodes.Infeasible] = "ممکن نیست"
    };

    public static readonly IReadOnlyDictionary<string, string> Emptiness = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [OptionHedgeCodes.EmptinessNoPut] = "برای این نماد اختیار فروش قابل معامله‌ای نیست.",
        [OptionHedgeCodes.EmptinessNoCurrentBook] = "اختیار فروش هست، ولی دفتر سفارش هیچ‌کدام به‌روز نیست؛ جدول قراردادها فقط برای آگاهی است.",
        [OptionHedgeCodes.EmptinessHoldingBelowOneContract] = "داشتهٔ شما از یک قرارداد کمتر است؛ پوشش بدون پوشش اضافه ممکن نیست.",
        [OptionHedgeCodes.EmptinessNoPutLowersLoss] = "هیچ اختیار فروشی با قیمت امروز زیان را کم نمی‌کند."
    };

    public static readonly IReadOnlyDictionary<string, string> Notes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["at_expiry_only"] = Qualifier,
        ["before_expiry_loss_can_be_larger"] = "پیش از سررسید، ارزش موقعیت ممکن است زیان بیشتری نشان دهد.",
        ["share_sale_fees_not_included"] = "کارمزد اعمال و مالیات فروش در اعمال حساب شده‌اند؛ کارمزد فروش سهم در بازار حساب نشده است.",
        ["calculation_not_advice"] = "این محاسبه است، نه توصیه به خرید یا فروش.",
        ["position_limit_not_checked"] = "سقف موقعیت باز هر قرارداد و موقعیت‌های فعلی شما بررسی نشده است.",
        ["existing_positions_not_considered"] = "تعداد هر قرارداد در سقف موقعیت تنظیم‌شده است؛ موقعیت‌های فعلی شما در نظر نیست.",
        ["entry_price_can_be_added"] = "با گفتن قیمت خرید، نتیجه نسبت به آن هم نشان داده می‌شود."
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
            Title, HoldingShares, HoldingMarketValue, HoldingAcquisitionCost, SharePrice, EntryPrice, BookTime, BookNotCurrent, Unhedged,
            Qualifier, ExpiriesTitle, ExpiryLine, MoreExpiries, OpenExpiryTitle, MaximumProtection, ZeroLoss, FrontierTitle,
            BudgetResult, LossLimitResult, BaselineCurrent, BaselineEntry, MinimumLoss, MinimumProfit, NoLoss, LossWithinGap,
            ProfitWithinGap, ZeroLossOptimal, ZeroLossWithinGap, ZeroLossInfeasible, ZeroLossInfeasibleRange, ZeroLossNotDetermined,
            NotDetermined, WorstLoss, WorstProfit, Cost, Coverage, MarginalCost, Certified, Approximate, SampleZeroLoss, SampleLoss,
            SampleMaximum, UndeterminedSamples, BudgetTooSmall, LossLimitNotAchievable, NoHedgeInExpiry, Leg, LegLevel, Contracts,
            Fillability, NoPuts, InvalidInput, NoExpiryInHorizon
        }
        .Concat(Statuses.Values).Concat(Emptiness.Values).Concat(Notes.Values).Concat(Questions.Values);
}

/// <summary>
/// The one text rendering of the hedge payload: the persisted message text, the text fallback and the Telegram reply
/// (B.7 order: header, expiry summary, the open expiry's results and three frontier points, notes). Deterministic.
/// Every statement follows the status of the result it describes (B.4.7).
/// </summary>
public static class OptionHedgeTextComposer
{
    /// <summary>Expiries listed in the text; the card shows all.</summary>
    public const int TextExpiries = 4;

    /// <summary>Frontier points listed for the open expiry, besides zero loss and maximum protection.</summary>
    public const int TextFrontierPoints = 3;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static string Compose(OptionHedgeAnalysis a)
    {
        var builder = new StringBuilder();
        builder.AppendLine(Format(OptionHedgeWording.Title, a.Holding.Shares.ToString("N0", Invariant), a.UnderlyingSymbol));
        builder.AppendLine(a.Holding.Reading switch
        {
            "market_value" when a.Holding.AmountRial is { } amount =>
                Format(OptionHedgeWording.HoldingMarketValue, Both(amount), a.Holding.Shares.ToString("N0", Invariant)),
            "acquisition_cost" when a.Holding.AmountRial is { } amount =>
                Format(OptionHedgeWording.HoldingAcquisitionCost, Both(amount), a.Holding.Shares.ToString("N0", Invariant)),
            _ => Format(OptionHedgeWording.HoldingShares, a.Holding.Shares.ToString("N0", Invariant))
        });
        builder.AppendLine(Format(OptionHedgeWording.SharePrice, Both(a.UnderlyingPrice), JalaliDateTime(a.UnderlyingObservedAt)));
        if (a.Holding.EntryPriceRial is { } entry)
            builder.AppendLine(Format(OptionHedgeWording.EntryPrice, Both(entry)));
        builder.AppendLine(a.OrderBookIsCurrent && a.OrderBookObservedAt is { } book
            ? Format(OptionHedgeWording.BookTime, JalaliDateTime(book))
            : OptionHedgeWording.BookNotCurrent);
        builder.AppendLine(Format(OptionHedgeWording.Unhedged, string.Join("؛ ", a.Unhedged.Select(outcome =>
            Baseline(outcome.Baseline) + " " + Toman(outcome.AmountRial) + " (" + Percent(outcome.PercentOfBaseline) + ")"))));

        if (a.Emptiness != OptionHedgeCodes.EmptinessNone)
        {
            builder.AppendLine().AppendLine(OptionHedgeWording.Emptiness.GetValueOrDefault(a.Emptiness, OptionHedgeWording.Emptiness[OptionHedgeCodes.EmptinessNoPut]));
            AppendTableAndNotes(builder, a);
            return builder.ToString().TrimEnd();
        }

        builder.AppendLine().AppendLine(OptionHedgeWording.Qualifier);
        builder.AppendLine().AppendLine(OptionHedgeWording.ExpiriesTitle);
        foreach (var expiry in a.Expiries.Take(TextExpiries))
        {
            builder.AppendLine(Format(OptionHedgeWording.ExpiryLine, JalaliDate(expiry.Expiry), expiry.DaysToExpiry.ToString(Invariant),
                expiry.Executable.ToString(Invariant), expiry.Evaluated.ToString(Invariant)));
            builder.Append("   ").Append(OptionHedgeWording.MaximumProtection).Append(": ").AppendLine(MaximumStatement(expiry.MaximumProtection));
            foreach (var zero in expiry.ZeroLoss)
                builder.Append("   ").Append(OptionHedgeWording.ZeroLoss).Append(" (").Append(Baseline(zero.Baseline)).Append("): ")
                    .AppendLine(ZeroLossStatement(zero.Result));
        }

        if (a.Expiries.Count > TextExpiries)
            builder.AppendLine(Format(OptionHedgeWording.MoreExpiries, (a.Expiries.Count - TextExpiries).ToString(Invariant)));

        if (a.Expiries.FirstOrDefault(expiry => expiry.IsOpen) is { } open)
            AppendOpenExpiry(builder, open, a.Holding.BudgetRial);

        AppendTableAndNotes(builder, a);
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

    private static void AppendOpenExpiry(StringBuilder builder, OptionHedgeExpiryView open, long? budgetRial)
    {
        builder.AppendLine().AppendLine(Format(OptionHedgeWording.OpenExpiryTitle, JalaliDate(open.Expiry), open.DaysToExpiry.ToString(Invariant)));
        builder.Append("• ").Append(OptionHedgeWording.MaximumProtection).Append(": ").AppendLine(MaximumStatement(open.MaximumProtection));
        AppendDetails(builder, open.MaximumProtection);
        foreach (var zero in open.ZeroLoss)
        {
            builder.Append("• ").Append(OptionHedgeWording.ZeroLoss).Append(" (").Append(Baseline(zero.Baseline)).Append("): ")
                .AppendLine(ZeroLossStatement(zero.Result));
            if (zero.Result.Status is OptionHedgeCodes.Optimal or OptionHedgeCodes.WithinGap)
                AppendDetails(builder, zero.Result);
        }

        var samples = open.SampledFrontier
            .Where(point => !point.IsMaximumProtectionSample && point.SamplePercent > 0)
            .OrderBy(point => point.SamplePercent)
            .Take(TextFrontierPoints)
            .ToList();
        if (samples.Count > 0)
        {
            builder.AppendLine(OptionHedgeWording.FrontierTitle);
            foreach (var point in samples)
            {
                builder.Append("• ").Append(Format(OptionHedgeWording.SampleLoss, point.SamplePercent.ToString(Invariant))).Append(": ")
                    .Append(Format(OptionHedgeWording.Cost, Toman(point.Result.RequiredBudgetRial))).Append("؛ ")
                    .Append(Outcomes(point.Result)).Append("؛ ")
                    .Append(point.CertifiedParetoOptimal
                        ? OptionHedgeWording.Certified
                        : Format(OptionHedgeWording.Approximate, Toman(point.CostGapRial ?? 0), Toman(point.LossGapRial ?? 0)))
                    .AppendLine();
                AppendLegs(builder, point.Result, "  ");
            }
        }

        if (open.UndeterminedSamples > 0)
            builder.AppendLine(Format(OptionHedgeWording.UndeterminedSamples, open.UndeterminedSamples.ToString(Invariant)));

        if (open.BudgetResult is { } budget)
        {
            builder.Append("• ").Append(Format(OptionHedgeWording.BudgetResult, Toman(budgetRial ?? budget.RequiredBudgetRial))).Append(": ");
            builder.AppendLine(budget.Legs.Count == 0 && budget.Status != OptionHedgeCodes.Undetermined
                ? OptionHedgeWording.BudgetTooSmall
                : MaximumStatement(budget));
            if (budget.Legs.Count > 0) AppendDetails(builder, budget);
        }

        if (open.LossLimitResult is { } limit)
        {
            builder.Append("• ").Append(OptionHedgeWording.LossLimitResult).Append(": ");
            builder.AppendLine(limit.Status switch
            {
                OptionHedgeCodes.Infeasible => OptionHedgeWording.LossLimitNotAchievable,
                OptionHedgeCodes.Undetermined => OptionHedgeWording.NotDetermined,
                _ => Format(OptionHedgeWording.Cost, Toman(limit.RequiredBudgetRial)) + "؛ " + Outcomes(limit) + StatusSuffix(limit)
            });
            if (limit.Legs.Count > 0) AppendLegs(builder, limit, "  ");
        }
    }

    private static void AppendTableAndNotes(StringBuilder builder, OptionHedgeAnalysis a)
    {
        builder.AppendLine();
        if (a.Contracts.Count > 0)
            builder.AppendLine(Format(OptionHedgeWording.Contracts, a.Contracts.Count.ToString(Invariant),
                a.Contracts.Count(row => row.Status == "executable").ToString(Invariant)));
        if (a.Emptiness == OptionHedgeCodes.EmptinessNone)
            builder.AppendLine(OptionHedgeWording.Fillability);
        foreach (var note in a.Notes)
            if (OptionHedgeWording.Notes.TryGetValue(note, out var text) && (note != "at_expiry_only" || a.Emptiness != OptionHedgeCodes.EmptinessNone))
                builder.AppendLine(text);
    }

    /// <summary>The maximum-protection (or budget) statement by status and the sign of the outcome on today's price.</summary>
    private static string MaximumStatement(OptionHedgeResultView result)
    {
        if (result.Status == OptionHedgeCodes.Undetermined)
            return OptionHedgeWording.NotDetermined;
        if (result.Legs.Count == 0)
            return OptionHedgeWording.NoHedgeInExpiry;
        var current = result.Outcomes.FirstOrDefault(outcome => outcome.Baseline == OptionHedgeCodes.Current) ?? result.Outcomes[0];
        var statement = result.Status == OptionHedgeCodes.Optimal
            ? current.Outcome switch
            {
                OptionHedgeCodes.Loss => Format(OptionHedgeWording.MinimumLoss, Toman(current.AmountRial)),
                OptionHedgeCodes.Gain => Format(OptionHedgeWording.MinimumProfit, Toman(current.AmountRial)),
                _ => OptionHedgeWording.NoLoss
            }
            : current.Outcome == OptionHedgeCodes.Gain
                ? Format(OptionHedgeWording.ProfitWithinGap, Toman(current.AmountRial), Toman(result.GapRial ?? 0))
                : Format(OptionHedgeWording.LossWithinGap, Toman(current.AmountRial), Toman(result.GapRial ?? 0));
        return statement + " " + OptionHedgeWording.BaselineCurrent + "؛ " +
               Format(OptionHedgeWording.Cost, Toman(result.RequiredBudgetRial)) + EntryOutcome(result);
    }

    private static string ZeroLossStatement(OptionHedgeResultView result) => result.Status switch
    {
        OptionHedgeCodes.Optimal when result.Legs.Count > 0 => Format(OptionHedgeWording.ZeroLossOptimal, Toman(result.RequiredBudgetRial)),
        OptionHedgeCodes.WithinGap => Format(OptionHedgeWording.ZeroLossWithinGap, Toman(result.RequiredBudgetRial), Toman(result.GapRial ?? 0)),
        OptionHedgeCodes.Infeasible when result is { MinimumLossRial: { } low, MinimumLossUpperRial: { } high } =>
            Format(OptionHedgeWording.ZeroLossInfeasibleRange, Toman(Math.Max(low, 0)), Toman(Math.Max(high, 0))),
        OptionHedgeCodes.Infeasible when result.MinimumLossRial is { } minimum =>
            Format(OptionHedgeWording.ZeroLossInfeasible, Toman(Math.Max(minimum, 0))),
        OptionHedgeCodes.Optimal => OptionHedgeWording.NoLoss,
        _ => OptionHedgeWording.ZeroLossNotDetermined
    };

    private static void AppendDetails(StringBuilder builder, OptionHedgeResultView result)
    {
        if (result.Legs.Count == 0) return;
        builder.Append("  ").Append(Format(OptionHedgeWording.Coverage, result.CoveredShares.ToString("N0", Invariant), Percent(result.Coverage)))
            .Append("؛ ").AppendLine(Outcomes(result));
        AppendLegs(builder, result, "  ");
    }

    private static void AppendLegs(StringBuilder builder, OptionHedgeResultView result, string indent)
    {
        foreach (var leg in result.Legs)
            builder.Append(indent).Append("- ").AppendLine(Format(OptionHedgeWording.Leg,
                leg.Contracts.ToString("N0", Invariant), leg.ContractSymbol, Rial(leg.StrikeRial), Rial(leg.PriceRial),
                leg.Level > 1 ? Format(OptionHedgeWording.LegLevel, leg.Level.ToString(Invariant)) : string.Empty));
    }

    /// <summary>«بیشترین زیان X» / «بدون زیان» / «کمترین سود X» on each baseline (B.3).</summary>
    private static string Outcomes(OptionHedgeResultView result) =>
        string.Join("؛ ", result.Outcomes.Select(outcome => Baseline(outcome.Baseline) + ": " + outcome.Outcome switch
        {
            OptionHedgeCodes.Loss => Format(OptionHedgeWording.WorstLoss, Toman(outcome.AmountRial)) + " (" + Percent(outcome.PercentOfBaseline) + ")",
            OptionHedgeCodes.Gain => Format(OptionHedgeWording.WorstProfit, Toman(outcome.AmountRial)),
            _ => OptionHedgeWording.NoLoss
        }));

    private static string EntryOutcome(OptionHedgeResultView result) =>
        result.Outcomes.FirstOrDefault(outcome => outcome.Baseline == OptionHedgeCodes.Entry) is { } entry
            ? "؛ " + OptionHedgeWording.BaselineEntry + ": " + entry.Outcome switch
            {
                OptionHedgeCodes.Loss => Format(OptionHedgeWording.WorstLoss, Toman(entry.AmountRial)),
                OptionHedgeCodes.Gain => Format(OptionHedgeWording.WorstProfit, Toman(entry.AmountRial)),
                _ => OptionHedgeWording.NoLoss
            }
            : string.Empty;

    private static string StatusSuffix(OptionHedgeResultView result) =>
        result.Status == OptionHedgeCodes.Optimal ? string.Empty : " (" + OptionHedgeWording.Statuses.GetValueOrDefault(result.Status, result.Status) + ")";

    private static string Baseline(string code) => code == OptionHedgeCodes.Entry ? OptionHedgeWording.BaselineEntry : OptionHedgeWording.BaselineCurrent;

    private static string Format(string template, params object[] values) => string.Format(Invariant, template, values);

    /// <summary>Toman, whole.</summary>
    private static string Toman(decimal rial) =>
        Math.Round(rial / 10m, 0, MidpointRounding.AwayFromZero).ToString("N0", Invariant) + " تومان";

    private static string Rial(decimal rial) => Math.Round(rial, 0, MidpointRounding.AwayFromZero).ToString("N0", Invariant) + " ریال";

    /// <summary>An input restated in toman and rial (B.1).</summary>
    private static string Both(decimal rial) => Toman(rial) + " (" + Rial(rial) + ")";

    private static string Percent(decimal fraction) =>
        Math.Round(fraction * 100, 1, MidpointRounding.AwayFromZero).ToString("0.#", Invariant) + "٪";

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
