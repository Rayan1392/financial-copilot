using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.UnitTests.OptionSelection;

/// <summary>
/// Feature 196 task 5.4: the owner's hand-computed fixture (specs/196-option-decision-support/references/
/// option-fees-candidate.md §7). The rates are candidates pending official verification and live here only; production
/// configuration is unchanged. P = 2,000, K = 10,000, M = 1,000, N = 10 (IRR).
/// </summary>
public sealed class OptionFeeCandidate196Tests
{
    private const decimal Premium = 2_000m;
    private const decimal Strike = 10_000m;
    private const int Size = 1_000;
    private const long Contracts = 10;

    private static readonly OptionTradingCosts TseStock = new(0.00103m, 0.0005m, 0.005m);
    private static readonly OptionTradingCosts IfbBuy = new(0.00102m, 0.0005m, 0.005m);

    [Fact]
    public void Entry_fee_is_charged_on_the_premium_value()
    {
        Assert.Equal(20_020_600m, SelectionFormulas.PremiumPaid(Premium, TseStock) * Size * Contracts);
        Assert.Equal(20_020_400m, SelectionFormulas.PremiumPaid(Premium, IfbBuy) * Size * Contracts);
    }

    [Fact]
    public void Long_call_physical_exercise_cash_includes_the_exercise_fee_and_no_transfer_tax()
    {
        Assert.Equal(100_050_000m, SelectionFormulas.ExerciseCash(OptionRight.Call, Strike, Size, Contracts, TseStock));
    }

    [Fact]
    public void Long_put_physical_net_proceeds_take_the_exercise_fee_and_the_seller_tax()
    {
        Assert.Equal(99_450_000m, TseStock.PutEffectiveSalePrice(Strike, 0m) * Size * Contracts);
        Assert.Equal(0m, SelectionFormulas.ExerciseCash(OptionRight.Put, Strike, Size, Contracts, TseStock));
    }
}
