using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 part B goldens G1–G11 (design B.10) to the rial. The reference is
/// <c>tests/fixtures/option-hedge/golden-search.py</c> (exhaustive or exact rational search).
/// </summary>
public sealed class OptionHedge188GoldenTests
{
    internal static readonly OptionTradingCosts ShareCosts = new(0.001m, 0.0005m, 0.005m);
    internal static readonly HedgeScale Scale = HedgeScale.For(ShareCosts);
    private const long S = 1_600;

    internal static HedgePutQuote Put(string symbol, long strike, long size, params (long Price, long Contracts)[] asks) =>
        new(symbol, strike, size, asks.Select(level => new HedgeAskLevel(level.Price, level.Contracts)).ToList());

    internal static HedgePlan Plan(HedgeRequest request, params HedgePutQuote[] puts) =>
        new ProtectivePutHedgeOptimizer(new BranchAndBoundHedgeSolver()).Optimize(
            request,
            Scale,
            [new HedgeExpiry(new DateOnly(2027, 2, 5), 60, HedgeItemSet.Create(Scale, puts))],
            new SearchBudget(200_000, 20_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static HedgePutQuote[] Chain1 => [Put("A", 1_500, 1_000, (40, 100_000))];

    private static HedgePutQuote[] Chain2 =>
    [
        Put("A", 1_500, 1_000, (40, 1_000), (45, 2_000)),
        Put("B", 1_700, 1_000, (135, 800), (150, 2_000)),
        Put("C", 1_300, 1_000, (8, 5_000))
    ];

    private static decimal Rial(Int128 scaled) => Scale.ToRial(scaled);

    private static Dictionary<string, long> Legs(HedgePlan plan, HedgeSolution hedge)
    {
        var items = plan.Expiries[0].Items.Items;
        return items.Select((item, index) => (item, n: hedge.Contracts[index]))
            .Where(pair => pair.n > 0)
            .GroupBy(pair => $"{pair.item.ContractSymbol}@{pair.item.AskRial}")
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.n));
    }

    [Fact]
    public void G1_MaximumProtection_OneSize()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S), Chain1);
        var result = plan.Expiries[0].MaximumProtection;

        Assert.Equal(HedgeSolveStatus.Optimal, result.Status);
        Assert.Equal(1_875, result.Solution!.TotalContracts);
        Assert.Equal(75_075_000m, Rial(result.Solution.Cost));
        Assert.Equal(278_043_750m, Rial(plan.SignedLoss(result.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G1z_ZeroLossAgainstToday_IsInfeasible()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S), Chain1);

        var zero = Assert.Single(plan.Expiries[0].ZeroLoss);
        Assert.Equal(HedgeBaseline.Current, zero.Baseline);
        Assert.Equal(HedgeSolveStatus.Infeasible, zero.Result.Status);
    }

    [Fact]
    public void G2_Budget5MillionToman()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, budgetRial: 50_000_000), Chain1);
        var result = plan.Expiries[0].BudgetResult!;

        Assert.Equal(HedgeSolveStatus.Optimal, result.Status);
        Assert.Equal(1_248, result.Solution!.TotalContracts);
        Assert.Equal(49_969_920m, Rial(result.Solution.Cost));
        Assert.Equal(1_188_265_920m, Rial(plan.SignedLoss(result.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G3_EntryPrice1800()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_800), Chain1);
        var hedge = plan.Expiries[0].MaximumProtection.Solution!;

        Assert.Equal(1_875, hedge.TotalContracts);
        Assert.Equal(75_075_000m, Rial(hedge.Cost));
        Assert.Equal(653_043_750m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Entry)));
        Assert.Equal(278_043_750m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Current)));
    }

    [Fact]
    public void G4_HoldingNotAMultipleOfTheSize_NeverOverHedges()
    {
        var plan = Plan(new HedgeRequest(1_875_500, S), Chain1);
        var hedge = plan.Expiries[0].MaximumProtection.Solution!;

        Assert.Equal(1_875, hedge.TotalContracts);
        Assert.Equal(1_875_000, hedge.CoveredShares);
        Assert.Equal(75_075_000m, Rial(hedge.Cost));
        Assert.Equal(278_843_750m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Current)));
    }

    [Fact]
    public void G5_HoldingBelowOneContract_IsNoHedgeAndFree()
    {
        var plan = Plan(new HedgeRequest(800, S), Chain1);

        Assert.Equal(HedgeEmptiness.HoldingBelowOneContract, plan.Emptiness);
        Assert.True(plan.Expiries[0].MaximumProtection.Solution!.IsEmpty);
        Assert.False(plan.IsChargeable);
    }

    [Fact]
    public void G6_MaximumProtection_GainAgainstEntry()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400), Chain2);
        var hedge = plan.Expiries[0].MaximumProtection.Solution!;

        Assert.Equal(new Dictionary<string, long> { ["B@135"] = 800, ["B@150"] = 1_075 }, Legs(plan, hedge));
        Assert.Equal(269_519_250m, Rial(hedge.Cost));
        Assert.Equal(-275_449_500m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Entry)));
        Assert.Equal(99_550_500m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Current)));
        Assert.True(plan.IsChargeable);
    }

    [Fact]
    public void G7_ZeroLossAgainstEntry_MinimumCost()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400), Chain2);
        var zero = plan.Expiries[0].ZeroLoss.Single(result => result.Baseline == HedgeBaseline.Entry).Result;

        Assert.Equal(HedgeSolveStatus.Optimal, zero.Status);
        Assert.Equal(new Dictionary<string, long> { ["A@40"] = 1_000, ["A@45"] = 304, ["C@8"] = 571 }, Legs(plan, zero.Solution!));
        Assert.Equal(58_306_248m, Rial(zero.Solution!.Cost));
        Assert.Equal(-153_102m, Rial(plan.SignedLoss(zero.Solution, HedgeBaseline.Entry)));
        Assert.Equal(374_846_898m, Rial(plan.SignedLoss(zero.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G7s_ZeroLossAgainstToday_IsInfeasible()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400), Chain2);

        Assert.Equal(HedgeSolveStatus.Infeasible, plan.Expiries[0].ZeroLoss.Single(result => result.Baseline == HedgeBaseline.Current).Result.Status);
    }

    [Fact]
    public void G8_LossLimitTenPercent()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400, lossLimit: HedgeLossLimit.Percent(10, HedgeBaseline.Current)), Chain2);
        var result = plan.Expiries[0].LossLimitResult!;

        Assert.Equal(HedgeSolveStatus.Optimal, result.Status);
        Assert.Equal(new Dictionary<string, long> { ["A@40"] = 1_000, ["A@45"] = 767, ["C@8"] = 108 }, Legs(plan, result.Solution!));
        Assert.Equal(75_454_379m, Rial(result.Solution!.Cost));
        Assert.Equal(299_904_329m, Rial(plan.SignedLoss(result.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G8_IsAlsoTheTenPercentFrontierPoint()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400), Chain2);
        var point = plan.Expiries[0].Frontier.Single(point => point.SamplePercent == 10 && !point.IsMaximumProtectionSample);

        Assert.True(point.Certified);
        Assert.Equal(75_454_379m, Rial(point.Hedge.Cost));
    }

    [Fact]
    public void G9_Budget5MillionToman_MixesStrikes()
    {
        var plan = Plan(new HedgeRequest(1_875_000, S, entryPriceRial: 1_400, budgetRial: 50_000_000), Chain2);
        var result = plan.Expiries[0].BudgetResult!;

        Assert.Equal(HedgeSolveStatus.Optimal, result.Status);
        Assert.Equal(new Dictionary<string, long> { ["A@40"] = 1_000, ["A@45"] = 79, ["C@8"] = 796 }, Legs(plan, result.Solution!));
        Assert.Equal(49_972_923m, Rial(result.Solution!.Cost));
        Assert.Equal(411_266_073m, Rial(plan.SignedLoss(result.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G10_MixedSizes_ExactNotGreedy()
    {
        var plan = Plan(new HedgeRequest(1_875_500, S), Put("A", 1_500, 1_000, (40, 3_000)), Put("D", 1_560, 1_250, (52, 3_000)));
        var result = plan.Expiries[0].MaximumProtection;

        Assert.Equal(HedgeSolveStatus.Optimal, result.Status);
        Assert.Equal(new Dictionary<string, long> { ["D@52"] = 1_498, ["A@40"] = 3 }, Legs(plan, result.Solution!));
        Assert.Equal(1_875_500, result.Solution!.CoveredShares);
        Assert.Equal(97_587_490m, Rial(result.Solution.Cost));
        Assert.Equal(188_878_290m, Rial(plan.SignedLoss(result.Solution, HedgeBaseline.Current)));
    }

    [Fact]
    public void G11_SevenLegs()
    {
        var puts = Enumerable.Range(0, 7)
            .Select(i => 1_540 + (20 * i))
            .Select(strike => Put($"P{strike}", strike, 1_000, (Math.Max(strike - 1_600, 0) + 30, 300)))
            .ToArray();
        var plan = Plan(new HedgeRequest(1_875_000, S), puts);
        var hedge = plan.Expiries[0].MaximumProtection.Solution!;

        Assert.Equal(
            new Dictionary<string, long>
            {
                ["P1600@30"] = 300, ["P1620@50"] = 300, ["P1640@70"] = 300, ["P1660@90"] = 300,
                ["P1580@30"] = 300, ["P1560@30"] = 300, ["P1540@30"] = 75
            },
            Legs(plan, hedge));
        Assert.Equal(92_342_250m, Rial(hedge.Cost));
        Assert.Equal(95_416_500m, Rial(plan.SignedLoss(hedge, HedgeBaseline.Current)));
    }
}
