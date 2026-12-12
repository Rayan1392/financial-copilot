using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;

/// <summary>
/// Feature 202: validates a Bale Mini App <c>initData</c> string (docs.bale.ai/miniapp, "Validating data").
/// secret_key = HMAC_SHA256(key "WebAppData", bot_token); hash = hex(HMAC_SHA256(secret_key, data_check_string)) where
/// data_check_string is every field except <c>hash</c>, sorted by key, as <c>key=value</c> lines joined by <c>\n</c>.
/// The hash is compared in constant time. Pure: no I/O, no logging of the input or the token.
/// </summary>
public sealed class BaleInitDataValidator(
    IOptions<BaleMiniAppOptions> options,
    TimeProvider timeProvider) : ITelegramInitDataValidator
{
    private const int Sha256HexLength = 64;

    public TelegramInitDataValidation Validate(string? initData)
    {
        if (string.IsNullOrEmpty(initData) || initData.Length > TelegramInitDataValidator.MaximumInitDataLength)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Malformed);
        }

        if (!TelegramInitDataValidator.TryParse(initData, out var fields) ||
            !fields.TryGetValue("hash", out var hashText) ||
            hashText.Length != Sha256HexLength ||
            !hashText.All(Uri.IsHexDigit) ||
            !fields.TryGetValue("auth_date", out var authDateText) ||
            !long.TryParse(authDateText, NumberStyles.None, CultureInfo.InvariantCulture, out var authDateSeconds))
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.Malformed);
        }

        var settings = options.Value;
        if (string.IsNullOrEmpty(settings.BotToken) || !Verify(settings.BotToken, fields, Convert.FromHexString(hashText)))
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

        var user = fields.TryGetValue("user", out var userJson) ? TelegramInitDataValidator.ParseUser(userJson) : null;
        if (user is null)
        {
            return TelegramInitDataValidation.Refused(TelegramInitDataFailure.MissingUser);
        }

        fields.TryGetValue("start_param", out var startParameter);
        return new TelegramInitDataValidation(null, user, authDate, startParameter);
    }

    /// <summary>The hash Bale puts in <c>initData</c> for these fields; also used to build test vectors.</summary>
    internal static byte[] ComputeHash(string botToken, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var dataCheckString = string.Join('\n', fields
            .Where(field => field.Key != "hash")
            .OrderBy(field => field.Key, StringComparer.Ordinal)
            .Select(field => $"{field.Key}={field.Value}"));
        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken));
        return HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));
    }

    private static bool Verify(string botToken, SortedDictionary<string, string> fields, byte[] presentedHash) =>
        CryptographicOperations.FixedTimeEquals(ComputeHash(botToken, fields), presentedHash);
}
