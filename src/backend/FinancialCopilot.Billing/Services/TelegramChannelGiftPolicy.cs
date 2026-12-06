using System.Globalization;

namespace FinancialCopilot.Billing.Services;

/// <summary>The two credit gifts for members of the required Telegram channel.</summary>
public enum TelegramChannelGiftKind
{
    /// <summary>Granted once per Telegram account, on its first verified membership.</summary>
    Welcome,

    /// <summary>Granted once per Persian calendar month while the Telegram account stays a member.</summary>
    Monthly
}

/// <summary>
/// The Persian calendar month (Asia/Tehran) that contains an instant, keyed <c>yyyy-MM</c> (for example <c>1405-09</c>).
/// One owner for the month boundary of the monthly channel gift.
/// </summary>
public readonly record struct TehranPersianMonth(int Year, int Month)
{
    private static readonly PersianCalendar Calendar = new();

    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}");

    public static TehranPersianMonth Containing(DateTimeOffset instant)
    {
        var day = TehranCalendarDay.Containing(instant).Date.ToDateTime(TimeOnly.MinValue);
        return new TehranPersianMonth(Calendar.GetYear(day), Calendar.GetMonth(day));
    }
}

/// <summary>A gift the Telegram account already received.</summary>
/// <param name="Kind">Welcome or monthly gift.</param>
/// <param name="MonthKey">The Persian month the gift was granted in.</param>
public sealed record TelegramChannelGiftHistoryItem(TelegramChannelGiftKind Kind, string MonthKey);

/// <summary>The gift due now, or none.</summary>
public sealed record TelegramChannelGiftDecision(TelegramChannelGiftKind Kind, decimal Amount, string PeriodKey, string MonthKey)
{
    /// <summary>The period key that is unique per Telegram account and gift kind.</summary>
    public const string WelcomePeriodKey = "welcome";
}

/// <summary>
/// Decides which channel gift a Telegram account is due. Rules approved by the owner on 2026-12-06: a welcome gift once
/// per Telegram account; then one monthly gift per Persian calendar month while a member; the month of the welcome gift
/// gets no monthly gift. Non-members and failed membership checks get nothing.
/// </summary>
public static class TelegramChannelGiftPolicy
{
    public static TelegramChannelGiftDecision? Decide(
        bool isVerifiedMember,
        IReadOnlyCollection<TelegramChannelGiftHistoryItem> history,
        TehranPersianMonth currentMonth,
        decimal welcomeCredits,
        decimal monthlyCredits)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (!isVerifiedMember)
        {
            return null;
        }

        var monthKey = currentMonth.Key;
        if (welcomeCredits > 0 && !history.Any(item => item.Kind == TelegramChannelGiftKind.Welcome))
        {
            return new TelegramChannelGiftDecision(
                TelegramChannelGiftKind.Welcome,
                welcomeCredits,
                TelegramChannelGiftDecision.WelcomePeriodKey,
                monthKey);
        }

        if (history.Any(item => item.MonthKey == monthKey))
        {
            return null;
        }

        return monthlyCredits > 0
            ? new TelegramChannelGiftDecision(TelegramChannelGiftKind.Monthly, monthlyCredits, monthKey, monthKey)
            : null;
    }
}
