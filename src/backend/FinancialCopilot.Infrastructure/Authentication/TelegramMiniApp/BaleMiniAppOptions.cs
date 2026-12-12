namespace FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;

/// <summary>
/// Feature 202: settings of the Sapio Mini App inside Bale. Bale signs <c>initData</c> only with an HMAC keyed by the bot
/// token (no third-party Ed25519 key, docs.bale.ai/miniapp), so the API must hold the Bale bot token. Off by default.
/// </summary>
public sealed class BaleMiniAppOptions
{
    public const string SectionName = "Authentication:BaleMiniApp";

    public bool Enabled { get; set; }

    /// <summary>The Bale bot token (<c>BALE_BOT_TOKEN</c>); secret, never logged.</summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>Oldest <c>auth_date</c> accepted (same 60 minutes as Telegram, OQ-499).</summary>
    public int MaxInitDataAgeMinutes { get; set; } = 60;

    public int MaxClockSkewSeconds { get; set; } = 120;

    public bool IsValid() =>
        !Enabled ||
        (!string.IsNullOrWhiteSpace(BotToken) &&
         BotToken.Contains(':', StringComparison.Ordinal) &&
         MaxInitDataAgeMinutes is >= 1 and <= 1440 &&
         MaxClockSkewSeconds is >= 0 and <= 600);
}
