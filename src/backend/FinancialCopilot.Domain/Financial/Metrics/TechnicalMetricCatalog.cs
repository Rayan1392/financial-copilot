using FinancialCopilot.Domain.Financial.Periods;

namespace FinancialCopilot.Domain.Financial.Metrics;

/// <summary>
/// Feature 199 slice F1: the one list of numeric technical metrics («TA_*») the general scanner and the filter
/// language may name. The metric registry has no parameters, so timeframe is part of the code (no suffix = daily,
/// <c>_W</c> = weekly) and the basis is the stored snapshot's (adjusted close, OQ-473). Values come from the current
/// technical snapshots of the newest market date, never from DerivedMetrics; a missing snapshot is missing data,
/// never 0. Crossings are not metrics: they are signal conditions (slice F2).
/// </summary>
public static class TechnicalMetricCatalog
{
    public const string Prefix = "TA_";
    public const string WeeklySuffix = "_W";

    /// <summary>The source fields a technical metric reads from a snapshot.</summary>
    public enum Field
    {
        Rsi14,
        SummaryRating,
        OscillatorsRating,
        MovingAveragesRating,
        Sma20DistancePercent,
        Sma50DistancePercent,
        Sma200DistancePercent,
        Mfi14,
        AtrPercent,
        RelativeVolume
    }

    /// <param name="Code">Metric code, e.g. <c>TA_RSI14</c> or <c>TA_RSI14_W</c>.</param>
    /// <param name="Field">The snapshot field it reads.</param>
    /// <param name="Weekly">True for the weekly snapshot, false for the daily one.</param>
    /// <param name="NameFa">Persian name for tables and explanations.</param>
    public sealed record Entry(string Code, Field Field, bool Weekly, string NameEn, string NameFa, MetricUnit Unit, IReadOnlyList<string> AliasesFa, IReadOnlyList<string> AliasesEn);

    private static readonly MetricUnit Index = new("index", "Index");
    private static readonly MetricUnit Score = new("score", "Score (-1..1)");
    private static readonly MetricUnit Percent = new("percent", "Percent");
    private static readonly MetricUnit Ratio = new("ratio", "Ratio");

    private sealed record Base(string Code, Field Field, string NameEn, string NameFa, MetricUnit Unit, string[] AliasesFa, string[] AliasesEn);

    private static readonly Base[] Bases =
    [
        new("TA_RSI14", Field.Rsi14, "RSI 14", "RSI ۱۴", Index, ["آر اس آی", "شاخص قدرت نسبی"], ["rsi", "rsi 14", "relative strength index"]),
        new("TA_RATING_SUMMARY", Field.SummaryRating, "Technical summary rating", "گیج خلاصهٔ تکنیکال", Score,
            ["خلاصه تکنیکال", "امتیاز تکنیکال"], ["technical rating", "technical summary"]),
        new("TA_RATING_OSCILLATORS", Field.OscillatorsRating, "Oscillators rating", "گیج نوسانگرها", Score,
            ["گیج نوسانگرها", "گیج اسیلاتورها"], ["oscillators rating"]),
        new("TA_RATING_MOVING_AVERAGES", Field.MovingAveragesRating, "Moving averages rating", "گیج میانگین‌های متحرک", Score,
            ["گیج میانگین های متحرک", "گیج میانگین‌های متحرک"], ["moving averages rating"]),
        new("TA_SMA20_DISTANCE_PCT", Field.Sma20DistancePercent, "Distance from SMA 20 (%)", "فاصله از میانگین ۲۰", Percent,
            ["فاصله از میانگین 20", "فاصله از میانگین ۲۰"], ["distance from sma 20"]),
        new("TA_SMA50_DISTANCE_PCT", Field.Sma50DistancePercent, "Distance from SMA 50 (%)", "فاصله از میانگین ۵۰", Percent,
            ["فاصله از میانگین 50", "فاصله از میانگین ۵۰"], ["distance from sma 50"]),
        new("TA_SMA200_DISTANCE_PCT", Field.Sma200DistancePercent, "Distance from SMA 200 (%)", "فاصله از میانگین ۲۰۰", Percent,
            ["فاصله از میانگین 200", "فاصله از میانگین ۲۰۰"], ["distance from sma 200"]),
        new("TA_MFI14", Field.Mfi14, "MFI 14", "MFI ۱۴", Index, ["جریان پول", "شاخص جریان پول"], ["mfi", "money flow index"]),
        new("TA_ATR_PCT", Field.AtrPercent, "ATR 14 (% of close)", "ATR ۱۴ (درصد قیمت)", Percent, ["نوسان ای تی آر"], ["atr percent"]),
        new("TA_RVOL", Field.RelativeVolume, "Relative volume (20)", "حجم نسبی", Ratio, ["حجم نسبی"], ["relative volume", "rvol"])
    ];

    /// <summary>Every technical metric, daily then weekly. Weekly aliases carry «هفتگی» / «weekly».</summary>
    public static IReadOnlyList<Entry> Entries { get; } =
        Bases.Select(item => new Entry(item.Code, item.Field, false, item.NameEn, item.NameFa, item.Unit, item.AliasesFa, item.AliasesEn))
            .Concat(Bases.Select(item => new Entry(
                item.Code + WeeklySuffix, item.Field, true, item.NameEn + " (weekly)", item.NameFa + " هفتگی", item.Unit,
                item.AliasesFa.Select(alias => alias + " هفتگی").ToArray(),
                item.AliasesEn.Select(alias => "weekly " + alias).ToArray())))
            .ToArray();

    public static bool IsTechnical(string? code) =>
        code is not null && code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
        Entries.Any(entry => string.Equals(entry.Code, code, StringComparison.OrdinalIgnoreCase));

    public static Entry? Find(string? code) =>
        Entries.FirstOrDefault(entry => string.Equals(entry.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The semantic-catalog definitions (no dependencies, so the recalculation processor never computes them).</summary>
    public static IReadOnlyList<FinancialMetricDefinition> Definitions(DateOnly effectiveFrom) =>
        Entries.Select(entry => new FinancialMetricDefinition(
                new MetricCode(entry.Code),
                new MetricVersion("v1"),
                entry.NameEn,
                $"Feature 199 technical snapshot value: {entry.NameEn}.",
                MetricCategory.Technical,
                entry.Unit,
                effectiveFrom,
                null,
                [FiscalPeriodType.LatestTradingDay],
                entry.AliasesFa.Select(alias => new MetricAlias(alias, "fa-IR", new MetricCode(entry.Code), new MetricVersion("v1"), null))
                    .Concat(entry.AliasesEn.Select(alias => new MetricAlias(alias, "en-US", new MetricCode(entry.Code), new MetricVersion("v1"), null)))
                    .ToArray(),
                [],
                []))
            .ToArray();
}
