using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.OptionPractice;

/// <summary>
/// Exercising a position at expiry on Feature 171's assumption: physical settlement on request, the share valued at the
/// underlying's price of that date. A call pays the strike and the exercise fee and sells the shares at that price; a put
/// buys them at that price, delivers them and receives the strike less the exercise fee and the transfer tax. A test
/// holds the result equal to Feature 171's figure.
/// </summary>
/// <param name="Pays">The strike (call) or the shares (put).</param>
/// <param name="Receives">The shares (call) or the strike (put).</param>
/// <param name="RequiredCash">What the free cash must cover: the strike and the fee, or the shares.</param>
public sealed record PracticeSettlement(Rial Pays, Rial Receives, Rial Fee, Rial Tax, Rial RequiredCash)
{
    /// <summary>What exercising changes in the cash; negative when it is a loss.</summary>
    public Rial Net => Receives - Pays - Fee - Tax;

    public static PracticeSettlement Of(PracticeContract contract, int quantity, decimal underlyingPrice, PracticeFees fees)
    {
        var costs = CostsOf(contract, fees);
        var call = contract.Side == PracticeOptionSide.Call;
        var shares = (decimal)contract.Size * quantity;
        var strike = contract.Strike * shares;
        var value = underlyingPrice * shares;
        var fee = Rial.Ceiling(strike * costs.ExerciseRate);
        var tax = call ? Rial.Zero : Rial.Ceiling(strike * costs.TransferTaxAtExercise);
        var pays = Rial.Ceiling(call ? strike : value);
        return new PracticeSettlement(pays, Rial.Floor(call ? value : strike), fee, tax, call ? pays + fee : pays);
    }

    /// <summary>Break-even at expiry (Feature 170) as a line in the premium: <c>AtZero + PerRial × premium</c>.</summary>
    public static (decimal AtZero, decimal PerRial) BreakEvenLine(PracticeContract contract, PracticeFees fees)
    {
        var costs = CostsOf(contract, fees);
        var right = contract.Side == PracticeOptionSide.Call ? OptionRight.Call : OptionRight.Put;
        var atZero = ContractAnalyticsCalculator.BreakEven(right, (double)contract.Strike, 0, costs);
        var atOne = ContractAnalyticsCalculator.BreakEven(right, (double)contract.Strike, 1, costs);
        return (Math.Round((decimal)atZero, 6), Math.Round((decimal)(atOne - atZero), 6));
    }

    private static OptionTradingCosts CostsOf(PracticeContract contract, PracticeFees fees)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(fees);
        return new OptionTradingCosts(fees.Trade, fees.Exercise, fees.TransferTaxOf(contract));
    }
}
