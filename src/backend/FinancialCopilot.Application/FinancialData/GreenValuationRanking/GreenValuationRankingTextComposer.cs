using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;

namespace FinancialCopilot.Application.FinancialData.GreenValuationRanking;

/// <summary>
/// Feature 190 requirements 9 and 10: the one text of the answer (stored message text, API text and Telegram reply).
/// It states the order it is sorted by and never ranks shares as «best» or advises a trade (OQ-193).
/// </summary>
public static class GreenValuationRankingTextComposer
{
    public const string Title = "سهام سه‌سبز امروز";
    public const string SortPrefix = "مرتب‌شده بر اساس: ";

    /// <summary>
    /// Requirement 10: words no ranking text, card label or follow-up may contain. The no-advice line
    /// («توصیهٔ خرید یا فروش نیست») is a denial, not advice, and is not in the list.
    /// </summary>
    public static readonly IReadOnlyList<string> ForbiddenWords =
        ["بهترین", "برترین", "پیشنهاد", "توصیه به خرید", "بخرید", "فرصت خرید"];

    public static string Compose(GreenValuationRankingCard card)
    {
        var order = GreenRankingOrders.Parse(card.Order);
        var builder = new StringBuilder();
        builder.Append(Title).Append(" — ").Append(Integer(card.GreenShares)).Append(" سهم").Append('\n');
        builder.Append(SortPrefix).Append(GreenRankingOrders.LabelFa(order)).Append('\n');
        builder.Append("ارزش‌گذاری: امروز، ").Append(Digits(card.ValuedOnJalali)).Append('\n');
        builder.Append(GreenValueBuyersTextComposer.GreenDefinitionLine).Append('\n').Append('\n');

        foreach (var row in card.Rows.Take(card.Count))
            builder.Append(Integer(row.Rank)).Append(". ").Append(row.Symbol).Append(" — ")
                .Append("P/E ").Append(Percent(row.PeDiscount)).Append("، ")
                .Append("P/S ").Append(Percent(row.PsDiscount)).Append("، ")
                .Append("قیمت تعادلی ").Append(Percent(row.EquilibriumDiscount)).Append(" زیر میانگین؛ ")
                .Append("میانگین ").Append(Percent(row.AverageDiscount)).Append('\n');
        var more = card.GreenShares - Math.Min(card.Count, card.Rows.Count);
        if (more > 0) builder.Append("و ").Append(Integer(more)).Append(" سهم سه‌سبز دیگر").Append('\n');

        if (GreenValueBuyersTextComposer.CoverageLine(card.Coverage) is { } coverage) builder.Append(coverage).Append('\n');
        builder.Append(GreenValueBuyersTextComposer.NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>Requirement 3: no share is all-green today (free, no card).</summary>
    public static string NoGreenSharesText(GreenValuationScreenResult screen) =>
        GreenValueBuyersTextComposer.NoGreenSharesText(screen);

    /// <summary>A fraction as «۳۸٫۲٪» (one decimal, Persian digits and decimal separator).</summary>
    public static string Percent(decimal fraction) =>
        Digits((Math.Round(fraction * 100m, 1, MidpointRounding.AwayFromZero)).ToString("0.0", CultureInfo.InvariantCulture)
            .Replace('.', '٫')) + "٪";

    private static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
