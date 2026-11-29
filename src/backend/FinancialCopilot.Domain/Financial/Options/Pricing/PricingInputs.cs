namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>Why a set of pricing inputs was refused.</summary>
public enum PricingInputsRejection
{
    None,
    NonPositiveSpot,
    NonPositiveStrike,
    NonPositiveTimeToExpiry,
    NonPositiveVolatility,
    NonFiniteRate,
    NonFiniteDividendYield
}

/// <summary>
/// Inputs of one Black–Scholes–Merton valuation, validated at construction: spot S &gt; 0, strike K &gt; 0,
/// years to expiry T &gt; 0 (calendar days ÷ 365), volatility σ &gt; 0 (annual, 0.30 = 30%), continuously
/// compounded risk-free rate r and continuous dividend yield q (both finite, 0.05 = 5%). An option at
/// expiry (T = 0) is worth its payoff; see <see cref="BlackScholesMerton.Payoff"/>.
/// </summary>
public sealed record PricingInputs
{
    private PricingInputs(double spot, double strike, double yearsToExpiry, double volatility, double riskFreeRate, double dividendYield)
    {
        Spot = spot;
        Strike = strike;
        YearsToExpiry = yearsToExpiry;
        Volatility = volatility;
        RiskFreeRate = riskFreeRate;
        DividendYield = dividendYield;
    }

    public double Spot { get; }

    public double Strike { get; }

    public double YearsToExpiry { get; }

    public double Volatility { get; }

    public double RiskFreeRate { get; }

    public double DividendYield { get; }

    public static PricingInputsRejection TryCreate(
        double spot,
        double strike,
        double yearsToExpiry,
        double volatility,
        double riskFreeRate,
        double dividendYield,
        out PricingInputs? inputs)
    {
        inputs = null;
        var rejection = Validate(spot, strike, yearsToExpiry, volatility, riskFreeRate, dividendYield);
        if (rejection != PricingInputsRejection.None) return rejection;

        inputs = new PricingInputs(spot, strike, yearsToExpiry, volatility, riskFreeRate, dividendYield);
        return PricingInputsRejection.None;
    }

    /// <summary>Creates the inputs or throws <see cref="ArgumentOutOfRangeException"/> naming the rejected input.</summary>
    public static PricingInputs Create(
        double spot, double strike, double yearsToExpiry, double volatility, double riskFreeRate, double dividendYield = 0)
    {
        var rejection = TryCreate(spot, strike, yearsToExpiry, volatility, riskFreeRate, dividendYield, out var inputs);
        return rejection == PricingInputsRejection.None ? inputs! : throw Rejected(rejection);
    }

    /// <summary>The same contract and market at another volatility (used by the implied volatility solver).</summary>
    public PricingInputs WithVolatility(double volatility) =>
        Create(Spot, Strike, YearsToExpiry, volatility, RiskFreeRate, DividendYield);

    private static ArgumentOutOfRangeException Rejected(PricingInputsRejection rejection) =>
        new(rejection switch
        {
            PricingInputsRejection.NonPositiveSpot => "spot",
            PricingInputsRejection.NonPositiveStrike => "strike",
            PricingInputsRejection.NonPositiveTimeToExpiry => "yearsToExpiry",
            PricingInputsRejection.NonPositiveVolatility => "volatility",
            PricingInputsRejection.NonFiniteRate => "riskFreeRate",
            _ => "dividendYield"
        }, $"Pricing inputs rejected: {rejection}.");

    private static PricingInputsRejection Validate(
        double spot, double strike, double yearsToExpiry, double volatility, double riskFreeRate, double dividendYield)
    {
        if (!(spot > 0) || !double.IsFinite(spot)) return PricingInputsRejection.NonPositiveSpot;
        if (!(strike > 0) || !double.IsFinite(strike)) return PricingInputsRejection.NonPositiveStrike;
        if (!(yearsToExpiry > 0) || !double.IsFinite(yearsToExpiry)) return PricingInputsRejection.NonPositiveTimeToExpiry;
        if (!(volatility > 0) || !double.IsFinite(volatility)) return PricingInputsRejection.NonPositiveVolatility;
        if (!double.IsFinite(riskFreeRate)) return PricingInputsRejection.NonFiniteRate;
        if (!double.IsFinite(dividendYield)) return PricingInputsRejection.NonFiniteDividendYield;
        return PricingInputsRejection.None;
    }
}
