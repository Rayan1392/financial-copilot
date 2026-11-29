namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>Why a historical volatility estimate carries no figure.</summary>
public enum HistoricalVolatilityFlag
{
    None,

    /// <summary>Fewer daily returns than the window or the minimum needs ("not enough history").</summary>
    InsufficientHistory,

    /// <summary>A close used by the estimate is zero or negative.</summary>
    NonPositiveClose,

    /// <summary>A window, minimum or annualisation factor that cannot produce a sample standard deviation.</summary>
    InvalidInput
}

/// <summary>
/// Annualised close-to-close volatility over a number of daily log returns.
/// </summary>
/// <param name="WindowReturns">Returns the estimate asked for (30, 60, 90; for a whole series, the returns it has).</param>
/// <param name="ReturnsUsed">Returns the figure is computed from; 0 when there is no figure.</param>
/// <param name="AnnualizedVolatility">Sample standard deviation of the returns × √(trading days per year); null with a flag.</param>
public sealed record VolatilityEstimate(
    int WindowReturns,
    int ReturnsUsed,
    double? AnnualizedVolatility,
    HistoricalVolatilityFlag Flag)
{
    public static VolatilityEstimate Unavailable(int windowReturns, HistoricalVolatilityFlag flag) =>
        new(windowReturns, 0, null, flag);
}

/// <summary>
/// Historical volatility from an ordered daily close series (design 169, section 5.5): log returns
/// ln(Cₜ ÷ Cₜ₋₁), sample standard deviation (n − 1), annualised × √240 by default. The caller decides which
/// series it passes (raw or adjusted closes, trading days only); the kernel does no I/O.
/// </summary>
public static class HistoricalVolatility
{
    /// <summary>The windows shown for an underlying, in daily returns.</summary>
    public static readonly IReadOnlyList<int> StandardWindows = [30, 60, 90];

    /// <summary>
    /// Volatility over the latest <paramref name="windowReturns"/> returns, i.e. the latest
    /// <paramref name="windowReturns"/> + 1 closes. A window is computed only when it has all its returns.
    /// </summary>
    public static VolatilityEstimate ForWindow(
        IReadOnlyList<decimal> closesOldestFirst,
        int windowReturns,
        int tradingDaysPerYear = PricingConventions.TradingDaysPerYear)
    {
        ArgumentNullException.ThrowIfNull(closesOldestFirst);
        if (windowReturns < 2 || tradingDaysPerYear < 1)
            return VolatilityEstimate.Unavailable(windowReturns, HistoricalVolatilityFlag.InvalidInput);
        if (closesOldestFirst.Count < windowReturns + 1)
            return VolatilityEstimate.Unavailable(windowReturns, HistoricalVolatilityFlag.InsufficientHistory);

        return Estimate(closesOldestFirst, closesOldestFirst.Count - (windowReturns + 1), windowReturns, windowReturns, tradingDaysPerYear);
    }

    /// <summary>The 30, 60 and 90 return windows, in that order.</summary>
    public static IReadOnlyList<VolatilityEstimate> ForStandardWindows(
        IReadOnlyList<decimal> closesOldestFirst,
        int tradingDaysPerYear = PricingConventions.TradingDaysPerYear) =>
        StandardWindows.Select(window => ForWindow(closesOldestFirst, window, tradingDaysPerYear)).ToArray();

    /// <summary>
    /// Volatility over every return of the series, provided it has at least <paramref name="minimumReturns"/>.
    /// This is Feature 168's rule: up to 90 returns, a figure from 20 returns on.
    /// </summary>
    public static VolatilityEstimate OfSeries(
        IReadOnlyList<decimal> closesOldestFirst,
        int minimumReturns,
        int tradingDaysPerYear = PricingConventions.TradingDaysPerYear)
    {
        ArgumentNullException.ThrowIfNull(closesOldestFirst);
        var returns = Math.Max(closesOldestFirst.Count - 1, 0);
        if (minimumReturns < 2 || tradingDaysPerYear < 1)
            return VolatilityEstimate.Unavailable(returns, HistoricalVolatilityFlag.InvalidInput);
        if (returns < minimumReturns)
            return VolatilityEstimate.Unavailable(returns, HistoricalVolatilityFlag.InsufficientHistory);

        return Estimate(closesOldestFirst, 0, returns, returns, tradingDaysPerYear);
    }

    private static VolatilityEstimate Estimate(
        IReadOnlyList<decimal> closes, int first, int returnCount, int windowReturns, int tradingDaysPerYear)
    {
        for (var index = first; index <= first + returnCount; index++)
        {
            if (closes[index] <= 0)
                return VolatilityEstimate.Unavailable(windowReturns, HistoricalVolatilityFlag.NonPositiveClose);
        }

        var returns = new double[returnCount];
        for (var index = 0; index < returnCount; index++)
            returns[index] = Math.Log((double)closes[first + index + 1] / (double)closes[first + index]);

        var mean = returns.Average();
        var variance = returns.Sum(value => (value - mean) * (value - mean)) / (returns.Length - 1);
        var volatility = Math.Sqrt(variance * tradingDaysPerYear);
        return double.IsFinite(volatility)
            ? new VolatilityEstimate(windowReturns, returnCount, volatility, HistoricalVolatilityFlag.None)
            : VolatilityEstimate.Unavailable(windowReturns, HistoricalVolatilityFlag.InvalidInput);
    }
}
