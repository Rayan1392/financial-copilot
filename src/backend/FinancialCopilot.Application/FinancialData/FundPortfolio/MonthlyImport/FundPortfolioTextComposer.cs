using System.Globalization;
using System.Text;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Feature 179 (requirements 21–22): the one text of the fund card. It is the stored message text, the API text and
/// the Telegram reply. Amounts use <see cref="FundAmountFormat"/> (change portfolio-accuracy: the unit follows the size,
/// OQ-309 for large amounts) with Persian digits. No advice wording.
/// </summary>
public static class FundPortfolioTextComposer
{
    private static readonly string[] MonthNames =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public const int CorporateActionLines = 3;

    /// <summary>BUG-110 (OQ-368): the note of a report whose lines do not add up to the workbook's totals.</summary>
    public const string IncompleteNote = "این گزارش با جمع کل فایل کدال نمی‌خواند؛ ارقام ممکن است ناقص باشد.";

    public static string Compose(FundPortfolioCard card)
    {
        if (card.TotalAssetsOnly) return ComposeTotalAssets(card);
        var builder = new StringBuilder();
        builder.Append("پرتفوی صندوق ").Append(FundName(card.Symbol, card.OfficialName, card.FundName))
            .Append(" — ").Append(MonthLabel(card.PeriodEndJalali)).Append('\n');
        builder.Append("گزارش ماهانهٔ صندوق، منتهی به ").Append(Digits(card.PeriodEndJalali ?? card.PeriodEndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .Append("؛ وضعیت لحظه‌ای نیست.").Append('\n').Append('\n');
        if (card.IsIncomplete) builder.Append("⚠️ ").Append(IncompleteNote).Append('\n').Append('\n');

        if (card.TotalAssets is { } total)
            builder.Append("• کل دارایی‌ها: ").Append(FundAmountFormat.AmountText(total)).Append('\n');
        var top = card.Holdings.Take(3).Select(item => $"{item.Symbol ?? item.Name} {FundAmountFormat.Weight(item.EndingWeight)}").ToArray();
        if (top.Length > 0)
            builder.Append("• بزرگ‌ترین دارایی‌ها: ").Append(string.Join("، ", top)).Append('\n');
        builder.Append("• ").Append(Integer(card.HoldingsCount)).Append(" نماد در پایان ماه؛ وزن ده نماد اول ")
            .Append(FundAmountFormat.Weight(card.TopTenWeight)).Append('\n');
        if (card.IssuerConcentration is { } issuers && (issuers.Count != card.HoldingsCount || issuers.TopTenWeight != card.TopTenWeight))
            builder.Append("• بر اساس شرکت ناشر: ").Append(Integer(issuers.Count)).Append(" ناشر؛ وزن ده ناشر اول ")
                .Append(FundAmountFormat.Weight(issuers.TopTenWeight)).Append('\n');
        builder.Append("• تغییرات ماه: ").Append(Integer(card.Counts.NewEntries)).Append(" ورود، ")
            .Append(Integer(card.Counts.FullExits)).Append(" خروج کامل، ")
            .Append(Integer(card.Counts.Increases)).Append(" افزایش، ")
            .Append(Integer(card.Counts.Decreases)).Append(" کاهش");
        if (card.Counts.CorporateActionOnly > 0)
            builder.Append("، ").Append(Integer(card.Counts.CorporateActionOnly)).Append(" تغییر ناشی از افزایش سرمایه");
        if (card.Counts.Transfers > 0)
            builder.Append("، ").Append(Integer(card.Counts.Transfers)).Append(" انتقال نماد");
        builder.Append('\n');
        builder.Append("• خرید ماه ").Append(FundAmountFormat.AmountText(card.Purchases)).Append(" و فروش ماه ")
            .Append(FundAmountFormat.AmountText(card.Sales));
        var notes = new List<string>();
        if (card.BonusShareLines > 0) notes.Add("سهام جایزهٔ افزایش سرمایه در خرید شمرده نشده");
        if (card.TransferPurchases > 0 || card.TransferSales > 0)
            notes.Add($"شامل {FundAmountFormat.AmountText(Math.Max(card.TransferPurchases, card.TransferSales))} جابه‌جایی نماد");
        if (notes.Count > 0) builder.Append(" (").Append(string.Join("؛ ", notes)).Append(')');
        builder.Append('\n');

        if (card.Mix.CommodityCertificates > 0)
            builder.Append("• گواهی سپرده کالایی: ").Append(FundAmountFormat.Weight(card.Mix.CommodityCertificates))
                .Append(card.CommodityCertificates is { Count: > 0 } commodities ? $" ({Integer(commodities.Count(item => item.EndingQuantity > 0))} گواهی)" : string.Empty)
                .Append('\n');

        if (card.ClosedWithinPeriod is { Count: > 0 } closed)
            builder.Append("• معاملات بسته‌شده طی دوره: ").Append(Integer(closed.Count)).Append(" نماد؛ خرید ")
                .Append(FundAmountFormat.AmountText(closed.Purchases)).Append(" و فروش ").Append(FundAmountFormat.AmountText(closed.Sales))
                .Append('\n');

        foreach (var holding in card.Holdings.Concat(card.FullExits)
                     .Where(item => item.Cause is nameof(FundPositionChangeCause.CorporateAction) or nameof(FundPositionChangeCause.Mixed) &&
                                    item.CapitalIncreaseQuantity != 0)
                     .Take(CorporateActionLines))
            builder.Append("• ").Append(CorporateActionSentence(holding)).Append('\n');
        foreach (var holding in card.Holdings.Where(item => item.Transfer is not null).Take(CorporateActionLines))
            builder.Append("• ").Append(holding.Symbol ?? holding.Name).Append(" — انتقال از نماد قدیمی؛ خرید و فروش واقعی نبوده است").Append('\n');
        if (card.DataQuality is { Count: > 0 } issues)
            builder.Append("• ").Append(Integer(issues.Count)).Append(" ردیف با اعداد خود گزارش نمی‌خواند؛ علت تغییر آن‌ها نامشخص است").Append('\n');
        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// «رپویا — افزایش ۱۳۰۰ درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره»; with trades as well, the
    /// part of the change that was traded.
    /// </summary>
    public static string CorporateActionSentence(FundPortfolioHolding holding)
    {
        var name = holding.Symbol ?? holding.Name;
        var total = holding.QuantityChangePercent is { } percent ? PercentNumber(percent) : null;
        if (holding.Cause == nameof(FundPositionChangeCause.CorporateAction))
            return total is null
                ? $"{name} — {Shares(holding.CapitalIncreaseQuantity)} سهم ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره"
                : $"{name} — افزایش {total} درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره";
        var traded = holding.TradeChangePercent is { } trade ? PercentNumber(trade) : null;
        return total is null || traded is null
            ? $"{name} — {Shares(holding.CapitalIncreaseQuantity)} سهم ناشی از افزایش سرمایه، به‌علاوهٔ خرید و فروش طی دوره"
            : $"{name} — تغییر {total} درصدی تعداد سهام؛ {traded} درصد ناشی از معاملات و بقیه ناشی از افزایش سرمایه";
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

    /// <summary>Feature 209 requirement 7: «کل دارایی صندوق اهرم طبق گزارش ماهانهٔ ۱۴۰۵/۰۸/۳۰: ۴۸٬۰۹۹ میلیارد تومان.»</summary>
    public static string ComposeTotalAssets(FundPortfolioCard card)
    {
        var name = FundName(card.Symbol, card.OfficialName, card.FundName);
        var date = Digits(card.PeriodEndJalali ?? card.PeriodEndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var builder = new StringBuilder();
        if (card.TotalAssets is { } total)
            builder.Append("کل دارایی صندوق ").Append(name).Append(" طبق گزارش ماهانهٔ ").Append(date).Append(" در کدال: ")
                .Append(BillionToman(total)).Append(" میلیارد تومان.");
        else
            builder.Append("گزارش ماهانهٔ ").Append(date).Append(" صندوق ").Append(name).Append(" جمع کل دارایی‌ها را ندارد.");
        if (card.IsIncomplete) builder.Append('\n').Append("⚠️ ").Append(IncompleteNote);
        builder.Append('\n').Append("این عدد ماهانه است و وضعیت لحظه‌ای نیست. برای دیدن ترکیب دارایی‌ها بپرسید «پرتفوی صندوق ")
            .Append(name).Append("».");
        return builder.ToString();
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

    private static string PercentNumber(decimal percent)
    {
        var rounded = Math.Round(percent, Math.Abs(percent) >= 10m ? 0 : 1, MidpointRounding.AwayFromZero);
        return Digits(rounded.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', '٫').Replace("-", "−"));
    }

    private static string Shares(decimal value) =>
        Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Year(int value) => Digits(value.ToString(CultureInfo.InvariantCulture));

    private static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
