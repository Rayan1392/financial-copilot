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
    public static string KeyOf(string goodsName)
    {
        var normalized = ImeNameNormalizer.Normalize(goodsName);
        var space = normalized.IndexOf(' ');
        return space < 0 ? normalized : normalized[..space];
    }

    /// <summary>The company's goods names grouped by head word; the label is the shortest name of the group.</summary>
    public static IReadOnlyList<ImeGoodsGroup> Groups(IEnumerable<string> goodsNames) => goodsNames
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Distinct(StringComparer.Ordinal)
        .GroupBy(KeyOf, StringComparer.Ordinal)
        .Where(group => group.Key.Length > 0)
        .Select(group =>
        {
            var names = group.OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal).ToList();
            return new ImeGoodsGroup(group.Key, group.Count() == 1 ? names[0] : group.Key, names);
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

    private static IReadOnlyList<string> Sorted(IEnumerable<string> names) =>
        names.OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal).ToList();
}
