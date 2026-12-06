namespace FinancialCopilot.Infrastructure.Authentication;

public sealed class TelegramMembershipOptions
{
    public const string SectionName = "Telegram:Membership";

    public string RequiredChannelId { get; set; } = string.Empty;
    public int VerificationCacheMinutes { get; set; } = 60;
    public int ProviderFailureCacheMinutes { get; set; } = 5;
    /// <summary>Retired daily allowance (replaced by the channel gift on 2026-12-06); kept for historic buckets.</summary>
    public decimal DailyFreeCredits { get; set; } = 5m;
    public string PolicyVersion { get; set; } = "telegram-free-daily-v1";
    /// <summary>Credits granted once per Telegram account on its first verified channel membership.</summary>
    public decimal WelcomeGiftCredits { get; set; } = 10m;
    /// <summary>Credits granted once per Persian calendar month while the Telegram account stays a member.</summary>
    public decimal MonthlyGiftCredits { get; set; } = 5m;
    public string GiftPolicyVersion { get; set; } = "telegram-channel-gift-v1";
}
