using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.ProfessionalScanners;

/// <summary>
/// Feature 199 phase 1 G1: the technical ready filters of the 094 catalog (rating, RSI levels, MACD cross, golden/death
/// cross, price above/below MA200, near MA200). They run on stored snapshots through <see cref="TechnicalScreenQuery"/>
/// and are listed only while <c>TechnicalAnalysis:ScreenerEnabled</c> is on. This class is the one owner of the mapping
/// from a filter code and its validated parameters to typed screen conditions.
/// </summary>
public static class TechnicalReadyFilters
{
    public const string Version = "1.0.0";

    public static IReadOnlyCollection<ProfessionalFilterDefinition> Definitions { get; } =
    [
        Define("TA_RATING_STRONG_POSITIVE", "تکنیکال مثبت قوی", ["خلاصه تکنیکال مثبت قوی", "خرید قوی تکنیکال"], []),
        Define("TA_RATING_POSITIVE", "تکنیکال مثبت", ["خلاصه تکنیکال مثبت"], []),
        Define("TA_RATING_STRONG_NEGATIVE", "تکنیکال منفی قوی", ["خلاصه تکنیکال منفی قوی", "فروش قوی تکنیکال"], []),
        Define("TA_RSI_OVERSOLD", "RSI اشباع فروش", ["آر اس آی زیر ۳۰", "اشباع فروش"],
            [Decimal("maxRsi", "حداکثر RSI", "index", 1m, 99m, 30m, ["حداکثر آر اس آی"])]),
        Define("TA_RSI_OVERBOUGHT", "RSI اشباع خرید", ["آر اس آی بالای ۷۰", "اشباع خرید"],
            [Decimal("minRsi", "حداقل RSI", "index", 1m, 99m, 70m, ["حداقل آر اس آی"])]),
        Define("TA_MACD_CROSS_UP", "تقاطع صعودی MACD", ["کراس صعودی مکدی", "عبور مکدی از خط سیگنال"],
            [Days(1m)]),
        Define("TA_MACD_CROSS_DOWN", "تقاطع نزولی MACD", ["کراس نزولی مکدی"], [Days(1m)]),
        Define("TA_GOLDEN_CROSS", "تقاطع طلایی", ["گلدن کراس", "عبور میانگین ۵۰ از ۲۰۰"], [Days(5m)]),
        Define("TA_DEATH_CROSS", "تقاطع مرگ", ["دث کراس"], [Days(5m)]),
        Define("TA_ABOVE_SMA200", "بالای میانگین ۲۰۰ روزه", ["قیمت بالای میانگین ۲۰۰"], []),
        Define("TA_BELOW_SMA200", "زیر میانگین ۲۰۰ روزه", ["قیمت زیر میانگین ۲۰۰"], []),
        Define("TA_NEAR_SMA200", "نزدیک میانگین ۲۰۰ روزه", ["نزدیک میانگین ۲۰۰"],
            [Decimal("maxDistancePercent", "حداکثر فاصله", "percent", 0.1m, 10m, 2m, ["حداکثر فاصله"])])
    ];

    /// <summary>The typed conditions of a technical ready filter (daily timeframe); parameters are already validated.</summary>
    public static IReadOnlyList<TechnicalScreenCondition> Conditions(string code, IReadOnlyDictionary<string, string> parameters)
    {
        const TechnicalTimeframe daily = TechnicalTimeframe.Daily;
        int Window() => (int)Number(parameters, "withinDays");
        return code switch
        {
            "TA_RATING_STRONG_POSITIVE" => [new RatingCondition(daily, TechnicalGauge.Summary, Positive: true, StrongOnly: true)],
            "TA_RATING_POSITIVE" => [new RatingCondition(daily, TechnicalGauge.Summary, Positive: true)],
            "TA_RATING_STRONG_NEGATIVE" => [new RatingCondition(daily, TechnicalGauge.Summary, Positive: false, StrongOnly: true)],
            "TA_RSI_OVERSOLD" => [new RsiCondition(daily, (double)Number(parameters, "maxRsi"), Below: true)],
            "TA_RSI_OVERBOUGHT" => [new RsiCondition(daily, (double)Number(parameters, "minRsi"), Below: false)],
            "TA_MACD_CROSS_UP" => [new MacdCrossCondition(daily, CrossDirection.Up, Window())],
            "TA_MACD_CROSS_DOWN" => [new MacdCrossCondition(daily, CrossDirection.Down, Window())],
            "TA_GOLDEN_CROSS" => [new MaCrossCondition(daily, MaCrossCondition.GoldenCross, CrossDirection.Up, Window())],
            "TA_DEATH_CROSS" => [new MaCrossCondition(daily, MaCrossCondition.GoldenCross, CrossDirection.Down, Window())],
            "TA_ABOVE_SMA200" => [new MaPositionCondition(daily, "SMA200", Above: true)],
            "TA_BELOW_SMA200" => [new MaPositionCondition(daily, "SMA200", Above: false)],
            "TA_NEAR_SMA200" => [new NearMaCondition(daily, "SMA200", (double)Number(parameters, "maxDistancePercent"))],
            _ => throw new ProfessionalScannerValidationException($"Ready filter '{code}' is not a technical filter.")
        };
    }

    private static decimal Number(IReadOnlyDictionary<string, string> parameters, string name) =>
        decimal.Parse(parameters[name], CultureInfo.InvariantCulture);

    private static ProfessionalFilterDefinition Define(
        string code, string title, IReadOnlyCollection<string> aliases, IReadOnlyCollection<ProfessionalFilterParameter> parameters) =>
        new(code, Version, title, aliases, ProfessionalFilterCategory.Technical, ProfessionalFilterExecutionKind.TechnicalSnapshot,
            parameters, [], null, ["TechnicalDailySnapshots", "TechnicalSignals"], ProfessionalSessionPolicy.LatestCompleteObservation,
            "event recency asc, summary rating desc", "symbol asc", GovernedProfessionalFilterCatalog.EntitlementCode,
            ProfessionalFilterState.Active);

    private static ProfessionalFilterParameter Days(decimal defaultValue) =>
        new("withinDays", "در چند روز معاملاتی اخیر", ProfessionalParameterType.Integer, "trading-days", 1m,
            MaCrossCondition.MaxWithinBars, defaultValue, ["روز اخیر", "تعداد روز"]);

    private static ProfessionalFilterParameter Decimal(string name, string title, string unit,
        decimal min, decimal max, decimal defaultValue, IReadOnlyCollection<string> aliases) =>
        new(name, title, ProfessionalParameterType.Decimal, unit, min, max, defaultValue, aliases);
}
