namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>
/// Lifecycle state of a stored price-adjustment event (Feature 169, design 5.6).
/// <para>
/// <see cref="Pending"/> means the event is stored but not evaluated yet: the boundary rule that turns the
/// source date into an ex-date, and the verification against raw trades, come with the shared adjusted-price
/// service. Until then no event is applied to any price.
/// </para>
/// </summary>
public enum PriceAdjustmentEventStatus
{
    Pending,
    Verified,
    PartiallyVerified,
    Unverified,
    Mismatch,
    Conflict,
    Rejected,
    Superseded,
    MissingFromSource
}

/// <summary>Identity of the rows one source reports for one instrument and date.</summary>
public readonly record struct PriceAdjustmentGroupKey(long InsCode, DateOnly SourceDate);

/// <summary>
/// One row of the provider's adjustment history: the closing price of <see cref="SourceDate"/> before
/// (<see cref="UnadjustedPrice"/>) and after (<see cref="AdjustedPrice"/>) a corporate action.
/// </summary>
public sealed record PriceAdjustmentSourceRow(
    long InsCode,
    DateOnly SourceDate,
    decimal AdjustedPrice,
    decimal UnadjustedPrice)
{
    /// <summary>Significant digits kept for a factor.</summary>
    public const int FactorSignificantDigits = 12;

    public PriceAdjustmentGroupKey Key => new(InsCode, SourceDate);

    public bool HasPositivePrices => AdjustedPrice > 0 && UnadjustedPrice > 0;

    /// <summary>
    /// Adjusted ÷ unadjusted, rounded to <see cref="FactorSignificantDigits"/> significant digits; null
    /// when either price is not positive (such a row is rejected).
    /// </summary>
    public decimal? Factor => HasPositivePrices
        ? RoundToSignificantDigits(AdjustedPrice / UnadjustedPrice, FactorSignificantDigits)
        : null;

    /// <summary>Status a newly seen row starts with.</summary>
    public PriceAdjustmentEventStatus InitialStatus =>
        HasPositivePrices ? PriceAdjustmentEventStatus.Pending : PriceAdjustmentEventStatus.Rejected;

    internal static decimal RoundToSignificantDigits(decimal value, int digits)
    {
        if (value == 0) return 0;
        var magnitude = (int)Math.Floor(Math.Log10((double)Math.Abs(value)));
        var decimals = Math.Clamp(digits - 1 - magnitude, 0, 28);
        return Math.Round(value, decimals, MidpointRounding.AwayFromZero);
    }
}
