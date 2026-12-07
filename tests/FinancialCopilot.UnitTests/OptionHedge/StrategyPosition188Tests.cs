using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>Feature 188 task 4 / AC-B09: the strategy engine (any number of legs) and its agreement with Feature 171.</summary>
public sealed class StrategyPosition188Tests
{
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly OptionTradingCosts Costs = OptionHedge188GoldenTests.ShareCosts;
    private const double Rate = 0.3;

    [Theory]
    [InlineData(OptionStance.Long, OptionRight.Put)]
    [InlineData(OptionStance.Long, OptionRight.Call)]
    [InlineData(OptionStance.Short, OptionRight.Put)]
    [InlineData(OptionStance.Short, OptionRight.Call)]
    [InlineData(OptionStance.Covered, OptionRight.Call)]
    public void SingleLegStrategy_EqualsTheFeature171Calculator(OptionStance stance, OptionRight right)
    {
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(30, null, null, null, out var axes));
        var position = OptionPosition.Create(stance, right, 2, 50, stance == OptionStance.Covered ? 1000 : null);
        var terms = new ListedOptionTerms(right, 1000m, 1000, Today.AddDays(30));
        var expected = OptionScenarioCalculator.Calculate(new OptionScenarioInputs(
            terms, 1000m, Today, Math.Log(1 + Rate), 0.4, position, Costs, axes!, null));
        var strategy = position.ToStrategy("X", terms);

        var nodes = StrategyScenarioCalculator.Evaluate(strategy, Costs, 1000m, Today, axes!.Moves, axes.DayOffsets, Math.Log(1 + Rate), _ => 0.4);

        foreach (var node in nodes)
        {
            var reference = expected.Nodes.Single(item => item.VolatilityShiftPoints == 0 && item.DayOffset == node.DayOffset && Math.Abs(item.Move - node.Move) < 1e-12);
            Assert.Equal(reference.ProfitLoss, node.ProfitLoss, 6);
            Assert.Equal(node.DayOffset < 30, node.IsModelValue);
        }
    }

    [Fact]
    public void G11_SevenLegs_ExpiryPayoffEqualsTheHedgeValueFunction()
    {
        var puts = Enumerable.Range(0, 7)
            .Select(i => 1_540 + (20 * i))
            .Select(strike => OptionHedge188GoldenTests.Put($"P{strike}", strike, 1_000, (Math.Max(strike - 1_600, 0) + 30, 300)))
            .ToArray();
        var plan = OptionHedge188GoldenTests.Plan(new HedgeRequest(1_875_000, 1_600), puts);
        var strategy = ToStrategy(plan, plan.Expiries[0].MaximumProtection.Solution!, perLevel: true);

        Assert.Equal(7, strategy.Legs.Count);
        AssertExpiryValueFunction(plan, plan.Expiries[0].MaximumProtection.Solution!, strategy);
    }

    [Fact]
    public void Property3_ManyLegs_EngineAcceptsThemAndMergedLegsMatch()
    {
        for (var seed = 0; seed < 2_000; seed++)
        {
            var generator = new ChainGenerator(30_000 + seed);
            var chain = generator.Chain(50, 2, 20, mixedSizes: false);
            var q = generator.Holding(chain, 600);
            // One size: P1 is the exact greedy (no nodes); a tiny budget skips the frontier this property does not need.
            var scale = OptionHedge188GoldenTests.Scale;
            var plan = new ProtectivePutHedgeOptimizer(new BranchAndBoundHedgeSolver()).Optimize(
                new HedgeRequest(Math.Max(q, 1), generator.Spot), scale,
                [new HedgeExpiry(new DateOnly(2027, 1, 1), 30, HedgeItemSet.Create(scale, chain))],
                new SearchBudget(1, 1, TimeSpan.FromMinutes(1), TimeProvider.System));
            var hedge = plan.Expiries[0].MaximumProtection.Solution!;
            if (hedge.IsEmpty)
            {
                continue;
            }

            var perLevel = ToStrategy(plan, hedge, perLevel: true);
            var merged = ToStrategy(plan, hedge, perLevel: false);
            AssertExpiryValueFunction(plan, hedge, perLevel);
            foreach (var move in new[] { -1.0, -0.5, -0.2, 0, 0.2 })
            {
                var price = generator.Spot * (decimal)(1 + move);
                Assert.Equal(
                    StrategyScenarioCalculator.ProfitLossAtExpiry(perLevel, Costs, price),
                    StrategyScenarioCalculator.ProfitLossAtExpiry(merged, Costs, price),
                    6);
            }
        }
    }

    private static void AssertExpiryValueFunction(HedgePlan plan, HedgeSolution hedge, StrategyPosition strategy)
    {
        var q = plan.Request.HoldingShares;
        var spot = plan.Request.CurrentPriceRial;
        var items = plan.Expiries[0].Items.Items;
        var cost = plan.Scale.ToRial(hedge.Cost);
        foreach (var priceAtExpiry in new decimal[] { 0, 1, spot / 2, spot - 1, spot, spot * 2 }.Concat(items.Select(item => Costs.PutFloor(item.StrikeRial))))
        {
            // B.3: V(S_T) = Q·S_T + Σ w n max(F − S_T, 0); P&L from S = V − Q·S − C.
            var value = (q * priceAtExpiry) + items.Select((item, index) => item.Size * hedge.Contracts[index] * Math.Max(Costs.PutFloor(item.StrikeRial) - priceAtExpiry, 0)).Sum();
            Assert.Equal(value - (q * spot) - cost, StrategyScenarioCalculator.ProfitLossAtExpiry(strategy, Costs, priceAtExpiry));
        }

        // The worst case is S_T → 0, which is −L_S.
        Assert.Equal(-plan.Scale.ToRial(plan.SignedLoss(hedge, HedgeBaseline.Current)), StrategyScenarioCalculator.ProfitLossAtExpiry(strategy, Costs, 0));
    }

    internal static StrategyPosition ToStrategy(HedgePlan plan, HedgeSolution hedge, bool perLevel)
    {
        var expiry = plan.Expiries[0];
        var legs = expiry.Items.Items
            .Select((item, index) => (item, n: hedge.Contracts[index]))
            .Where(pair => pair.n > 0)
            .Select(pair => new StrategyOptionLeg(
                pair.item.ContractSymbol,
                new ListedOptionTerms(OptionRight.Put, pair.item.StrikeRial, (int)pair.item.Size, expiry.Expiry),
                OptionStance.Long,
                pair.n,
                pair.item.AskRial))
            .ToList();
        if (!perLevel)
        {
            legs = legs.GroupBy(leg => leg.ContractSymbol)
                .Select(group => group.First() with
                {
                    Contracts = group.Sum(leg => leg.Contracts),
                    EntryPremium = group.Sum(leg => leg.EntryPremium * leg.Contracts) / group.Sum(leg => leg.Contracts)
                })
                .ToList();
        }

        return StrategyPosition.Create(new StrategyShareLeg(plan.Request.HoldingShares, plan.Request.CurrentPriceRial), legs);
    }
}
