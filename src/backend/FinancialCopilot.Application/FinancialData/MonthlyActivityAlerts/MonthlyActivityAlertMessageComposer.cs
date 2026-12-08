using System.Globalization;
using System.Text;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;

/// <summary>
/// The Persian text of an alert and of the two free notices (Feature 175). Figures only: what changed, by how
/// much and against what. No wording that recommends buying or selling.
/// </summary>
public static class MonthlyActivityAlertMessageComposer
{
    /// <summary>
    /// Longest product title printed in full. Provider titles are unbounded; with at most five products this keeps
    /// a message well under the 2,000 characters of an in-app message body.
    /// </summary>
    public const int MaxProductTitleLength = 80;

    public const string Disclaimer = "این پیام فقط اطلاع‌رسانی بر پایه‌ی گزارش ماهانه‌ی شرکت است و توصیه‌ی خرید یا فروش نیست.";

    private static readonly string[] MonthNames =
    [
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    ];

    public static string ComposeAlert(
        StoredMonthlyActivityEvaluation evaluation,
        bool isCorrection,
        int maxProducts,
        string? appUrl)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var text = new StringBuilder();
        var company = string.IsNullOrWhiteSpace(evaluation.Symbol)
            ? evaluation.CompanyName ?? evaluation.ExternalCompanyId
            : evaluation.Symbol;
        text.Append("📊 ").Append(company).Append(" — گزارش تولید و فروش ")
            .Append(MonthNames[evaluation.Month.Month - 1]).Append(' ').AppendLine(Digits(evaluation.Month.Year.ToString(CultureInfo.InvariantCulture)));
        if (isCorrection)
        {
            text.AppendLine("اصلاحیه: گزارش این ماه اصلاح شده و نتیجه تغییر کرده است.");
        }

        // BUG-133: the first message of a month whose first report we received is a Codal correction says so.
        var timeliness = evaluation.EffectiveTimeliness;
        if (!isCorrection && timeliness.Publication is { IsCorrection: true })
        {
            text.AppendLine("این پیام بر پایه‌ی اصلاحیه‌ی گزارش این ماه است.");
        }

        if (timeliness is { Delivery: ReportDeliveryClass.Late, Publication: { } publication })
        {
            text.Append("این گزارش ").Append(JalaliDate(publication.PublishedAtUtc))
                .AppendLine(" در کدال منتشر شده و با تأخیر به دست ما رسیده است.");
        }

        var ordered = evaluation.Signals
            .OrderByDescending(signal => signal.Level)
            .ThenBy(signal => signal.Kind)
            .ThenByDescending(signal => Size(signal))
            .ToArray();

        foreach (var signal in ordered.Where(signal => signal.Kind == MonthlyActivitySignalKind.CompanySalesAmount))
        {
            text.Append("• مبلغ فروش شرکت: ")
                .Append(Times(evaluation.Measure.RatioToAverage ?? signal.Ratio))
                .Append(" میانگین ۱۲ ماهه");
            if (evaluation.MarketMedian.Value is { } median)
            {
                text.Append(" (میانه‌ی بازار در ")
                    .Append(evaluation.MarketMedian.Source == MarketMedianSource.PreviousMonth ? "ماه قبل" : "این ماه")
                    .Append(": ").Append(Times(median)).Append(')');
            }

            text.AppendLine();
        }

        var productLines = ProductLines(ordered.Where(signal => signal.Kind != MonthlyActivitySignalKind.CompanySalesAmount).ToArray());
        foreach (var line in productLines.Take(maxProducts))
        {
            text.Append("• ").AppendLine(line);
        }

        if (productLines.Count > maxProducts)
        {
            text.Append("و ").Append(Digits((productLines.Count - maxProducts).ToString(CultureInfo.InvariantCulture))).AppendLine(" مورد دیگر");
        }

        if (!string.IsNullOrWhiteSpace(appUrl))
        {
            text.AppendLine(appUrl.Trim());
        }

        text.Append(Disclaimer);
        return text.ToString();
    }

    public static string ComposeCapReached(int monthlyCreditCap) =>
        $"سقف مصرف ماهانه‌ی هشدار گزارش تولید و فروش ({Digits(monthlyCreditCap.ToString(CultureInfo.InvariantCulture))} اعتبار) پر شد. "
        + "تا ماه بعد پیام هشداری فرستاده نمی‌شود. سقف را می‌توانید در تنظیمات هشدار تغییر دهید. این پیام رایگان است.";

    public static string ComposeNoCredits() =>
        "اعتبار شما برای هشدار گزارش تولید و فروش کافی نیست. تا زمانی که اعتبار اضافه نشود، پیام هشداری فرستاده نمی‌شود. این پیام رایگان است.";

    /// <summary>
    /// One line per product signal, except that a product whose production and sales quantity read the same
    /// (for example a power plant that sells all it produces) gets one «تولید و فروش» line instead of two identical
    /// ones (BUG-121).
    /// </summary>
    private static List<string> ProductLines(IReadOnlyList<MonthlyActivitySignal> signals)
    {
        var lines = new List<string>(signals.Count);
        var merged = new HashSet<MonthlyActivitySignal>(ReferenceEqualityComparer.Instance);
        foreach (var signal in signals)
        {
            if (merged.Contains(signal))
            {
                continue;
            }

            var twin = signal.Kind is MonthlyActivitySignalKind.ProductionQuantity or MonthlyActivitySignalKind.SalesQuantity
                ? signals.FirstOrDefault(other =>
                    !ReferenceEquals(other, signal)
                    && !merged.Contains(other)
                    && other.Kind != signal.Kind
                    && other.Kind is MonthlyActivitySignalKind.ProductionQuantity or MonthlyActivitySignalKind.SalesQuantity
                    && other.Product == signal.Product
                    && SameFigures(other, signal))
                : null;
            if (twin is not null)
            {
                merged.Add(twin);
            }

            lines.Add(ProductLine(signal, twin is null ? null : "تولید و فروش"));
        }

        return lines;
    }

    private static bool SameFigures(MonthlyActivitySignal first, MonthlyActivitySignal second) =>
        Times(first.Ratio) == Times(second.Ratio)
        && OptionalTimes(first.PreviousMonthRatio) == OptionalTimes(second.PreviousMonthRatio)
        && OptionalTimes(first.LastYearRatio) == OptionalTimes(second.LastYearRatio);

    private static string? OptionalTimes(decimal? ratio) => ratio is { } value ? Times(value) : null;

    private static string ProductLine(MonthlyActivitySignal signal, string? subjectOverride = null)
    {
        var title = signal.ProductTitle ?? "محصول";
        if (title.Length > MaxProductTitleLength)
        {
            title = title[..(MaxProductTitleLength - 1)].TrimEnd() + "…";
        }
        if (signal.Kind == MonthlyActivitySignalKind.NewProduct)
        {
            return $"محصول جدید: {title} با سهم {Percent(signal.Ratio)} از فروش این ماه";
        }

        var subject = subjectOverride
                      ?? (signal.Kind == MonthlyActivitySignalKind.ProductionQuantity ? "تولید" : "مقدار فروش");
        var line = new StringBuilder()
            .Append(subject).Append(" «").Append(title).Append("»: ").Append(Times(signal.Ratio)).Append(" میانگین ۱۲ ماهه");
        if (signal.PreviousMonthRatio is { } previous && signal.LastYearRatio is { } lastYear)
        {
            line.Append(" (ماه قبل: ").Append(Times(previous)).Append("، ماه مشابه پارسال: ").Append(Times(lastYear)).Append(')');
        }

        return line.ToString();
    }

    /// <summary>How far a signal is from "no change", so the largest moves are listed first.</summary>
    private static decimal Size(MonthlyActivitySignal signal) =>
        signal.Kind == MonthlyActivitySignalKind.NewProduct || signal.Ratio >= 1m
            ? signal.Ratio
            : signal.Ratio <= 0m ? decimal.MaxValue : 1m / signal.Ratio;

    /// <summary>A Codal publication instant as a Tehran-time Jalali date («۱۴۰۵/۰۹/۰۷»).</summary>
    private static string JalaliDate(DateTimeOffset instant)
    {
        var tehran = instant.ToOffset(TimeSpan.FromMinutes(210)).DateTime;
        var calendar = new PersianCalendar();
        return Digits(string.Create(CultureInfo.InvariantCulture,
            $"{calendar.GetYear(tehran):0000}/{calendar.GetMonth(tehran):00}/{calendar.GetDayOfMonth(tehran):00}"));
    }

    private static string Times(decimal ratio) =>
        Digits(Math.Round(ratio, ratio < 10m ? 2 : 1, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture)) + " برابر";

    private static string Percent(decimal share) =>
        Digits(Math.Round(share * 100m, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture)) + "٪";

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(character switch
            {
                >= '0' and <= '9' => (char)('۰' + (character - '0')),
                '.' => '٫',
                _ => character
            });
        }

        return builder.ToString();
    }
}
