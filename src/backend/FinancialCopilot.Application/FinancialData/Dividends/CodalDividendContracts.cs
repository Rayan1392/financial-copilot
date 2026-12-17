using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

namespace FinancialCopilot.Application.FinancialData.Dividends;

// Feature 216: approved cash dividend per share (DPS) from Codal's «تصمیمات مجمع عمومی عادی سالیانه» letters (ن-۵۲,
// LetterType 20). The Codal shapes (JSON list, the Decision.aspx page) stay in Infrastructure; this layer sees only the
// local types below. Failures use the shared Codal failure type (CodalSourceException).

/// <summary>A publish-date window of Codal's list, both ends inclusive, as Codal's own Jalali dates («1405/09/01»).</summary>
public sealed record CodalPublishWindow(string FromJalali, string ToJalali);

/// <summary>One annual general meeting decision letter from Codal's list.</summary>
/// <param name="FiscalYearEndJalali">«1405/06/31», from the title.</param>
/// <param name="PeriodMonths">The fiscal period length in the title («دوره ۱۲ ماهه»); 9 for a shortened year.</param>
/// <param name="PublishKey">Codal publish time as a sortable key («1405/09/24 17:03:43», Tehran time).</param>
/// <param name="LetterUrl">Absolute https://codal.ir address of the letter page.</param>
public sealed record CodalDividendLetter(
    long TracingNo,
    string CodalSymbol,
    string CompanyName,
    string Title,
    string FiscalYearEndJalali,
    int? PeriodMonths,
    bool IsCorrection,
    string PublishKey,
    string LetterUrl);

public sealed record CodalDividendLetterPage(IReadOnlyList<CodalDividendLetter> Letters, int Total, int PageCount, int SkippedTitles);

/// <summary>Port to Codal for dividend letters; every request is low priority behind the fund portfolio fetch.</summary>
public interface ICodalDividendLetterSource
{
    /// <summary>One page (20 letters, newest first) of ن-۵۲ letters published inside <paramref name="window"/>.</summary>
    Task<CodalDividendLetterPage> ListAsync(CodalPublishWindow window, int page, CancellationToken cancellationToken);

    /// <summary>One page of one Codal symbol's ن-۵۲ letters (admin repair of a single symbol).</summary>
    Task<CodalDividendLetterPage> ListBySymbolAsync(string codalSymbol, int page, CancellationToken cancellationToken);

    /// <summary>Reads and parses one letter page. The raw page is returned too, for diagnosis and re-parsing.</summary>
    Task<CodalAssemblyDecisionRead> ReadAsync(CodalDividendLetter letter, CancellationToken cancellationToken);
}

public enum CodalAssemblyParseStatus
{
    /// <summary>The retained-earnings allocation table was read and has a DPS value.</summary>
    Parsed,

    /// <summary>The table is there but has no DPS row: needs review, never zero.</summary>
    DpsRowMissing,

    /// <summary>The DPS row is there but its value cannot be read (or is negative).</summary>
    ValueUnreadable,

    /// <summary>
    /// The page has the allocation section but it is empty: Codal's older form (fiscal years up to 1401 checked on
    /// 2026-12-17) published no structured DPS. Not a parser failure.
    /// </summary>
    NoStructuredTable,

    /// <summary>The page is not the known ن-۵۲ form: possibly a Codal layout change.</summary>
    FormUnrecognized
}

/// <summary>What the ن-۵۲ page says. Money in rials (DPS, EPS) and million rials (capital, approved total dividend).</summary>
/// <param name="TableUnit">The unit in the table header («میلیون ريال»), as written.</param>
/// <param name="CompanyLabel">«شرکت … - نماد: …» from the page header, for the subsidiary check.</param>
/// <param name="NewerTracingNo">Codal's «نسخه جدیدتر» notice: the tracing number of a newer version, when the page has one.</param>
public sealed record CodalAssemblyDecision(
    CodalAssemblyParseStatus Status,
    decimal? DpsRial,
    decimal? EpsRial,
    decimal? CapitalMillionRial,
    decimal? TotalDividendMillionRial,
    decimal? NetIncomeMillionRial,
    string? FiscalYearEndJalali,
    string? TableUnit,
    string? CompanyLabel,
    long? NewerTracingNo,
    string FormSignature,
    IReadOnlyList<string> Issues);

public sealed record CodalAssemblyDecisionRead(CodalAssemblyDecision Decision, string RawHtml);

/// <summary>The ن-۵۲ letter title: «تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به ۱۴۰۵/۰۶/۳۱(اصلاحیه)».</summary>
public static class CodalAssemblyTitle
{
    private static readonly System.Text.RegularExpressions.Regex Pattern = new(
        @"^تصمیمات\s*مجمع\s*عمومی\s*عادی\s*سالیانه(?:\s*دوره\s*(?<months>\d{1,2})\s*ماهه)?\s*منتهی\s*به\s*(?<date>1[34]\d\d/\d{1,2}/\d{1,2})\s*(?<rest>.*)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool TryParse(string? title, out string fiscalYearEndJalali, out int? periodMonths, out bool isCorrection)
    {
        fiscalYearEndJalali = string.Empty;
        periodMonths = null;
        isCorrection = false;
        var text = FinancialCopilot.Domain.Financial.FundPortfolio.FundSecurityName.Normalize(title).Trim();
        var match = Pattern.Match(text);
        if (!match.Success || !CodalJalali.TryFindDate(match.Groups["date"].Value, out var year, out var month, out var day))
            return false;
        var rest = match.Groups["rest"].Value.Replace(" ", string.Empty, StringComparison.Ordinal);
        isCorrection = rest.Contains("اصلاحیه", StringComparison.Ordinal);
        // Anything else after the date («فوق العاده», an unrelated suffix) is not an annual decision letter.
        if (rest.Length > 0 && !isCorrection) return false;
        if (match.Groups["months"].Success) periodMonths = int.Parse(match.Groups["months"].Value, System.Globalization.CultureInfo.InvariantCulture);
        fiscalYearEndJalali = CodalJalali.Format(year, month, day);
        return true;
    }
}
