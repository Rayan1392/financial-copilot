using System.Text;
using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>How well a holder's name matches a typed name; lower is better (change 182 «holder-holdings», requirement 7).</summary>
public enum HolderMatchRank
{
    SameName = 0,
    StartsWith = 1,
    ContainsWhole = 2,
    ContainsAllWords = 3
}

/// <summary>
/// Change 182 «holder-holdings» requirements 4–7 (OQ-357): a holder's name as a user types it, whole or in part. The
/// stored key (<see cref="ShareholderName.Key"/>) has no spaces, so «توسعه و نوسازی» and TSETMC's «توسعه ونوسازی» are the
/// same; this query also folds letters the key keeps apart («آ/ا», «ة/ه», «ؤ/و», «ئ/ی», digits). A holder matches when
/// every typed word is contained in its folded key, in any order.
/// </summary>
public sealed class HolderNameQuery
{
    /// <summary>Fewer letters than this in the whole text match too many holders to be useful.</summary>
    public const int MinimumLetters = 3;

    private HolderNameQuery(string text, string whole, IReadOnlyList<string> words) => (Text, Whole, Words) = (text, whole, words);

    /// <summary>The typed text, trimmed, with single spaces.</summary>
    public string Text { get; }

    /// <summary>The folded text without spaces.</summary>
    public string Whole { get; }

    /// <summary>The folded words, each of two letters or more.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>Null when the text has fewer than <see cref="MinimumLetters"/> letters or digits after folding.</summary>
    public static HolderNameQuery? Create(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Replace('‌', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var words = parts.Select(Fold).Where(word => word.Length >= 2).Distinct(StringComparer.Ordinal).ToArray();
        var whole = Fold(string.Concat(parts));
        if (words.Length == 0 || whole.Length < MinimumLetters) return null;
        return new HolderNameQuery(string.Join(' ', parts), whole, words);
    }

    /// <summary>The rank of a stored key, or null when some typed word is not in it.</summary>
    public HolderMatchRank? Rank(string storedKey)
    {
        var key = Fold(storedKey);
        if (key.Length == 0) return null;
        if (key == Whole) return HolderMatchRank.SameName;
        if (key.StartsWith(Whole, StringComparison.Ordinal)) return HolderMatchRank.StartsWith;
        if (key.Contains(Whole, StringComparison.Ordinal)) return HolderMatchRank.ContainsWhole;
        return Words.All(word => key.Contains(word, StringComparison.Ordinal)) ? HolderMatchRank.ContainsAllWords : null;
    }

    /// <summary>
    /// <see cref="PersianSymbolNormalizer.Normalize"/> (no spaces, punctuation or invisible marks; «ي/ك» → «ی/ک»), then
    /// «آ/أ/إ» → «ا», «ة» → «ه», «ؤ» → «و», «ئ» → «ی», Persian and Arabic-Indic digits → Latin, «ـ» and diacritics removed.
    /// </summary>
    public static string Fold(string? text)
    {
        var normalized = PersianSymbolNormalizer.Normalize(text);
        var result = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            switch (ch)
            {
                case 'آ' or 'أ' or 'إ' or 'ٱ': result.Append('ا'); break;
                case 'ة': result.Append('ه'); break;
                case 'ؤ': result.Append('و'); break;
                case 'ئ': result.Append('ی'); break;
                case 'ـ': break;
                case >= '۰' and <= '۹': result.Append((char)('0' + (ch - '۰'))); break;
                case >= '٠' and <= '٩': result.Append((char)('0' + (ch - '٠'))); break;
                case >= 'ً' and <= 'ٰ': break; // tashkil
                default: result.Append(char.ToLowerInvariant(ch)); break;
            }
        }

        return result.ToString();
    }
}
