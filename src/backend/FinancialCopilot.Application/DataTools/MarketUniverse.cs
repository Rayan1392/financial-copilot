using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.DataTools;

/// <summary>Instruments a screen runs over (OQ-519). Phase-1 approximation by ISIN until F199 B11 classification.</summary>
public enum MarketUniverse
{
    /// <summary>Ordinary shares (TSE, IFB, base market): ISIN <c>IRO…0001</c>, not option contracts. Default.</summary>
    Shares,

    /// <summary>Exchange-traded fund units: ISIN <c>IRT…</c>.</summary>
    Etfs,

    /// <summary>Every instrument with a bar on the as-of day.</summary>
    AllTraded
}

public static class MarketUniversePolicy
{
    public static IReadOnlyDictionary<string, MarketUniverse> Codes { get; } =
        new Dictionary<string, MarketUniverse>(StringComparer.OrdinalIgnoreCase)
        {
            ["shares"] = MarketUniverse.Shares,
            ["etfs"] = MarketUniverse.Etfs,
            ["all_traded"] = MarketUniverse.AllTraded
        };

    public static string CodeOf(MarketUniverse universe) => Codes.First(pair => pair.Value == universe).Key;

    public static bool TryParse(string? code, out MarketUniverse universe, out DataToolError? error)
    {
        error = null;
        universe = MarketUniverse.Shares;
        if (string.IsNullOrWhiteSpace(code))
            return true;
        if (Codes.TryGetValue(code.Trim(), out universe))
            return true;
        error = new DataToolError("bad_universe", $"Unknown universe '{code}'. Use: {string.Join(", ", Codes.Keys)}.");
        return false;
    }

    /// <summary>
    /// Members by kind. For <see cref="MarketUniverse.AllTraded"/> the caller keeps only instruments with an as-of bar.
    /// </summary>
    public static bool Includes(MarketUniverse universe, MarketInstrument instrument, IReadOnlyCollection<string>? markets)
    {
        if (markets is { Count: > 0 } && !markets.Contains(instrument.MarketCode, StringComparer.OrdinalIgnoreCase))
            return false;
        var isin = instrument.Isin.Trim().ToUpperInvariant();
        return universe switch
        {
            MarketUniverse.Shares => instrument.IsActive && !instrument.IsOptionContract &&
                isin.StartsWith("IRO", StringComparison.Ordinal) && isin.EndsWith("0001", StringComparison.Ordinal),
            MarketUniverse.Etfs => instrument.IsActive && isin.StartsWith("IRT", StringComparison.Ordinal),
            _ => true
        };
    }

    /// <summary>The instrument kind shown to callers, from the same ISIN rule.</summary>
    public static string KindOf(MarketInstrument instrument)
    {
        var isin = instrument.Isin.Trim().ToUpperInvariant();
        if (instrument.IsOptionContract)
            return "option";
        if (isin.StartsWith("IRO", StringComparison.Ordinal) && isin.EndsWith("0001", StringComparison.Ordinal))
            return "share";
        if (isin.StartsWith("IRT", StringComparison.Ordinal))
            return "etf";
        if (isin.StartsWith("IRR", StringComparison.Ordinal))
            return "right";
        if (isin.StartsWith("IRB", StringComparison.Ordinal))
            return "bond";
        return "other";
    }
}

/// <summary>
/// Bars of one instrument aligned to market days (design §5.5): offset i = the i-th market day back from as-of.
/// A market day without a bar has volume, value and trades 0 and unknown prices.
/// </summary>
public sealed class AlignedBarSeries : IInstrumentBarSeries
{
    private readonly DailyBar?[] bars;

    /// <param name="tradingDaysNewestFirst">Market days, offset 0 first.</param>
    /// <param name="barsByDate">The instrument's bars on those days.</param>
    public AlignedBarSeries(IReadOnlyList<DateOnly> tradingDaysNewestFirst, IReadOnlyDictionary<DateOnly, DailyBar> barsByDate)
    {
        bars = new DailyBar?[tradingDaysNewestFirst.Count];
        for (var i = 0; i < bars.Length; i++)
            bars[i] = barsByDate.TryGetValue(tradingDaysNewestFirst[i], out var bar) ? bar : null;
    }

    public int Length => bars.Length;

    public DailyBar? BarAt(int offset) => offset < bars.Length ? bars[offset] : null;

    public double? Get(BarField field, int offset)
    {
        if (offset < 0 || offset >= bars.Length)
            return null;
        var bar = bars[offset];
        if (bar is null)
            return field is BarField.Volume or BarField.Value or BarField.Trades ? 0d : null;
        return field switch
        {
            BarField.Close => Positive(bar.Close),
            BarField.Last => Positive(bar.Last),
            BarField.Open => Positive(bar.Open),
            BarField.High => Positive(bar.High),
            BarField.Low => Positive(bar.Low),
            BarField.YesterdayClose => Positive(bar.YesterdayClose),
            BarField.ClosePercent => Percent(bar.Close, bar.YesterdayClose),
            BarField.LastPercent => Percent(bar.Last, bar.YesterdayClose),
            BarField.Volume => (double)bar.Volume,
            BarField.Value => (double)bar.Value,
            BarField.Trades => (double)bar.Trades,
            _ => null
        };
    }

    private static double? Positive(decimal? value) => value is > 0 ? (double)value.Value : null;

    private static double? Percent(decimal price, decimal reference) =>
        price > 0 && reference > 0 ? (double)((price - reference) / reference * 100m) : null;
}
