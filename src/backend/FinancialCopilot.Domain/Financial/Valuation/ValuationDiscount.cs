namespace FinancialCopilot.Domain.Financial.Valuation;

/// <summary>
/// Feature 190 requirement 1: how far each gauge of an all-green share sits below its middle, as a fraction of that
/// middle. P/E and P/S against their historical means, the price against the median of the equilibrium range. The one
/// owner of «how cheap against its own history»: the ranking card, its text and any later answer read it here.
/// Exact decimals; rounding is for display only.
/// </summary>
public sealed record ValuationDiscount
{
    private ValuationDiscount(decimal pe, decimal ps, decimal equilibrium)
    {
        Pe = pe;
        Ps = ps;
        Equilibrium = equilibrium;
    }

    /// <summary>(P/E mean − P/E) ÷ P/E mean; usually in (0, 1] for a green P/E.</summary>
    public decimal Pe { get; }

    /// <summary>(P/S mean − P/S) ÷ P/S mean; usually in (0, 1] for a green P/S.</summary>
    public decimal Ps { get; }

    /// <summary>(median − price) ÷ median; in (0, 1) for a green equilibrium gauge.</summary>
    public decimal Equilibrium { get; }

    /// <summary>The arithmetic mean of the three discounts (the default order, OQ-401).</summary>
    public decimal Average => (Pe + Ps + Equilibrium) / 3m;

    /// <summary>The smallest of the three discounts: how cheap the share is on its least cheap gauge.</summary>
    public decimal Weakest => Math.Min(Pe, Math.Min(Ps, Equilibrium));

    /// <summary>The discount the given order sorts by.</summary>
    public decimal By(ValuationDiscountOrder order) => order switch
    {
        ValuationDiscountOrder.Average => Average,
        ValuationDiscountOrder.Weakest => Weakest,
        ValuationDiscountOrder.Pe => Pe,
        ValuationDiscountOrder.Ps => Ps,
        ValuationDiscountOrder.Equilibrium => Equilibrium,
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "Unknown discount order.")
    };

    /// <summary>
    /// Only an all-green share has a discount: a share that is not green on every gauge is a caller error, since the
    /// green rule (<see cref="ValuationVerdict"/>) decides membership, not this object.
    /// </summary>
    public static ValuationDiscount Create(
        ValuationVerdict verdict, decimal pe, decimal peMean, decimal ps, decimal psMean, decimal price, decimal equilibriumMedian)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        if (!verdict.IsAllGreen)
            throw new ArgumentException("A valuation discount exists only for an all-green share.", nameof(verdict));
        if (peMean <= 0m || psMean <= 0m || equilibriumMedian <= 0m)
            throw new ArgumentException("A gauge middle must be positive.");
        return new ValuationDiscount(
            Below(pe, peMean),
            Below(ps, psMean),
            Below(price, equilibriumMedian));
    }

    /// <summary>
    /// A provider can mark a ratio green while today's value is at or above its mean (rounded strings); the discount
    /// then is zero, never negative, so the share stays in the list at the bottom of that order.
    /// </summary>
    private static decimal Below(decimal value, decimal middle) => Math.Max(0m, (middle - value) / middle);
}

/// <summary>Feature 190 requirement 2: what the all-green shares are ordered by (biggest discount first).</summary>
public enum ValuationDiscountOrder
{
    Average,
    Weakest,
    Pe,
    Ps,
    Equilibrium
}
