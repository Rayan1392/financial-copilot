using System.Globalization;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace FinancialCopilot.UnitTests.TelegramMiniApp;

/// <summary>Builds initData the way Telegram does, signed with a test Ed25519 key (Feature 200 tests).</summary>
internal static class TelegramInitDataTestSigner
{
    public static readonly Ed25519PrivateKeyParameters PrivateKey = new(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
    public static string PublicKeyHex => Convert.ToHexString(PrivateKey.GeneratePublicKey().GetEncoded()).ToLowerInvariant();
    public const long BotId = 8405781191;

    public static string Build(
        DateTimeOffset authDate,
        long userId = 4242,
        string? startParameter = null,
        long botId = BotId,
        Action<SortedDictionary<string, string>>? tamperAfterSigning = null,
        Ed25519PrivateKeyParameters? key = null)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ["chat_instance"] = "-123456789",
            ["chat_type"] = "sender",
            ["query_id"] = "AAE-test",
            ["user"] = $"{{\"id\":{userId},\"first_name\":\"کاربر\",\"username\":\"sapio_user\",\"language_code\":\"fa\",\"allows_write_to_pm\":true}}"
        };
        if (startParameter is not null) fields["start_param"] = startParameter;

        var dataCheck = new StringBuilder($"{botId}:WebAppData");
        foreach (var (name, value) in fields) dataCheck.Append('\n').Append(name).Append('=').Append(value);
        var message = Encoding.UTF8.GetBytes(dataCheck.ToString());
        var signer = new Ed25519Signer();
        signer.Init(true, key ?? PrivateKey);
        signer.BlockUpdate(message, 0, message.Length);
        var signature = Convert.ToBase64String(signer.GenerateSignature()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        tamperAfterSigning?.Invoke(fields);
        fields["signature"] = signature;
        fields["hash"] = new string('a', 64);
        return string.Join('&', fields.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }
}
