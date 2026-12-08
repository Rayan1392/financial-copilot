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

    private static readonly Regex DateTimePattern = new(
        @"(?<y>1[34]\d\d)/(?<m>\d{1,2})/(?<d>\d{1,2})(?:\s+(?<h>\d{1,2}):(?<min>\d{1,2})(?::(?<s>\d{1,2}))?)?", RegexOptions.CultureInvariant);

    /// <summary>
    /// Change «codal-fetch-skip-stored»: a Codal publish time («۱۴۰۵/۰۹/۱۱ ۱۵:۳۰:۰۱») as a key that sorts by time
    /// («1405/09/11 15:30:01»); null when the text has no Jalali date.
    /// </summary>
    public static string? PublishKey(string? text)
    {
        var match = DateTimePattern.Match(FundSecurityName.Normalize(text));
        if (!match.Success) return null;
        int Part(string name) => match.Groups[name].Success ? int.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture) : 0;
        var (month, day) = (Part("m"), Part("d"));
        if (month is < 1 or > 12 || day is < 1 or > 31) return null;
        return string.Create(CultureInfo.InvariantCulture, $"{Part("y"):0000}/{month:00}/{day:00} {Part("h"):00}:{Part("min"):00}:{Part("s"):00}");
    }

    /// <summary>The month key of a publish key («1405/09/11 …» → <see cref="MonthKey(int,int)"/> of 1405/09).</summary>
    public static int MonthKeyOf(string publishKey) =>
        MonthKey(int.Parse(publishKey[..4], CultureInfo.InvariantCulture), int.Parse(publishKey.Substring(5, 2), CultureInfo.InvariantCulture));

    /// <summary>A Jalali date («1405/08/30») as a calendar date; null when it is not a valid date.</summary>
    public static DateOnly? ToDate(string? jalali)
    {
        if (!TryFindDate(jalali, out var year, out var month, out var day)) return null;
        try
        {
            return DateOnly.FromDateTime(Calendar.ToDateTime(year, month, day, 0, 0, 0, 0));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}

public enum CodalLetterDecision
{
    /// <summary>Open the letter: a fund of it lacks the period, or nothing registered publishes under its symbol.</summary>
    Fetch,
    /// <summary>Do not send any request for it (<see cref="CodalFetchOutcome.AlreadyStored"/>).</summary>
    Skip
}

/// <summary>
/// Change «codal-fetch-skip-stored»: whether a letter needs any request to Codal, decided from the list row alone. A fund of
/// the letter is done when the letter is not a correction and the fund already has an active report for the period end in
/// the title, or when an earlier run settled a workbook of this very letter for that fund (a handled correction is not
/// read again). The letter is skipped only when all the funds published under its Codal symbol are done and no workbook of
/// it is still waiting for its fund to be registered. A letter of an unknown symbol is opened (the fund is registered).
/// </summary>
public static class CodalLetterSkipPolicy
{
    public static CodalLetterDecision Decide(CodalPortfolioLetter letter, IReadOnlyList<CodalFund> fundsOfLetter, CodalLetterHistory history)
    {
        if (fundsOfLetter.Count == 0) return CodalLetterDecision.Fetch;
        if (history.LettersWithUnregisteredWorkbooks.Contains(letter.TracingNo)) return CodalLetterDecision.Fetch;
        var periodEnd = CodalJalali.ToDate(letter.PeriodEndJalali);
        foreach (var fund in fundsOfLetter)
        {
            var id = fund.Fund.FundId;
            var stored = !letter.IsCorrection && periodEnd is { } date && history.ActivePeriods.Contains((id, date));
            if (!stored && !history.SettledLetterFunds.Contains((letter.TracingNo, id))) return CodalLetterDecision.Fetch;
        }

        return CodalLetterDecision.Skip;
    }

    /// <summary>The funds published under a Codal symbol: their Codal symbol (or own symbol when none is set) is that symbol.</summary>
    public static IReadOnlyList<CodalFund> FundsOf(string codalSymbol, IEnumerable<CodalFund> funds)
    {
        var key = CodalAttachmentFundResolver.Key(codalSymbol);
        return key.Length == 0 ? [] : funds.Where(fund => CodalAttachmentFundResolver.Key(fund.EffectiveCodalSymbol) == key).ToArray();
    }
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
        if (named is not null) return ByNamedSymbol(named, funds);

        if (workbooksInLetter != 1) return new(CodalFundResolution.NotDetected, null, null);
        var letterKey = Key(letter.CodalSymbol);
        var own = funds.Where(fund => Key(fund.Fund.Symbol) == letterKey).ToArray();
        if (own.Length == 1) return new(CodalFundResolution.Resolved, own[0].Fund, letter.CodalSymbol);
        var underCodalSymbol = funds.Where(fund => Key(fund.EffectiveCodalSymbol) == letterKey).ToArray();
        return underCodalSymbol.Length == 1
            ? new(CodalFundResolution.Resolved, underCodalSymbol[0].Fund, letter.CodalSymbol)
            : new(underCodalSymbol.Length == 0 ? CodalFundResolution.NotRegistered : CodalFundResolution.NotDetected, null, letter.CodalSymbol);
    }

    /// <summary>
    /// The fund a named symbol is: the one registered fund whose symbol or alias it is; none (to be registered) or several
    /// (review).
    /// </summary>
    public static CodalFundMatch ByNamedSymbol(string named, IReadOnlyList<CodalFund> funds)
    {
        var key = CodalSubFundText.Key(named);
        var matches = funds.Where(fund => Names(fund).Contains(key)).ToArray();
        return matches.Length == 1
            ? new(CodalFundResolution.Resolved, matches[0].Fund, named)
            : new(matches.Length == 0 ? CodalFundResolution.NotRegistered : CodalFundResolution.NotDetected, null, named);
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
        if (CodalSubFundText.Key(fund.Fund.Symbol) is { Length: > 0 } symbol) names.Add(symbol);
        foreach (var alias in fund.Fund.Aliases)
            if (CodalSubFundText.Key(alias) is { Length: > 0 } key) names.Add(key);
        return names;
    }

    /// <summary>Symbols compared without spaces or ZWNJ, with Arabic «ي/ك» read as Persian.</summary>
    public static string Key(string? symbol) =>
        FundSecurityName.Normalize(symbol).Replace(" ", string.Empty, StringComparison.Ordinal);
}
