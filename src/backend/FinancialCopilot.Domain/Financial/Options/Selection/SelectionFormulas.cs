using System;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>
/// Feature 196 task 5.1 (Gate condition C3): the per-share formulas of a bought option, one function each, with their fee
/// and tax bases written out. The trade fee is on the premium value (the buyer pays it); the exercise fee is on the strike
/// value (the holder pays it); the transfer tax is on the sale value of the delivered share, so a put holder (who sells the
/// share) pays it and a call holder (who buys the share) does not. Exact decimal arithmetic, rial per share.
/// </summary>
public static class SelectionFormulas
{
    /// <summary>Premium paid per share with the trade fee: p(1 + f_t).</summary>
    public static decimal PremiumPaid(decimal premium, OptionTradingCosts costs)
    {
        Guard(premium);
        return premium * (1 + costs.TradeRate);
    }

    /// <summary>
    /// The underlying price at expiry where the position neither gains nor loses, fees included:
    /// call K(1 + f_e) + p(1 + f_t); put K(1 − f_e − τ) − p(1 + f_t).
    /// </summary>
    public static decimal BreakEven(OptionRight right, decimal strike, decimal premium, OptionTradingCosts costs)
    {
        Guard(strike);
        return right == OptionRight.Call
            ? strike * (1 + costs.ExerciseRate) + PremiumPaid(premium, costs)
            : costs.PutEffectiveSalePrice(strike, premium);
    }

    /// <summary>Distance from today's price to the break-even in the direction the option needs (negative = already past it).</summary>
    public static decimal BreakEvenDistance(OptionRight right, decimal spot, decimal breakEven)
    {
        Guard(spot);
        return right == OptionRight.Call ? breakEven / spot - 1 : 1 - breakEven / spot;
    }

    /// <summary>Intrinsic value per share today: max(S − K, 0) for a call, max(K − S, 0) for a put.</summary>
    public static decimal Intrinsic(OptionRight right, decimal spot, decimal strike) =>
        Math.Max(right == OptionRight.Call ? spot - strike : strike - spot, 0m);

    /// <summary>
    /// What is paid above intrinsic value, as a share of today's price: (max(p − intrinsic, 0) + p·f_t) ÷ S.
    /// </summary>
    public static decimal EffectiveCost(OptionRight right, decimal spot, decimal strike, decimal premium, OptionTradingCosts costs)
    {
        Guard(spot);
        var timeValue = Math.Max(premium - Intrinsic(right, spot, strike), 0m);
        return (timeValue + premium * costs.TradeRate) / spot;
    }

    /// <summary>
    /// Goal «acquire_underlying»: the effective price per share of the trade made through exercise. Call (buy the share):
    /// K(1 + f_e) + p(1 + f_t). Put (sell the share): K(1 − f_e − τ) − p(1 + f_t).
    /// </summary>
    public static decimal EffectiveSharePrice(OptionRight right, decimal strike, decimal premium, OptionTradingCosts costs) =>
        BreakEven(right, strike, premium, costs);

    /// <summary>
    /// Cash a call holder pays at exercise for <paramref name="contracts"/> contracts: n × size × K × (1 + f_e). A put
    /// holder pays no cash (it delivers shares and receives K(1 − f_e − τ) per share), so its need is zero.
    /// </summary>
    public static decimal ExerciseCash(OptionRight right, decimal strike, int contractSize, long contracts, OptionTradingCosts costs)
    {
        Guard(strike);
        if (contractSize <= 0) throw new ArgumentOutOfRangeException(nameof(contractSize));
        if (contracts < 0) throw new ArgumentOutOfRangeException(nameof(contracts));
        return right == OptionRight.Call ? contracts * contractSize * strike * (1 + costs.ExerciseRate) : 0m;
    }

    /// <summary>
    /// Profit or loss per share at expiry for an underlying price, held to expiry. The holder exercises only when the
    /// payoff beats the exercise costs (call S − K − f_e·K &gt; 0; put K − S − f_e·K − τ·K &gt; 0); otherwise the
    /// option lapses and the premium paid is lost.
    /// </summary>
    public static decimal ExpiryProfitLoss(OptionRight right, decimal strike, decimal premium, decimal priceAtExpiry, OptionTradingCosts costs)
    {
        if (priceAtExpiry < 0) throw new ArgumentOutOfRangeException(nameof(priceAtExpiry));
        var settlement = right == OptionRight.Call
            ? priceAtExpiry - strike - costs.ExerciseRate * strike
            : strike - priceAtExpiry - costs.ExerciseRate * strike - costs.TransferTaxAtExercise * strike;
        return Math.Max(settlement, 0m) - PremiumPaid(premium, costs);
    }

    /// <summary>Simple leverage S ÷ p.</summary>
    public static decimal SimpleLeverage(decimal spot, decimal premium)
    {
        Guard(premium);
        return spot / premium;
    }

    private static void Guard(decimal value)
    {
        if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value), "Prices must be positive.");
    }
}
