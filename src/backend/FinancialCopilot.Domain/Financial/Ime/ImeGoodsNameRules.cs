namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>One goods group of a company: the head word and the exact source names (grades) under it.</summary>
public sealed record ImeGoodsGroup(string Key, string Label, IReadOnlyList<string> Names);

/// <summary>
/// Feature 208 A2: a product is found among the company's own IME goods names, never in a global catalogue. Names are
/// compared in <see cref="ImeNameNormalizer"/> form. Grades of one product share the head word («شمش فولادی 5SP»,
/// «شمش فولادی 3SP» → «شمش»), so a question about «شمش» gets every grade and each grade can still be asked alone.
/// </summary>
public static class ImeGoodsNameRules
{
    /// <summary>
    /// Feature 214: generic first words that name no product alone («پلی اتیلن» and «پلی پروپیلن» are two products, so are
    /// «اسید سولفوریک» and «اسید نیتریک»); their head word is the first two words.
    /// </summary>
    private static readonly HashSet<string> PrefixWords = new(StringComparer.Ordinal) { "پلی", "اسید", "کود", "مواد", "گاز" };

    public static string KeyOf(string goodsName)
    {
        var words = ImeNameNormalizer.Normalize(goodsName).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return string.Empty;
        return words.Length > 1 && PrefixWords.Contains(words[0]) ? $"{words[0]} {words[1]}" : words[0];
    }

    /// <summary>
    /// The company's goods names grouped by head word; a group of one name is labelled by that name, a larger group by the
    /// words all its names share («پلی اتیلن سنگین CRP100B», «پلی اتیلن سنگین BL3» → «پلی اتیلن سنگین»).
    /// </summary>
    public static IReadOnlyList<ImeGoodsGroup> Groups(IEnumerable<string> goodsNames) => goodsNames
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Distinct(StringComparer.Ordinal)
        .GroupBy(KeyOf, StringComparer.Ordinal)
        .Where(group => group.Key.Length > 0)
        .Select(group =>
        {
            var names = group.OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal).ToList();
            return new ImeGoodsGroup(group.Key, names.Count == 1 ? names[0] : SharedWords(group.Key, names), names);
        })
        .OrderBy(group => group.Key, StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// The goods names the user's product text names, or empty. Order: every name whose head word is the text («گندله» →
    /// all گندله grades); else one exact name («گندله اکسیدی»); else names that contain the text or are contained in it; else the
    /// names sharing the most words with it.
    /// </summary>
    public static IReadOnlyList<string> Match(string? productText, IReadOnlyCollection<string> goodsNames)
    {
        var text = ImeNameNormalizer.Normalize(productText);
        if (text.Length < 2 || goodsNames.Count == 0) return [];

        var normalized = goodsNames.Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Form: ImeNameNormalizer.Normalize(name)))
            .Where(item => item.Form.Length > 0)
            .ToList();

        var byHead = normalized.Where(item => KeyOf(item.Name) == text).Select(item => item.Name).ToList();
        if (byHead.Count > 0) return Sorted(byHead);

        var exact = normalized.Where(item => item.Form == text).Select(item => item.Name).ToList();
        if (exact.Count > 0) return exact;

        var contains = normalized
            .Where(item => item.Form.Contains(text, StringComparison.Ordinal) || text.Contains(item.Form, StringComparison.Ordinal))
            .Select(item => item.Name)
            .ToList();
        if (contains.Count > 0) return Sorted(contains);

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 2).ToHashSet(StringComparer.Ordinal);
        var scored = normalized
            .Select(item => (item.Name, Score: item.Form.Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(words.Contains)))
            .Where(item => item.Score > 0)
            .ToList();
        if (scored.Count == 0) return [];
        var best = scored.Max(item => item.Score);
        return Sorted(scored.Where(item => item.Score == best).Select(item => item.Name));
    }

    private static string SharedWords(string key, IReadOnlyList<string> names)
    {
        var split = names.Select(name => ImeNameNormalizer.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var shared = 0;
        while (split.All(words => words.Length > shared) && split.All(words => words[shared] == split[0][shared])) shared++;
        var label = string.Join(' ', split[0].Take(shared));
        return label.Length >= key.Length ? label : key;
    }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> names) =>
        names.OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal).ToList();
}
