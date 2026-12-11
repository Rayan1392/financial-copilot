namespace FinancialCopilot.Domain.Identity.Telegram;

/// <summary>
/// Feature 202: the code a user sends to the Bale bot to link it to a Sapio account. Typed by hand, so it is short,
/// case-insensitive and avoids look-alike characters (no 0/O, 1/I); it always mixes letters and digits so an ordinary
/// word or number is never read as a code.
/// </summary>
public static class BaleLinkCode
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int Length = 8;

    public static bool TryNormalize(string? value, out string code)
    {
        code = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var candidate = value.Trim().ToUpperInvariant();
        if (candidate.Length != Length ||
            !candidate.All(character => Alphabet.Contains(character, StringComparison.Ordinal)) ||
            !candidate.Any(char.IsDigit) ||
            !candidate.Any(char.IsLetter))
        {
            return false;
        }

        code = candidate;
        return true;
    }

    /// <summary>Accepts the code bare or as the <c>link_</c> start payload.</summary>
    public static bool TryParseStartParameter(string? value, out string code)
    {
        var trimmed = value?.Trim();
        if (trimmed is not null && trimmed.StartsWith("link_", StringComparison.Ordinal)) trimmed = trimmed[5..];
        return TryNormalize(trimmed, out code);
    }
}
