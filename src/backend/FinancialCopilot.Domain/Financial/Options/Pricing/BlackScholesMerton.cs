namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>
/// Sensitivities of one option on one underlying share (multiply by the contract size for one contract).
/// The analytic values are kept in model units; the display units are derived here so every caller uses
/// the same conversion.
/// </summary>
/// <param name="Delta">Change in value per 1 unit (rial) of spot.</param>
/// <param name="Gamma">Change in delta per 1 unit (rial) of spot.</param>
/// <param name="ThetaPerYear">Change in value per year of calendar time passing (sign: value lost is negative).</param>
/// <param name="VegaPerUnitVolatility">Change in value per 1.00 (100 points) of volatility.</param>
/// <param name="RhoPerUnitRate">Change in value per 1.00 (100 percentage points) of the risk-free rate.</param>
public sealed record OptionGreeks(
    double Delta,
    double Gamma,
    double ThetaPerYear,
    double VegaPerUnitVolatility,
    double RhoPerUnitRate)
{
    /// <summary>Theta per calendar day: per year ÷ 365.</summary>
    public double ThetaPerCalendarDay => ThetaPerYear / PricingConventions.CalendarDaysPerYear;

    /// <summary>Vega per volatility point (σ from 30% to 31%): per 1.00 ÷ 100.</summary>
    public double VegaPerVolatilityPoint => VegaPerUnitVolatility / 100.0;

    /// <summary>Rho per percentage point of the rate: per 1.00 ÷ 100.</summary>
    public double RhoPerPercentagePoint => RhoPerUnitRate / 100.0;
}

/// <summary>Theoretical value and Greeks of one option.</summary>
public sealed record OptionValuation(double Price, OptionGreeks Greeks);

/// <summary>
/// Black–Scholes–Merton value of a European option with a continuous dividend yield (design 169,
/// sections 5.1 and 5.2). Iranian equity options are exercised at expiry, so the European model applies.
/// Pure and deterministic: no clock, no I/O.
/// </summary>
public static class BlackScholesMerton
{
    /// <summary>
    /// Below this total volatility σ√T the distribution of the log price at expiry is treated as a point:
    /// the option is worth its discounted forward intrinsic value, and gamma and vega are zero.
    /// </summary>
    public const double MinimumTotalVolatility = 1e-8;

    /// <summary>Payoff at expiry (T = 0): max(S − K, 0) for a call, max(K − S, 0) for a put.</summary>
    public static double Payoff(OptionRight right, double spot, double strike) =>
        right == OptionRight.Call ? Math.Max(spot - strike, 0) : Math.Max(strike - spot, 0);

    public static double Price(OptionRight right, PricingInputs inputs) => Terms.Of(inputs).Price(right);

    public static OptionGreeks Greeks(OptionRight right, PricingInputs inputs) => Terms.Of(inputs).Greeks(right);

    public static OptionValuation Value(OptionRight right, PricingInputs inputs)
    {
        var terms = Terms.Of(inputs);
        return new OptionValuation(terms.Price(right), terms.Greeks(right));
    }

    /// <summary>Vega per 1.00 of volatility; the same for a call and a put.</summary>
    public static double Vega(PricingInputs inputs) => Terms.Of(inputs).Vega;

    /// <summary>
    /// The no-arbitrage range of a European option's price: call in [max(S e^(−qT) − K e^(−rT), 0), S e^(−qT)],
    /// put in [max(K e^(−rT) − S e^(−qT), 0), K e^(−rT)].
    /// </summary>
    public static (double Floor, double Cap) NoArbitrageBounds(
        OptionRight right, double spot, double strike, double yearsToExpiry, double riskFreeRate, double dividendYield)
    {
        var discountedSpot = spot * Math.Exp(-dividendYield * yearsToExpiry);
        var discountedStrike = strike * Math.Exp(-riskFreeRate * yearsToExpiry);
        return right == OptionRight.Call
            ? (Math.Max(discountedSpot - discountedStrike, 0), discountedSpot)
            : (Math.Max(discountedStrike - discountedSpot, 0), discountedStrike);
    }

    private readonly record struct Terms(
        PricingInputs Inputs,
        double DiscountedSpot,
        double DiscountedStrike,
        double SqrtYears,
        double D1,
        double D2,
        bool Degenerate)
    {
        public static Terms Of(PricingInputs inputs)
        {
            ArgumentNullException.ThrowIfNull(inputs);

            var sqrtYears = Math.Sqrt(inputs.YearsToExpiry);
            var totalVolatility = inputs.Volatility * sqrtYears;
            var discountedSpot = inputs.Spot * Math.Exp(-inputs.DividendYield * inputs.YearsToExpiry);
            var discountedStrike = inputs.Strike * Math.Exp(-inputs.RiskFreeRate * inputs.YearsToExpiry);

            if (totalVolatility < MinimumTotalVolatility)
            {
                // σ√T → 0: N(d1) and N(d2) become 1 when the forward is above the strike and 0 below it.
                var moneyness = discountedSpot - discountedStrike;
                var limit = moneyness > 0 ? double.PositiveInfinity : double.NegativeInfinity;
                return new Terms(inputs, discountedSpot, discountedStrike, sqrtYears, limit, limit, true);
            }

            var d1 = (Math.Log(inputs.Spot / inputs.Strike)
                      + (inputs.RiskFreeRate - inputs.DividendYield + inputs.Volatility * inputs.Volatility / 2) * inputs.YearsToExpiry)
                     / totalVolatility;
            return new Terms(inputs, discountedSpot, discountedStrike, sqrtYears, d1, d1 - totalVolatility, false);
        }

        public double Vega => Degenerate ? 0 : DiscountedSpot * NormalDistribution.Pdf(D1) * SqrtYears;

        public double Price(OptionRight right) => right == OptionRight.Call
            ? DiscountedSpot * NormalDistribution.Cdf(D1) - DiscountedStrike * NormalDistribution.Cdf(D2)
            : DiscountedStrike * NormalDistribution.Cdf(-D2) - DiscountedSpot * NormalDistribution.Cdf(-D1);

        public OptionGreeks Greeks(OptionRight right)
        {
            var dividendDiscount = Math.Exp(-Inputs.DividendYield * Inputs.YearsToExpiry);
            var density = Degenerate ? 0 : NormalDistribution.Pdf(D1);
            var gamma = Degenerate ? 0 : dividendDiscount * density / (Inputs.Spot * Inputs.Volatility * SqrtYears);
            var decay = Degenerate ? 0 : -DiscountedSpot * density * Inputs.Volatility / (2 * SqrtYears);

            if (right == OptionRight.Call)
            {
                var nd1 = NormalDistribution.Cdf(D1);
                var nd2 = NormalDistribution.Cdf(D2);
                return new OptionGreeks(
                    dividendDiscount * nd1,
                    gamma,
                    decay - Inputs.RiskFreeRate * DiscountedStrike * nd2 + Inputs.DividendYield * DiscountedSpot * nd1,
                    Vega,
                    Inputs.Strike * Inputs.YearsToExpiry * Math.Exp(-Inputs.RiskFreeRate * Inputs.YearsToExpiry) * nd2);
            }

            var nMinusD1 = NormalDistribution.Cdf(-D1);
            var nMinusD2 = NormalDistribution.Cdf(-D2);
            return new OptionGreeks(
                -dividendDiscount * nMinusD1,
                gamma,
                decay + Inputs.RiskFreeRate * DiscountedStrike * nMinusD2 - Inputs.DividendYield * DiscountedSpot * nMinusD1,
                Vega,
                -Inputs.Strike * Inputs.YearsToExpiry * Math.Exp(-Inputs.RiskFreeRate * Inputs.YearsToExpiry) * nMinusD2);
        }
    }
}
