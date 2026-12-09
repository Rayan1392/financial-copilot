using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options.Selection;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 196 S2 task 7.4 (design §9.2, §9.4): the Persian text of a selection answer, for the web text, the mobile app
/// and Telegram. Neutral (OQ-193): objectives name what a contract leads on; «مناسب‌تر برای هدف شما» appears only with
/// its criteria (§8.5); no buy or sell imperative and no guarantee wording. Every figure comes from the payload.
/// </summary>
public static class OptionSelectionTextComposer
{
    public const string NeutralityLine = "این مقایسه بر اساس معیارهای شماست؛ توصیهٔ قطعی خرید یا فروش نیست و بازدهی تضمین نمی‌شود.";
    public const string HypotheticalTitle = "سناریوهای فرضی تخصیص (فرضی؛ پیشنهاد تخصیص نیست)";
    public const string AllocationQuestion = "چه مبلغی را برای خرید اختیار در نظر دارید؟";
    public const string ExerciseNote = "اعمال خودکار نیست: اعمال فقط با درخواست شما در مهلت مشخصات قرارداد انجام می‌شود و پول (اختیار خرید) یا سهم (اختیار فروش) باید همان زمان در حساب باشد.";
    public const string SimulationNote = "دفتر سفارش این پاسخ به‌روز نیست؛ ارقام شبیه‌سازی بر پایهٔ آخرین داده است و اندازهٔ قابل اجرا ندارد.";
    public const string FarOutOfTheMoneyTag = "بسیار دور از پول — احتمال بی‌ارزش شدن بالا";
    public const string HistoricalReference = "دامنهٔ آماری، نه پیش‌بینی";
    public const string UnusualMove = "فراتر از دامنهٔ معمول نوسان";

    /// <summary>Contract lines per group in the text; the card lists all.</summary>
    public const int TextRowsPerGroup = 3;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] Months =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public static readonly IReadOnlyDictionary<string, string> Groups = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["conservative"] = "محافظه‌کارانه‌تر",
        ["balanced"] = "متعادل",
        ["aggressive"] = "تهاجمی"
    };

    public static readonly IReadOnlyDictionary<string, string> Objectives = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["nearest_break_even"] = "کمترین فاصله تا سربه‌سر",
        ["lowest_effective_cost"] = "کمترین هزینهٔ مؤثر",
        ["best_scenario_return"] = "بیشترین بازده در سناریوی شما",
        ["cheapest_vs_theoretical"] = "ارزان‌تر نسبت به ارزش نظری",
        ["most_liquid"] = "نقدشونده‌ترین"
    };

    public static readonly IReadOnlyDictionary<string, string> RiskLevels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["low"] = "کم",
        ["medium"] = "متوسط",
        ["high"] = "زیاد",
        ["very_high"] = "بسیار زیاد"
    };

    public static readonly IReadOnlyDictionary<string, string> Issues = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["stale_book"] = "دفتر سفارش قدیمی",
        ["no_ask"] = "سفارش فروشی در دفتر نیست",
        ["no_bid"] = "سفارش خریدی در دفتر نیست (اسپرد تعریف‌نشده)",
        ["implied_volatility_not_converged"] = "نوسان ضمنی همگرا نشد (دلتا بر پایهٔ نوسان تاریخی)",
        ["no_historical_volatility"] = "نوسان تاریخی ناموجود",
        ["missing_open_interest"] = "موقعیت باز ناموجود",
        ["missing_last_trade"] = "آخرین معامله ناموجود",
        ["missing_trade_value"] = "ارزش معاملات امروز ناموجود",
        ["below_liquidity_floor"] = "زیر حد نقدشوندگی (اسپرد زیاد یا عمق کم)",
        ["expired"] = "سررسید گذشته",
        ["not_tradable"] = "غیرقابل معامله"
    };

    public static readonly IReadOnlyDictionary<string, string> Stops = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["allocation"] = "بودجهٔ تخصیصی",
        ["capital"] = "سرمایه",
        ["max_loss"] = "حداکثر زیان",
        ["book_depth"] = "عمق فعلی سفارش‌ها",
        ["position_limit"] = "سقف موقعیت",
        ["holding_shares"] = "سهم در اختیار",
        ["shares_target"] = "تعداد سهم خواسته‌شده"
    };

    public static readonly IReadOnlyDictionary<string, string> NotRunReasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["not_supported_yet"] = "هنوز پشتیبانی نمی‌شود",
        ["underlying_missing"] = "نماد پایه گفته نشده است",
        ["execution_limit"] = "بیش از سقف اجرا در یک پرسش",
        ["general_route"] = "به پاسخ عمومی سپرده شد"
    };

    public static string Compose(OptionSelectionAnalysis a)
    {
        var builder = new StringBuilder();
        var side = a.Right == "put" ? "اختیار فروش" : "اختیار خرید";
        var expiries = string.Join("، ", a.Expiries.Select(expiry => ShortDate(expiry.Expiry)));
        builder.Append("انتخاب قرارداد ").Append(side).Append(' ').Append(a.Underlying)
            .Append(" (قیمت پایه ").Append(Rial(a.Spot)).Append(')').AppendLine();
        builder.Append(Number(a.Rows.Count)).Append(" قرارداد در سررسید ").Append(expiries).Append(" مقایسه شد");
        if (a.Rows.Count(row => row.Executable) is var executable && executable < a.Rows.Count)
            builder.Append("؛ ").Append(Number(executable)).Append(" قرارداد اکنون قابل اجراست");
        builder.Append('.').AppendLine();
        if (!a.Executable) builder.AppendLine(SimulationNote);
        AppendUnderstood(builder, a);
        builder.AppendLine(NeutralityLine).AppendLine();

        var rows = a.Rows.ToDictionary(row => row.Symbol, StringComparer.Ordinal);
        foreach (var expiry in a.Expiries)
        {
            builder.Append("سررسید ").Append(LongDate(expiry.Expiry)).Append(" (").Append(Number(expiry.Sessions)).Append(" جلسه، ریسک زمانی ")
                .Append(Label(RiskLevels, expiry.TimeRisk)).Append(')');
            if (expiry.Asked) builder.Append(" — ").Append(AskedExpiry);
            if (expiry.SigmaMove is { } sigma)
                builder.Append("؛ نوسان تاریخی ±۱σ تا سررسید: ±").Append(Percent(sigma)).Append(" (").Append(HistoricalReference).Append(')');
            if (expiry.StatedMoveUnusual && expiry.StatedMoveInSigmas is { } z)
                builder.Append("؛ سناریوی شما حدود ").Append(Decimal(Math.Round(Math.Abs(z), 1))).Append("σ است: ").Append(UnusualMove)
                    .Append(" (محاسبه شده، ولی کم‌احتمال)");
            builder.AppendLine();
            foreach (var group in expiry.Groups)
            {
                builder.Append("• ").Append(Label(Groups, group.Group)).Append(" (").Append(Number(group.Contracts)).Append(" قرارداد)").AppendLine();
                foreach (var leader in group.Leaders.GroupBy(leader => leader.Symbol, StringComparer.Ordinal).Take(TextRowsPerGroup))
                {
                    var objectives = string.Join("، ", leader.Select(item => Label(Objectives, item.Objective)));
                    builder.Append("  ").Append(leader.Key).Append(" — ").Append(objectives);
                    if (rows.TryGetValue(leader.Key, out var row)) builder.Append(": ").Append(Measures(row));
                    builder.AppendLine();
                }

                if (group.Leaders.Count == 0)
                    builder.AppendLine("  قرارداد قابل اجرایی در این گروه نیست.");
                foreach (var alternative in group.Alternatives)
                {
                    if (rows.TryGetValue(alternative, out var row))
                        builder.Append("  جایگزین: ").Append(alternative).Append(": ").Append(Measures(row)).AppendLine();
                }
            }

            builder.AppendLine();
        }

        AppendFit(builder, a, rows);
        AppendSizing(builder, a, rows);
        AppendLiquidity(builder, a);
        AppendNotRun(builder, a);
        AppendExcluded(builder, a);
        if (a.Acquisition is { } acquisition)
        {
            builder.AppendLine(acquisition.Executable
                ? "شرایط تسویه با نسخهٔ " + acquisition.Version + " (" + acquisition.Source + ") بررسی شد."
                : "برآورد خرید سهم از راه اعمال قابل اجرا نیست: شرایط تسویهٔ زیر تأیید نشده است: " +
                  string.Join("، ", acquisition.Unverified.Select(SettlementTerm)) + ". فقط سمت پرمیوم تحلیل شد.");
            builder.AppendLine(ExerciseNote);
        }

        if (a.Question.Allocation is null)
            builder.AppendLine(AllocationQuestion);
        // BUG-140: without a current book the figures are the trading day's close, not the time of a later sync.
        builder.Append("قیمت پایه از روز معاملاتی ").Append(ShortDate(a.ValuationDate)).Append("؛ زمان داده: ")
            .Append(a.Executable ? DateTimeText(a.AsOf) : "پایان روز " + ShortDate(a.ValuationDate)).Append(". کارمزد معامله ").Append(Percent(a.Fees.TradeRate))
            .Append("، کارمزد اعمال ").Append(Percent(a.Fees.ExerciseRate)).Append('.');
        return builder.ToString().TrimEnd();
    }

    /// <summary>BUG-142: the free question when a selection names no symbol; the rest of the question is kept.</summary>
    public const string AskSymbol =
        "نماد پایه را بنویسید (مثلاً «وبملت») تا قراردادهای اختیار آن را مقایسه کنم. مبلغ، سررسید و بقیهٔ پرسش شما یادم می‌ماند. این پرسش اعتباری کسر نمی‌کند.";

    public static string Unavailable(OptionSelectionUnavailable unavailable) => unavailable.Failure switch
    {
        OptionSelectionFailure.NoExpiryInHorizon when unavailable.ListedExpiries.Count > 0 =>
            "برای " + unavailable.Underlying + " در ماه گفته‌شده سررسیدی نیست. سررسیدهای فهرست‌شده: " +
            string.Join("، ", unavailable.ListedExpiries.Select(ShortDate)) + ".",
        OptionSelectionFailure.NoUnderlyingPrice => "قیمت نماد پایهٔ " + unavailable.Underlying + " در دادهٔ ذخیره‌شده نیست؛ مقایسه انجام نشد.",
        OptionSelectionFailure.InvalidInput when unavailable.Underlying.Length == 0 => AskSymbol,
        OptionSelectionFailure.InvalidInput => "یکی از مبلغ‌ها یا درصدهای پرسش معتبر نیست (باید مثبت باشد).",
        _ => "برای " + unavailable.Underlying + " قرارداد اختیار فهرست‌شده‌ای در این سمت نیست."
    };

    private static void AppendUnderstood(StringBuilder builder, OptionSelectionAnalysis a)
    {
        var q = a.Question;
        var parts = new List<string>
        {
            "هدف: " + (q.Goal == "acquire_underlying" ? "خرید سهم از راه اعمال" : "سود از خود اختیار") + (q.GoalStated ? string.Empty : " (فرض)")
        };
        if (q.Capital is { } capital) parts.Add("سرمایه: " + Toman(capital) + " (به‌عنوان بودجهٔ خرید اختیار به کار نرفت)");
        if (q.Allocation is { } allocation) parts.Add("بودجهٔ خرید اختیار: " + Toman(allocation));
        if (q.MaxLoss is { } loss) parts.Add("حداکثر زیان: " + Toman(loss));
        if (q.ExpectedMove is { } move) parts.Add("سناریوی شما: " + SignedPercent(move));
        if (q.TargetPrice is { } target) parts.Add("قیمت هدف: " + Rial(target));
        if (q.Appetite is { } appetite) parts.Add("ریسک‌پذیری: " + Label(RiskLevels, appetite));
        if (q.SharesHeld is { } shares) parts.Add("سهم در اختیار: " + Number(shares));
        if (q.SharesToAcquire is { } wanted) parts.Add("سهم برای خرید از راه اعمال: " + Number(wanted));
        parts.Add(q.ExpiryMonths.Count > 0
            ? "ماه سررسید: " + string.Join("، ", q.ExpiryMonths.Select(month => Months[month - 1]))
            : "سررسید: نزدیک‌ترین‌ها (فرض)");
        builder.Append("برداشت از پرسش: ").Append(string.Join("؛ ", parts)).Append('.').AppendLine();
    }

    private static void AppendFit(StringBuilder builder, OptionSelectionAnalysis a, IReadOnlyDictionary<string, OptionSelectionRowView> rows)
    {
        if (a.Fit.Symbol is not { } symbol || !rows.TryGetValue(symbol, out var row)) return;
        builder.Append("مناسب‌تر برای هدف شما: ").Append(symbol);
        if (a.Fit.Objective is { } objective) builder.Append(" (").Append(Label(Objectives, objective)).Append(')');
        builder.Append(": ").Append(Measures(row)).AppendLine();
        if (a.Fit.Criteria.Count > 0)
            builder.Append("معیارها: ").Append(string.Join("، ", a.Fit.Criteria.Select(Criterion))).Append('.').AppendLine();
        builder.AppendLine(NeutralityLine).AppendLine();
    }

    /// <summary>Why the budget analysis has no row: a simulation, unconfirmed settlement terms, or the budget itself.</summary>
    public static string NoSizingReason(OptionSelectionAnalysis a) =>
        !a.Executable ? NoSizingSimulation
        : a.Question.Goal == "acquire_underlying" && a.Acquisition is { Executable: false } ? NoSizingAcquisition
        : NoSizingBudget;

    /// <summary>«سررسید بعدی» (owner 2026-12-09): every listed expiry is shown; the nearest is marked as the one asked.</summary>
    public const string AskedExpiry = "سررسید بعدی که پرسیدید";

    public const string AfterExerciseTitle = "پس از اعمال (ریسک سرمایه‌گذاری در سهم، جدا از زیان خود اختیار)";

    private static void AppendAfterExercise(StringBuilder builder, OptionSelectionAfterExerciseView after)
    {
        builder.Append("    ").Append(AfterExerciseTitle).Append(": ").Append(Number(after.Shares)).Append(" سهم با قیمت مؤثر ")
            .Append(Rial(after.EffectivePrice)).Append("؛ کل پول درگیر ").Append(Toman(after.CashInvested))
            .Append(" که در بدترین حالت همه‌اش از دست می‌رود");
        if (after.UserScenario is { } user)
            builder.Append("؛ در سناریوی شما (").Append(Rial(user.Price)).Append("): ").Append(Change(user.ValueChange));
        if (after.Grid.Count > 0 && after.Grid.MinBy(point => point.Move) is { } low)
            builder.Append("؛ با ").Append(low.Move < 0 ? "−" : "+").Append(Percent(low.Move)).Append(" تغییر قیمت: ").Append(Change(low.ValueChange));
        builder.AppendLine(" (پیش از هزینه‌های فروش بعدی)");
    }

    private static string Change(decimal value) =>
        value >= 0 ? "سود " + Toman(value) : "زیان " + Toman(-value);

    public const string NoSizingSimulation = "در حالت شبیه‌سازی اندازهٔ قابل اجرا محاسبه نمی‌شود.";
    public const string NoSizingAcquisition = "تا تأیید شرایط تسویه، تعداد قرارداد برای خرید سهم از راه اعمال محاسبه نمی‌شود.";
    public const string NoSizingBudget = "با این بودجه هیچ قرارداد قابل اجرایی خریدنی نیست.";

    private static void AppendSizing(StringBuilder builder, OptionSelectionAnalysis a, IReadOnlyDictionary<string, OptionSelectionRowView> rows)
    {
        var sized = a.Rows.Where(row => row.Shown && row.Sizing is { Contracts: > 0 }).Take(TextRowsPerGroup * 2).ToArray();
        if (a.Question.Allocation is not null || a.Question.Goal == "acquire_underlying" && sized.Length > 0)
        {
            builder.AppendLine("تحلیل بودجه:");
            foreach (var row in sized)
            {
                var sizing = row.Sizing!;
                builder.Append("  ").Append(row.Symbol).Append(": ").Append(Number(sizing.Contracts)).Append(" قرارداد، هزینهٔ پرمیوم ")
                    .Append(Toman(sizing.PremiumCost)).Append(" (حداکثر زیان خود اختیار)");
                if (sizing.ExerciseCash > 0) builder.Append("، پول لازم برای اعمال ").Append(Toman(sizing.ExerciseCash));
                if (sizing.Remaining is { } remaining) builder.Append("، باقی‌مانده ").Append(Toman(remaining));
                builder.Append("؛ محدودکننده: ").Append(Label(Stops, sizing.Stop));
                if (sizing.Stop == "book_depth")
                    builder.Append(" (با عمق فعلی سفارش‌ها فقط ").Append(Number(sizing.Contracts)).Append(" قرارداد قابل خرید است)");
                builder.AppendLine();
                if (row.AfterExercise is { } after) AppendAfterExercise(builder, after);
            }

            if (sized.Length == 0) builder.Append("  ").AppendLine(NoSizingReason(a));
            builder.AppendLine();
            return;
        }

        if (a.Question.Capital is null) return;
        var first = a.Rows.FirstOrDefault(row => row.Shown && row.Hypothetical.Count > 0);
        if (first is null) return;
        builder.AppendLine(HypotheticalTitle + " — نمونه: " + first.Symbol);
        foreach (var row in first.Hypothetical)
        {
            builder.Append("  ").Append(Percent(row.Share)).Append(" سرمایه (").Append(Toman(row.Allocation)).Append(")")
                .Append(row.Share >= 1m ? " — کل سرمایه، فقط برای مقایسه" : string.Empty)
                .Append(": ").Append(Number(row.Contracts)).Append(" قرارداد، ").Append(Toman(row.PremiumCost)).AppendLine();
        }

        builder.AppendLine();
    }

    private static void AppendLiquidity(StringBuilder builder, OptionSelectionAnalysis a)
    {
        var thin = a.Rows.Where(row => row.Shown && row.Issues.Contains("below_liquidity_floor")).Select(row => row.Symbol).ToArray();
        if (thin.Length > 0)
            builder.Append("نقدشوندگی: ").Append(string.Join("، ", thin)).Append(" زیر حد نقدشوندگی است؛ خرید با قیمت بهترین سفارش فروش تضمین نمی‌شود.").AppendLine();
        var far = a.Rows.Where(row => row.Shown && row.FarOutOfTheMoney).Select(row => row.Symbol).ToArray();
        if (far.Length > 0)
            builder.Append(string.Join("، ", far)).Append(": ").Append(FarOutOfTheMoneyTag).Append('.').AppendLine();
    }

    private static void AppendNotRun(StringBuilder builder, OptionSelectionAnalysis a)
    {
        foreach (var step in a.Question.NotRun)
        {
            builder.Append("بخش اجرا‌نشده: ").Append(step.Intent).Append(" — ").Append(Label(NotRunReasons, step.Reason));
            if (step.Parameters.Count > 0)
                builder.Append(" (").Append(string.Join("، ", step.Parameters.Select(pair => pair.Key + ": " + pair.Value))).Append(')');
            builder.AppendLine();
        }
    }

    private static void AppendExcluded(StringBuilder builder, OptionSelectionAnalysis a)
    {
        var parts = a.Excluded.Concat(a.Incomplete).Select(count => Label(Issues, count.Reason) + " " + Number(count.Count)).ToArray();
        if (parts.Length > 0)
            builder.Append("قراردادهای کنارگذاشته یا ناقص: ").Append(string.Join("، ", parts)).Append('.').AppendLine();
    }

    /// <summary>One contract's figures in a fixed order (design §9.2 item 3).</summary>
    private static string Measures(OptionSelectionRowView row)
    {
        var parts = new List<string> { "اعمال " + Rial(row.Strike) };
        parts.Add(row.Ask is { } ask ? "قیمت فروش " + Rial(ask) : "قیمت فروش ناموجود");
        if (row.BreakEven is { } breakEven)
            parts.Add("سربه‌سر " + Rial(breakEven) + (row.BreakEvenDistance is { } distance ? " (" + SignedPercent(distance) + ")" : string.Empty) +
                      (row.BreakEvenSigma is { } sigma ? "، " + Decimal(sigma) + "σ" : string.Empty));
        if (row.AbsoluteDelta is { } delta)
            parts.Add("|Δ| " + Decimal(delta) + (row.DeltaSource == "historical" ? " (بر پایهٔ نوسان تاریخی)" : string.Empty));
        parts.Add("ریسک " + Label(RiskLevels, row.Risk.Level));
        if (row.EffectiveCost is { } cost) parts.Add("هزینهٔ مؤثر " + Percent(cost));
        if (row.EffectiveLeverage is { } leverage) parts.Add("اهرم مؤثر " + Decimal(leverage));
        if (row.CostOfOneContract is { } one) parts.Add("هزینهٔ یک قرارداد " + Toman(one));
        if (row.UserScenario is { } scenario)
            parts.Add("در سناریوی شما " + (scenario.ProfitLossPerContract >= 0 ? "سود " : "زیان ") +
                      Toman(Math.Abs(scenario.ProfitLossPerContract)) + " (" + SignedPercent(scenario.ReturnOnPremium) + ")");
        if (!row.Executable) parts.Add("اکنون قابل اجرا نیست");
        return string.Join("، ", parts);
    }

    private static string Criterion(string code) => code switch
    {
        "executable" => "قابل اجرا با دفتر سفارش فعلی",
        "within_money_limits" => "در حد بودجه و حداکثر زیان شما",
        "risk_within_appetite" => "ریسک در حد ریسک‌پذیری شما",
        "effective_share_price" => "کمترین قیمت مؤثر سهم",
        "return_at_your_scenario" => "بیشترین بازده در سناریوی شما",
        "nearest_break_even" => "کمترین فاصله تا سربه‌سر",
        _ => code
    };

    private static string SettlementTerm(string code) => code switch
    {
        "exercise_fee_rate" => "نرخ کارمزد اعمال",
        "transfer_tax_rate" => "نرخ مالیات نقل‌وانتقال",
        "physical_settlement" => "امکان تسویهٔ فیزیکی",
        _ => code
    };

    private static string Label(IReadOnlyDictionary<string, string> labels, string code) => labels.TryGetValue(code, out var label) ? label : code;

    private static string Toman(decimal rial) => OptionHedgeTextComposer.Toman(rial);

    private static string Rial(decimal rial) => Persian(Math.Round(rial, 0, MidpointRounding.AwayFromZero).ToString("N0", Invariant)) + " ریال";

    private static string Number(long value) => Persian(value.ToString("N0", Invariant));

    private static string Decimal(decimal value) => Persian(Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.##", Invariant));

    private static string Percent(decimal fraction)
    {
        var percent = Math.Abs(fraction) * 100m;
        var rounded = percent < 9.95m ? Math.Round(percent, 2, MidpointRounding.AwayFromZero) : Math.Round(percent, 0, MidpointRounding.AwayFromZero);
        return Persian(rounded.ToString("0.##", Invariant)) + "٪";
    }

    private static string SignedPercent(decimal fraction) => (fraction < 0 ? "−" : fraction > 0 ? "+" : string.Empty) + Percent(fraction);

    private static string Persian(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
            builder.Append(c switch
            {
                >= '0' and <= '9' => (char)('۰' + (c - '0')),
                ',' => '٬',
                '.' => '٫',
                _ => c
            });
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
        var local = instant.ToOffset(TimeSpan.FromHours(3.5));
        return ShortDate(DateOnly.FromDateTime(local.DateTime)) + " " + Persian(local.ToString("HH:mm", Invariant));
    }
}
