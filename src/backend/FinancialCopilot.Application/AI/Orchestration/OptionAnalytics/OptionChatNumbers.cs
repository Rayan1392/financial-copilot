using System.Globalization;
using System.Text.RegularExpressions;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Numbers in option chat questions, shared by the screen (Feature 172) and hedge (Feature 188) rules: Persian and
/// Arabic digits, thousands separators, a decimal point kept as «point» through tokenization, and the scale words
/// («هزار»، «میلیون»، «میلیارد»).
/// </summary>
internal static class OptionChatNumbers
{
    private static readonly Regex DecimalPoint = new(@"(\d)[\.٫/](\d)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Thousands = new(@"(\d)[,٬](\d{3})", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static readonly IReadOnlyDictionary<string, decimal> Multipliers = new Dictionary<string, decimal>(StringComparer.Ordinal)
    {
        ["هزار"] = 1_000m, ["میلیون"] = 1_000_000m, ["میلیارد"] = 1_000_000_000m,
        ["thousand"] = 1_000m, ["million"] = 1_000_000m, ["billion"] = 1_000_000_000m
    };

    /// <summary>ASCII digits, separators removed, «1.5» as «1point5», «٪»/«%» as « درصد ».</summary>
    public static string Prepare(string message) =>
        DecimalPoint.Replace(Thousands.Replace(Thousands.Replace(AsciiDigits(message), "$1$2"), "$1$2"), "$1point$2")
            .Replace("٪", " درصد ", StringComparison.Ordinal)
            .Replace("%", " درصد ", StringComparison.Ordinal);

    /// <summary>A token written as a number («1875000»، «1point5»), or null.</summary>
    public static decimal? Number(string token)
    {
        if (token.Length == 0 || !char.IsAsciiDigit(token[0])) return null;
        var text = token.Replace("point", ".", StringComparison.Ordinal);
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public static string AsciiDigits(string text) => string.Concat(text.Select(character => character switch
    {
        >= '۰' and <= '۹' => (char)('0' + character - '۰'),
        >= '٠' and <= '٩' => (char)('0' + character - '٠'),
        _ => character
    }));
}
