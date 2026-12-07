using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using Kind = FinancialCopilot.UnitTests.OptionHedge.HedgeReference.Kind;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 property tests (design B.11, tasks T2/T3) with seeded generators. Each property runs
/// <see cref="Cases"/> generated instances; a failure message carries the seed.
/// </summary>
public sealed class OptionHedge188PropertyTests
{
    private static readonly int Cases = GoldenSolver.PropertyCases;
    private static readonly HedgeScale Scale = OptionHedge188GoldenTests.Scale;
    private static readonly IHedgeSolver Solver = GoldenSolver.Create();

    private static ProblemBudget Unlimited() => new SearchBudget(10_000_000, 10_000_000, TimeSpan.FromMinutes(5), TimeProvider.System).StartProblem();

    private static ProblemBudget Nodes(long nodes) => new SearchBudget(nodes, nodes, TimeSpan.FromMinutes(5), TimeProvider.System).StartProblem();

    private static void ForEachCase(int salt, Action<ChainGenerator> body)
    {
        for (var i = 0; i < Cases; i++)
        {
            var seed = (salt * 100_003) + i;
            try
            {
                body(new ChainGenerator(seed));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw new InvalidOperationException($"Property failed for seed {seed}: {exception.Message}", exception);
            }
        }
    }

    private static void AssertSameOptimum(Kind kind, HedgeSolution? expected, HedgeSolveResult actual)
    {
        if (expected is null)
        {
            Assert.Equal(HedgeSolveStatus.Infeasible, actual.Status);
            return;
        }

        Assert.Equal(HedgeSolveStatus.Optimal, actual.Status);
        var solution = actual.Solution!;
        if (kind == Kind.MinimumCost)
        {
            Assert.Equal(expected.Cost, solution.Cost);
        }
        else
        {
            Assert.Equal(expected.Benefit, solution.Benefit);
        }

        // The tie rules (B.4.7) pick the same point as the exhaustive reference.
        Assert.Equal(expected.Contracts, solution.Contracts);
    }

    private static (List<HedgeItem> Items, long Holding, long Spot) Instance(ChainGenerator generator, bool mixedSizes, int maxLevels = 2)
    {
        var chain = generator.Chain(3, maxLevels, 4, mixedSizes);
        var items = HedgeItemSet.Create(Scale, chain).Items.ToList();
        return (items, generator.Holding(chain, 8), generator.Spot);
    }

    [Fact]
    public void Property1_MixedSizes_AllProblemsEqualExhaustiveSearch()
    {
        ForEachCase(1, generator =>
        {
            var (items, q, spot) = Instance(generator, mixedSizes: true);
            var p1 = Solver.MaximizeProtection(items, q, Unlimited());
            AssertSameOptimum(Kind.MaximumProtection, HedgeReference.Solve(items, q, Kind.MaximumProtection, 0), p1);

            var target = (Int128)(generator.NextDouble() * (double)(p1.Solution!.Benefit + Scale.Unit * 1_000));
            AssertSameOptimum(Kind.MinimumCost, HedgeReference.Solve(items, q, Kind.MinimumCost, target), Solver.MinimizeCost(items, q, target, p1, Unlimited()));

            var limit = (Int128)(generator.NextDouble() * (double)(p1.Solution.Cost + Scale.Unit * 1_000));
            AssertSameOptimum(Kind.WithinCost, HedgeReference.Solve(items, q, Kind.WithinCost, limit), Solver.MaximizeProtectionWithinCost(items, q, limit, null, Unlimited()));
        });
    }

    [Fact]
    public void Property2_MultiLevelDepth_EqualsExhaustiveAndFillsLevelsInOrder()
    {
        ForEachCase(2, generator =>
        {
            var chain = generator.Chain(2, 4, 3, mixedSizes: false);
            var items = HedgeItemSet.Create(Scale, chain).Items.ToList();
            var q = generator.Holding(chain, 8);
            var p1 = Solver.MaximizeProtection(items, q, Unlimited());
            AssertSameOptimum(Kind.MaximumProtection, HedgeReference.Solve(items, q, Kind.MaximumProtection, 0), p1);
            var target = (Int128)(generator.NextDouble() * (double)p1.Solution!.Benefit);
            var p2 = Solver.MinimizeCost(items, q, target, p1, Unlimited());
            AssertSameOptimum(Kind.MinimumCost, HedgeReference.Solve(items, q, Kind.MinimumCost, target), p2);
            var p3 = Solver.MaximizeProtectionWithinCost(items, q, p1.Solution.Cost / 2, null, Unlimited());
            AssertSameOptimum(Kind.WithinCost, HedgeReference.Solve(items, q, Kind.WithinCost, p1.Solution.Cost / 2), p3);

            foreach (var result in new[] { p1, p2, p3 }.Where(result => result.Solution is not null))
            {
                AssertLevelsInOrderAndFillCost(items, chain, result.Solution!);
            }
        });
    }

    private static void AssertLevelsInOrderAndFillCost(IReadOnlyList<HedgeItem> items, IReadOnlyList<HedgePutQuote> chain, HedgeSolution hedge)
    {
        foreach (var put in chain)
        {
            var levels = items.Select((item, index) => (item, n: hedge.Contracts[index]))
                .Where(pair => pair.item.ContractSymbol == put.ContractSymbol)
                .OrderBy(pair => pair.item.Level)
                .ToList();
            for (var l = 1; l < levels.Count; l++)
            {
                if (levels[l].n > 0)
                {
                    Assert.Equal(levels[l - 1].item.Depth, levels[l - 1].n);
                }
            }

            // Cost of n contracts of one put = the 168 fill over the book, with the trade fee.
            var total = levels.Sum(pair => pair.n);
            decimal fill = 0;
            var left = total;
            foreach (var level in put.Asks.OrderBy(level => level.PriceRial))
            {
                var take = Math.Min(left, level.Contracts);
                fill += take * level.PriceRial * put.ContractSize * 1.001m;
                left -= take;
            }

            Assert.Equal(fill, Scale.ToRial(levels.Aggregate((Int128)0, (sum, pair) => sum + (pair.item.Cost * pair.n))));
        }
    }

    [Fact]
    public void Property4_NodeLimit_NeverInfeasibleWithoutProof_AndGapsContainTheOptimum()
    {
        ForEachCase(4, generator =>
        {
            var (items, q, _) = Instance(generator, mixedSizes: true, maxLevels: 3);
            var exactP1 = HedgeReference.Solve(items, q, Kind.MaximumProtection, 0)!;
            var p1 = Solver.MaximizeProtection(items, q, Nodes(1));
            Assert.NotEqual(HedgeSolveStatus.Infeasible, p1.Status);
            Assert.NotEqual(HedgeSolveStatus.Undetermined, p1.Status);
            Assert.True(p1.Gap >= 0);
            Assert.InRange(exactP1.Benefit, p1.Solution!.Benefit, p1.Solution.Benefit + p1.Gap);

            var target = (Int128)(generator.NextDouble() * (double)(exactP1.Benefit + Scale.Unit * 500));
            var exactP2 = HedgeReference.Solve(items, q, Kind.MinimumCost, target);
            var p2 = Solver.MinimizeCost(items, q, target, p1, Nodes(1));
            if (exactP2 is not null)
            {
                Assert.NotEqual(HedgeSolveStatus.Infeasible, p2.Status);
                if (p2.Solution is { } found)
                {
                    Assert.True(p2.Gap >= 0);
                    Assert.InRange(exactP2.Cost, found.Cost - p2.Gap, found.Cost);
                }
                else
                {
                    Assert.Equal(HedgeSolveStatus.Undetermined, p2.Status);
                }
            }
            else if (p2.Status != HedgeSolveStatus.Infeasible)
            {
                Assert.Equal(HedgeSolveStatus.Undetermined, p2.Status);
            }

            var limit = (Int128)(generator.NextDouble() * (double)(exactP1.Cost + Scale.Unit * 500));
            var exactP3 = HedgeReference.Solve(items, q, Kind.WithinCost, limit)!;
            var p3 = Solver.MaximizeProtectionWithinCost(items, q, limit, null, Nodes(1));
            Assert.True(p3.Gap >= 0);
            Assert.InRange(exactP3.Benefit, p3.Solution!.Benefit, p3.Solution.Benefit + p3.Gap);
        });
    }

    [Fact]
    public void Property4_UndeterminedWhenP1StoppedBelowTheTarget()
    {
        // P1 incumbent I₁ < T ≤ U₁ and no node left: Undetermined, never Infeasible.
        var items = HedgeItemSet.Create(Scale,
        [
            OptionHedge188GoldenTests.Put("A", 1_500, 1_250, (40, 3_000)),
            OptionHedge188GoldenTests.Put("D", 1_560, 1_000, (52, 3_000))
        ]).Items;
        const long q = 1_875_500;
        var p1 = Solver.MaximizeProtection(items, q, Nodes(1));
        if (!GoldenSolver.StopsAtTheNodeLimit)
        {
            // A solver that finishes past the node cap (the service's CP-SAT step) proves P1, so a target above its
            // optimum is proven infeasible rather than left undetermined.
            Assert.Equal(HedgeSolveStatus.Optimal, p1.Status);
            Assert.Equal(HedgeSolveStatus.Infeasible, Solver.MinimizeCost(items, q, p1.Solution!.Benefit + 1, p1, Nodes(1)).Status);
            return;
        }

        Assert.Equal(HedgeSolveStatus.WithinGap, p1.Status);
        var target = p1.Solution!.Benefit + 1;
        Assert.True(target <= p1.Bound);

        var p2 = Solver.MinimizeCost(items, q, target, p1, Nodes(1));

        Assert.NotEqual(HedgeSolveStatus.Infeasible, p2.Status);
    }

    [Fact]
    public void Property5_StoppedBoundsAreValid()
    {
        ForEachCase(5, generator =>
        {
            var (items, q, _) = Instance(generator, mixedSizes: true, maxLevels: 3);
            var exact = HedgeReference.Solve(items, q, Kind.MaximumProtection, 0)!;
            var nodes = generator.NextLong(1, 6);
            var p1 = Solver.MaximizeProtection(items, q, Nodes(nodes));
            Assert.True(p1.Bound >= exact.Benefit);

            var limit = (Int128)(generator.NextDouble() * (double)exact.Cost);
            var p3 = Solver.MaximizeProtectionWithinCost(items, q, limit, null, Nodes(nodes));
            Assert.True(p3.Bound >= HedgeReference.Solve(items, q, Kind.WithinCost, limit)!.Benefit);

            var target = (Int128)(generator.NextDouble() * (double)exact.Benefit);
            var p2 = Solver.MinimizeCost(items, q, target, p1, Nodes(nodes));
            if (p2.Bound is { } lower)
            {
                Assert.True(lower <= HedgeReference.Solve(items, q, Kind.MinimumCost, target)!.Cost);
            }
        });
    }

    [Fact]
    public void Property6_FrontierPointsAreNotDominated()
    {
        ForEachCase(6, generator =>
        {
            var chain = generator.Chain(3, 2, 3, mixedSizes: generator.Next(0, 2) == 1);
            var q = generator.Holding(chain, 6);
            var plan = Optimize(new HedgeRequest(q, generator.Spot), chain);
            var all = AllPoints(plan.Expiries[0].Items.Items, q);
            foreach (var point in plan.Expiries[0].Frontier.Where(point => point.Certified))
            {
                Assert.DoesNotContain(all, other =>
                    other.Cost <= point.Hedge.Cost && other.Benefit >= point.Hedge.Benefit
                    && (other.Cost < point.Hedge.Cost || other.Benefit > point.Hedge.Benefit));
            }
        });
    }

    [Fact]
    public void Property7_Determinism_ShuffledQuotesAndRepeatedRuns()
    {
        ForEachCase(7, generator =>
        {
            var chain = generator.Chain(4, 3, 5, mixedSizes: true);
            var q = generator.Holding(chain, 10);
            var request = new HedgeRequest(q, generator.Spot, budgetRial: generator.NextLong(0, 20_000_000));
            var first = Describe(Optimize(request, chain));
            var shuffled = chain.OrderBy(_ => generator.Next(0, 1_000)).ToList();
            Assert.Equal(first, Describe(Optimize(request, shuffled)));
            Assert.Equal(first, Describe(Optimize(request, chain)));
        });
    }

    [Fact]
    public void Property8_Baselines()
    {
        ForEachCase(8, generator =>
        {
            var chain = generator.Chain(3, 2, 3, mixedSizes: false);
            var q = generator.Holding(chain, 6);
            var spot = generator.Spot;
            var e1 = generator.NextLong(spot / 2, spot * 2);
            var e2 = generator.NextLong(spot / 2, spot * 2);
            var first = Optimize(new HedgeRequest(q, spot, e1, budgetRial: 5_000_000), chain);
            var second = Optimize(new HedgeRequest(q, spot, e2, budgetRial: 5_000_000), chain);
            var x1 = first.Expiries[0];
            var x2 = second.Expiries[0];

            // (a) P1, the S-based frontier and the budget result do not depend on E.
            Assert.Equal(x1.MaximumProtection.Solution!.Contracts, x2.MaximumProtection.Solution!.Contracts);
            Assert.Equal(x1.Frontier.Select(point => point.Hedge.Contracts.ToArray()), x2.Frontier.Select(point => point.Hedge.Contracts.ToArray()));
            Assert.Equal(x1.BudgetResult!.Solution!.Contracts, x2.BudgetResult!.Solution!.Contracts);

            // (b) L_E − L_S = Q(E − S) for any hedge.
            var hedge = x1.MaximumProtection.Solution;
            Assert.Equal(Scale.FromRial(q) * (e1 - spot), first.SignedLoss(hedge, HedgeBaseline.Entry) - first.SignedLoss(hedge, HedgeBaseline.Current));

            // (c) Zero loss vs E follows its own target: checked against exhaustive search.
            var items = x2.Items.Items;
            var zero = x2.ZeroLoss.Single(result => result.Baseline == HedgeBaseline.Entry).Result;
            AssertSameOptimum(Kind.MinimumCost, HedgeReference.Solve(items, q, Kind.MinimumCost, Scale.HoldingValue(q, e2)), zero);
        });
    }

    [Fact]
    public void Property9_Completeness_IntegralInnerSolutions()
    {
        // Equal-ratio items make the Lagrangian inner solution integral at the root while the dualized constraint is
        // violated or slack; the search must still reach the exhaustive optimum (closing rule 4 and the midpoint split).
        ForEachCase(9, generator =>
        {
            var strike = generator.NextLong(1_200, 2_000);
            var ask = generator.NextLong(10, 80);
            var chain = Enumerable.Range(0, generator.Next(2, 4))
                .Select(i => OptionHedge188GoldenTests.Put($"E{i}", strike, 1_000, (ask, generator.NextLong(1, 5))))
                .Append(OptionHedge188GoldenTests.Put("Z", strike - generator.NextLong(1, 200), 1_250, (ask, generator.NextLong(1, 4))))
                .ToList();
            var items = HedgeItemSet.Create(Scale, chain).Items;
            var q = generator.NextLong(0, 9_000);
            var p1 = Solver.MaximizeProtection(items, q, Unlimited());
            AssertSameOptimum(Kind.MaximumProtection, HedgeReference.Solve(items, q, Kind.MaximumProtection, 0), p1);
            var exactCost = p1.Solution!.Cost;
            foreach (var limit in new[] { exactCost, exactCost / 2, exactCost / 3 + 1 })
            {
                AssertSameOptimum(Kind.WithinCost, HedgeReference.Solve(items, q, Kind.WithinCost, limit), Solver.MaximizeProtectionWithinCost(items, q, limit, null, Unlimited()));
            }

            foreach (var target in new[] { p1.Solution.Benefit, p1.Solution.Benefit / 2, p1.Solution.Benefit / 3 + 1 })
            {
                AssertSameOptimum(Kind.MinimumCost, HedgeReference.Solve(items, q, Kind.MinimumCost, target), Solver.MinimizeCost(items, q, target, p1, Unlimited()));
            }
        });
    }

    [Fact]
    public void Property10_ExactArithmetic_RandomRates()
    {
        ForEachCase(10, generator =>
        {
            var costs = new OptionTradingCosts(
                generator.Next(0, 10_000) / 1_000_000m,
                generator.Next(0, 10_000) / 1_000_000m,
                generator.Next(0, 2) == 0 ? 0m : generator.Next(0, 100_000) / 1_000_000m);
            var scale = HedgeScale.For(costs);
            var strike = generator.NextLong(1, 100_000);
            var ask = generator.NextLong(1, 10_000);
            var size = generator.NextLong(1, 10_000);
            var item = HedgeItemSet.Create(scale, [OptionHedge188GoldenTests.Put("X", strike, size, (ask, 1))]).Items[0];

            Assert.Equal(costs.PutEffectiveSalePrice(strike, ask) * size, scale.ToRial(item.Benefit));
            Assert.Equal(costs.PremiumPaid(ask) * size, scale.ToRial(item.Cost));
            var gap = (Int128)generator.NextLong(0, 1_000_000_000);
            Assert.True(scale.ToRialCeiling(gap) >= scale.ToRial(gap));
        });
    }

    [Fact]
    public void Property10_RejectsRatesBeyondSixDecimalsAndOverflowingInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HedgeScale.For(new OptionTradingCosts(0.0000001m, 0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Scale.FloorPerShare(HedgeScale.MaxPriceRial + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => HedgeItemSet.Create(Scale, [OptionHedge188GoldenTests.Put("X", 1_000, HedgeScale.MaxContractSize + 1, (10, 1))]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HedgeRequest(HedgeScale.MaxHoldingShares + 1, 1_000));
        Assert.Equal(4, Scale.Decimals);
        Assert.Equal(3, HedgeScale.For(new OptionTradingCosts(0.0010m, 0.001m, 0)).Decimals);
    }

    [Fact]
    public void Property11_AggregatePositionLimit()
    {
        ForEachCase(11, generator =>
        {
            var chain = generator.Chain(2, 3, 4, mixedSizes: false);
            var limit = generator.NextLong(0, 6);
            var q = generator.Holding(chain, 8);
            var limited = HedgeItemSet.Create(Scale, chain, limit).Items;
            var unlimited = HedgeItemSet.Create(Scale, chain).Items;
            var p1 = Solver.MaximizeProtection(limited, q, Unlimited());

            foreach (var group in limited.Select((item, index) => (item.ContractSymbol, n: p1.Solution!.Contracts[index])).GroupBy(pair => pair.ContractSymbol))
            {
                Assert.True(group.Sum(pair => pair.n) <= limit);
            }

            var exact = HedgeReference.Solve(unlimited, q, Kind.MaximumProtection, 0, aggregateLimit: limit)!;
            Assert.Equal(exact.Benefit, p1.Solution!.Benefit);
            Assert.Equal(exact.Cost, p1.Solution.Cost);
        });
    }

    [Fact]
    public void Property12_ZeroContracts_NoHedgeAndNoCredit()
    {
        var put = OptionHedge188GoldenTests.Put("A", 1_500, 1_000, (40, 10));
        var cases = new (HedgePlan Plan, HedgeEmptiness Expected)[]
        {
            (Optimize(new HedgeRequest(1_000_000, 1_600), []), HedgeEmptiness.NoItems),
            (Optimize(new HedgeRequest(1_000_000, 1_600), [OptionHedge188GoldenTests.Put("A", 1_500, 1_000)]), HedgeEmptiness.NoItems),
            (Optimize(new HedgeRequest(999, 1_600), [put]), HedgeEmptiness.HoldingBelowOneContract),
            (Optimize(new HedgeRequest(1_000_000, 1_600), [OptionHedge188GoldenTests.Put("A", 100, 1_000, (200, 10))]), HedgeEmptiness.NoPutLowersLoss)
        };

        foreach (var (plan, expected) in cases)
        {
            Assert.Equal(expected, plan.Emptiness);
            Assert.False(plan.IsChargeable);
            Assert.All(plan.Expiries, expiry => Assert.False(expiry.HasHedge));
            Assert.All(plan.Expiries, expiry => Assert.Empty(expiry.Frontier));
        }
    }

    [Fact]
    public void GateA_TieRules_LowerCostWinsAmongEqualProtection()
    {
        // Two puts with the same net floor per share (equal b): the cheaper one is chosen (B.4.7).
        var items = HedgeItemSet.Create(Scale,
        [
            OptionHedge188GoldenTests.Put("A", 1_500, 1_000, (40, 5)),
            OptionHedge188GoldenTests.Put("B", 1_500, 1_000, (40, 5))
        ]).Items;
        var p1 = Solver.MaximizeProtection(items, 5_000, Unlimited());

        Assert.Equal([5L, 0L], p1.Solution!.Contracts);
    }

    [Fact]
    public void GateA_TimeGuard_CoversPreprocessingAndStopsHonestly()
    {
        var clock = new SteppingClock(TimeSpan.FromMilliseconds(1));
        var budget = new SearchBudget(200_000, 20_000, TimeSpan.FromMilliseconds(5), clock);
        var generator = new ChainGenerator(42);
        var chain = generator.Chain(20, 5, 50, mixedSizes: true);
        var plan = new ProtectivePutHedgeOptimizer(Solver).Optimize(
            new HedgeRequest(5_000_000, generator.Spot, generator.Spot, 50_000_000, HedgeLossLimit.Percent(10, HedgeBaseline.Current)),
            Scale,
            [new HedgeExpiry(new DateOnly(2027, 1, 1), 30, HedgeItemSet.Create(Scale, chain))],
            budget);

        Assert.True(plan.GuardFired);
        var expiry = plan.Expiries[0];
        Assert.All(expiry.ZeroLoss, zero => Assert.True(
            zero.Result.Status != HedgeSolveStatus.Infeasible || expiry.MaximumProtection.Status == HedgeSolveStatus.Optimal
            || expiry.MaximumProtection.Bound < Scale.HoldingValue(5_000_000, generator.Spot)));
    }

    [Fact]
    public void GateA_RequestNodeBudget_IsSharedAcrossProblems()
    {
        var generator = new ChainGenerator(7);
        var chain = generator.Chain(10, 5, 50, mixedSizes: true);
        var budget = new SearchBudget(50, 20, TimeSpan.FromMinutes(1), TimeProvider.System);
        var plan = new ProtectivePutHedgeOptimizer(Solver).Optimize(
            new HedgeRequest(3_000_000, generator.Spot), Scale,
            [new HedgeExpiry(new DateOnly(2027, 1, 1), 30, HedgeItemSet.Create(Scale, chain))], budget);

        Assert.True(plan.NodesUsed <= 50);
    }

    internal static HedgePlan Optimize(HedgeRequest request, IReadOnlyList<HedgePutQuote> chain) =>
        new ProtectivePutHedgeOptimizer(Solver).Optimize(
            request, Scale,
            [new HedgeExpiry(new DateOnly(2027, 1, 1), 30, HedgeItemSet.Create(Scale, chain))],
            new SearchBudget(2_000_000, 200_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static string Describe(HedgePlan plan) => string.Join("|", plan.Expiries.Select(expiry =>
        $"{expiry.MaximumProtection.Status}:{string.Join(",", expiry.MaximumProtection.Solution?.Contracts ?? [])};"
        + string.Join(";", expiry.ZeroLoss.Select(zero => $"{zero.Result.Status}:{string.Join(",", zero.Result.Solution?.Contracts ?? [])}"))
        + $";B{expiry.BudgetResult?.Status}:{string.Join(",", expiry.BudgetResult?.Solution?.Contracts ?? [])}"
        + ";F" + string.Join(";", expiry.Frontier.Select(point => $"{point.SamplePercent}{point.Certified}:{string.Join(",", point.Hedge.Contracts)}"))));

    private static List<HedgeSolution> AllPoints(IReadOnlyList<HedgeItem> items, long capacity)
    {
        var points = new List<HedgeSolution>();
        var counts = new long[items.Count];
        void Visit(int index, long used)
        {
            if (index == items.Count)
            {
                points.Add(HedgeSolution.From(items, counts));
                return;
            }

            for (long n = 0; n <= Math.Min(items[index].Depth, (capacity - used) / items[index].Size); n++)
            {
                counts[index] = n;
                Visit(index + 1, used + (n * items[index].Size));
            }

            counts[index] = 0;
        }

        Visit(0, 0);
        return points;
    }

    private sealed class SteppingClock(TimeSpan step) : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks += step.Ticks;
    }
}

/// <summary>
/// Regression found by the CP-SAT oracle (2026-12-07): with the capacity exactly used by an item left strictly inside its
/// bounds, reduced-value fixing priced capacity with the wrong item and cut off the optimum. CP-SAT's optimum is the
/// expected value.
/// </summary>
public sealed class OptionHedge188OracleRegressionTests
{
    [Fact]
    public void ExactlyUsedCapacity_WithAnInteriorItem_KeepsTheOptimum()
    {
        var scale = OptionHedge188GoldenTests.Scale;
        var random = new Random(2);
        var spot = (long)random.Next(800, 3000);
        var quotes = new List<HedgePutQuote>();
        for (var p = 0; p < 15; p++)
        {
            var strike = (long)(spot * (0.7 + (random.NextDouble() * 0.5)));
            var ask = Math.Max(strike - spot, 0) + random.Next(1, Math.Max(2, (int)(spot * 0.08)));
            var levels = new List<HedgeAskLevel>();
            for (var l = 0; l < 5; l++)
            {
                levels.Add(new HedgeAskLevel(ask, random.NextInt64(1, 50)));
                ask += random.Next(1, 15);
            }

            quotes.Add(new HedgePutQuote($"P{p:D2}", strike, 1_000, levels));
        }

        var items = HedgeItemSet.Create(scale, quotes).Items;
        const long q = 300_000;
        var solver = new BranchAndBoundHedgeSolver();
        var budget = new SearchBudget(1_000_000, 1_000_000, TimeSpan.FromMinutes(5), TimeProvider.System);
        var p1 = solver.MaximizeProtection(items, q, budget.StartProblem());
        var value = scale.HoldingValue(q, spot);

        var atTwo = solver.MinimizeCost(items, q, value - (value * 2 / 100), p1, budget.StartProblem());
        var atThree = solver.MinimizeCost(items, q, value - (value * 3 / 100), p1, budget.StartProblem());

        Assert.Equal(HedgeSolveStatus.Optimal, atTwo.Status);
        Assert.Equal((Int128)197_517_320_000, atTwo.Solution!.Cost);
        Assert.Equal((Int128)169_028_860_000, atThree.Solution!.Cost);
    }
}
