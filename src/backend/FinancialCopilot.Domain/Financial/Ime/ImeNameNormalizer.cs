using System.Text;

namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>
/// Deterministic comparison form of an IME producer name (Feature 140 §5). Two names are the same producer name when
/// their normalized forms are equal: whitespace, Arabic/Persian letter forms, zero-width characters, tatweel and
/// harmless punctuation do not count. Nothing here is fuzzy; source names are never changed.
/// </summary>
public static class ImeNameNormalizer
{
    private static readonly char[] HarmlessPunctuation = ['.', '،', ',', '-', '_', '"', '\'', '«', '»', '/', '\\', ':', '؛', ';'];

    private static readonly string[] LegalFormWords = ["شرکت", "سهامی عام", "سهامی خاص", "سهامی", "عام", "خاص", "شرکت سهامی"];

    /// <summary>Comparison form; empty for a blank name.</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var text = name.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(text.Length);
        foreach (var raw in text)
        {
            var ch = raw switch
            {
                'ي' or 'ى' or 'ئ' => 'ی',
                'ك' => 'ک',
                'ة' => 'ه',
                'أ' or 'إ' or 'ٱ' => 'ا',
                'ؤ' => 'و',
                '‌' or '​' or '‍' or ' ' or '\t' or '\r' or '\n' => ' ',
                _ => raw
            };

            if (ch == 'ـ' || Array.IndexOf(HarmlessPunctuation, ch) >= 0)
            {
                builder.Append(' ');
                continue;
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        return CollapseSpaces(builder.ToString());
    }

    /// <summary>
    /// Keys used only to suggest a company for a producer (Feature 205 FR-5): the whole name, the part outside
    /// parentheses and each part inside them, each without legal-form words such as «شرکت» or «سهامی عام». An
    /// administrator confirms every suggestion; equal keys never map a producer by themselves.
    /// </summary>
    public static IReadOnlySet<string> SuggestionKeys(string? name)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(name))
            return keys;

        var outside = new StringBuilder();
        var inside = new List<string>();
        var current = new StringBuilder();
        var depth = 0;
        foreach (var ch in name)
        {
            if (ch is '(' or '（')
            {
                if (depth == 0) current.Clear();
                depth++;
                continue;
            }

            if (ch is ')' or '）' && depth > 0)
            {
                depth--;
                if (depth == 0) inside.Add(current.ToString());
                continue;
            }

            if (depth > 0) current.Append(ch);
            else outside.Append(ch);
        }

        Add(keys, name.Replace('(', ' ').Replace(')', ' '));
        Add(keys, outside.ToString());
        foreach (var part in inside)
            Add(keys, part);

        return keys;
    }

    private static void Add(HashSet<string> keys, string value)
    {
        var normalized = WithoutLegalForms(Normalize(value));
        if (normalized.Length >= 3)
            keys.Add(normalized);
    }

    private static string WithoutLegalForms(string normalized)
    {
        var padded = $" {normalized} ";
        foreach (var word in LegalFormWords.OrderByDescending(word => word.Length))
            padded = padded.Replace($" {word} ", " ", StringComparison.Ordinal);
        return CollapseSpaces(padded);
    }

    private static string CollapseSpaces(string value)
    {
        var builder = new StringBuilder(value.Length);
        var space = false;
        foreach (var ch in value)
        {
            if (ch == ' ')
            {
                space = builder.Length > 0;
                continue;
            }

            if (space) builder.Append(' ');
            space = false;
            builder.Append(ch);
        }

        return builder.ToString();
    }
}
