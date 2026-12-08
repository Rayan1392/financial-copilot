using System.Globalization;
using System.Text;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>
/// Feature 182 requirements 16–17: the one text of the major shareholders answer. It is the stored message text, the
/// API text and the Telegram reply, dated by the latest known session (change 181 «latest-session-date», requirement
/// 10). Persian digits; share counts in «میلیون» / «میلیارد سهم». No advice wording.
/// </summary>
public static class MajorShareholdersTextComposer
{
    public const string NotAListedShareText = "این پاسخ فعلاً برای سهم‌های بورس و فرابورس داده می‌شود.";
    public const string SourceLine = "منبع: TSETMC، فهرست سهامداران بالای ۱٪. «ورود» و «خروج» یعنی گذشتن سهم سهامدار از ۱٪.";
    public const string NoChangeText = "تغییری ثبت نشده است.";
    public const string CapitalChangedText = "تعداد سهام شرکت در این فاصله تغییر کرده است؛ تغییرها بر پایهٔ درصد مالکیت نشان داده می‌شود.";

    private static readonly string LatestWindow = ShareholdingWindows.Code(ShareholdingWindow.Latest);

    public const int NamedHolders = 5;
    public const int NamedChanges = 6;

    public static string NoSnapshot(string symbol) => $"برای {symbol} هنوز فهرست سهامداران عمده ثبت نشده است.";

    public static string Compose(MajorShareholdersCard card)
    {
        var builder = new StringBuilder();
        builder.Append("سهامداران عمدهٔ ").Append(card.Symbol).Append(" — ").Append(DayLabel(card.AsOf));
        if (card.LastChange is { } since) builder.Append(" · بدون تغییر از ").Append(Digits(since.Jalali));
        builder.Append('\n');
        builder.Append(Integer(card.Totals.HolderCount)).Append(" سهامدار بالای ۱٪ در مجموع ")
            .Append(Percent(card.Totals.TotalPercent)).Append(" شرکت را دارند.").Append('\n').Append('\n');

        builder.Append("بزرگ‌ترین سهامداران:").Append('\n');
        foreach (var holder in card.Holders.Take(NamedHolders))
            builder.Append("• ").Append(holder.Name).Append(" — ").Append(Percent(holder.Percent))
                .Append(" (").Append(Shares(holder.Shares)).Append(')').Append('\n');
        if (card.Holders.Count > NamedHolders)
            builder.Append("و ").Append(Integer(card.Holders.Count - NamedHolders)).Append(" سهامدار دیگر").Append('\n');
        builder.Append('\n');

        var set = card.ChangeSets.FirstOrDefault(item => item.Window == card.Window) ?? card.ChangeSets.FirstOrDefault();
        if (set is null)
        {
            builder.Append("فهرست این نماد از ").Append(Digits(card.TrackedSince.Jalali))
                .Append(" پایش می‌شود و تا امروز تغییری نداشته است.").Append('\n');
        }
        else if (set.Window == LatestWindow && set.Items.Count == 0 && card.LastChange is { } lastChange)
        {
            // Change 181 «latest-session-date» (BUG-102): the latest session brought no change.
            builder.Append("در آخرین روز معاملاتی (").Append(Digits(card.AsOf.Jalali)).Append(") فهرست تغییری نکرد؛ آخرین تغییر در ")
                .Append(Digits(lastChange.Jalali)).Append(" بود.").Append('\n');
        }
        else
        {
            builder.Append(ChangesTitle(set)).Append('\n');
            if (set.CapitalChanged) builder.Append(CapitalChangedText).Append('\n');
            if (set.Items.Count == 0) builder.Append(NoChangeText).Append('\n');
            foreach (var change in set.Items.Take(NamedChanges))
                builder.Append("• ").Append(ChangeLine(change)).Append('\n');
            if (set.Items.Count > NamedChanges)
                builder.Append("و ").Append(Integer(set.Items.Count - NamedChanges)).Append(" تغییر دیگر").Append('\n');
        }

        builder.Append('\n').Append(SourceLine);
        return builder.ToString();
    }

    /// <summary>«پس از معاملات ۱۴۰۵/۰۹/۱۱» or «دریافت‌شده در ۱۴۰۵/۰۹/۱۱».</summary>
    public static string DayLabel(MajorShareholdersDay day) =>
        (day.AfterSession ? "پس از معاملات " : "دریافت‌شده در ") + Digits(day.Jalali);

    private static string ChangesTitle(MajorShareholdersChangeSet set)
    {
        var from = Digits(set.Base.Jalali);
        if (set.Partial) return $"تغییر خالص از {from} (آغاز پایش این نماد):";
        return set.Window switch
        {
            "d7" => $"تغییر خالص در ۷ روز اخیر (نسبت به فهرست {from}):",
            "d30" => $"تغییر خالص در ۳۰ روز اخیر (نسبت به فهرست {from}):",
            "d90" => $"تغییر خالص در ۹۰ روز اخیر (نسبت به فهرست {from}):",
            _ => $"در آخرین روز معاملاتی (نسبت به فهرست {from}):"
        };
    }

    private static string ChangeLine(MajorShareholdersChange change)
    {
        var moved = PercentMove(change.PreviousPercent, change.CurrentPercent);
        return change.Kind switch
        {
            "entered" => $"ورود به فهرست: {change.Name} ({Percent(change.CurrentPercent)})",
            "left" => $"خروج از فهرست: {change.Name} (آخرین ثبت {Percent(change.PreviousPercent)})",
            // Without a share-count change the set is a capital change: only the percent of ownership is comparable.
            "increased" when change.SharesDelta is null => $"افزایش سهم: {change.Name} — {Points(change.PercentDelta)} ({moved})",
            "decreased" when change.SharesDelta is null => $"کاهش سهم: {change.Name} — {Points(change.PercentDelta)} ({moved})",
            "increased" => $"خرید: {change.Name} — {Shares(change.SharesDelta)} ({moved})",
            _ => $"فروش: {change.Name} — {Shares(change.SharesDelta)} ({moved})"
        };
    }

    /// <summary>«۱۲٫۵ میلیون سهم», «۱۳٫۷۶ میلیارد سهم» or «۸۵۰٬۰۰۰ سهم»; the sign is dropped (the word says the direction).</summary>
    public static string Shares(decimal? value)
    {
        if (value is not { } shares) return "—";
        var size = Math.Abs(shares);
        if (size >= 1_000_000_000m) return Number(size / 1_000_000_000m, 2) + " میلیارد سهم";
        if (size >= 1_000_000m) return Number(size / 1_000_000m, 2) + " میلیون سهم";
        return Number(size, 0) + " سهم";
    }

    /// <summary>«۱۶٫۷۱٪».</summary>
    public static string Percent(decimal? value) => value is { } percent ? Number(percent, 2) + "٪" : "—";

    /// <summary>
    /// «۲٫۲۶۱٪ ← ۲٫۲۶۳٪». BUG-126 (owner 2026-12-08): when two decimals show the same percent for two different ones, both
    /// get three, so a real change never reads «۲٫۲۶٪ ← ۲٫۲۶٪».
    /// </summary>
    public static string PercentMove(decimal? previous, decimal? current)
    {
        var digits = previous is { } before && current is { } after && before != after &&
                     Math.Round(before, 2, MidpointRounding.AwayFromZero) == Math.Round(after, 2, MidpointRounding.AwayFromZero)
            ? 3
            : 2;
        string Show(decimal? value) => value is { } percent ? Number(percent, digits) + "٪" : "—";
        return $"{Show(previous)} ← {Show(current)}";
    }

    private static string Points(decimal? value) => value is { } points ? Number(Math.Abs(points), 2) + " واحد درصد" : "—";

    private static string Integer(int value) => Number(value, 0);

    internal static string Number(decimal value, int decimals)
    {
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        var format = decimals == 0 ? "#,##0" : "#,##0." + new string('#', decimals);
        return Digits(rounded.ToString(format, CultureInfo.InvariantCulture).Replace('.', '٫').Replace(',', '٬'));
    }

    internal static string Digits(string value) =>
        string.Concat(value.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
