using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Feature 179 (requirements 21–22): the one text of the fund card. It is the stored message text, the API text and
/// the Telegram reply. Amounts are «میلیارد تومان» with Persian digits (OQ-309). No advice wording.
/// </summary>
public static class FundPortfolioTextComposer
{
    private static readonly string[] MonthNames =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public static string Compose(FundPortfolioCard card)
    {
        var builder = new StringBuilder();
        builder.Append("پرتفوی صندوق ").Append(FundName(card.Symbol, card.OfficialName, card.FundName))
            .Append(" — ").Append(MonthLabel(card.PeriodEndJalali)).Append('\n');
        builder.Append("گزارش ماهانهٔ صندوق، منتهی به ").Append(Digits(card.PeriodEndJalali ?? card.PeriodEndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .Append("؛ وضعیت لحظه‌ای نیست.").Append('\n').Append('\n');

        if (card.TotalAssets is { } total)
            builder.Append("• کل دارایی‌ها: ").Append(BillionToman(total)).Append(" میلیارد تومان").Append('\n');
        var top = card.Holdings.Take(3).Select(item => $"{item.Symbol ?? item.Name} {Percent(item.EndingWeight)}").ToArray();
        if (top.Length > 0)
            builder.Append("• بزرگ‌ترین دارایی‌ها: ").Append(string.Join("، ", top)).Append('\n');
        builder.Append("• ").Append(Integer(card.HoldingsCount)).Append(" نماد در پایان ماه؛ وزن ده نماد اول ")
            .Append(Percent(card.TopTenWeight)).Append('\n');
        builder.Append("• تغییرات ماه: ").Append(Integer(card.Counts.NewEntries)).Append(" ورود، ")
            .Append(Integer(card.Counts.FullExits)).Append(" خروج کامل، ")
            .Append(Integer(card.Counts.Increases)).Append(" افزایش، ")
            .Append(Integer(card.Counts.Decreases)).Append(" کاهش").Append('\n');
        builder.Append("• خرید ماه ").Append(BillionToman(card.Purchases)).Append(" و فروش ماه ")
            .Append(BillionToman(card.Sales)).Append(" میلیارد تومان");
        if (card.BonusShareLines > 0) builder.Append(" (سهام جایزهٔ افزایش سرمایه در خرید شمرده نشده)");
        return builder.ToString().TrimEnd();
    }

    /// <summary>«برای صندوق اهرم هنوز گزارش پرتفوی ثبت نشده است.»</summary>
    public static string NoReport(string fundName) => $"برای صندوق {fundName} هنوز گزارش پرتفوی ثبت نشده است.";

    /// <summary>A named month that is not on file, with the months that are.</summary>
    public static string MonthNotOnFile(string fundName, FundPortfolioMonthQuery asked, IReadOnlyList<FundPortfolioCardMonth> onFile)
    {
        var askedLabel = asked.Year is { } year ? $"{MonthNames[asked.Month - 1]} {Year(year)}" : MonthNames[asked.Month - 1];
        var months = string.Join("، ", onFile.Select(item => MonthLabel(item.PeriodEndJalali)));
        return $"گزارش پرتفوی صندوق {fundName} برای {askedLabel} ثبت نشده است. ماه‌های ثبت‌شده: {months}.";
    }

    public static string FundName(string? symbol, string? officialName, string nameInReports) =>
        !string.IsNullOrWhiteSpace(symbol) ? symbol : !string.IsNullOrWhiteSpace(officialName) ? officialName : nameInReports;

    /// <summary>«1405/08/30» → «آبان ۱۴۰۵».</summary>
    public static string MonthLabel(string? jalali) =>
        FundJalaliMonth.Parse(jalali) is { } parsed ? $"{MonthNames[parsed.Month - 1]} {Year(parsed.Year)}" : Digits(jalali ?? "—");

    /// <summary>Rial → «۴۸٬۰۹۹» (1 billion toman = 10^10 rial); one decimal below 100.</summary>
    public static string BillionToman(decimal rial)
    {
        var value = rial / 10_000_000_000m;
        var rounded = Math.Round(value, Math.Abs(value) >= 100m ? 0 : 1, MidpointRounding.AwayFromZero);
        return Digits(rounded.ToString("#,##0.#", CultureInfo.InvariantCulture).Replace('.', '٫').Replace(',', '٬'));
    }

    /// <summary>A fraction (0.149) → «۱۴٫۹٪».</summary>
    public static string Percent(decimal? fraction) =>
        fraction is { } value
            ? Digits(Math.Round(value * 100m, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', '٫')) + "٪"
            : "—";

    private static string Year(int value) => Digits(value.ToString(CultureInfo.InvariantCulture));

    private static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
