using System.Globalization;
using System.Text;
using FinancialCopilot.Application.Authentication;

namespace FinancialCopilot.Application.Telegram;

/// <summary>
/// The Telegram <c>/credits</c> reply (change 088 channel-gift-and-credits-reply). One owner for its Persian wording:
/// plan, spendable credit, the channel gift line and at most one next-step sentence. No status or enum name is shown.
/// </summary>
public static class TelegramCreditStatusText
{
    public const string RecheckCallbackData = "tgm.recheck.v1";
    public const string RecheckLabel = "بررسی دوباره عضویت";

    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static string Build(TelegramCreditStatusView status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var text = new StringBuilder();
        text.AppendLine("وضعیت اعتبار شما");
        text.AppendLine();
        text.AppendLine(PlanLine(status));
        text.AppendLine(CreditLine(status));
        var gift = GiftLine(status);
        if (gift is not null)
        {
            text.AppendLine(gift);
        }

        var nextStep = NextStep(status);
        if (nextStep is not null)
        {
            text.AppendLine();
            text.AppendLine(nextStep);
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>The recheck button is offered only when membership is the thing to act on.</summary>
    public static bool OffersMembershipRecheck(TelegramCreditStatusView status) =>
        status.Membership is TelegramChannelMembershipOutcome.NotMember or TelegramChannelMembershipOutcome.Unknown;

    private static string PlanLine(TelegramCreditStatusView status)
    {
        var name = string.IsNullOrWhiteSpace(status.PlanName) ? "رایگان" : status.PlanName.Trim();
        return status.PlanExpiresAtUtc is { } expires
            ? $"اشتراک: {name} (تا {JalaliDate(expires)})"
            : $"اشتراک: {name}";
    }

    private static string CreditLine(TelegramCreditStatusView status)
    {
        if (status.IsUnlimited)
        {
            return "اعتبار: نامحدود";
        }

        var available = Math.Max(0m, status.AvailableCredits);
        return status.PlanIncludedCredits is { } included && included > 0 && available <= included
            ? $"اعتبار باقی‌مانده: {Number(available)} از {Number(included)}"
            : $"اعتبار باقی‌مانده: {Number(available)}";
    }

    private static string? GiftLine(TelegramCreditStatusView status) =>
        status.GiftGranted switch
        {
            TelegramChannelGiftGranted.Welcome => $"هدیهٔ عضویت کانال: {Number(status.GiftAmount)} اعتبار همین حالا به حسابتان اضافه شد",
            TelegramChannelGiftGranted.Monthly => $"هدیهٔ عضویت کانال: {Number(status.GiftAmount)} اعتبار این ماه به حسابتان اضافه شد",
            _ when status.Membership == TelegramChannelMembershipOutcome.Member && status.GiftReceivedThisMonth =>
                "هدیهٔ عضویت کانال: هدیهٔ این ماه دریافت شده است",
            _ => null
        };

    private static string? NextStep(TelegramCreditStatusView status)
    {
        switch (status.Membership)
        {
            case TelegramChannelMembershipOutcome.NotLinked:
                return "برای استفاده از اعتبار حسابتان، تلگرام را به حساب ساپیو وصل کنید.";
            case TelegramChannelMembershipOutcome.NotMember:
                var join = string.IsNullOrWhiteSpace(status.ChannelJoinUrl) ? "کانال ساپیو" : $"کانال ساپیو ({status.ChannelJoinUrl})";
                return $"با عضویت در {join} {Number(status.WelcomeGiftCredits)} اعتبار هدیه و هر ماه {Number(status.MonthlyGiftCredits)} اعتبار می‌گیرید. بعد از عضویت، دکمهٔ «{RecheckLabel}» را بزنید.";
            case TelegramChannelMembershipOutcome.Unknown:
                return "عضویت شما در کانال الان قابل بررسی نیست؛ چند دقیقهٔ دیگر دوباره امتحان کنید.";
        }

        return !status.IsUnlimited && status.AvailableCredits <= 0
            ? "اعتبار شما تمام شده است. برای خرید اشتراک /plans را بزنید."
            : null;
    }

    private static string Number(decimal value) =>
        PersianDigits(value.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string JalaliDate(DateTimeOffset instant)
    {
        var local = instant.ToOffset(TehranOffset).DateTime;
        var calendar = new PersianCalendar();
        return PersianDigits(string.Create(
            CultureInfo.InvariantCulture,
            $"{calendar.GetYear(local):0000}/{calendar.GetMonth(local):00}/{calendar.GetDayOfMonth(local):00}"));
    }

    private static string PersianDigits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? "۰۱۲۳۴۵۶۷۸۹"[character - '0'] : character));
}
