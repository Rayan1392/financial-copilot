using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.FinancialData.ProductionSales;

/// <summary>The one text rendering of the answer: the API text, the stored message and the Telegram reply.</summary>
public static class ProductionSalesTrendTextComposer
{
    public static string Compose(ProductionSalesTrendResult result)
    {
        var builder = new StringBuilder();
        builder.Append("تولید و فروش ماهانهٔ ").Append(result.CompanySymbol)
            .Append(" (").Append(result.Unit).Append(')').Append('\n');
        if (result.Notice is { } notice) builder.Append('\n').Append(notice).Append('\n');

        builder.Append('\n').Append(Month(result.LatestYear, result.LatestMonth)).Append('\n');
        AppendLatest(builder, "تولید", result.LatestProduction);
        AppendLatest(builder, "فروش", result.LatestSales);

        // The single-month period repeats the latest month; its figures are already above.
        if (result.Cumulative.From != result.Cumulative.To)
        {
            builder.Append('\n').Append(CumulativeTitle(result)).Append('\n');
            AppendCumulative(builder, "تولید", result.Cumulative.Production);
            AppendCumulative(builder, "فروش", result.Cumulative.Sales);
        }

        if (result.Cumulative.CurrentSalesToProductionPercent is { } ratio)
        {
            builder.Append("• نسبت فروش به تولید: ").Append(Percent(ratio));
            if (result.Cumulative.PreviousSalesToProductionPercent is { } previous)
                builder.Append(" (دورهٔ مشابه سال قبل: ").Append(Percent(previous)).Append(')');
            builder.Append('\n');
        }

        foreach (var note in result.Notes) builder.Append('\n').Append(note).Append('\n');
        return builder.ToString().TrimEnd();
    }

    /// <summary>«فروردین تا مهر ۱۴۰۵», or «۶ ماه اخیر» for a last-months question.</summary>
    public static string CumulativeTitle(ProductionSalesTrendResult result)
    {
        var (from, to) = (result.Cumulative.From, result.Cumulative.To);
        if (from == to) return Month(to.Year, to.Month);
        return result.LastMonths is { } count
            ? $"{Integer(count)} ماه اخیر"
            : $"{ProductionSalesNotes.MonthName(from.Month)} تا {Month(to.Year, to.Month)}";
    }

    public static string Month(int year, int month) => $"{ProductionSalesNotes.MonthName(month)} {Integer(year)}";

    /// <summary>A quantity with Persian digits and at most two decimals (none from 100,000 up).</summary>
    public static string Quantity(decimal value)
    {
        var magnitude = Math.Round(Math.Abs(value), Math.Abs(value) >= 100_000m ? 0 : 2, MidpointRounding.AwayFromZero);
        var text = ProductionSalesNotes.Digits(magnitude.ToString("#,##0.##", CultureInfo.InvariantCulture)
            .Replace('.', '٫').Replace(',', '٬'));
        return value < 0m && magnitude != 0m ? "‎−" + text : text;
    }

    public static string Change(decimal percent)
    {
        var magnitude = Math.Round(Math.Abs(percent), 1, MidpointRounding.AwayFromZero);
        return magnitude == 0m ? "بدون تغییر" : $"{Percent(magnitude)} {(percent > 0m ? "افزایش" : "کاهش")}";
    }

    public static string Percent(decimal value) =>
        ProductionSalesNotes.Digits(Math.Round(value, 1, MidpointRounding.AwayFromZero)
            .ToString("#,##0.0", CultureInfo.InvariantCulture).Replace('.', '٫').Replace(',', '٬')) + "٪";

    private static string Integer(int value) =>
        ProductionSalesNotes.Digits(value.ToString(CultureInfo.InvariantCulture));

    private static void AppendLatest(StringBuilder builder, string label, ProductionSalesLatestFigure figure)
    {
        builder.Append("• ").Append(label).Append(": ").Append(figure.Value is { } value ? Quantity(value) : "—");
        if (figure.SameMonthPreviousYearChangePercent is { } year)
            builder.Append("، ").Append(Change(year)).Append(" نسبت به ماه مشابه سال قبل");
        if (figure.PreviousMonthChangePercent is { } month)
            builder.Append("، ").Append(Change(month)).Append(" نسبت به ماه قبل");
        builder.Append('\n');
    }

    private static void AppendCumulative(StringBuilder builder, string label, ProductionSalesCumulativeFigure figure)
    {
        builder.Append("• ").Append(label).Append(": ").Append(figure.Current is { } value ? Quantity(value) : "—");
        if (figure.ChangePercent is { } change)
            builder.Append("، ").Append(Change(change)).Append(" نسبت به دورهٔ مشابه سال قبل");
        builder.Append('\n');
    }
}
