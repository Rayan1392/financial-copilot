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

    public static IEnumerable<string> All =>
        new[] { ContractTitle, VolatilityTitle, Disclaimer }
            .Concat(Flags.Values).Concat(Missing.Values).Concat(SolverFailures.Values)
            .Concat(Basis.Values).Concat(Moneyness.Values).Concat(Failures.Values);

    public static string Flag(string code) => Flags.GetValueOrDefault(code, code);

    public static string Reason(OptionFigure figure) =>
        figure.SolverFailure is { } solver && SolverFailures.TryGetValue(solver, out var solverText)
            ? solverText
            : figure.Missing is { } missing ? Missing.GetValueOrDefault(missing, missing) : string.Empty;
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
        _ => OptionAnalyticsWording.Disclaimer
    };

    public static string Unavailable(OptionAnalyticsUnavailable unavailable) =>
        string.Format(Invariant,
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

    private static void AppendInputs(StringBuilder builder, OptionAnalyticsInputs inputs)
    {
        builder.Append("ورودی‌ها: نرخ بدون ریسک ")
            .Append(inputs.RiskFreeAnnualRate is { } rate ? Percent(rate) : "—");
        if (inputs.RiskFreeEffectiveFrom is { } from)
            builder.Append(" (از ").Append(JalaliDate(from)).Append(')');
        if (inputs.ModelVolatilityWindow is { } window && inputs.ModelVolatility is { } sigma)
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
