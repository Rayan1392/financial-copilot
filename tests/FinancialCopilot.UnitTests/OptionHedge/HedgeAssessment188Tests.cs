using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 change «investor-centric-hedge-answer» (D1–D4, D6): the economic assessment of engine hedges and the
/// presentation choices. Goldens are hand-computed without fees (the proposal's example); one test checks fees against
/// <see cref="StrategyScenarioCalculator"/>.
/// </summary>
public sealed class HedgeAssessment188Tests
{
    private static readonly OptionTradingCosts NoFees = new(0m, 0m, 0m);
    private static readonly DateOnly Expiry = new(2027, 2, 10);
    private static readonly HedgeRequest Holding = new(200_000, 2_500);
    private static readonly HedgeEffectivenessPolicy Policy = HedgeEffectivenessPolicy.Default;

    private static HedgeAssessment Assess(int days, params HedgeAssessedLeg[] legs) =>
        HedgeAssessor.Assess(Holding, NoFees, Expiry, days, legs, Policy);

    private static HedgeAssessedLeg Leg(long strike, long ask, long contracts) => new($"P{strike}", strike, ask, 1_000, contracts);

    [Fact]
    public void OutOfTheMoneyFullHedge_ProposalExample_IsEffective()
    {
        var assessment = Assess(65, Leg(2_400, 120, 200));

        Assert.Equal(200_000, assessment.CoveredShares);
        Assert.Equal(1m, assessment.Coverage);
        Assert.Equal(24_000_000m, assessment.CashRial);
        Assert.Equal(24_000_000m, assessment.CostIfUnchangedRial);
        Assert.Equal(0.048m, assessment.CostIfUnchangedRatio);
        Assert.Equal(0.2695m, Math.Round(assessment.AnnualCostRatio, 4));
        Assert.Equal(2_280m, assessment.FloorPerShareRial);
        Assert.Equal(0.912m, assessment.FloorRatio);
        Assert.Equal(0.088m, assessment.BreakevenDrop);
        Assert.Equal([0.10m, 0.20m, 0.30m, 0.50m], assessment.Scenarios.Select(s => s.Drop));
        Assert.Equal([-50_000_000m, -100_000_000m, -150_000_000m, -250_000_000m], assessment.Scenarios.Select(s => s.UnhedgedProfitLossRial));
        Assert.All(assessment.Scenarios, s => Assert.Equal(-44_000_000m, s.HedgedProfitLossRial));
        Assert.Equal([0.12m, 0.56m, 0.7067m, 0.824m], assessment.Scenarios.Select(s => Math.Round(s.Reduction, 4)));
        Assert.Equal(0.7067m, Math.Round(assessment.StressReduction, 4));
        Assert.Equal(HedgeVerdict.Effective, assessment.Verdict);
        Assert.Empty(assessment.Shortfalls);
    }

    [Fact]
    public void FarStrike_CheapButWeak_IsNotEffective_WithBothReasons()
    {
        var assessment = Assess(65, Leg(2_000, 40, 200));

        Assert.Equal(8_000_000m, assessment.CostIfUnchangedRial);
        Assert.Equal(0.784m, assessment.FloorRatio);
        Assert.Equal(0.28m, assessment.StressReduction);
        Assert.Equal(HedgeVerdict.NotEffective, assessment.Verdict);
        Assert.Equal([HedgeShortfall.FarStrike, HedgeShortfall.WeakEffect], assessment.Shortfalls);
    }

    [Fact]
    public void ExpensiveShortHedge_ProtectsEffectively_AtAHighCost()
    {
        // Change «hedge-cost-and-wording» D1 (OQ-539): G3 no longer limits the protection verdict.
        var assessment = Assess(30, Leg(2_400, 200, 200));

        Assert.Equal(0.08m, assessment.CostIfUnchangedRatio);
        Assert.Equal(0.6m, assessment.StressReduction);
        Assert.Equal(HedgeVerdict.Effective, assessment.Verdict);
        Assert.Empty(assessment.Shortfalls);
        // Change «hedge-profiles-and-explainability» (OQ-619): 8% for 30 days ≈ 97% a year reads «بسیار بالا», same tier.
        Assert.Equal(HedgeCostLevel.VeryHigh, assessment.CostLevel);
        Assert.Equal(1, HedgePresentation.TierOf(assessment));
    }

    [Fact]
    public void ThinBook_IsIlliquid_AndNeverLimited()
    {
        var assessment = Assess(65, Leg(2_400, 120, 40));

        Assert.Equal(0.2m, assessment.Coverage);
        Assert.Equal(HedgeVerdict.NotEffective, assessment.Verdict);
        Assert.Contains(HedgeShortfall.Illiquid, assessment.Shortfalls);
    }

    [Fact]
    public void InTheMoneyPut_CostIfUnchangedExcludesIntrinsicValue()
    {
        var assessment = Assess(65, Leg(2_800, 350, 200));

        Assert.Equal(70_000_000m, assessment.CashRial);
        Assert.Equal(10_000_000m, assessment.CostIfUnchangedRial);
        Assert.Equal(2_450m, assessment.FloorPerShareRial);
        Assert.Equal(0.02m, assessment.BreakevenDrop);
    }

    [Fact]
    public void Breakeven_TwoStrikes_SolvedOnTheRightSegment()
    {
        var price = HedgeAssessor.BreakevenPrice([Leg(2_400, 120, 100), Leg(2_200, 50, 100)], NoFees);

        Assert.Equal(2_230m, price);
    }

    [Fact]
    public void WithFees_FiguresAgreeWithTheStrategyCalculator()
    {
        var costs = OptionHedge188GoldenTests.ShareCosts;
        HedgeAssessedLeg[] legs = [Leg(2_400, 120, 150), Leg(2_200, 50, 50)];
        var assessment = HedgeAssessor.Assess(Holding, costs, Expiry, 65, legs, Policy);
        var position = HedgeAssessor.PositionOf(Holding, Expiry, legs);

        Assert.Equal(-StrategyScenarioCalculator.ProfitLossAtExpiry(position, costs, 2_500m), assessment.CostIfUnchangedRial);
        foreach (var scenario in assessment.Scenarios)
        {
            Assert.Equal(StrategyScenarioCalculator.ProfitLossAtExpiry(position, costs, scenario.PriceRial), scenario.HedgedProfitLossRial);
        }

        var breakeven = 2_500m * (1 - assessment.BreakevenDrop!.Value);
        var putsOnly = StrategyScenarioCalculator.ProfitLossAtExpiry(position, costs, breakeven) - (200_000m * (breakeven - 2_500m));
        Assert.True(Math.Abs(putsOnly) < 0.01m, $"puts P&L at breakeven {putsOnly}");
        Assert.Equal(legs.Sum(leg => costs.PremiumPaid(leg.AskRial) * leg.ContractSize * leg.Contracts), assessment.CashRial);
    }

    [Fact]
    public void Policy_RejectsInconsistentThresholds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeEffectivenessPolicy(0.5m, 0.8m, 0.3m, 0.3m, 0.6m, 0.3m, [0.1m]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeEffectivenessPolicy(0.5m, 0.8m, 0.3m, 0.6m, 0.3m, 1m, [0.1m]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeEffectivenessPolicy(0.5m, 0.8m, 0m, 0.6m, 0.3m, 0.3m, [0.1m]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeEffectivenessPolicy(0.5m, 0.8m, 0.3m, 0.6m, 0.3m, 0.3m, []));
    }

    // ── Presentation (D3, D4, D6) ────────────────────────────────────────────────────────────────────────────

    private static readonly HedgeScale Scale = HedgeScale.For(NoFees);

    private static HedgePlan Plan(HedgeRequest request, params (DateOnly Expiry, int Days, HedgePutQuote[] Puts)[] expiries) =>
        new ProtectivePutHedgeOptimizer(GoldenSolver.Create()).Optimize(
            request,
            Scale,
            expiries.Select(e => new HedgeExpiry(e.Expiry, e.Days, HedgeItemSet.Create(Scale, e.Puts))).ToList(),
            new SearchBudget(2_000_000, 200_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static HedgePutQuote Put(long strike, long ask, long contracts = 1_000) =>
        OptionHedge188GoldenTests.Put($"P{strike}", strike, 1_000, (ask, contracts));

    [Fact]
    public void DefaultExpiry_SkipsAWeakNearExpiry_ForALaterEffectiveOne()
    {
        var near = new DateOnly(2026, 12, 30);
        var later = new DateOnly(2027, 2, 10);
        var plan = Plan(Holding, (near, 23, [Put(1_900, 20)]), (later, 65, [Put(2_400, 120), Put(2_000, 40)]));

        var result = HedgePresentation.Present(plan, NoFees, Policy);

        Assert.Equal(later, result.DisplayExpiry);
        var nearView = result.Expiries[0];
        Assert.Equal(HedgeVerdict.NotEffective, nearView.Verdict);
        Assert.Null(nearView.MainPlan);
        Assert.Contains(HedgeShortfall.FarStrike, nearView.Shortfalls);
        Assert.Empty(nearView.Alternatives);
        var laterView = result.Expiries[1];
        Assert.Equal(HedgeVerdict.Effective, laterView.Verdict);
        Assert.Equal(2_400, Assert.Single(laterView.MainPlan!.Legs).StrikeRial);
    }

    [Fact]
    public void NoEffectiveHedgeAnywhere_HasNoDefaultExpiry_AndNamesTheReasons()
    {
        var plan = Plan(Holding, (Expiry, 65, [Put(1_800, 15)]));

        var result = HedgePresentation.Present(plan, NoFees, Policy);

        Assert.Null(result.DisplayExpiry);
        var view = Assert.Single(result.Expiries);
        Assert.Equal(HedgeVerdict.NotEffective, view.Verdict);
        Assert.NotNull(view.Strongest);
        Assert.Equal([HedgeShortfall.FarStrike, HedgeShortfall.WeakEffect], view.Shortfalls);
    }

    [Fact]
    public void MaximumProtection_DeepInTheMoney_IsNotTheMainPlan_WhenACheaperEffectiveOneExists()
    {
        // P1 buys the deep in-the-money put (highest net floor, but 45% a year if the price does not move); the main plan
        // is an effective engine result instead.
        var plan = Plan(Holding, (Expiry, 65, [Put(3_200, 900), Put(2_400, 120)]));

        var view = HedgePresentation.Present(plan, NoFees, Policy).Expiries[0];

        var maximum = view.Candidates.Single(c => c.Kind == HedgeCandidateKind.MaximumProtection);
        Assert.Equal(3_200, Assert.Single(maximum.Legs).StrikeRial);
        Assert.Empty(maximum.Assessment.Shortfalls);
        Assert.Equal(HedgeCostLevel.High, maximum.Assessment.CostLevel);
        Assert.Equal(HedgeVerdict.Effective, view.Verdict);
        Assert.NotSame(maximum, view.MainPlan);
        Assert.True(view.MainPlan!.Assessment.AnnualCostRatio <= Policy.MaximumAnnualCost);
        Assert.Contains(view.MainPlan.Legs, leg => leg.StrikeRial == 2_400);
    }

    [Fact]
    public void UserBudget_IsTheMainPlan_WhateverItsVerdict()
    {
        var request = new HedgeRequest(200_000, 2_500, budgetRial: 2_000_000);
        var plan = Plan(request, (Expiry, 65, [Put(2_400, 120), Put(2_000, 40)]));

        var view = HedgePresentation.Present(plan, NoFees, Policy).Expiries[0];

        Assert.Equal(HedgeCandidateKind.Budget, view.MainPlan!.Kind);
        Assert.Equal(HedgeVerdict.NotEffective, view.Verdict);
    }

    [Fact]
    public void ParetoView_NeedsThreeMeaningfulPoints()
    {
        // Only results that are not effective: nothing worth comparing.
        var weak = HedgePresentation.Present(Plan(Holding, (Expiry, 65, [Put(1_800, 15)])), NoFees, Policy).Expiries[0];
        Assert.Empty(weak.ParetoPoints);

        // One useful result: a single point is no choice.
        var one = HedgePresentation.Present(Plan(Holding, (Expiry, 65, [Put(2_400, 120, 200)])), NoFees, Policy).Expiries[0];
        Assert.True(one.ParetoPoints.Count is 0 or >= HedgePresentation.MinimumParetoPoints);

        var ladder = HedgePresentation.Present(
            Plan(Holding, (Expiry, 65, [Put(2_450, 150), Put(2_400, 120), Put(2_350, 95), Put(2_300, 75), Put(2_250, 58)])),
            NoFees,
            Policy).Expiries[0];
        Assert.True(ladder.ParetoPoints.Count >= HedgePresentation.MinimumParetoPoints);
        Assert.All(ladder.ParetoPoints.Zip(ladder.ParetoPoints.Skip(1)), pair =>
        {
            Assert.True(pair.Second.Assessment.CostIfUnchangedRial >= pair.First.Assessment.CostIfUnchangedRial);
            Assert.True(pair.Second.Assessment.StressReduction > pair.First.Assessment.StressReduction);
        });
        Assert.True(ladder.ParetoPoints[^1].Assessment.StressReduction - ladder.ParetoPoints[0].Assessment.StressReduction >= HedgePresentation.ParetoReductionSpan);
    }
}
