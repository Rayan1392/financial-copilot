using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Builds Bale-style initData, signed independently of the production validator (docs.bale.ai/miniapp).</summary>
internal static class BaleInitDataTestSigner
{
    public const string BotToken = "1234567:bale-test-token";

    public static string Build(
        DateTimeOffset authDate,
        long userId = 4242,
        string? startParameter = null,
        Action<SortedDictionary<string, string>>? tamperAfterSigning = null,
        string botToken = BotToken,
        bool includeUser = true)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ["query_id"] = "AAbale",
        };
        if (includeUser)
        {
            fields["user"] = $"{{\"id\":{userId},\"first_name\":\"کامران\",\"username\":\"sapio_bale\"}}";
        }
        if (startParameter is not null)
        {
            fields["start_param"] = startParameter;
        }

        var dataCheckString = string.Join('\n', fields.Select(field => $"{field.Key}={field.Value}"));
        using var secretHmac = new HMACSHA256(Encoding.UTF8.GetBytes("WebAppData"));
        var secret = secretHmac.ComputeHash(Encoding.UTF8.GetBytes(botToken));
        using var hmac = new HMACSHA256(secret);
        fields["hash"] = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();

        tamperAfterSigning?.Invoke(fields);
        return string.Join('&', fields.Select(field => $"{Uri.EscapeDataString(field.Key)}={Uri.EscapeDataString(field.Value)}"));
    }
}
