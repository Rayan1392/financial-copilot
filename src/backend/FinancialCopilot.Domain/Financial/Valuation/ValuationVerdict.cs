namespace FinancialCopilot.Domain.Financial.Valuation;

/// <summary>Feature 184: where one valuation gauge of a share stands against its middle.</summary>
public enum GaugeVerdict
{
    /// <summary>Below the middle: the gauge sits in its green half.</summary>
    Green,
    /// <summary>At or above the middle.</summary>
    NotGreen,
    /// <summary>The gauge, its current value or its middle is not known.</summary>
    Missing
}

/// <summary>
/// Feature 184: the provider's position of a ratio gauge (P/E, P/S). The one owner of what the provider's status means:
/// 1 below the lower bound, 2 between the lower bound and the mean, 3 between the mean and the upper bound, 4 above the
/// upper bound; anything else is not ranked. The gauge card's position and the green verdict both read it here.
/// </summary>
public static class RatioGaugeStatus
{
    public const int BelowLowerBound = 1;
    public const int LowerBoundToMean = 2;
    public const int MeanToUpperBound = 3;
    public const int AboveUpperBound = 4;

    /// <summary>Below the historical mean (owner, 2026-12-05: «below the lower bound» counts too).</summary>
    public static bool IsBelowMean(int? status) => status is BelowLowerBound or LowerBoundToMean;

    public static bool IsRanked(int? status) => status is >= BelowLowerBound and <= AboveUpperBound;

    public static GaugeVerdict Verdict(int? status) =>
        IsBelowMean(status) ? GaugeVerdict.Green : IsRanked(status) ? GaugeVerdict.NotGreen : GaugeVerdict.Missing;
}

/// <summary>
/// Feature 184 requirement 1: the three valuation gauges of one share and whether all three are green. A share is
/// «all-green» when its P/E and its P/S are below their historical means and its price is below the median of its
/// equilibrium range (strictly: a price equal to the median is not green). A missing gauge is never green.
/// </summary>
public sealed record ValuationVerdict(GaugeVerdict Pe, GaugeVerdict Ps, GaugeVerdict Equilibrium)
{
    public bool IsAllGreen => Pe == GaugeVerdict.Green && Ps == GaugeVerdict.Green && Equilibrium == GaugeVerdict.Green;

    /// <summary>At least one gauge is missing (the share is left out for coverage, not for its values).</summary>
    public bool HasMissing => Pe == GaugeVerdict.Missing || Ps == GaugeVerdict.Missing || Equilibrium == GaugeVerdict.Missing;

    /// <param name="peStatus">The provider status of the P/E gauge; null when the share has no P/E gauge.</param>
    /// <param name="psStatus">The provider status of the P/S gauge; null when the share has no P/S gauge.</param>
    /// <param name="price">Today's price; null or not positive when none is known.</param>
    /// <param name="equilibriumMedian">The median of the equilibrium range; null when the share has no range.</param>
    public static ValuationVerdict Create(int? peStatus, int? psStatus, decimal? price, decimal? equilibriumMedian) =>
        new(RatioGaugeStatus.Verdict(peStatus), RatioGaugeStatus.Verdict(psStatus), EquilibriumVerdict(price, equilibriumMedian));

    public static GaugeVerdict EquilibriumVerdict(decimal? price, decimal? median) =>
        price is not > 0m || median is not > 0m
            ? GaugeVerdict.Missing
            : price.Value < median.Value ? GaugeVerdict.Green : GaugeVerdict.NotGreen;
}
