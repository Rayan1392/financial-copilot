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

        var productSignals = ordered.Where(signal => signal.Kind != MonthlyActivitySignalKind.CompanySalesAmount).ToArray();
        foreach (var signal in productSignals.Take(maxProducts))
        {
            text.Append("• ").AppendLine(ProductLine(signal));
        }

        if (productSignals.Length > maxProducts)
        {
            text.Append("و ").Append(Digits((productSignals.Length - maxProducts).ToString(CultureInfo.InvariantCulture))).AppendLine(" مورد دیگر");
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

    private static string ProductLine(MonthlyActivitySignal signal)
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

        var subject = signal.Kind == MonthlyActivitySignalKind.ProductionQuantity ? "تولید" : "مقدار فروش";
        var line = new StringBuilder()
            .Append(subject).Append(' ').Append(title).Append(": ").Append(Times(signal.Ratio)).Append(" میانگین ۱۲ ماهه");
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
