using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 change «hedge-cost-and-wording»: protection verdict apart from the cost level (D1, OQ-539), the reference
/// value of the puts (D2, OQ-540), the upward breakeven and the locked price (D3, OQ-541). The اهرم-like case mirrors the
/// owner's 17,100-unit answer (30 Dey, 42 days): puts ≈3% in the money, loss if unchanged ≈8% (≈70% a year).
/// </summary>
public sealed class HedgeCostAndWording188Tests
{
    private static readonly OptionTradingCosts NoFees = new(0m, 0m, 0m);
    private static readonly OptionTradingCosts Fees = new(0.00103m, 0.0005m, 0.005m);
    private static readonly DateOnly Expiry = new(2027, 1, 20);
    private static readonly HedgeRequest Ahrom = new(17_100, 116_400);
    private static readonly HedgeEffectivenessPolicy Policy = HedgeEffectivenessPolicy.Default;

    private static HedgeAssessedLeg Leg(long strike, long ask, long contracts) => new($"P{strike}", strike, ask, 1_000, contracts);

    [Fact]
    public void InTheMoneyHedgeOfALeveragedFund_ProtectsEffectively_AtAHighCost_AndLocksThePrice()
    {
        var assessment = HedgeAssessor.Assess(Ahrom, NoFees, Expiry, 42, [Leg(120_000, 13_025, 17)], Policy);

        Assert.Equal(17_000, assessment.CoveredShares);
        Assert.Equal(0.0805m, Math.Round(assessment.CostIfUnchangedRatio, 4));
        Assert.Equal(0.70m, Math.Round(assessment.AnnualCostRatio, 2));
        Assert.Equal(0.73m, Math.Round(assessment.StressReduction, 2));
        Assert.Equal(HedgeVerdict.Effective, assessment.Verdict);
        Assert.Empty(assessment.Shortfalls);
        // Change «hedge-profiles-and-explainability» (OQ-619): 70% a year is above 60%; the tier is unchanged.
        Assert.Equal(HedgeCostLevel.VeryHigh, assessment.CostLevel);
        Assert.True(assessment.PriceLocked);
        Assert.Equal(1, HedgePresentation.TierOf(assessment));
    }

    [Fact]
    public void FarOrWeakHedges_KeepTheirVerdict_WithoutTheCostGate()
    {
        var holding = new HedgeRequest(200_000, 2_500);

        var far = HedgeAssessor.Assess(holding, NoFees, Expiry, 65, [Leg(2_000, 40, 200)], Policy);
        var thin = HedgeAssessor.Assess(holding, NoFees, Expiry, 65, [Leg(2_400, 120, 50)], Policy);

        Assert.Equal(HedgeVerdict.NotEffective, far.Verdict);
        Assert.Equal([HedgeShortfall.FarStrike, HedgeShortfall.WeakEffect], far.Shortfalls);
        Assert.Equal(HedgeVerdict.NotEffective, thin.Verdict);
        Assert.Contains(HedgeShortfall.Illiquid, thin.Shortfalls);
        Assert.DoesNotContain(HedgeShortfall.Expensive, far.Shortfalls.Concat(thin.Shortfalls));
        Assert.False(far.PriceLocked);
    }

    [Theory]
    [InlineData(120_000, 13_025, 17)]
    [InlineData(110_000, 2_500, 14)]
    [InlineData(118_000, 6_000, 10)]
    public void TheUpsideBreakeven_IsWhereSharesAndPutsMakeNoLoss_WithFees(long strike, long ask, long contracts)
    {
        // Never more than ⌊17,100 ÷ 1,000⌋ = 17 contracts in all (OQ-402).
        var legs = new[] { Leg(strike, ask, contracts), Leg(100_000, 900, 17 - contracts) }.Where(leg => leg.Contracts > 0).ToArray();
        var assessment = HedgeAssessor.Assess(Ahrom, Fees, Expiry, 42, legs, Policy);
        var position = HedgeAssessor.PositionOf(Ahrom, Expiry, legs);

        var up = Assert.IsType<decimal>(assessment.UpsideBreakevenPriceRial);
        Assert.True(up > Ahrom.CurrentPriceRial);
        Assert.InRange(StrategyScenarioCalculator.ProfitLossAtExpiry(position, Fees, up), -1m, 1m);
        Assert.True(StrategyScenarioCalculator.ProfitLossAtExpiry(position, Fees, up - 10) < 0);
    }

    [Fact]
    public void AnOutOfTheMoneyHedge_DoesNotLockThePrice()
    {
        var assessment = HedgeAssessor.Assess(Ahrom, NoFees, Expiry, 42, [Leg(105_000, 2_000, 17)], Policy);

        Assert.False(assessment.PriceLocked);
        Assert.Equal(116_400m + (17_000m * 2_000m / 17_100m), assessment.UpsideBreakevenPriceRial);
    }

    [Fact]
    public void TheFairPremiumRatio_IsTheAsksOverTheBlackScholesValue_AndNullWithoutInputs()
    {
        var legs = new[] { Leg(120_000, 13_025, 17) };
        var market = new HedgeMarketReference(0.60m, 0.30m);

        var withMarket = HedgeAssessor.Assess(Ahrom, NoFees, Expiry, 42, legs, Policy, market);
        var without = HedgeAssessor.Assess(Ahrom, NoFees, Expiry, 42, legs, Policy);

        var fair = BlackScholesMerton.Price(OptionRight.Put, PricingInputs.Create(
            116_400, 120_000, PricingConventions.YearsFromCalendarDays(42), 0.60,
            PricingConventions.ContinuousRateFromAnnualEffective(0.30), 0));
        Assert.Equal(Math.Round(13_025m / (decimal)fair, 6), Math.Round(withMarket.FairPremiumRatio!.Value, 6));
        Assert.Null(without.FairPremiumRatio);
        Assert.Equal(withMarket.Verdict, without.Verdict);
        Assert.Equal(withMarket.CostIfUnchangedRial, without.CostIfUnchangedRial);
    }

    [Fact]
    public void TheMarketReference_RejectsImpossibleInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeMarketReference(0m, 0.3m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeMarketReference(0.5m, -1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeEffectivenessPolicy(0.5m, 0.8m, 0.3m, 0.6m, 0.3m, 0.3m, [0.1m], 0m));
    }

    [Fact]
    public void ACostlyEffectiveHedge_NeverDisplacesAReasonablyPricedEffectiveOne()
    {
        // Same order as before the split: tier 0 (effective, reasonable cost) before tier 1 (costly or limited).
        var cheap = HedgeAssessor.Assess(new HedgeRequest(200_000, 2_500), NoFees, Expiry, 65, [Leg(2_400, 120, 200)], Policy);
        var costly = HedgeAssessor.Assess(new HedgeRequest(200_000, 2_500), NoFees, Expiry, 30, [Leg(2_400, 200, 200)], Policy);

        Assert.Equal(0, HedgePresentation.TierOf(cheap));
        Assert.Equal(1, HedgePresentation.TierOf(costly));
    }
}
