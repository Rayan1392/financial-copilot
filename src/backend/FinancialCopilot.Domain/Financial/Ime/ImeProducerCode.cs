using System.Text.RegularExpressions;

namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>
/// The producer key of an Iran Mercantile Exchange product symbol: the part before the first hyphen
/// (<c>SHPC-PBR1220WWP-00</c> and <c>SHPC-OAVAMB-00</c> both give <c>SHPC</c>). The full symbol names a product, not a
/// producer (Feature 140 §3). Upper-case Latin letters and digits only.
/// </summary>
public sealed partial record ImeProducerCode
{
    public const int MaxLength = 16;

    private ImeProducerCode(string value) => Value = value;

    public string Value { get; }

    /// <summary>The code of <paramref name="symbol"/>, or null when the symbol is empty or has no usable prefix.</summary>
    public static ImeProducerCode? FromSymbol(string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            return null;

        var trimmed = symbol.Trim();
        var hyphen = trimmed.IndexOf('-');
        if (hyphen <= 0)
            return null;

        return Parse(trimmed[..hyphen]);
    }

    /// <summary>A stored or typed code; null when it is not a valid code.</summary>
    public static ImeProducerCode? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim().ToUpperInvariant();
        return normalized.Length <= MaxLength && CodePattern().IsMatch(normalized) ? new ImeProducerCode(normalized) : null;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9]+$")]
    private static partial Regex CodePattern();
}
