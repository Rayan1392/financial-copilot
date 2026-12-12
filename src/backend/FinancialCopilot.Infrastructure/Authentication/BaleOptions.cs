namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Feature 202: settings of the Sapio bot on the Bale messenger. Off by default; while off every
/// <c>api/v1/bale/...</c> route answers 404 and no Bale service is used.
/// </summary>
public sealed class BaleOptions
{
    public const string SectionName = "Bale";

    public bool Enabled { get; set; }
    public BaleAccountLinkingOptions AccountLinking { get; set; } = new();
    public BaleMembershipOptions Membership { get; set; } = new();
    /// <summary>The Bale gateway container; the same signed gateway contract as Telegram's, inside the Iran host.</summary>
    public TelegramGatewayOptions Gateway { get; set; } = new();

    public bool IsValid()
    {
        if (!Enabled) return true;
        if (string.IsNullOrWhiteSpace(AccountLinking.BotUsername) ||
            AccountLinking.TokenLifetimeMinutes is < 1 or > 60)
        {
            return false;
        }

        return !Gateway.Enabled || IsValidGateway(Gateway);
    }

    /// <summary>The Bale gateway runs beside the API, so plain HTTP is allowed to a single-label (compose) host.</summary>
    private static bool IsValidGateway(TelegramGatewayOptions gateway) =>
        Uri.TryCreate(gateway.BaseUrl, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps ||
         uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || !uri.Host.Contains('.', StringComparison.Ordinal))) &&
        !string.IsNullOrWhiteSpace(gateway.ServiceId) &&
        !string.IsNullOrWhiteSpace(gateway.ServiceSecret) &&
        gateway.RequestTimeoutSeconds is > 0 and <= 120;
}

public sealed class BaleAccountLinkingOptions
{
    /// <summary>Public bot username on Bale (https://ble.ir/&lt;name&gt;).</summary>
    public string BotUsername { get; set; } = "SapioBot";
    /// <summary>
    /// Bale does not document the <c>?start=</c> payload; until the rollout probe shows it arrives, the web page shows
    /// the short code to send to the bot and the button only opens the bot.
    /// </summary>
    public bool DeepLinkEnabled { get; set; }
    public int TokenLifetimeMinutes { get; set; } = 10;
}

public sealed class BaleMembershipOptions
{
    /// <summary>Sapio's Bale channel (@username or numeric id); empty = no channel gift on Bale.</summary>
    public string RequiredChannelId { get; set; } = string.Empty;
}
