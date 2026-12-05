using System.Text.RegularExpressions;

namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>
/// A security name without the words that only say how the report lists it; whether it is a rights name; and whether the
/// report says the symbol was retired («نماد قدیمی حذف شده»), which changes the identity and is never matched by name.
/// </summary>
public sealed record FundCleanName(string Name, bool IsRights, bool IsRetiredSymbol = false);

/// <summary>
/// Change «unresolved-backfill» (2026-12-05): the knowledge of how a disclosure decorates a security name, and of what a
/// fund-unit or bond name looks like. Used by the import's matching rules and by the backfill of stored lines.
/// </summary>
public static partial class FundSecurityNameRules
{
    /// <summary>The kind words of bonds, as written in reports and in the catalog.</summary>
    public static readonly IReadOnlyList<string> BondKindWords = ["مرابحه", "اجاره", "صکوک", "اسناد خزانه", "گواهی اعتبار مولد", "گام بانک"];

    private const string FundWord = "صندوق";

    /// <summary>
    /// The normalized name without «(خروج)», «(ورود)», a trailing «واحد/واحدهای عادی/ممتاز» (with or without «-» or
    /// parentheses), the rights markers (a leading «ح.» or «حق تقدم», «(تقدم)», «(حق تقدم)») and a retired-symbol note
    /// («(نماد قدیمی حذف شده)»): «صندوق اهرمی موج-واحدهای عادی» → «صندوق اهرمی موج», «ح. فولاد مبارکه» and
    /// «گلتاش (تقدم)» → rights names «فولاد مبارکه», «گلتاش».
    /// </summary>
    public static FundCleanName Clean(string? value)
    {
        var name = FundSecurityName.Normalize(value);
        var rights = RightsPrefix().IsMatch(name) || RightsMarker().IsMatch(name);
        name = RightsMarker().Replace(RightsPrefix().Replace(name, string.Empty), " ");
        var retired = RetiredMarker().IsMatch(name);
        name = RetiredMarker().Replace(name, " ");
        name = Movement().Replace(name, " ");
        name = FundSecurityName.Normalize(UnitClass().Replace(FundSecurityName.Normalize(name), string.Empty));
        name = name.Trim(' ', '-', '–', '_');
        return new FundCleanName(FundSecurityName.Normalize(name), rights, retired);
    }

    /// <summary>A name the report lists as a fund unit: it starts with «صندوق» or contains «واحد».</summary>
    public static bool LooksLikeFundUnit(string? value)
    {
        var name = FundSecurityName.Normalize(value);
        return name.StartsWith(FundWord, StringComparison.Ordinal) || name.Contains("واحد", StringComparison.Ordinal);
    }

    /// <summary>The name without a leading «صندوق», or the name itself.</summary>
    public static string WithoutFundWord(string normalizedName) =>
        normalizedName.StartsWith(FundWord + " ", StringComparison.Ordinal) ? normalizedName[(FundWord.Length + 1)..] : normalizedName;

    /// <summary>The bond kind words the name contains (compared without spaces); empty when it is not a bond name.</summary>
    public static IReadOnlyList<string> BondKinds(string? value)
    {
        var compact = FundSecurityName.Normalize(value).Replace(" ", string.Empty, StringComparison.Ordinal);
        return BondKindWords.Where(word => compact.Contains(word.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal)).ToArray();
    }

    /// <summary>
    /// The numbers of a name (series number, maturity date), each without leading zeros. A date «1404/11/18» and an
    /// eight-digit «14041118» are read as the catalog's «041118» (YYMMDD).
    /// </summary>
    public static IReadOnlyList<string> Numbers(string? value)
    {
        var name = FundSecurityName.Normalize(value);
        name = SlashDate().Replace(name, match =>
        {
            var year = match.Groups[1].Value;
            return " " + year[^2..] + match.Groups[2].Value.PadLeft(2, '0') + match.Groups[3].Value.PadLeft(2, '0') + " ";
        });
        return Digits().Matches(name)
            .Select(match => match.Value.Length == 8 && match.Value.StartsWith("14", StringComparison.Ordinal) ? match.Value[2..] : match.Value)
            .Select(number => number.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The words of a name, split at spaces, dashes and parentheses.</summary>
    public static IReadOnlyList<string> Words(string? value) =>
        FundSecurityName.Normalize(value).Split([' ', '-', '–', '_', '(', ')', '/', '،', ','], StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex(@"^ح\s*\.\s*")]
    private static partial Regex RightsPrefix();

    [GeneratedRegex(@"^حق\s*تقدم\s*|\(\s*(?:حق\s*)?تقدم\s*\)")]
    private static partial Regex RightsMarker();

    [GeneratedRegex(@"\([^)]*(?:نماد\s*قدیمی|حذف\s*شده)[^)]*\)?")]
    private static partial Regex RetiredMarker();

    [GeneratedRegex(@"\(\s*(?:خروج|ورود)\s*\)")]
    private static partial Regex Movement();

    [GeneratedRegex(@"[-–_]?\s*\(?\s*واحد\s*(?:های|ها)?\s*(?:عادی|ممتاز)\s*\)?\s*$")]
    private static partial Regex UnitClass();

    [GeneratedRegex(@"(\d{2,4})/(\d{1,2})/(\d{1,2})")]
    private static partial Regex SlashDate();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
