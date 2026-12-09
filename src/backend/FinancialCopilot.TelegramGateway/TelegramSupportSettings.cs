namespace FinancialCopilot.TelegramGateway;

/// <summary>
/// Feature 197: the support bot (<c>@SapioSupportAIBot</c>) connected to the official support account through Telegram
/// Business. Its own token and state files; the primary API address and key are the gateway's. Off by default.
/// </summary>
public sealed class TelegramSupportSettings
{
    public const string SectionName = "TelegramSupport";

    public bool Enabled { get; set; }

    /// <summary>From the environment only (<c>TELEGRAM_SUPPORT_BOT_TOKEN</c>); never in source or logs.</summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>Numeric Telegram user id of the support account; a connection owned by anyone else is ignored.</summary>
    public long OwnerTelegramUserId { get; set; }

    public string OffsetFilePath { get; set; } = "telegram-support-offset.txt";
    public string IdempotencyFilePath { get; set; } = "telegram-support-idempotency.json";

    /// <summary>Sent replies remembered for duplicate protection; older ones fall back to the API's own dedupe.</summary>
    public int IdempotencyMaxEntries { get; set; } = 5000;

    /// <summary>Attempts of one update before it is given up (logged) so one broken message cannot block the chat.</summary>
    public int MaxAttemptsPerUpdate { get; set; } = 3;

    /// <summary>How long a business connection read from Telegram is trusted before it is read again.</summary>
    public int ConnectionCacheMinutes { get; set; } = 10;

    /// <summary>Longest joined question sent to the API (the helper's own limit is 500).</summary>
    public int MaxJoinedTextLength { get; set; } = 500;

    public bool IsValidForStartup(TelegramGatewaySettings gateway) =>
        !Enabled ||
        !string.IsNullOrWhiteSpace(BotToken) &&
        BotToken != gateway.BotToken &&
        OwnerTelegramUserId > 0 &&
        Uri.TryCreate(gateway.PrimaryApiBaseUrl, UriKind.Absolute, out var api) &&
        (api.Scheme == Uri.UriSchemeHttps ||
         (!gateway.RequireHttps && api.Scheme == Uri.UriSchemeHttp &&
          string.Equals(api.Host, "localhost", StringComparison.OrdinalIgnoreCase))) &&
        !string.IsNullOrWhiteSpace(gateway.PrimaryApiKey) &&
        Path.IsPathFullyQualified(OffsetFilePath) &&
        Path.IsPathFullyQualified(IdempotencyFilePath) &&
        OffsetFilePath != gateway.OffsetFilePath &&
        IdempotencyFilePath != gateway.IdempotencyFilePath &&
        IdempotencyMaxEntries is >= 100 and <= 100_000 &&
        MaxAttemptsPerUpdate is >= 1 and <= 10 &&
        ConnectionCacheMinutes is >= 1 and <= 1440 &&
        MaxJoinedTextLength is >= 50 and <= 4000;
}
