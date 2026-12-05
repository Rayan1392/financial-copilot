namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>What a row of a disclosure table is, by the text in its name column.</summary>
public enum FundDisclosureRowKind
{
    /// <summary>A holding: a security, deposit or other item of the portfolio.</summary>
    Item,

    /// <summary>The section total («جمع», «جمع کل»): it closes the table.</summary>
    Total,

    /// <summary>
    /// The running total carried out to the next page («جمع نقل به صفحه بعد», «نقل به صفحه بعد»): not a holding and not
    /// the end of the table; BUG-110 checks it against the sum of the lines read so far.
    /// </summary>
    CarryOut,

    /// <summary>
    /// The running total carried in from the previous page («جمع نقل از صفحه قبل»), usually the first row of a
    /// continuation sheet: not a holding; BUG-110 checks it against the sum of the earlier pages.
    /// </summary>
    CarryIn,

    /// <summary>A row that holds no item («ندارد», a «واحدهای صندوق» subheading): skipped, the table goes on.</summary>
    Placeholder
}

/// <summary>
/// BUG-109 (2026-12-05): «جمع», «نقل به صفحه بعد», «ندارد» and «واحدهای صندوق» were stored as holdings. The label is
/// judged on the normalized text, so a leading direction mark (common in Codal workbooks) or Arabic letters do not
/// hide a total row.
/// </summary>
public static class FundDisclosureRowLabel
{
    // BUG-110: «جمع نقل از صفحه قبل» starts with «جمع» too, so the carry words are tested first, with or without «جمع».
    private static readonly string[] CarryOutPrefixes = ["نقلبهصفحه", "انتقالبهصفحه", "نقلبهبرگ", "انتقالبهبرگ"];
    private static readonly string[] CarryInPrefixes = ["نقلازصفحه", "انتقالازصفحه", "نقلازبرگ", "انتقالازبرگ"];
    private static readonly string[] PlaceholderLabels = ["ندارد", "واحدهایصندوق", "واحدهاصندوق"];

    public static FundDisclosureRowKind Classify(string? name)
    {
        var compact = FundSecurityName.Normalize(name).Replace(" ", string.Empty, StringComparison.Ordinal).Trim('-', '–', '_', '.', ':');
        if (compact.Length == 0) return FundDisclosureRowKind.Placeholder;
        var carry = compact.StartsWith("جمع", StringComparison.Ordinal) ? compact["جمع".Length..] : compact;
        if (CarryInPrefixes.Any(prefix => carry.StartsWith(prefix, StringComparison.Ordinal))) return FundDisclosureRowKind.CarryIn;
        if (CarryOutPrefixes.Any(prefix => carry.StartsWith(prefix, StringComparison.Ordinal))) return FundDisclosureRowKind.CarryOut;
        if (compact.StartsWith("جمع", StringComparison.Ordinal)) return FundDisclosureRowKind.Total;
        if (PlaceholderLabels.Contains(compact, StringComparer.Ordinal)) return FundDisclosureRowKind.Placeholder;
        return FundDisclosureRowKind.Item;
    }
}
