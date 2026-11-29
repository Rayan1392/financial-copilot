namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>Why no implied volatility was found for a market price.</summary>
public enum ImpliedVolatilityFailure
{
    None,

    /// <summary>A non-positive or non-finite spot, strike, time, price, or a non-finite rate or yield.</summary>
    InvalidInput,

    /// <summary>Less than one calendar day to expiry; the price carries almost no volatility information.</summary>
    ExpiryTooNear,

    /// <summary>The price is below the no-arbitrage floor (discounted intrinsic value).</summary>
    BelowIntrinsic,

    /// <summary>The price is at or above the no-arbitrage cap (S e^(−qT) for a call, K e^(−rT) for a put).</summary>
    AboveUpperBound,

    /// <summary>The price is above the floor but below the model price at the lowest volatility searched.</summary>
    BelowVolatilityRange,

    /// <summary>The price is below the cap but above the model price at the highest volatility searched.</summary>
    AboveVolatilityRange,

    /// <summary>The search did not reach the price tolerance within the iteration limit.</summary>
    NoConvergence
}

/// <summary>An implied volatility, or the reason there is none.</summary>
public sealed record ImpliedVolatilityResult(double? Volatility, ImpliedVolatilityFailure Failure, int Iterations)
{
    public bool IsSolved => Volatility is not null;

    public static ImpliedVolatilityResult Solved(double volatility, int iterations) =>
        new(volatility, ImpliedVolatilityFailure.None, iterations);

    public static ImpliedVolatilityResult Failed(ImpliedVolatilityFailure failure, int iterations = 0) =>
        new(null, failure, iterations);
}

/// <summary>
/// The volatility at which the Black–Scholes–Merton price equals a market price (design 169, section 5.4).
/// Newton–Raphson on vega from σ₀ = 0.5 inside a shrinking bracket, with a bisection step whenever vega is
/// too small or a Newton step leaves the bracket. Deterministic: fixed start, bounds, tolerance and limit.
/// </summary>
public static class ImpliedVolatilitySolver
{
    public const double MinVolatility = 0.01;
    public const double MaxVolatility = 5.0;
    public const int MaxIterations = 100;

    /// <summary>Absolute price tolerance, in the price's own unit (rial per share).</summary>
    public const double PriceTolerance = 1e-6;

    /// <summary>One calendar day, in years: the shortest time to expiry the solver accepts.</summary>
    public const double MinimumYearsToExpiry = 1 / PricingConventions.CalendarDaysPerYear;

    private const double InitialVolatility = 0.5;
    private const double MinimumVega = 1e-8;

    // When the bracket is narrower than this the volatility is known to double precision even if the
    // price cannot be matched to the tolerance (very large prices); the bracket midpoint is the answer.
    private const double VolatilityResolution = 1e-12;

    public static ImpliedVolatilityResult Solve(
        OptionRight right,
        double marketPrice,
        double spot,
        double strike,
        double yearsToExpiry,
        double riskFreeRate,
        double dividendYield = 0)
    {
        if (!(marketPrice > 0) || !double.IsFinite(marketPrice))
            return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.InvalidInput);
        if (yearsToExpiry >= 0 && yearsToExpiry < MinimumYearsToExpiry)
            return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.ExpiryTooNear);
        if (PricingInputs.TryCreate(spot, strike, yearsToExpiry, InitialVolatility, riskFreeRate, dividendYield, out var inputs)
            != PricingInputsRejection.None)
            return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.InvalidInput);

        var (floor, cap) = BlackScholesMerton.NoArbitrageBounds(right, spot, strike, yearsToExpiry, riskFreeRate, dividendYield);
        if (marketPrice < floor) return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.BelowIntrinsic);
        if (marketPrice >= cap) return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.AboveUpperBound);

        // The price rises with volatility, so the range of reachable prices is [price(min), price(max)].
        var priceAtMin = BlackScholesMerton.Price(right, inputs!.WithVolatility(MinVolatility));
        if (Math.Abs(priceAtMin - marketPrice) <= PriceTolerance) return ImpliedVolatilityResult.Solved(MinVolatility, 0);
        if (marketPrice < priceAtMin) return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.BelowVolatilityRange);

        var priceAtMax = BlackScholesMerton.Price(right, inputs.WithVolatility(MaxVolatility));
        if (Math.Abs(priceAtMax - marketPrice) <= PriceTolerance) return ImpliedVolatilityResult.Solved(MaxVolatility, 0);
        if (marketPrice > priceAtMax) return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.AboveVolatilityRange);

        var low = MinVolatility;
        var high = MaxVolatility;
        var volatility = InitialVolatility;
        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var trial = inputs.WithVolatility(volatility);
            var difference = BlackScholesMerton.Price(right, trial) - marketPrice;
            if (Math.Abs(difference) <= PriceTolerance) return ImpliedVolatilityResult.Solved(volatility, iteration);

            if (difference > 0) high = volatility;
            else low = volatility;
            if (high - low <= VolatilityResolution) return ImpliedVolatilityResult.Solved((low + high) / 2, iteration);

            var vega = BlackScholesMerton.Vega(trial);
            var next = vega >= MinimumVega ? volatility - difference / vega : double.NaN;
            volatility = next > low && next < high ? next : (low + high) / 2;
        }

        return ImpliedVolatilityResult.Failed(ImpliedVolatilityFailure.NoConvergence, MaxIterations);
    }
}
