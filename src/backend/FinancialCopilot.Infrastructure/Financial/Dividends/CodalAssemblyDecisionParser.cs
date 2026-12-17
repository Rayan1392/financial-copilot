using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.Dividends;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Domain.Financial.Dividends;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;
using HtmlAgilityPack;

namespace FinancialCopilot.Infrastructure.Financial.Dividends;

/// <summary>
/// Feature 216: reads Codal's ن-۵۲ page (<c>Reports/Decision.aspx</c>). Verified on 2026-12-17 (شپدیس letters 1655587,
/// 1136011, 707325, 316781): the retained-earnings allocation table <c>…grdAssemblyProportionedRetainedEarning</c> has
/// one row per item; the item key is in a hidden cell (<c>td.PropertyName</c>, e.g. <c>DividendPerShare</c>), the
/// formatted value in the element whose id ends with <c>_Span1</c> («۱,۴۰۰», «(۳۲۷,۰۰۱,۸۸۱)») and the raw value in the
/// hidden input. Rows are found by key, never by position. Letters for fiscal years up to 1401 have the section but an
/// empty table (<see cref="CodalAssemblyParseStatus.NoStructuredTable"/>).
/// </summary>
public static partial class CodalAssemblyDecisionParser
{
    public const string GridSignature = "assembly-allocation-grid";
    public const string EmptySectionSignature = "assembly-allocation-empty";
    public const string UnknownSignature = "unknown";

    private const string AllocationSectionId = "divAssemblyProportionedRetainedEarning";
    private const string DividendPerShareKey = "DividendPerShare";
    private const string EarningsPerShareKey = "EarningsPerShareAfterTax";
    private const string CapitalKey = "ListedCapital";
    private const string ApprovedDividendKey = "DividedRetainedEarning";
    private const string NetIncomeKey = "NetIncomeLoss";

    [GeneratedRegex(@"\d{4,}")]
    private static partial Regex Digits();

    public static CodalAssemblyDecision Parse(string html)
    {
        if (CodalVerificationPage.IsVerificationPage(html))
            throw new CodalSourceException(CodalSourceFailure.Throttled, "verification page instead of the decision page");

        var document = new HtmlDocument();
        document.LoadHtml(html);
        var issues = new List<string>();

        var fiscalYearEnd = Text(document, "lblYearEndToDate") is { } yearText && CodalJalali.TryFindDate(yearText, out var y, out var m, out var d)
            ? CodalJalali.Format(y, m, d)
            : null;
        var company = Text(document, "lblCompany");
        var newer = Text(document, "ucNavigateToNextPrevLetter_trNewVersion") is { } notice && Digits().Match(FundSecurityName.Normalize(notice)) is { Success: true } digits
            ? long.Parse(digits.Value, System.Globalization.CultureInfo.InvariantCulture)
            : (long?)null;

        var keyCells = document.DocumentNode.SelectNodes("//td[contains(concat(' ', normalize-space(@class), ' '), ' PropertyName ')]");
        if (keyCells is null || keyCells.Count == 0)
        {
            var section = document.GetElementbyId(AllocationSectionId);
            var status = section is not null ? CodalAssemblyParseStatus.NoStructuredTable : CodalAssemblyParseStatus.FormUnrecognized;
            if (section is null) issues.Add("The page has neither the allocation table nor its section.");
            return new CodalAssemblyDecision(status, null, null, null, null, null, fiscalYearEnd, null, company, newer,
                section is not null ? EmptySectionSignature : UnknownSignature, issues);
        }

        var rows = new Dictionary<string, HtmlNode>(StringComparer.Ordinal);
        HtmlNode? table = null;
        foreach (var cell in keyCells)
        {
            var row = cell.Ancestors("tr").FirstOrDefault();
            if (row is null) continue;
            table ??= row.Ancestors("table").FirstOrDefault();
            rows.TryAdd(cell.InnerText.Trim(), row);
        }

        var unit = TableUnit(table);
        var moneyScale = unit switch
        {
            null => (decimal?)null,
            _ when unit.Contains("میلیون", StringComparison.Ordinal) => 1m,
            _ when unit.Contains("ریال", StringComparison.Ordinal) => 0.000001m,
            _ => null
        };
        if (moneyScale is null) issues.Add($"Unknown table unit «{unit}»; capital and total dividend not read.");

        decimal? Money(string key, bool magnitude = false)
        {
            if (moneyScale is null) return null;
            var value = Read(rows, key, issues);
            if (value is null) return null;
            return (magnitude ? Math.Abs(value.Value) : value.Value) * moneyScale.Value;
        }

        var capital = Money(CapitalKey);
        // The approved dividend is shown as a deduction («(۳۲۷,۰۰۱,۸۸۱)»); its size is the total dividend.
        var totalDividend = Money(ApprovedDividendKey, magnitude: true);
        var netIncome = Money(NetIncomeKey);
        var eps = Read(rows, EarningsPerShareKey, issues);

        CodalAssemblyParseStatus outcome;
        decimal? dps = null;
        if (!rows.ContainsKey(DividendPerShareKey))
        {
            outcome = CodalAssemblyParseStatus.DpsRowMissing;
            issues.Add("No DividendPerShare row.");
        }
        else if (Read(rows, DividendPerShareKey, issues) is not { } value || value < 0)
        {
            outcome = CodalAssemblyParseStatus.ValueUnreadable;
            issues.Add("The DividendPerShare value is empty, unreadable or negative.");
        }
        else
        {
            outcome = CodalAssemblyParseStatus.Parsed;
            dps = value;
        }

        return new CodalAssemblyDecision(outcome, dps, eps, capital, totalDividend, netIncome, fiscalYearEnd, unit, company, newer,
            GridSignature, issues);
    }

    /// <summary>
    /// The formatted value (<c>…_Span1</c>) is what Codal shows; the hidden input carries the same number unformatted. When
    /// both are present they must agree, else the value is not trusted.
    /// </summary>
    private static decimal? Read(IReadOnlyDictionary<string, HtmlNode> rows, string key, List<string> issues)
    {
        if (!rows.TryGetValue(key, out var row)) return null;
        var shown = row.Descendants().FirstOrDefault(node => node.Id.EndsWith("_Span1", StringComparison.Ordinal));
        var raw = row.Descendants("input").FirstOrDefault()?.GetAttributeValue("value", null);
        var shownNumber = DisclosedNumber.Parse(shown is null ? null : HtmlEntity.DeEntitize(shown.InnerText));
        var rawNumber = DisclosedNumber.Parse(raw);
        if (shownNumber.Kind == DisclosedNumberKind.Invalid || rawNumber.Kind == DisclosedNumberKind.Invalid)
        {
            issues.Add($"{key}: unreadable number.");
            return null;
        }

        if (shownNumber.HasValue && rawNumber.HasValue && shownNumber.Value != rawNumber.Value)
        {
            issues.Add($"{key}: shown {shownNumber.Value} differs from the form value {rawNumber.Value}.");
            return null;
        }

        return shownNumber.HasValue ? shownNumber.Value : rawNumber.HasValue ? rawNumber.Value : null;
    }

    private static string? TableUnit(HtmlNode? table)
    {
        var header = table?.Descendants("th").Select(cell => FundSecurityName.Normalize(HtmlEntity.DeEntitize(cell.InnerText)))
            .FirstOrDefault(text => text.Contains("ریال", StringComparison.Ordinal));
        if (header is null) return null;
        var open = header.LastIndexOf('(');
        var close = header.LastIndexOf(')');
        return open >= 0 && close > open ? header[(open + 1)..close].Trim() : header;
    }

    private static string? Text(HtmlDocument document, string id)
    {
        var node = document.GetElementbyId(id);
        if (node is null) return null;
        var text = string.Join(' ', HtmlEntity.DeEntitize(node.InnerText).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? null : text;
    }
}
