namespace FinancialCopilot.TelegramGateway;

public sealed class TelegramGatewaySettings
{
    public const string SectionName = "TelegramGateway";
    public bool Enabled { get; set; }
    /// <summary>Feature 202: <c>Telegram</c> (default) or <c>Bale</c>; one gateway process serves one messenger.</summary>
    public string Platform { get; set; } = "Telegram";
    /// <summary>Feature 202: the Bot API host; <c>https://tapi.bale.ai/</c> for Bale. The token is appended as <c>bot{token}/</c>.</summary>
    public string BotApiBaseUrl { get; set; } = "https://api.telegram.org/";
    public string BotToken { get; set; } = string.Empty;
    public string PrimaryApiBaseUrl { get; set; } = string.Empty;
    public string PrimaryApiKey { get; set; } = string.Empty;
    public string ServiceId { get; set; } = string.Empty;
    public string ServiceSecret { get; set; } = string.Empty;
    public bool RequireHttps { get; set; } = true;
    public int MaximumClockSkewSeconds { get; set; } = 120;
    public int RateLimitPermitLimit { get; set; } = 120;
    public int RateLimitWindowSeconds { get; set; } = 60;
    public int RateLimitQueueLimit { get; set; }
    public int PollIntervalSeconds { get; set; } = 1;
    public int LongPollTimeoutSeconds { get; set; } = 25;
    public int RequestTimeoutSeconds { get; set; } = 40;
    public int Limit { get; set; } = 50;
    public bool DeleteWebhookOnStart { get; set; } = true;
    /// <summary>Feature 183: registers the bot's command menu (<c>/ask</c>, <c>/credits</c>) when polling starts.</summary>
    public bool RegisterCommandsOnStart { get; set; } = true;
    public string OffsetFilePath { get; set; } = "telegram-gateway-offset.txt";
    public string IdempotencyFilePath { get; set; } = "telegram-gateway-idempotency.json";

    public FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform MessengerPlatform =>
        FinancialCopilot.Domain.Identity.Telegram.MessengerPlatforms.TryParse(Platform, out var platform)
            ? platform
            : FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Telegram;

    public bool IsBale => MessengerPlatform == FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Bale;

    public bool HasInboundApiCredentials =>
        !string.IsNullOrWhiteSpace(ServiceId) &&
        !string.IsNullOrWhiteSpace(ServiceSecret);

    /// <summary>
    /// Plain HTTP to the API is allowed only without the HTTPS rule and only to <c>localhost</c> or a single-label
    /// compose service name (Feature 202: the Bale gateway runs next to the API and calls <c>http://api:8080/</c>).
    /// </summary>
    private static bool IsInternalHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        (host.Length > 0 && !host.Contains('.') && !host.Contains(':') && Uri.CheckHostName(host) == UriHostNameType.Dns);

    public bool IsValidForStartup()
    {
        var pollingIsValid = !Enabled ||
            !string.IsNullOrWhiteSpace(BotToken) &&
            Uri.TryCreate(PrimaryApiBaseUrl, UriKind.Absolute, out var api) &&
            (api.Scheme == Uri.UriSchemeHttps ||
             (!RequireHttps && api.Scheme == Uri.UriSchemeHttp && IsInternalHost(api.Host))) &&
            !string.IsNullOrWhiteSpace(PrimaryApiKey) &&
            PollIntervalSeconds is >= 0 and <= 30 &&
            LongPollTimeoutSeconds is > 0 and <= 50 &&
            RequestTimeoutSeconds is >= 5 and <= 120 &&
            Limit is > 0 and <= 100 &&
            Path.IsPathFullyQualified(OffsetFilePath) &&
            Path.IsPathFullyQualified(IdempotencyFilePath);
        var inboundCredentialsArePaired =
            string.IsNullOrWhiteSpace(ServiceId) == string.IsNullOrWhiteSpace(ServiceSecret);

        var platformIsValid =
            FinancialCopilot.Domain.Identity.Telegram.MessengerPlatforms.TryParse(Platform, out _) &&
            Uri.TryCreate(BotApiBaseUrl, UriKind.Absolute, out var botApi) &&
            botApi.Scheme == Uri.UriSchemeHttps &&
            BotApiBaseUrl.EndsWith('/');

        return pollingIsValid &&
            platformIsValid &&
            inboundCredentialsArePaired &&
            MaximumClockSkewSeconds is > 0 and <= 600 &&
            RateLimitPermitLimit > 0 &&
            RateLimitWindowSeconds is > 0 and <= 3600 &&
            RateLimitQueueLimit >= 0;
    }
}
