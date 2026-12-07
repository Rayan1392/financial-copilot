using System;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>Why a contract figure has no value (Feature 170). A missing figure is never shown as zero.</summary>
public enum ContractFigureGap
{
    None,

    /// <summary>No risk-free rate is in force on the valuation date.</summary>
    NoRiskFreeRate,

    /// <summary>No complete historical volatility window of the underlying.</summary>
    NoHistoricalVolatility,

    /// <summary>The price basis has no market price (no usable mid and no trade on the trading date).</summary>
    NoMarketPrice,

    /// <summary>The contract expires on the valuation date: no time is left for implied volatility or Greeks.</summary>
    AtExpiry,

    /// <summary>The bid–ask implied volatility range needs both level-1 sides of a current book.</summary>
    NoTwoSidedBook,

    /// <summary>The implied volatility solver found no volatility; its reason is carried with the figure.</summary>
    ImpliedVolatilityNotSolved,

    /// <summary>Neither a market price nor a theoretical value exists to compute the figure from.</summary>
    NoPrice
}

/// <summary>One figure, or the reason it has none.</summary>
public sealed record AnalyticsFigure(double? Value, ContractFigureGap Gap)
{
    public static AnalyticsFigure Of(double value) => new(value, ContractFigureGap.None);

    public static AnalyticsFigure Missing(ContractFigureGap gap) => new(null, gap);
}

/// <summary>An implied volatility, or why there is none (the solver's own reason when it ran).</summary>
public sealed record ImpliedVolatilityFigure(double? Value, ContractFigureGap Gap, ImpliedVolatilityFailure SolverFailure)
{
    public static ImpliedVolatilityFigure Missing(ContractFigureGap gap) => new(null, gap, ImpliedVolatilityFailure.None);

    public static ImpliedVolatilityFigure From(ImpliedVolatilityResult result) =>
        result.Volatility is { } value
            ? new ImpliedVolatilityFigure(value, ContractFigureGap.None, ImpliedVolatilityFailure.None)
            : new ImpliedVolatilityFigure(null, ContractFigureGap.ImpliedVolatilityNotSolved, result.Failure);
}

/// <summary>The terms of one listed option.</summary>
public sealed record ListedOptionTerms(OptionRight Right, decimal Strike, int ContractSize, DateOnly ExpiryDate);

/// <summary>
/// Fee rates applied to a position (Feature 168's formulas): the trade fee on the premium, the exercise fee on the
/// strike, and the transfer tax on the strike paid by the side that delivers the underlying (zero for fund units).
/// </summary>
public sealed record OptionTradingCosts(decimal TradeRate, decimal ExerciseRate, decimal TransferTaxAtExercise)
{
    /// <summary>Per-share premium paid for a bought option, fees included: p(1 + f_t).</summary>
    public decimal PremiumPaid(decimal premium) => premium * (1 + TradeRate);

    /// <summary>
    /// Feature 188: per-share amount a put holder receives at exercise after the exercise fee and the transfer tax on the
    /// delivered underlying: F = K(1 − f_e − τ). The one owner of this formula (Feature 168 put view and the hedge optimizer).
    /// </summary>
    public decimal PutFloor(decimal strike) => strike * (1 - ExerciseRate - TransferTaxAtExercise);

    /// <summary>Feature 168's effective sale price of a bought put: F − p(1 + f_t) (the hedge optimizer's net floor e).</summary>
    public decimal PutEffectiveSalePrice(decimal strike, decimal premium) => PutFloor(strike) - PremiumPaid(premium);
}

/// <summary>Everything one contract's figures are computed from. The valuation date is an input, never a clock.</summary>
/// <param name="AnnualEffectiveRate">The risk-free rate in force on the valuation date (0.30 = 30%); null when none.</param>
/// <param name="HistoricalVolatility">The underlying's HV estimates (30/60/90 windows) as of the valuation date.</param>
/// <param name="Quantity">Contracts in the position, at least 1.</param>
public sealed record ContractAnalyticsInputs(
    ListedOptionTerms Contract,
    decimal UnderlyingPrice,
    DateOnly ValuationDate,
    decimal? AnnualEffectiveRate,
    IReadOnlyList<VolatilityEstimate> HistoricalVolatility,
    OptionPriceBasis Basis,
    OptionTradingCosts Costs,
    int Quantity);

/// <summary>The historical volatility the theoretical value uses, and the window it came from.</summary>
public sealed record ModelVolatility(int WindowReturns, double Volatility);

/// <summary>The volatility the Greeks were computed at.</summary>
public enum GreeksVolatilitySource
{
    /// <summary>The implied volatility at the price basis.</summary>
    ImpliedAtBasis,

    /// <summary>The model's historical volatility, used when the basis has no implied volatility.</summary>
    Historical
}

/// <summary>Which price the break-even, leverages and position value use.</summary>
public enum AnalyticsPriceSource
{
    MarketBasis,
    Theoretical
}

/// <summary>Greeks per share, or why there are none, with the volatility they were computed at.</summary>
public sealed record GreeksFigure(OptionGreeks? PerShare, double? Volatility, GreeksVolatilitySource? Source, ContractFigureGap Gap)
{
    public static GreeksFigure Missing(ContractFigureGap gap) => new(null, null, null, gap);

    /// <summary>Greeks per share × a number of shares (one contract: × contract size; a position: × size × n).</summary>
    public OptionGreeks? Times(double shares) => PerShare is { } greeks
        ? new OptionGreeks(
            greeks.Delta * shares,
            greeks.Gamma * shares,
            greeks.ThetaPerYear * shares,
            greeks.VegaPerUnitVolatility * shares,
            greeks.RhoPerUnitRate * shares)
        : null;
}

/// <summary>
/// Every figure of one contract (Feature 170, requirement 2), in the kernel's units: rial per share unless named,
/// volatilities and rates as fractions. Rounding belongs to the payload boundary.
/// </summary>
public sealed record ContractAnalytics(
    int DaysToExpiry,
    double YearsToExpiry,
    double? ContinuousRate,
    ModelVolatility? ModelVolatility,
    AnalyticsFigure TheoreticalValue,
    AnalyticsFigure DifferenceFromMarket,
    ImpliedVolatilityFigure ImpliedAtBasis,
    ImpliedVolatilityFigure ImpliedAtBid,
    ImpliedVolatilityFigure ImpliedAtAsk,
    GreeksFigure Greeks,
    double IntrinsicValue,
    AnalyticsFigure TimeValueAtMarket,
    AnalyticsFigure TimeValueAtTheoretical,
    AnalyticsPriceSource? PriceSource,
    AnalyticsFigure BreakEven,
    AnalyticsFigure BreakEvenDistance,
    AnalyticsFigure SimpleLeverage,
    AnalyticsFigure EffectiveLeverage,
    double MoneynessRatio,
    OptionMoneyness Moneyness,
    int Quantity,
    AnalyticsFigure PositionValue)
{
    public OptionGreeks? GreeksPerContract(int contractSize) => Greeks.Times(contractSize);

    public OptionGreeks? GreeksOfPosition(int contractSize) => Greeks.Times((double)contractSize * Quantity);
}

/// <summary>
/// The single owner of per-contract option figures (Feature 170; reused by 171 and 172). Uses the Feature 169
/// kernel — Black–Scholes–Merton with q = 0, the implied volatility solver and the pricing conventions — and adds
/// no formula of its own beyond the fee arithmetic of Feature 168. Pure and deterministic.
/// </summary>
public static class ContractAnalyticsCalculator
{
    /// <summary>The window the theoretical value prefers (HV90); otherwise the longest complete window.</summary>
    public const int PreferredVolatilityWindow = 90;

    public const int MaxQuantity = 100_000;

    /// <summary>
    /// The smallest theoretical value, in rial, that stands in for a missing market price (BUG-070). Below one rial no
    /// order can be placed, and dividing by it gives meaningless or unrepresentable leverages.
    /// </summary>
    public const double MinimumModelPrice = 1d;

    public static ContractAnalytics Calculate(ContractAnalyticsInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var contract = inputs.Contract;
        if (inputs.UnderlyingPrice <= 0) throw new ArgumentOutOfRangeException(nameof(inputs), "The underlying price must be positive.");
        if (contract.Strike <= 0) throw new ArgumentOutOfRangeException(nameof(inputs), "The strike must be positive.");
        if (contract.ContractSize < 1) throw new ArgumentOutOfRangeException(nameof(inputs), "The contract size must be at least 1.");
        if (inputs.Quantity is < 1 or > MaxQuantity) throw new ArgumentOutOfRangeException(nameof(inputs), "The quantity must be 1–100,000.");
        var days = contract.ExpiryDate.DayNumber - inputs.ValuationDate.DayNumber;
        if (days < 0) throw new ArgumentOutOfRangeException(nameof(inputs), "The contract has expired.");

        var right = contract.Right;
        var spot = (double)inputs.UnderlyingPrice;
        var strike = (double)contract.Strike;
        var years = PricingConventions.YearsFromCalendarDays(days);
        double? rate = inputs.AnnualEffectiveRate is { } annual
            ? PricingConventions.ContinuousRateFromAnnualEffective((double)annual)
            : null;
        var modelVolatility = ChooseModelVolatility(inputs.HistoricalVolatility);
        var basisPrice = inputs.Basis.Price is { } basis ? (double)basis : (double?)null;

        var theoretical = Theoretical(right, spot, strike, years, rate, modelVolatility);
        var difference = theoretical.Value is { } theory && basisPrice is { } market
            ? AnalyticsFigure.Of((theory - market) / market)
            : AnalyticsFigure.Missing(theoretical.Value is null ? theoretical.Gap : ContractFigureGap.NoMarketPrice);

        var impliedAtBasis = Implied(right, basisPrice, spot, strike, years, rate, ContractFigureGap.NoMarketPrice);
        var (impliedAtBid, impliedAtAsk) = inputs.Basis.HasTwoSidedBook
            ? (Implied(right, (double?)inputs.Basis.Bid, spot, strike, years, rate, ContractFigureGap.NoTwoSidedBook),
               Implied(right, (double?)inputs.Basis.Ask, spot, strike, years, rate, ContractFigureGap.NoTwoSidedBook))
            : (ImpliedVolatilityFigure.Missing(ContractFigureGap.NoTwoSidedBook), ImpliedVolatilityFigure.Missing(ContractFigureGap.NoTwoSidedBook));

        var greeks = Greeks(right, spot, strike, years, rate, impliedAtBasis, modelVolatility);
        var intrinsic = BlackScholesMerton.Payoff(right, spot, strike);

        var (price, source) = basisPrice is { } observed && observed > 0
            ? (observed, AnalyticsPriceSource.MarketBasis)
            : theoretical.Value is { } model && model >= MinimumModelPrice
                ? (model, AnalyticsPriceSource.Theoretical)
                : ((double?)null, (AnalyticsPriceSource?)null);

        var breakEven = price is { } p ? AnalyticsFigure.Of(BreakEven(right, strike, p, inputs.Costs)) : AnalyticsFigure.Missing(ContractFigureGap.NoPrice);
        var breakEvenDistance = breakEven.Value is { } level ? AnalyticsFigure.Of((level - spot) / spot) : breakEven;
        var simpleLeverage = price is { } q ? AnalyticsFigure.Of(spot / q) : AnalyticsFigure.Missing(ContractFigureGap.NoPrice);
        var effectiveLeverage = price is not { } r
            ? AnalyticsFigure.Missing(ContractFigureGap.NoPrice)
            : greeks.PerShare is { } perShare
                ? AnalyticsFigure.Of(perShare.Delta * spot / r)
                : AnalyticsFigure.Missing(greeks.Gap);
        var positionValue = price is { } v
            ? AnalyticsFigure.Of(v * contract.ContractSize * inputs.Quantity)
            : AnalyticsFigure.Missing(ContractFigureGap.NoPrice);

        return new ContractAnalytics(
            days,
            years,
            rate,
            modelVolatility,
            theoretical,
            difference,
            impliedAtBasis,
            impliedAtBid,
            impliedAtAsk,
            greeks,
            intrinsic,
            basisPrice is { } atMarket ? AnalyticsFigure.Of(atMarket - intrinsic) : AnalyticsFigure.Missing(ContractFigureGap.NoMarketPrice),
            theoretical.Value is { } atModel ? AnalyticsFigure.Of(atModel - intrinsic) : AnalyticsFigure.Missing(theoretical.Gap),
            source,
            breakEven,
            breakEvenDistance,
            simpleLeverage,
            effectiveLeverage,
            spot / strike,
            OptionMoneynessRule.Of(right == OptionRight.Call, inputs.UnderlyingPrice, contract.Strike),
            inputs.Quantity,
            positionValue);
    }

    /// <summary>HV90 when it has a figure; otherwise the longest window that has one; otherwise none.</summary>
    public static ModelVolatility? ChooseModelVolatility(IReadOnlyList<VolatilityEstimate> estimates)
    {
        ArgumentNullException.ThrowIfNull(estimates);
        var complete = estimates
            .Where(estimate => estimate.Flag == HistoricalVolatilityFlag.None && estimate.AnnualizedVolatility is > 0)
            .ToArray();
        var chosen = complete.FirstOrDefault(estimate => estimate.WindowReturns == PreferredVolatilityWindow)
                     ?? complete.OrderByDescending(estimate => estimate.WindowReturns).FirstOrDefault();
        return chosen is null ? null : new ModelVolatility(chosen.WindowReturns, chosen.AnnualizedVolatility!.Value);
    }

    /// <summary>
    /// Break-even underlying price at expiry with fees (Feature 168). A call holder pays the premium with the trade
    /// fee and the strike with the exercise fee; a put holder receives the strike less the exercise fee and the
    /// transfer tax on the delivered underlying, less the premium paid with the trade fee.
    /// </summary>
    public static double BreakEven(OptionRight right, double strike, double premium, OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(costs);
        var trade = (double)costs.TradeRate;
        var exercise = (double)costs.ExerciseRate;
        var tax = (double)costs.TransferTaxAtExercise;
        return right == OptionRight.Call
            ? strike * (1 + exercise) + premium * (1 + trade)
            : strike * (1 - exercise - tax) - premium * (1 + trade);
    }

    private static AnalyticsFigure Theoretical(
        OptionRight right, double spot, double strike, double years, double? rate, ModelVolatility? volatility)
    {
        // An option at expiry is worth its payoff; no rate or volatility is needed.
        if (years <= 0) return AnalyticsFigure.Of(BlackScholesMerton.Payoff(right, spot, strike));
        if (rate is not { } r) return AnalyticsFigure.Missing(ContractFigureGap.NoRiskFreeRate);
        if (volatility is null) return AnalyticsFigure.Missing(ContractFigureGap.NoHistoricalVolatility);
        var inputs = PricingInputs.Create(spot, strike, years, volatility.Volatility, r);
        return AnalyticsFigure.Of(BlackScholesMerton.Price(right, inputs));
    }

    private static ImpliedVolatilityFigure Implied(
        OptionRight right, double? price, double spot, double strike, double years, double? rate, ContractFigureGap noPrice)
    {
        if (price is not { } marketPrice || marketPrice <= 0) return ImpliedVolatilityFigure.Missing(noPrice);
        if (years <= 0) return ImpliedVolatilityFigure.Missing(ContractFigureGap.AtExpiry);
        if (rate is not { } r) return ImpliedVolatilityFigure.Missing(ContractFigureGap.NoRiskFreeRate);
        return ImpliedVolatilityFigure.From(ImpliedVolatilitySolver.Solve(right, marketPrice, spot, strike, years, r));
    }

    /// <summary>Greeks at the implied volatility of the price basis when it is solved, otherwise at the model's HV.</summary>
    private static GreeksFigure Greeks(
        OptionRight right, double spot, double strike, double years, double? rate,
        ImpliedVolatilityFigure impliedAtBasis, ModelVolatility? modelVolatility)
    {
        if (years <= 0) return GreeksFigure.Missing(ContractFigureGap.AtExpiry);
        if (rate is not { } r) return GreeksFigure.Missing(ContractFigureGap.NoRiskFreeRate);
        var (volatility, source) = impliedAtBasis.Value is { } implied
            ? (implied, GreeksVolatilitySource.ImpliedAtBasis)
            : modelVolatility is not null
                ? (modelVolatility.Volatility, GreeksVolatilitySource.Historical)
                : ((double?)null, (GreeksVolatilitySource?)null);
        if (volatility is not { } sigma) return GreeksFigure.Missing(ContractFigureGap.NoHistoricalVolatility);
        var greeks = BlackScholesMerton.Greeks(right, PricingInputs.Create(spot, strike, years, sigma, r));
        return new GreeksFigure(greeks, sigma, source, ContractFigureGap.None);
    }
}
