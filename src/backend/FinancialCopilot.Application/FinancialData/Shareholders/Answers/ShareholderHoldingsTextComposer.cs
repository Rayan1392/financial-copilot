using System.Text;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>
/// Change 182 «holder-holdings» requirements 15–17 and 22: the text of the reverse answer (stored message text, API text,
/// Telegram reply) and its no-data sentences. Persian digits. No advice wording.
/// </summary>
public static class ShareholderHoldingsTextComposer
{
    public const int NamedRows = 15;
    public const int NamedOtherHolders = 3;

    public const string SourceLine =
        "منبع: TSETMC، آخرین فهرست سهامداران بالای ۱٪ هر سهم. مالکیت زیر ۱٪ در این فهرست‌ها نیست و سهامدار با نامش پیدا شده است.";

    public const string QueryTooShortText = "لطفاً دست‌کم سه حرف از نام سهامدار را بنویسید؛ مثلاً «سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟»";

    public const string NoListsText = "فهرست سهامداران عمدهٔ سهم‌ها هنوز در دسترس نیست.";

    public static string NoHolder(string holderText, string? symbol)
    {
        var text = $"سهامداری با نام «{holderText.Trim()}» در فهرست سهامداران عمدهٔ بورس و فرابورس پیدا نشد. نام را همان‌طور که در فهرست سهامداران عمده آمده بنویسید.";
        return symbol is null ? text : text + $" اگر سهامداران عمدهٔ {symbol} را می‌خواهید، بپرسید «سهامداران عمده {symbol}».";
    }

    public static string Compose(ShareholderHoldingsCard card)
    {
        var builder = new StringBuilder();
        if (card.Holders.Count == 0) return NoHolder(card.Query, null);

        var holder = card.Holders[0];
        builder.Append(holder.Name).Append(" — آخرین فهرست‌ها تا ")
            .Append(MajorShareholdersTextComposer.Digits(holder.AsOf.Jalali)).Append('\n');
        builder.Append("سهامدار عمدهٔ ").Append(Integer(holder.ShareCount)).Append(" سهم");
        if (holder.TotalValueToman is { } total) builder.Append(" · ارزش تقریبی ").Append(Toman(total));
        builder.Append('\n').Append('\n');

        foreach (var row in holder.Rows.Take(NamedRows))
        {
            builder.Append("• ").Append(row.Symbol).Append(" — ").Append(MajorShareholdersTextComposer.Percent(row.Percent));
            if (row.ValueToman is { } value) builder.Append(" — ").Append(Toman(value));
            if (row.ListDate is { } date) builder.Append(" (فهرست ").Append(MajorShareholdersTextComposer.Digits(date.Jalali)).Append(')');
            builder.Append('\n');
        }
        if (holder.Rows.Count > NamedRows)
            builder.Append("و ").Append(Integer(holder.Rows.Count - NamedRows)).Append(" سهم دیگر").Append('\n');

        var others = card.Holders.Skip(1).Take(NamedOtherHolders).Select(other => other.Name).ToArray();
        var moreCount = card.Holders.Count - 1 - others.Length + card.MoreHolders;
        if (others.Length > 0)
        {
            builder.Append('\n').Append("سهامداران دیگر با این نام: ").Append(string.Join("، ", others));
            if (moreCount > 0) builder.Append(" و ").Append(Integer(moreCount)).Append(" سهامدار دیگر");
            builder.Append('\n');
        }

        builder.Append('\n').Append(SourceLine);
        return builder.ToString();
    }

    /// <summary>«۱۲٫۳ همت» (thousand billion), «۸۵۰ میلیارد تومان» or «۱۲ میلیون تومان».</summary>
    public static string Toman(decimal value)
    {
        var size = Math.Abs(value);
        if (size >= 1_000_000_000_000m) return MajorShareholdersTextComposer.Number(size / 1_000_000_000_000m, 1) + " همت";
        if (size >= 1_000_000_000m) return MajorShareholdersTextComposer.Number(size / 1_000_000_000m, 0) + " میلیارد تومان";
        return MajorShareholdersTextComposer.Number(size / 1_000_000m, 0) + " میلیون تومان";
    }

    private static string Integer(int value) => MajorShareholdersTextComposer.Number(value, 0);
}
