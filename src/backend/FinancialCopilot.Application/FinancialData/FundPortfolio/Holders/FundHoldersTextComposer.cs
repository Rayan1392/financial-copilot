using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;

/// <summary>
/// Feature 180 requirements 9–10: the one text of the fund holders answer. It is the stored message text, the API text
/// and the Telegram reply. Amounts are «میلیارد تومان» with Persian digits. No advice wording.
/// </summary>
public static class FundHoldersTextComposer
{
    public const string SourceLine = "گزارش‌های ماهانهٔ صندوق‌ها؛ وضعیت لحظه‌ای نیست.";
    public const string NoReportsText = "هنوز گزارش پرتفوی هیچ صندوقی ثبت نشده است.";
    public const string NotAListedShareText = "این پرسش فعلاً برای سهم‌های بورسی پاسخ داده می‌شود.";

    private const int NamedFunds = 5;

    private static readonly string[] CountWords = ["", "یک", "دو", "سه", "چهار", "پنج", "شش"];

    public static string Compose(FundHoldersCard card)
    {
        var builder = new StringBuilder();
        var months = card.FullWindowMonths();
        builder.Append("صندوق‌ها و ").Append(card.Symbol).Append(" — ").Append(WindowLabel(card.Months)).Append('\n');
        if (HasPartialMonth(card))
        {
            builder.Append(BasisLine(card)).Append('\n');
        }
        else
        {
            builder.Append("بر اساس گزارش ").Append(Integer(card.FundsOnFile)).Append(" صندوق");
            if (card.LatestFullMonth() is { } latest)
                builder.Append("؛ ").Append(Integer(card.FundsInLatestMonth)).Append(" صندوق گزارش ")
                    .Append(FundPortfolioTextComposer.MonthLabel(latest.PeriodEndJalali)).Append(" را دارند");
            builder.Append('.').Append('\n');
        }
        if (card.Capped)
            builder.Append("پاسخ برای ").Append(CountWord(months)).Append(" ماه اخیر است؛ بیش از شش ماه پاسخ داده نمی‌شود.").Append('\n');
        builder.Append('\n');

        builder.Append("• ").Append(Integer(card.Tiles.HoldersNow)).Append(" صندوق ").Append(card.Symbol).Append(" دارند");
        var top = card.Holders.OrderByDescending(fund => fund.EndingWeight ?? -1m).Take(3)
            .Select(fund => $"{FundName(fund)} ({FundPortfolioTextComposer.Percent(fund.EndingWeight)})").ToArray();
        if (top.Length > 0) builder.Append("؛ بیشترین وزن: ").Append(string.Join("، ", top));
        builder.Append('\n');

        builder.Append("• ").Append(months <= 1 ? "در این ماه " : $"در {CountWord(months)} ماه ")
            .Append(Integer(card.Counts.Entries)).Append(" صندوق وارد و ")
            .Append(Integer(card.Counts.Exits)).Append(" صندوق کامل خارج شدند").Append('\n');

        var asked = card.Measure switch
        {
            "entries" => ("وارد شدند", card.Entries, card.Counts.Entries),
            "exits" => ("خارج شدند", card.Exits, card.Counts.Exits),
            "buyers" => ("خریدند", card.Buyers, card.Counts.Buyers),
            "sellers" => ("فروختند", card.Sellers, card.Counts.Sellers),
            _ => ((string, IReadOnlyList<FundHoldersFund>, int)?)null
        };
        if (asked is { } list && list.Item2.Count > 0)
        {
            builder.Append("• ").Append(list.Item1).Append(": ")
                .Append(string.Join("، ", list.Item2.Take(NamedFunds).Select(FundName)));
            if (list.Item3 > NamedFunds) builder.Append(" و ").Append(Integer(list.Item3 - NamedFunds)).Append(" صندوق دیگر");
            builder.Append('\n');
        }

        builder.Append("• خالص خرید منهای فروش: ").Append(FundPortfolioTextComposer.BillionToman(card.Tiles.NetPurchase))
            .Append(" میلیارد تومان").Append('\n');
        builder.Append(SourceLine);
        return builder.ToString();
    }

    /// <summary>
    /// «در گزارش‌های ۴۲ صندوق ثبت‌شده، در سه ماه اخیر هیچ صندوقی فولاد نداشت.» With a newer partial month (BUG-169):
    /// «… در آخرین گزارش هر صندوق (تا آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵) …».
    /// </summary>
    public static string NoFundHolds(string symbol, int fundsOnFile, int monthsRead, IReadOnlyList<FundHoldersMonth>? monthsOldestFirst = null)
    {
        var newer = monthsOldestFirst is null ? [] : FundHoldersWindowMonths.NewerPartial(monthsOldestFirst);
        var span = newer.Count > 0 && FundHoldersWindowMonths.LatestFull(monthsOldestFirst!) is { } latest
            ? $"در آخرین گزارش هر صندوق (تا {FundPortfolioTextComposer.MonthLabel(latest.PeriodEndJalali)} و {PartialLabel(newer)})"
            : monthsRead <= 1 ? "در آخرین ماه ثبت‌شده" : $"در {CountWord(monthsRead)} ماه اخیر";
        return $"در گزارش‌های {Integer(fundsOnFile)} صندوق ثبت‌شده، {span} هیچ صندوقی {symbol} نداشت و معامله نکرد.";
    }

    /// <summary>
    /// BUG-169: «بر اساس آخرین گزارش هر صندوق (۵۹۹ صندوق): ۵۸۰ صندوق آبان ۱۴۰۵، ۱۹ صندوق آذر ۱۴۰۵. گزارش‌های آذر ۱۴۰۵ هنوز
    /// کامل نیست. گزارش مهر ۱۴۰۵ فقط برای ۲۷ صندوق ثبت شده است.»
    /// </summary>
    public static string BasisLine(FundHoldersCard card)
    {
        var builder = new StringBuilder("بر اساس آخرین گزارش هر صندوق (").Append(Integer(card.FundsOnFile)).Append(" صندوق)");
        var basis = (card.Basis ?? []).Where(month => month.Funds > 0).ToArray();
        if (basis.Length > 0)
            builder.Append(": ").Append(string.Join("، ", basis.Select(month =>
                $"{Integer(month.Funds)} صندوق {FundPortfolioTextComposer.MonthLabel(month.PeriodEndJalali)}")));
        builder.Append('.');
        var newer = FundHoldersWindowMonths.NewerPartial(card.Months);
        if (newer.Count > 0)
            builder.Append(' ').Append(PartialLabel(newer)).Append(" هنوز کامل نیست.");
        var latest = card.LatestFullMonth();
        foreach (var thin in card.PerMonth.Where(month => month.IsPartial && latest is not null && month.PeriodEndDate < latest.PeriodEndDate))
            builder.Append(" گزارش ").Append(FundPortfolioTextComposer.MonthLabel(thin.PeriodEndJalali)).Append(" فقط برای ")
                .Append(Integer(thin.Funds)).Append(" صندوق ثبت شده است.");
        return builder.ToString();
    }

    private static bool HasPartialMonth(FundHoldersCard card) => card.Months.Any(month => month.IsPartial);

    /// <summary>«گزارش‌های آذر ۱۴۰۵».</summary>
    private static string PartialLabel(IReadOnlyList<FundHoldersMonth> newerPartial) =>
        "گزارش‌های " + string.Join(" و ", newerPartial.Select(month => FundPortfolioTextComposer.MonthLabel(month.PeriodEndJalali)));

    public static string FundName(FundHoldersFund fund) =>
        FundPortfolioTextComposer.FundName(fund.Symbol, fund.OfficialName, fund.FundName);

    /// <summary>
    /// «آبان ۱۴۰۵» or «سه ماه اخیر (شهریور ۱۴۰۵ تا آبان ۱۴۰۵)»; a newer partial month is added after the full window:
    /// «آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵» (BUG-169).
    /// </summary>
    private static string WindowLabel(IReadOnlyList<FundHoldersMonth> monthsOldestFirst)
    {
        var newer = FundHoldersWindowMonths.NewerPartial(monthsOldestFirst);
        var full = FullLabel(FundHoldersWindowMonths.UpToLatestFull(monthsOldestFirst));
        return newer.Count > 0 ? $"{full} و {PartialLabel(newer)}" : full;
    }

    private static string FullLabel(IReadOnlyList<FundHoldersMonth> monthsOldestFirst) =>
        monthsOldestFirst.Count switch
        {
            0 => "—",
            1 => FundPortfolioTextComposer.MonthLabel(monthsOldestFirst[0].PeriodEndJalali),
            var count => $"{CountWord(count)} ماه اخیر ({FundPortfolioTextComposer.MonthLabel(monthsOldestFirst[0].PeriodEndJalali)} تا " +
                         $"{FundPortfolioTextComposer.MonthLabel(monthsOldestFirst[^1].PeriodEndJalali)})"
        };

    private static string CountWord(int count) => count is >= 1 and <= 6 ? CountWords[count] : Integer(count);

    private static string Integer(int value) =>
        string.Concat(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬')
            .Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
