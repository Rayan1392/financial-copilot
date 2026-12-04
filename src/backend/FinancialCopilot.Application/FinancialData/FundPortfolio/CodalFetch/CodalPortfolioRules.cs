using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

/// <summary>Jalali helpers for Codal dates («۱۴۰۵/۰۹/۰۲ ۱۴:۵۹:۱۷», «1405/08/30»).</summary>
public static class CodalJalali
{
    private static readonly PersianCalendar Calendar = new();
    private static readonly Regex DatePattern = new(@"(?<y>1[34]\d\d)/(?<m>\d{1,2})/(?<d>\d{1,2})", RegexOptions.CultureInvariant);

    public static int MonthKey(int year, int month) => year * 12 + (month - 1);

    public static int MonthKey(DateTimeOffset instant)
    {
        // Codal dates are Tehran dates (UTC+03:30).
        var tehran = instant.ToOffset(TimeSpan.FromMinutes(210)).DateTime;
        return MonthKey(Calendar.GetYear(tehran), Calendar.GetMonth(tehran));
    }

    /// <summary>The first Jalali date (yyyy/mm/dd, Latin digits) in the text, after normalizing Persian digits.</summary>
    public static bool TryFindDate(string? text, out int year, out int month, out int day)
    {
        year = month = day = 0;
        var match = DatePattern.Match(FundSecurityName.Normalize(text));
        if (!match.Success) return false;
        year = int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture);
        month = int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture);
        day = int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture);
        return month is >= 1 and <= 12 && day is >= 1 and <= 31;
    }

    public static string Format(int year, int month, int day) =>
        string.Create(CultureInfo.InvariantCulture, $"{year:0000}/{month:00}/{day:00}");
}

/// <summary>
/// Change 179 «codal-fetch»: a portfolio letter is recognised by its title, because Codal gives these letters no letter code:
/// «صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به  ۱۴۰۵/۰۸/۳۰», with «(اصلاحیه)» on a correction.
/// </summary>
public static class CodalPortfolioTitle
{
    private static readonly Regex PeriodEnd = new(@"منتهی\s*به\s*(?<date>1[34]\d\d/\d{1,2}/\d{1,2})", RegexOptions.CultureInvariant);

    public static bool TryParse(string? title, out string periodEndJalali, out bool isCorrection)
    {
        periodEndJalali = string.Empty;
        isCorrection = false;
        var text = FundSecurityName.Normalize(title);
        if (!(text.Contains("صورت وضعیت", StringComparison.Ordinal) &&
              (text.Contains("پورتفو", StringComparison.Ordinal) || text.Contains("پرتفو", StringComparison.Ordinal))))
            return false;
        var match = PeriodEnd.Match(text);
        if (!match.Success || !CodalJalali.TryFindDate(match.Groups["date"].Value, out var year, out var month, out var day))
            return false;
        periodEndJalali = CodalJalali.Format(year, month, day);
        isCorrection = text.Contains("اصلاحیه", StringComparison.Ordinal);
        return true;
    }
}

public enum CodalFundResolution
{
    Resolved,
    /// <summary>The description names a symbol, but no registered fund has it.</summary>
    NotRegistered,
    /// <summary>Nothing names the fund (several workbooks, no symbol in the description), or several funds fit.</summary>
    NotDetected
}

public sealed record CodalFundMatch(CodalFundResolution Resolution, FundIdentity? Fund, string? NamedSymbol);

/// <summary>
/// Change 179 «codal-fetch»: which fund a workbook of a Codal letter belongs to. Umbrella («بخشی») funds publish one letter
/// with one workbook per sub-fund, and the sub-fund's symbol is only in the attachment description («… - نماد سورنافود»,
/// «…(نقرابي)»). Order: the symbol in the description; else, for a letter with a single workbook, the letter's Codal symbol.
/// The fund is never taken from the report name (BUG-100).
/// </summary>
public static class CodalAttachmentFundResolver
{
    private static readonly Regex SymbolAfterWord = new(@"نماد\s*[:：]?\s*(?<symbol>[^\s()\-–,،]+(?:\s[^\s()\-–,،]+)?)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex LastParentheses = new(@"\((?<symbol>[^()]{1,40})\)\s*$", RegexOptions.CultureInvariant);

    public static CodalFundMatch Resolve(
        CodalAttachment attachment,
        CodalPortfolioLetter letter,
        int workbooksInLetter,
        IReadOnlyList<CodalFund> funds)
    {
        var named = NamedSymbol(attachment.Description);
        if (named is not null)
        {
            var matches = funds.Where(fund => Names(fund).Contains(Key(named))).ToArray();
            return matches.Length == 1
                ? new(CodalFundResolution.Resolved, matches[0].Fund, named)
                : new(matches.Length == 0 ? CodalFundResolution.NotRegistered : CodalFundResolution.NotDetected, null, named);
        }

        if (workbooksInLetter != 1) return new(CodalFundResolution.NotDetected, null, null);
        var letterKey = Key(letter.CodalSymbol);
        var own = funds.Where(fund => Key(fund.Fund.Symbol) == letterKey).ToArray();
        if (own.Length == 1) return new(CodalFundResolution.Resolved, own[0].Fund, letter.CodalSymbol);
        var underCodalSymbol = funds.Where(fund => Key(fund.EffectiveCodalSymbol) == letterKey).ToArray();
        return underCodalSymbol.Length == 1
            ? new(CodalFundResolution.Resolved, underCodalSymbol[0].Fund, letter.CodalSymbol)
            : new(underCodalSymbol.Length == 0 ? CodalFundResolution.NotRegistered : CodalFundResolution.NotDetected, null, letter.CodalSymbol);
    }

    /// <summary>«… - نماد سورنافود» → «سورنافود»; «…(نقرابي)» → «نقرابی»; null when the description names no symbol.</summary>
    public static string? NamedSymbol(string? description)
    {
        var text = FundSecurityName.Normalize(description);
        if (text.Length == 0) return null;
        var afterWord = SymbolAfterWord.Match(text);
        if (afterWord.Success) return afterWord.Groups["symbol"].Value.Trim();
        var parentheses = LastParentheses.Match(text);
        if (!parentheses.Success) return null;
        var inside = parentheses.Groups["symbol"].Value.Trim();
        // «(اصلاحیه)» or a date in parentheses is not a symbol.
        return inside.Length == 0 || inside.Contains("اصلاحیه", StringComparison.Ordinal) || inside.Any(char.IsDigit) ? null : inside;
    }

    private static HashSet<string> Names(CodalFund fund)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (Key(fund.Fund.Symbol) is { Length: > 0 } symbol) names.Add(symbol);
        foreach (var alias in fund.Fund.Aliases)
            if (Key(alias) is { Length: > 0 } key) names.Add(key);
        return names;
    }

    /// <summary>Symbols compared without spaces or ZWNJ, with Arabic «ي/ك» read as Persian.</summary>
    public static string Key(string? symbol) =>
        FundSecurityName.Normalize(symbol).Replace(" ", string.Empty, StringComparison.Ordinal);
}
