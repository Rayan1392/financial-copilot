using System.Globalization;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;

/// <summary>
/// Feature 200: validates a Telegram Mini App <c>initData</c> string with Telegram's Ed25519 third-party signature.
/// Data-check string = <c>"{botId}:WebAppData\n"</c> + every field except <c>hash</c> and <c>signature</c>, sorted by key,
/// as <c>key=value</c> lines joined by <c>\n</c>, values URL-decoded. Pure: no I/O, no logging of the input.
/// </summary>
public sealed class TelegramInitDataValidator(
    IOptions<TelegramMiniAppOptions> options,
    TimeProvider timeProvider) : ITelegramInitDataValidator
{
    public const int MaximumInitDataLength = 4096;
    private const int Ed25519SignatureSize = 64;

    public TelegramInitDataValidation Validate(string? initData)
    {
        if (string.IsNullOrEmpty(initData) || initData.Length > MaximumInitDataLength)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Malformed);
        }

        if (!TryParse(initData, out var fields) ||
            !fields.TryGetValue("signature", out var signatureText) ||
            !fields.TryGetValue("auth_date", out var authDateText) ||
            !long.TryParse(authDateText, NumberStyles.None, CultureInfo.InvariantCulture, out var authDateSeconds) ||
            !TryDecodeBase64Url(signatureText, out var signature) ||
            signature.Length != Ed25519SignatureSize)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Malformed);
        }

        var settings = options.Value;
        if (!Verify(settings, fields, signature))
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.BadSignature);
        }

        DateTimeOffset authDate;
        try
        {
            authDate = DateTimeOffset.FromUnixTimeSeconds(authDateSeconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Malformed);
        }

        var now = timeProvider.GetUtcNow();
        if (authDate > now.AddSeconds(settings.MaxClockSkewSeconds))
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.FromTheFuture);
        }
        if (authDate < now.AddMinutes(-settings.MaxInitDataAgeMinutes))
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Expired);
        }

        var user = fields.TryGetValue("user", out var userJson) ? ParseUser(userJson) : null;
        if (user is null)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.MissingUser);
        }

        fields.TryGetValue("start_param", out var startParameter);
        return new TelegramInitDataValidation(null, user, authDate, startParameter);
    }

    private static bool Verify(TelegramMiniAppOptions settings, SortedDictionary<string, string> fields, byte[] signature)
    {
        var builder = new StringBuilder();
        builder.Append(settings.BotId.ToString(CultureInfo.InvariantCulture)).Append(":WebAppData");
        foreach (var (key, value) in fields)
        {
            if (key is "hash" or "signature") continue;
            builder.Append('\n').Append(key).Append('=').Append(value);
        }

        var message = Encoding.UTF8.GetBytes(builder.ToString());
        var verifier = new Ed25519Signer();
        verifier.Init(false, new Ed25519PublicKeyParameters(Convert.FromHexString(settings.PublicKeyHex)));
        verifier.BlockUpdate(message, 0, message.Length);
        return verifier.VerifySignature(signature);
    }

    /// <summary>Parses <c>a=b&amp;c=d</c>; a repeated or empty key makes the whole string malformed.</summary>
    internal static bool TryParse(string initData, out SortedDictionary<string, string> fields)
    {
        fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in initData.Split('&'))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0) return false;
            string key, value;
            try
            {
                key = Uri.UnescapeDataString(pair[..separator].Replace('+', ' '));
                value = Uri.UnescapeDataString(pair[(separator + 1)..].Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return false;
            }
            if (key.Length == 0 || !fields.TryAdd(key, value)) return false;
        }
        return fields.Count > 0;
    }

    private static bool TryDecodeBase64Url(string text, out byte[] bytes)
    {
        bytes = [];
        if (text.Length is 0 or > 128) return false;
        var normalized = text.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
        try
        {
            bytes = Convert.FromBase64String(normalized);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    internal static TelegramMiniAppUser? ParseUser(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("id", out var id) ||
                id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt64(out var telegramUserId) ||
                telegramUserId <= 0)
            {
                return null;
            }

            var username = root.TryGetProperty("username", out var name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()
                : null;
            bool? allowsWrite = root.TryGetProperty("allows_write_to_pm", out var allows) &&
                allows.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? allows.GetBoolean()
                : null;
            return new TelegramMiniAppUser(telegramUserId, username, allowsWrite);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
