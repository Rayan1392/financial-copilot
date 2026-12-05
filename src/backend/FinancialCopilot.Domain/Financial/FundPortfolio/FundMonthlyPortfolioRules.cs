using System.Globalization;
using System.Text;

namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>Feature 179: how one holding moved between the start and the end of the reported month.</summary>
public enum FundHoldingChangeKind
{
    NewEntry,
    FullExit,
    Increase,
    Decrease,
    Unchanged,
    NotHeld
}

/// <summary>
/// Feature 179: the one owner of the month-over-month rules of a fund's monthly portfolio disclosure.
/// Quantities are share counts (or units); amounts are rial.
/// </summary>
public static class FundHoldingChange
{
    public static FundHoldingChangeKind Classify(decimal beginningQuantity, decimal endingQuantity) =>
        (beginningQuantity, endingQuantity) switch
        {
            ( <= 0m, <= 0m) => FundHoldingChangeKind.NotHeld,
            ( <= 0m, > 0m) => FundHoldingChangeKind.NewEntry,
            ( > 0m, <= 0m) => FundHoldingChangeKind.FullExit,
            var (begin, end) when end > begin => FundHoldingChangeKind.Increase,
            var (begin, end) when end < begin => FundHoldingChangeKind.Decrease,
            _ => FundHoldingChangeKind.Unchanged
        };

    /// <summary>
    /// OQ-310 (owner, 2026-12-02): shares received with zero cost are bonus shares of a capital increase,
    /// not a purchase. They do not count in the month's purchases.
    /// </summary>
    public static bool IsBonusShares(decimal purchasedQuantity, decimal purchaseCost) =>
        purchasedQuantity > 0 && purchaseCost == 0;

    /// <summary>
    /// Beginning + capital increase + purchased − sold − ending; zero when the row reconciles. The capital increase is
    /// the report's own column («افزایش سرمایه», change portfolio-accuracy); zero when the report has none.
    /// </summary>
    public static decimal ReconciliationDifference(decimal beginning, decimal purchased, decimal sold, decimal ending, decimal capitalIncrease = 0m) =>
        beginning + capitalIncrease + purchased - sold - ending;

    /// <summary>Change of the share count in percent of the beginning count; null when the fund did not hold it.</summary>
    public static decimal? QuantityChangePercent(decimal beginningQuantity, decimal endingQuantity) =>
        beginningQuantity > 0 ? Math.Round((endingQuantity - beginningQuantity) / beginningQuantity * 100m, 2) : null;
}

/// <summary>
/// Feature 179: a security or fund name as written in a disclosure, with the normalized form used to match it.
/// Normalization: Arabic ي/ى/ك and digits to Persian/ASCII forms, zero-width and directional marks removed,
/// ZWNJ and runs of spaces to one space, spaces around «.» removed, trimmed.
/// </summary>
public sealed record FundSecurityName
{
    private FundSecurityName(string raw, string normalized)
    {
        Raw = raw;
        Normalized = normalized;
    }

    public string Raw { get; }
    public string Normalized { get; }

    public static FundSecurityName Create(string? raw)
    {
        var value = raw?.Trim() ?? string.Empty;
        return new FundSecurityName(value, Normalize(value));
    }

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Normalize(NormalizationForm.FormKC))
        {
            if (character == '‌' || char.IsWhiteSpace(character)) { builder.Append(' '); continue; }
            if (char.GetUnicodeCategory(character) == UnicodeCategory.Format) continue;
            builder.Append(character switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                'ة' => 'ه',
                'أ' or 'إ' => 'ا',
                'ؤ' => 'و',
                >= '۰' and <= '۹' => (char)('0' + character - '۰'),
                >= '٠' and <= '٩' => (char)('0' + character - '٠'),
                _ => character
            });
        }

        var collapsed = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Replace(" .", ".", StringComparison.Ordinal).Replace(". ", ".", StringComparison.Ordinal);
    }

    /// <summary>
    /// BUG-092: the looser key used when the normalized names differ only in spacing or legal form: «البرزدارو» and
    /// «البرز دارو», «شرکت آهن و فولاد ارفع» and «آهن و فولاد ارفع», «گروه مپنا (سهامی عام)» and «گروه مپنا». It drops
    /// parentheses, the word «شرکت», «سهامی» with the «عام» or «خاص» after it, every space, and reads «ئ» as «ی»
    /// («داروئی» = «دارویی»).
    /// </summary>
    public static string CompactKey(string? value)
    {
        var words = Normalize(value).Replace('(', ' ').Replace(')', ' ').Replace('ئ', 'ی')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var builder = new StringBuilder();
        for (var index = 0; index < words.Length; index++)
        {
            if (words[index] == "شرکت") continue;
            if (words[index] == "سهامی" && index + 1 < words.Length && words[index + 1] is "عام" or "خاص")
            {
                index++;
                continue;
            }

            builder.Append(words[index]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// BUG-095: the name without its parenthesized parts, normalized: «ملی صنایع مس ایران (فملی)» → «ملی صنایع مس ایران».
    /// An unclosed «(» drops the rest of the name («داروپخش (هلدینگ» → «داروپخش»). Equal to the normalized name when it
    /// has no parentheses.
    /// </summary>
    public static string BaseName(string? value)
    {
        var name = Normalize(value);
        if (name.IndexOf('(') < 0 && name.IndexOf(')') < 0) return name;
        var builder = new StringBuilder(name.Length);
        var depth = 0;
        foreach (var character in name)
        {
            if (character == '(') { depth++; builder.Append(' '); continue; }
            if (character == ')') { if (depth > 0) depth--; builder.Append(' '); continue; }
            if (depth == 0) builder.Append(character);
        }

        return Normalize(builder.ToString());
    }

    /// <summary>
    /// BUG-095: the text inside each pair of parentheses, normalized, as a report writes a symbol after the company
    /// name: «ملی صنایع مس ایران (فملی)» → [«فملی»]. The text after an unclosed «(» counts too.
    /// </summary>
    public static IReadOnlyList<string> ParenthesizedWords(string? value)
    {
        var name = Normalize(value);
        var words = new List<string>();
        var start = name.IndexOf('(');
        while (start >= 0)
        {
            var end = name.IndexOf(')', start + 1);
            var inner = Normalize(end < 0 ? name[(start + 1)..] : name[(start + 1)..end]);
            if (inner.Length > 0 && !words.Contains(inner, StringComparer.Ordinal)) words.Add(inner);
            if (end < 0) break;
            start = name.IndexOf('(', end + 1);
        }

        return words;
    }

    /// <summary>
    /// Change portfolio-accuracy (BUG-107): a parenthesized «تقدم» or «حق تقدم» marks a rights line written after the
    /// company name: «گلتاش (تقدم)». Such a line is a different instrument from the company's share.
    /// </summary>
    public static bool HasRightsMarker(string? value) =>
        ParenthesizedWords(value).Any(word => word is "تقدم" or "حق تقدم");

    /// <summary>
    /// Change portfolio-accuracy (BUG-107): a parenthesized note that the line is the old, removed symbol of the
    /// security: «بيمه زندگي كاريزما(نمادقدیمی حذف شده)». Such a line is never matched by its base name.
    /// </summary>
    public static bool IsRetiredSymbol(string? value) =>
        ParenthesizedWords(value).Any(word => word.Contains("نماد قدیمی", StringComparison.Ordinal) ||
                                              word.Contains("نمادقدیمی", StringComparison.Ordinal) ||
                                              word.Contains("حذف شده", StringComparison.Ordinal));

    /// <summary>
    /// BUG-095: a market catalog «symbol» made only of digits is a TSETMC instrument code, not a symbol
    /// («17403065366457237» next to «آواپارس»). Such rows are never matched or offered.
    /// </summary>
    public static bool IsCodeSymbol(string? symbol)
    {
        var text = Normalize(symbol);
        return text.Length > 0 && text.All(char.IsAsciiDigit);
    }
}

/// <summary>Feature 179: which section of the monthly disclosure a line was read from.</summary>
public enum FundDisclosureSection
{
    Equity,
    FundUnits,
    FixedIncome
}

/// <summary>Feature 179: the kind of a disclosed line, decided from its section and its name.</summary>
public static class FundInstrumentKindRule
{
    public static FundEquitySecurityType Classify(FundDisclosureSection section, string normalizedName)
    {
        switch (section)
        {
            case FundDisclosureSection.FundUnits:
                return FundEquitySecurityType.InvestmentFundUnit;
            case FundDisclosureSection.FixedIncome:
                return FundEquitySecurityType.FixedIncomeSecurity;
        }

        var name = normalizedName.Trim();
        if (name.StartsWith("اختیار", StringComparison.Ordinal)) return FundEquitySecurityType.Option;
        if (name.StartsWith("شمش", StringComparison.Ordinal) || name.StartsWith("گواهی سپرده", StringComparison.Ordinal) ||
            name.StartsWith("سکه", StringComparison.Ordinal) || name.StartsWith("گواهی سکه", StringComparison.Ordinal))
            return FundEquitySecurityType.CommodityCertificate;
        if (name.StartsWith("ح.", StringComparison.Ordinal) || name.StartsWith("ح ", StringComparison.Ordinal) ||
            name.Contains("حق تقدم", StringComparison.Ordinal) || FundSecurityName.HasRightsMarker(name))
            return FundEquitySecurityType.PreemptiveRight;
        return FundEquitySecurityType.OrdinaryEquity;
    }
}

/// <summary>Feature 179: a name users type for a fund («اهرم», «اطلس»); 1–40 characters, not only digits.</summary>
public sealed record FundAlias
{
    private FundAlias(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? raw, out FundAlias? alias)
    {
        alias = null;
        var normalized = FundSecurityName.Normalize(raw);
        if (normalized.Length is < 1 or > 40 || normalized.All(char.IsAsciiDigit)) return false;
        alias = new FundAlias(normalized);
        return true;
    }
}
