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

    /// <summary>Beginning + purchased − sold − ending; zero when the row reconciles.</summary>
    public static decimal ReconciliationDifference(decimal beginning, decimal purchased, decimal sold, decimal ending) =>
        beginning + purchased - sold - ending;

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
            name.Contains("حق تقدم", StringComparison.Ordinal))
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
