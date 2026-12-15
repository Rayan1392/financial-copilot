using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>Bounds of one expression. Values come from configuration; defaults are design §5.1.</summary>
public sealed record FilterLanguageLimits(
    int MaxLength = 1_000,
    int MaxNodes = 64,
    int MaxWindow = 250,
    int MaxLag = 250,
    int MaxLookbackBars = 260)
{
    public static FilterLanguageLimits Default { get; } = new();
}

/// <summary>One owner of the expression vocabulary: field and function names, and names refused as ambiguous.</summary>
public static class FilterLanguage
{
    /// <summary>
    /// Version of the expression grammar and meaning. A stored expression (scanner plan, Feature 204 phase 3) carries
    /// it, so a later change of meaning can be told apart. Bump it when a field, function or rule changes meaning.
    /// </summary>
    public const string Version = "1";

    /// <summary>A window whose share of unknown values is above this is unknown (OQ-509).</summary>
    public const double MaxUnknownShareInWindow = 0.20;

    /// <summary>
    /// Window statistics (avg, sum, min, max, std, median) start this many trading days before the day they are
    /// evaluated on: avg(x, n) is the mean of the n previous days, today excluded (owner decision 2026-12-12).
    /// count(condition, n) is not a statistic of a series and still includes the day itself.
    /// </summary>
    public const int WindowStartOffset = 1;

    public static IReadOnlyDictionary<string, BarField> Fields { get; } = new Dictionary<string, BarField>(StringComparer.Ordinal)
    {
        ["close"] = BarField.Close,
        ["last"] = BarField.Last,
        ["open"] = BarField.Open,
        ["high"] = BarField.High,
        ["low"] = BarField.Low,
        ["yclose"] = BarField.YesterdayClose,
        ["close_pct"] = BarField.ClosePercent,
        ["last_pct"] = BarField.LastPercent,
        ["volume"] = BarField.Volume,
        ["value"] = BarField.Value,
        ["trades"] = BarField.Trades
    };

    /// <summary>Prefix of the technical snapshot fields.</summary>
    public const string TechnicalFieldPrefix = "ta.";

    /// <summary>
    /// Feature 199 F1: <c>ta.*</c> names, derived from <see cref="TechnicalMetricCatalog"/> (one list): <c>TA_RSI14</c> →
    /// <c>ta.rsi14</c>, <c>TA_RSI14_W</c> → <c>ta.rsi14_w</c>. A daily value is that market day's snapshot; a weekly value is
    /// the newest weekly snapshot built on or before it (week to date). Lag only, no window or count (OQ-536).
    /// </summary>
    public static IReadOnlyDictionary<string, string> TechnicalFields { get; } =
        TechnicalMetricCatalog.Entries.ToDictionary(
            entry => TechnicalFieldPrefix + entry.Code[TechnicalMetricCatalog.Prefix.Length..].ToLowerInvariant(),
            entry => entry.Code,
            StringComparer.Ordinal);

    public static string NameOfTechnical(string code) => TechnicalFields.First(pair => pair.Value == code).Key;

    public static IReadOnlyDictionary<string, WindowFunction> WindowFunctions { get; } =
        new Dictionary<string, WindowFunction>(StringComparer.Ordinal)
        {
            ["avg"] = WindowFunction.Average,
            ["sum"] = WindowFunction.Sum,
            ["min"] = WindowFunction.Minimum,
            ["max"] = WindowFunction.Maximum,
            ["std"] = WindowFunction.StandardDeviation,
            ["median"] = WindowFunction.Median
        };

    public const string CountFunction = "count";
    public const string AbsFunction = "abs";

    /// <summary>Names that mean different things to different people; the caller must choose (design §5.2).</summary>
    public static IReadOnlyDictionary<string, string> AmbiguousNames { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["price"] = "ambiguous: use close («قیمت پایانی») or last («آخرین قیمت»)",
        ["change"] = "ambiguous: use close_pct («درصد تغییر قیمت پایانی») or last_pct («درصد تغییر آخرین قیمت»)",
        ["pct"] = "ambiguous: use close_pct or last_pct",
        ["percent"] = "ambiguous: use close_pct or last_pct",
        ["change_pct"] = "ambiguous: use close_pct or last_pct",
        ["vol"] = "use volume (number of shares) or value (traded value in rials)",
        ["amount"] = "use value (traded value in rials) or volume (number of shares)"
    };

    /// <summary>Price-level fields: comparing them across days needs adjusted prices (design §5.5).</summary>
    public static bool IsPriceLevel(BarField field) => field is BarField.Close or BarField.Last or BarField.Open
        or BarField.High or BarField.Low or BarField.YesterdayClose;

    public static string NameOf(BarField field) => Fields.First(pair => pair.Value == field).Key;

    public static string NameOf(WindowFunction function) => WindowFunctions.First(pair => pair.Value == function).Key;
}
