using FinancialCopilot.Application.Scanner;

namespace FinancialCopilot.Application.FinancialData.ProfessionalScanners;

/// <summary>
/// Feature 204 phase 4 task 10 (OQ-553): five ready filters of the 094 catalog written as Market Filter Expressions. They
/// run through the scanner's expression conditions (adjusted prices, shares, latest stored day) and are listed only while
/// <c>ChatScreener:ExpressionsEnabled</c> is on. This class is the one owner of each filter's expression.
/// </summary>
public static class MarketExpressionReadyFilters
{
    public const string Version = "1.0.0";

    private static readonly IReadOnlyDictionary<string, string> Expressions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MX_SUSPICIOUS_VOLUME"] = "volume > 2 * avg(volume, 20) and value > 5e9",
        ["MX_TWO_GREEN_DAYS_HIGH_VALUE"] = "close_pct > 0 and close_pct[1] > 0 and value > 1e10",
        ["MX_20D_HIGH_BREAKOUT"] = "close > max(high, 20)",
        ["MX_RSI_BACK_ABOVE_30"] = "ta.rsi14[1] < 30 and ta.rsi14 >= 30",
        ["MX_ABOVE_AVG_CLOSE_200"] = "close > avg(close, 200)"
    };

    public static IReadOnlyCollection<ProfessionalFilterDefinition> Definitions { get; } =
    [
        // «حجم مشکوک» and «حجم غیرعادی» stay with the 094 insight filter VOLUME_ANOMALY; this one is the plain volume rule.
        Define("MX_SUSPICIOUS_VOLUME", "حجم بیش از دو برابر میانگین ۲۰ روز", ["حجم دو برابر میانگین", "جهش حجم با ارزش بالا"], ProfessionalFilterCategory.Volume),
        Define("MX_TWO_GREEN_DAYS_HIGH_VALUE", "دو روز مثبت با ارزش بالا", ["دو روز مثبت", "دو روز صعودی"], ProfessionalFilterCategory.Flow),
        Define("MX_20D_HIGH_BREAKOUT", "سقف ۲۰ روزه شکسته", ["شکست سقف ۲۰ روزه", "سقف بیست روزه"], ProfessionalFilterCategory.Technical),
        Define("MX_RSI_BACK_ABOVE_30", "RSI از زیر ۳۰ برگشت", ["برگشت آر اس آی از ۳۰", "خروج از اشباع فروش"], ProfessionalFilterCategory.Technical),
        Define("MX_ABOVE_AVG_CLOSE_200", "قیمت پایانی بالای میانگین ۲۰۰ روز قبل", ["بالای میانگین ۲۰۰ روز قبل"], ProfessionalFilterCategory.Technical)
    ];

    public static string ExpressionOf(string code) =>
        Expressions.TryGetValue(code, out var expression)
            ? expression
            : throw new ProfessionalScannerValidationException($"Ready filter '{code}' is not a market expression filter.");

    /// <summary>The validated scanner condition of a filter; the expressions are fixed, so a failure is a programming error.</summary>
    public static ScannerExpressionCondition Condition(string code)
    {
        var validation = ScannerExpressionConditions.Validate(new ScannerExpressionDraft(
            ExpressionOf(code), Origin: FilterOrigin.Explicit, OriginReason: $"Ready filter {code}/{Version}"));
        return validation.Condition ?? throw new InvalidOperationException(
            $"Ready filter {code} has an invalid expression: {validation.Clarification?.Reason}");
    }

    private static ProfessionalFilterDefinition Define(
        string code, string title, IReadOnlyCollection<string> aliases, ProfessionalFilterCategory category) =>
        new(code, Version, title, aliases, category, ProfessionalFilterExecutionKind.MarketExpression,
            [], [], null, ["DailyInstrumentTrades", "AdjustedDailyBars"], ProfessionalSessionPolicy.LatestCompleteObservation,
            "symbol asc", "symbol asc", GovernedProfessionalFilterCatalog.EntitlementCode, ProfessionalFilterState.Active);
}
