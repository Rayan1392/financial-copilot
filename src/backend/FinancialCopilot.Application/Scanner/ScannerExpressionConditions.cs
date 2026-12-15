using System.Globalization;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.Scanner;

/// <summary>An expression condition as a parser (fixed rules or the LLM) proposed it, before validation.</summary>
public sealed record ScannerExpressionDraft(
    string? Expression,
    string? Universe = null,
    string? AsOf = null,
    string? PriceBasis = null,
    FilterOrigin Origin = FilterOrigin.Explicit,
    string? OriginReason = null);

/// <summary>Either a valid condition or the clarification to ask instead (never both).</summary>
public sealed record ScannerExpressionValidation(ScannerExpressionCondition? Condition, ScannerClarificationItem? Clarification)
{
    public bool Succeeded => Condition is not null;
}

/// <summary>
/// Feature 204 phase 3 task 2: validates a proposed expression with the Domain parser and turns it into the stored
/// form. Invalid input becomes a Persian clarification item, never an exception. In the scanner, prices are adjusted
/// by default (plan item 4); the MCP tools keep published prices (OQ-535).
/// </summary>
public static class ScannerExpressionConditions
{
    public const PriceAdjustmentBasis DefaultBasis = PriceAdjustmentBasis.Adjusted;

    public static ScannerExpressionValidation Validate(ScannerExpressionDraft draft, FilterLanguageLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var term = draft.Expression?.Trim() ?? string.Empty;

        var parsed = FilterExpression.Parse(draft.Expression, limits ?? FilterLanguageLimits.Default);
        if (!parsed.Succeeded)
        {
            var error = parsed.Error!;
            return Ask(term, $"عبارت فیلتر خوانده نشد: {error.Message} (جایگاه {error.Position.ToString(CultureInfo.InvariantCulture)})", [error.Code]);
        }

        if (!MarketUniversePolicy.TryParse(draft.Universe, out var universe, out _))
            return Ask(term, "دامنهٔ نمادها معتبر نیست. یکی از این‌ها را انتخاب کنید:", [.. MarketUniversePolicy.Codes.Keys]);

        DateOnly? asOf = null;
        if (!string.IsNullOrWhiteSpace(draft.AsOf))
        {
            if (!MarketAsOfResolver.TryParseDate(draft.AsOf, out var date))
                return Ask(term, "تاریخ مبنا خوانده نشد. آن را به شکل ۱۴۰۵/۰۹/۲۲ یا 2026-12-13 بنویسید.", []);
            asOf = date;
        }

        if (!PriceAdjustmentBasisNames.TryParse(draft.PriceBasis, DefaultBasis, out var basis))
            return Ask(term, "مبنای قیمت را انتخاب کنید: تعدیل‌شده یا خام.",
                [PriceAdjustmentBasisNames.Adjusted, PriceAdjustmentBasisNames.Raw]);

        var expression = parsed.Expression!;
        return new ScannerExpressionValidation(
            new ScannerExpressionCondition(
                expression.Normalized,
                FilterLanguage.Version,
                MarketUniversePolicy.CodeOf(universe),
                asOf,
                basis,
                draft.Origin,
                draft.OriginReason),
            null);
    }

    private static ScannerExpressionValidation Ask(string term, string reason, IReadOnlyCollection<string> candidates) =>
        new(null, new ScannerClarificationItem(term, reason, candidates));
}
