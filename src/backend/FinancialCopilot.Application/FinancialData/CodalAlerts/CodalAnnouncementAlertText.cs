using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.FinancialData.CodalAlerts;

/// <summary>
/// What a Codal alert says about one publication (BUG-121). Plain facts only: no provider, statement,
/// subscription or correlation identifiers ever reach the user.
/// </summary>
public sealed record CodalAnnouncementAlertFacts(
    string Symbol,
    string AnnouncementType,
    DateOnly? PeriodEnd,
    string? PeriodType,
    bool? IsAudited,
    DateOnly? PublishedOn);

/// <summary>
/// The Persian Telegram text of a matched Codal announcement (BUG-121). Returns null when the facts are not enough
/// for a meaningful card, so the caller can fall back to its generic text.
/// </summary>
public static class CodalAnnouncementAlertText
{
    public const string FinancialStatement = "FinancialStatement";
    public const string MonthlyActivity = "MonthlyActivity";

    public const string Disclaimer = "این پیام فقط اطلاع‌رسانی بر پایه‌ی اطلاعیه‌ی کدال است و توصیه‌ی خرید یا فروش نیست.";

    private static readonly PersianCalendar Jalali = new();

    private static readonly string[] MonthNames =
    [
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    ];

    public static string? Compose(CodalAnnouncementAlertFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (string.IsNullOrWhiteSpace(facts.Symbol) || facts.PeriodEnd is not { } periodEnd)
        {
            return null;
        }

        var symbol = facts.Symbol.Trim();
        var text = new StringBuilder();
        if (string.Equals(facts.AnnouncementType, FinancialStatement, StringComparison.OrdinalIgnoreCase))
        {
            text.Append("📄 ").Append(symbol).AppendLine(" — صورت‌های مالی جدید در کدال");
            text.Append("صورت‌های مالی ").Append(PeriodPhrase(facts.PeriodType)).Append(" منتهی به ").Append(JalaliDate(periodEnd));
            if (facts.IsAudited is { } audited)
            {
                text.Append(audited ? " (حسابرسی‌شده)" : " (حسابرسی‌نشده)");
            }

            text.AppendLine();
        }
        else if (string.Equals(facts.AnnouncementType, MonthlyActivity, StringComparison.OrdinalIgnoreCase))
        {
            var date = periodEnd.ToDateTime(TimeOnly.MinValue);
            text.Append("📄 ").Append(symbol).AppendLine(" — گزارش فعالیت ماهانه در کدال");
            text.Append("گزارش فعالیت ماهانه‌ی ").Append(MonthNames[Jalali.GetMonth(date) - 1]).Append(' ')
                .Append(Digits(Jalali.GetYear(date).ToString(CultureInfo.InvariantCulture))).AppendLine(" منتشر شد.");
        }
        else
        {
            return null;
        }

        if (facts.PublishedOn is { } publishedOn)
        {
            text.Append("تاریخ انتشار: ").AppendLine(JalaliDate(publishedOn));
        }

        text.Append(Disclaimer);
        return text.ToString();
    }

    private static string PeriodPhrase(string? periodType) => periodType switch
    {
        "ThreeMonths" => "۳ ماهه",
        "SixMonths" => "۶ ماهه",
        "NineMonths" => "۹ ماهه",
        "TwelveMonths" => "سالانه",
        _ => "دوره‌ی"
    };

    private static string JalaliDate(DateOnly value)
    {
        var date = value.ToDateTime(TimeOnly.MinValue);
        return Digits(string.Create(
            CultureInfo.InvariantCulture,
            $"{Jalali.GetYear(date):0000}/{Jalali.GetMonth(date):00}/{Jalali.GetDayOfMonth(date):00}"));
    }

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(character is >= '0' and <= '9' ? (char)('۰' + (character - '0')) : character);
        }

        return builder.ToString();
    }
}
