using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.GreenValueBuyers;

/// <summary>
/// Feature 184 requirements 10 and 12: the one text of the answer (stored message text, API text and Telegram reply).
/// Amounts are «میلیارد تومان» with Persian digits. No advice wording beyond the fixed no-advice line.
/// </summary>
public static class GreenValueBuyersTextComposer
{
    public const string NoAdviceLine = "این فهرست توصیهٔ خرید یا فروش نیست.";
    public const string GreenDefinitionLine =
        "سه‌سبز یعنی امروز P/E و P/S زیر میانگین تاریخی خود و قیمت زیر میانهٔ بازهٔ قیمت تعادلی است.";
    public const string NoReportsText = "هنوز گزارش پرتفوی هیچ صندوقی ثبت نشده است.";

    public const int NamedShares = 10;

    public static string Compose(GreenValueBuyersCard card)
    {
        if (card.BuyerKind == GreenValueBuyerKinds.MajorHolders) return ComposeForHolders(card);
        var month = FundPortfolioTextComposer.MonthLabel(card.PeriodEndJalali);
        var builder = new StringBuilder();
        builder.Append("صندوق‌های خریدار سهام سه‌سبز — ").Append(month).Append('\n');
        builder.Append("ارزش‌گذاری: امروز، ").Append(Digits(card.ValuedOnJalali))
            .Append(" · خرید و فروش: گزارش ").Append(month).Append(" (").Append(Integer(card.BuyersInPeriod)).Append(" صندوق)").Append('\n');
        builder.Append(GreenDefinitionLine).Append('\n').Append('\n');

        builder.Append("• ").Append(Integer(card.Tiles.GreenShares)).Append(" سهم امروز سه‌سبز است؛ ")
            .Append(Integer(card.Tiles.Buyers)).Append(" صندوق در ").Append(Integer(card.Tiles.GreenSharesBought))
            .Append(" سهم از آن‌ها خرید خالص داشتند، جمعاً ").Append(FundPortfolioTextComposer.BillionToman(card.Tiles.NetAmount))
            .Append(" میلیارد تومان.").Append('\n');

        var rank = 0;
        foreach (var share in card.Shares.Take(NamedShares))
            builder.Append(Integer(++rank)).Append(". ").Append(share.Symbol).Append(" — ").Append(Integer(share.BuyerCount))
                .Append(" صندوق، خرید خالص ").Append(FundPortfolioTextComposer.BillionToman(share.NetAmount)).Append(" میلیارد تومان").Append('\n');
        var more = card.Shares.Count + card.MoreShares - NamedShares;
        if (more > 0) builder.Append("و ").Append(Integer(more)).Append(" سهم دیگر").Append('\n');

        if (CoverageLine(card.Coverage) is { } coverage) builder.Append(coverage).Append('\n');
        if (card.UnresolvedNotCounted > 0)
            builder.Append(Integer(card.UnresolvedNotCounted)).Append(" ردیف گزارش صندوق‌ها بدون نماد است و شمرده نشد.").Append('\n');
        builder.Append(NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>Slice 2: the same answer for major shareholders over a window.</summary>
    private static string ComposeForHolders(GreenValueBuyersCard card)
    {
        var window = WindowLabel(card.Window);
        var builder = new StringBuilder();
        builder.Append("سهامداران عمدهٔ خریدار سهام سه‌سبز — ").Append(window).Append('\n');
        builder.Append("ارزش‌گذاری: امروز، ").Append(Digits(card.ValuedOnJalali))
            .Append(" · تغییر سهامداران: ").Append(window);
        if (card.PeriodEndJalali is { } asOf) builder.Append(" تا ").Append(Digits(asOf));
        builder.Append(" (").Append(Integer(card.BuyersInPeriod)).Append(" سهم با فهرست)").Append('\n');
        builder.Append(GreenDefinitionLine).Append('\n').Append('\n');

        builder.Append("• ").Append(Integer(card.Tiles.GreenShares)).Append(" سهم امروز سه‌سبز است؛ ")
            .Append(Integer(card.Tiles.Buyers)).Append(" سهامدار عمده در ").Append(Integer(card.Tiles.GreenSharesBought))
            .Append(" سهم از آن‌ها وارد فهرست شدند یا سهمشان را بیشتر کردند");
        if (card.Tiles.NetAmount > 0)
            builder.Append("؛ ارزش خریدهای قابل محاسبه ").Append(About(card.Tiles.NetAmount)).Append(" میلیارد تومان");
        builder.Append('.').Append('\n');

        var rank = 0;
        foreach (var share in card.Shares.Take(NamedShares))
        {
            builder.Append(Integer(++rank)).Append(". ").Append(share.Symbol).Append(" — ").Append(Integer(share.BuyerCount)).Append(" سهامدار");
            if (share.NetAmount > 0)
                builder.Append("، ").Append(About(share.NetAmount)).Append(" میلیارد تومان");
            builder.Append('\n');
        }

        var more = card.Shares.Count + card.MoreShares - NamedShares;
        if (more > 0) builder.Append("و ").Append(Integer(more)).Append(" سهم دیگر").Append('\n');
        if (CoverageLine(card.Coverage) is { } coverage) builder.Append(coverage).Append('\n');
        if (card.SharesWithoutLists > 0)
            builder.Append(Integer(card.SharesWithoutLists)).Append(" سهم سه‌سبز دو فهرست سهامداران برای مقایسه ندارد.").Append('\n');
        if (card.PartialShares > 0)
            builder.Append(Integer(card.PartialShares)).Append(" سهم کمتر از این بازه پیگیری شده و از قدیمی‌ترین فهرستش مقایسه شد.").Append('\n');
        builder.Append("ورود به فهرست یعنی رسیدن به یک درصد یا بیشتر؛ مقدار پیش از آن منتشر نمی‌شود و ارزشش حساب نشد.").Append('\n');
        builder.Append(NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>A positive value that would round to «۰» reads «کمتر از ۰٫۱»; others «حدود ۱۰».</summary>
    public static string About(decimal rial) =>
        rial > 0m && rial < SmallestShownRial ? "کمتر از ۰٫۱" : "حدود " + FundPortfolioTextComposer.BillionToman(rial);

    /// <summary>0.05 billion toman in rial: below it one decimal of billion toman shows «۰».</summary>
    private const decimal SmallestShownRial = 500_000_000m;

    /// <summary>«آخرین تغییر فهرست», «۷ روز گذشته», «۳۰ روز گذشته», «۹۰ روز گذشته».</summary>
    public static string WindowLabel(string? window) => window switch
    {
        "latest" => "آخرین تغییر فهرست",
        "d7" => "۷ روز گذشته",
        "d90" => "۹۰ روز گذشته",
        _ => "۳۰ روز گذشته"
    };

    public static string NoListsText(GreenValuationScreenResult? screen) =>
        $"برای هیچ‌کدام از {Integer(screen?.Coverage.Green ?? 0)} سهم سه‌سبز امروز دو فهرست سهامداران عمده برای مقایسه ثبت نشده است.";

    public static string NoHolderBuyersText(string? window, int compared, int greenShares) =>
        $"در {WindowLabel(window)}، هیچ سهامدار عمده‌ای در {Integer(greenShares)} سهم سه‌سبز امروز ({Integer(compared)} سهم با فهرست) وارد فهرست نشد یا سهمش را بیشتر نکرد.";

    /// <summary>«۱۲ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.» Null when none was left out.</summary>
    public static string? CoverageLine(GreenValuationCoverage coverage)
    {
        var left = coverage.MissingGauge + coverage.NoPrice;
        return left <= 0 ? null : $"{Integer(left)} سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.";
    }

    public static string NoGreenSharesText(GreenValuationScreenResult? screen) =>
        "امروز هیچ سهمی هر سه عقربه‌اش (P/E، P/S و قیمت تعادلی) زیر میانگین نیست." +
        (screen is not null && CoverageLine(screen.Coverage) is { } coverage ? " " + coverage : string.Empty);

    public static string NoBuyersText(string? periodEndJalali, int fundsFiled, int greenShares) =>
        $"در گزارش {FundPortfolioTextComposer.MonthLabel(periodEndJalali)} ({Integer(fundsFiled)} صندوق)، هیچ صندوقی در {Integer(greenShares)} سهم سه‌سبز امروز خرید خالص نداشت.";

    private static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
