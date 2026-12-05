namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>What a row of a disclosure table is, by the text in its name column.</summary>
public enum FundDisclosureRowKind
{
    /// <summary>A holding: a security, deposit or other item of the portfolio.</summary>
    Item,

    /// <summary>The section total («جمع», «جمع کل»): it closes the table.</summary>
    Total,

    /// <summary>A page carry-over line of a printed table («نقل به صفحه بعد», «نقل از صفحه قبل»): skipped, the table goes on.</summary>
    CarryOver,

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
    private static readonly string[] CarryOverPrefixes = ["نقلبهصفحه", "نقلازصفحه", "انتقالبهصفحه", "انتقالازصفحه"];
    private static readonly string[] PlaceholderLabels = ["ندارد", "واحدهایصندوق", "واحدهاصندوق"];

    public static FundDisclosureRowKind Classify(string? name)
    {
        var compact = FundSecurityName.Normalize(name).Replace(" ", string.Empty, StringComparison.Ordinal).Trim('-', '–', '_', '.', ':');
        if (compact.Length == 0) return FundDisclosureRowKind.Placeholder;
        if (compact.StartsWith("جمع", StringComparison.Ordinal)) return FundDisclosureRowKind.Total;
        if (CarryOverPrefixes.Any(prefix => compact.StartsWith(prefix, StringComparison.Ordinal))) return FundDisclosureRowKind.CarryOver;
        if (PlaceholderLabels.Contains(compact, StringComparer.Ordinal)) return FundDisclosureRowKind.Placeholder;
        return FundDisclosureRowKind.Item;
    }
}
