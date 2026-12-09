using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>
/// The evidence rule (Feature 196 design §5): every text the model returns must be written in the message or in the
/// previous frame it was given. Comparison is on normalized text (Persian/Arabic letters and digits unified, zero-width
/// joiners and punctuation as spaces, «%» as «درصد», case folded), so «یک‌میلیارد» and «یک میلیارد» match; nothing else is fuzzy.
/// </summary>
public static class IntentEvidence
{
    private static readonly System.Text.RegularExpressions.Regex ThousandsSeparator = new(
        @"([\d۰-۹٠-٩])[,٬']([\d۰-۹٠-٩]{3})", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        // BUG-142: the general normalization drops «%»/«٪», so «۱۵٪ رشد» lost its percentage; it is the word «درصد» here.
        var percentAsWord = text.Replace("٪", " درصد ", StringComparison.Ordinal).Replace("%", " درصد ", StringComparison.Ordinal);
        var unified = new string(ThousandsSeparator.Replace(percentAsWord, "$1$2").Select(character => character switch
        {
            '٫' => ' ',
            '؟' or '?' or '،' or ',' or '.' or '!' or '«' or '»' or ':' or '؛' or ';' or '(' or ')' or '"' or '\'' => ' ',
            'ۀ' => 'ه',
            'ٔ' => ' ',
            'أ' or 'إ' => 'ا',
            _ => character
        }).ToArray());
        return QueryNormalization.Normalize(unified).ToLowerInvariant();
    }

    /// <summary>True when <paramref name="span"/> (normalized) is part of one of the sources (normalized).</summary>
    public static bool IsGrounded(string? span, params string?[] sources)
    {
        var needle = Normalize(span);
        if (needle.Length == 0)
            return false;
        foreach (var source in sources)
        {
            var haystack = Normalize(source);
            if (haystack.Length > 0 && haystack.Contains(needle, StringComparison.Ordinal))
                return true;
            // «یک‌میلیارد» vs «یک میلیارد»: compare once more without spaces.
            if (haystack.Length > 0 &&
                haystack.Replace(" ", string.Empty, StringComparison.Ordinal)
                    .Contains(needle.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
