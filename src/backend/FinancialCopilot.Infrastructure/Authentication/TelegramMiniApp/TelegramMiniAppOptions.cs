namespace FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;

/// <summary>
/// Feature 200 settings. The Iran API never holds the bot token: initData is checked with Telegram's published
/// Ed25519 key for third-party validation (core.telegram.org/bots/webapps, "Validating data for Third-Party Use").
/// </summary>
public sealed class TelegramMiniAppOptions
{
    public const string SectionName = "Authentication:TelegramMiniApp";

    /// <summary>Telegram's production key for third-party initData validation.</summary>
    public const string TelegramProductionPublicKeyHex = "e7bf03a2fa4602af4580703d88dda5bb59f32ed8b02a56c187fe7d34caed242d";

    public bool Enabled { get; set; }

    /// <summary>Numeric id of the bot that opens the Mini App (the part of the token before the colon).</summary>
    public long BotId { get; set; }

    public string PublicKeyHex { get; set; } = TelegramProductionPublicKeyHex;

    /// <summary>Oldest <c>auth_date</c> accepted for sign-in (OQ-499: 60 minutes).</summary>
    public int MaxInitDataAgeMinutes { get; set; } = 60;

    /// <summary>How far in the future <c>auth_date</c> may be, for clock differences.</summary>
    public int MaxClockSkewSeconds { get; set; } = 120;

    public bool IsValid() =>
        !Enabled ||
        (BotId > 0 &&
         PublicKeyHex.Length == 64 &&
         PublicKeyHex.All(Uri.IsHexDigit) &&
         MaxInitDataAgeMinutes is >= 1 and <= 1440 &&
         MaxClockSkewSeconds is >= 0 and <= 600);
}
