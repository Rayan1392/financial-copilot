namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>
/// BUG-114 (2026-12-06): how a fund-unit name reads once the words that only frame it are gone. Reports and TSETMC write
/// one fund in many ways: «صندوق سرمایه گذاری اهرمی کاریزما -عادی», «صندوق س.اهرمی کاریزما-واحد عادی» and the catalog's
/// «صندوق س سهامي كاريزما- اهرمي» all have the core {اهرمی, کاریزما}. The core is a set of words, so word order does not
/// matter.
/// </summary>
public static class FundUnitName
{
    private static readonly char[] Separators = [' ', '-', '–', '_', '.', '(', ')', '/', '،', ','];

    /// <summary>Words that only frame a fund name: «صندوق», «سرمایه گذاری» and its abbreviation «س», «مشترک», «سهامی», «واحد».</summary>
    private static readonly HashSet<string> FramingWords = new(StringComparer.Ordinal)
    {
        "صندوق", "س", "سرمایه", "گذاری", "سرمایهگذاری", "مشترک", "سهامی", "واحد", "واحدهای", "واحدها"
    };

    /// <summary>A unit-class tail: «عادی», «واحد/واحدهای عادی (صندوق)».</summary>
    private static readonly HashSet<string> UnitClassTail = new(StringComparer.Ordinal)
    {
        "عادی", "صندوق", "واحد", "واحدهای", "واحدها", "های", "ها"
    };

    /// <summary>TSETMC's one-letter fund-type tail: «-س» سهامی, «-م» مختلط, «-ب» بخشی, «-د» درآمد ثابت.</summary>
    private static readonly HashSet<string> TypeTail = new(StringComparer.Ordinal) { "س", "م", "ب", "د" };

    private const string PreferredWord = "ممتاز";

    /// <summary>The core word set of a fund-unit name; empty when nothing but framing words is left.</summary>
    public static IReadOnlySet<string> Core(string? name)
    {
        var words = Words(name);
        var end = words.Count;
        while (end > 0 && (UnitClassTail.Contains(words[end - 1]) || TypeTail.Contains(words[end - 1]))) end--;
        return words.Take(end).Where(word => !FramingWords.Contains(word)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The core as one comparable key (its words sorted and joined by a space); empty when the core is empty.
    /// </summary>
    public static string CoreKey(string? name) => string.Join(' ', Core(name).Order(StringComparer.Ordinal));

    /// <summary>
    /// OQ-396 (a): a «ممتاز» (preferred, not traded) unit line, e.g. «صندوق اهرمی موج - واحدهای ممتاز». It is never matched
    /// to the fund's traded unit.
    /// </summary>
    public static bool IsPreferredUnit(string? name) => Words(name).Contains(PreferredWord);

    private static IReadOnlyList<string> Words(string? name) =>
        FundSecurityName.Normalize(name).Split(Separators, StringSplitOptions.RemoveEmptyEntries);
}
