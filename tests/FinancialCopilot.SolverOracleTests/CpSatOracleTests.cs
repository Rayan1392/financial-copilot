using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using Google.OrTools.Sat;

namespace FinancialCopilot.SolverOracleTests;

/// <summary>
/// Feature 188 property 13 (design B.11, task T4): on chains too large for exhaustive search (up to 60 puts × 5 levels,
/// mixed sizes), every <c>Optimal</c> result of the custom solver equals the CP-SAT optimum, and every <c>WithinGap</c>
/// interval contains it. CP-SAT runs with one worker and a fixed seed.
/// </summary>
public sealed class CpSatOracleTests
{
    private const int Cases = 150;
    private static readonly HedgeScale Scale = HedgeScale.For(new OptionTradingCosts(0.001m, 0.0005m, 0.005m));
    private static readonly long[] Sizes = [1_000, 1_100, 1_250, 1_500, 2_000];
    private static readonly BranchAndBoundHedgeSolver Solver = new();

    private enum Problem
    {
        MaximumProtection,
        MinimumCost,
        WithinCost
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void EveryResultAgreesWithCpSat(int salt, bool mixedSizes)
    {
        for (var i = 0; i < Cases; i++)
        {
            var seed = (salt * 10_007) + i;
            var random = new Random(seed);
            var spot = random.Next(800, 3_000);
            var puts = random.Next(1, 61);
            var quotes = new List<HedgePutQuote>();
            for (var p = 0; p < puts; p++)
            {
                var strike = (long)(spot * (0.7 + (random.NextDouble() * 0.5)));
                var size = mixedSizes ? Sizes[random.Next(Sizes.Length)] : 1_000;
                var ask = Math.Max(strike - spot, 0) + random.Next(1, Math.Max(2, (int)(spot * 0.08)));
                var levels = new List<HedgeAskLevel>();
                for (var l = random.Next(1, 6); l > 0; l--)
                {
                    levels.Add(new HedgeAskLevel(ask, random.NextInt64(1, 80)));
                    ask += random.Next(1, 15);
                }

                quotes.Add(new HedgePutQuote($"P{p:D2}", strike, size, levels));
            }

            var items = HedgeItemSet.Create(Scale, quotes).Items;
            var q = random.NextInt64(0, 600) * 1_000 + random.NextInt64(0, 1_000);
            var budget = new SearchBudget(1_000_000, 100_000, TimeSpan.FromMinutes(2), TimeProvider.System);
            var p1 = Solver.MaximizeProtection(items, q, budget.StartProblem());
            Check(seed, Problem.MaximumProtection, items, q, 0, p1);
            if (p1.Solution is not { IsEmpty: false } best)
            {
                continue;
            }

            var target = (Int128)(random.NextDouble() * (double)best.Benefit) + 1;
            Check(seed, Problem.MinimumCost, items, q, target, Solver.MinimizeCost(items, q, target, p1, budget.StartProblem()));
            var limit = (Int128)(random.NextDouble() * (double)best.Cost);
            Check(seed, Problem.WithinCost, items, q, limit, Solver.MaximizeProtectionWithinCost(items, q, limit, null, budget.StartProblem()));
        }
    }

    private static void Check(int seed, Problem problem, IReadOnlyList<HedgeItem> items, long q, Int128 rhs, HedgeSolveResult result)
    {
        var (status, optimum) = SolveWithCpSat(problem, items, q, rhs);
        var where = $"seed {seed}, {problem}, status {result.Status}";
        if (status == CpSolverStatus.Infeasible)
        {
            Assert.True(result.Status is HedgeSolveStatus.Infeasible or HedgeSolveStatus.Undetermined, where);
            return;
        }

        Assert.True(status == CpSolverStatus.Optimal, $"{where}: CP-SAT {status}");
        Assert.NotEqual(HedgeSolveStatus.Infeasible, result.Status);
        if (result.Solution is not { } solution)
        {
            Assert.Equal(HedgeSolveStatus.Undetermined, result.Status);
            return;
        }

        var value = problem == Problem.MinimumCost ? solution.Cost : solution.Benefit;
        if (result.Status == HedgeSolveStatus.Optimal)
        {
            Assert.True(value == optimum, $"{where}: custom {value}, CP-SAT {optimum}");
        }
        else if (problem == Problem.MinimumCost)
        {
            Assert.InRange(optimum, value - result.Gap, value);
        }
        else
        {
            Assert.InRange(optimum, value, value + result.Gap);
        }
    }

    private static (CpSolverStatus Status, Int128 Optimum) SolveWithCpSat(Problem problem, IReadOnlyList<HedgeItem> items, long q, Int128 rhs)
    {
        var model = new CpModel();
        var counts = items.Select((item, index) => model.NewIntVar(0, Math.Min(item.Depth, q / item.Size), $"n{index}")).ToArray();
        var benefit = LinearExpr.WeightedSum(counts, items.Select(item => (long)item.Benefit));
        var cost = LinearExpr.WeightedSum(counts, items.Select(item => (long)item.Cost));
        model.Add(LinearExpr.WeightedSum(counts, items.Select(item => item.Size)) <= q);
        switch (problem)
        {
            case Problem.MaximumProtection:
                model.Maximize(benefit);
                break;
            case Problem.MinimumCost:
                model.Add(benefit >= (long)rhs);
                model.Minimize(cost);
                break;
            default:
                model.Add(cost <= (long)rhs);
                model.Maximize(benefit);
                break;
        }

        var solver = new CpSolver { StringParameters = "num_workers:1,random_seed:7,max_time_in_seconds:60" };
        var status = solver.Solve(model);
        if (status != CpSolverStatus.Optimal)
        {
            return (status, 0);
        }

        // The objective is recomputed exactly from the solution (ObjectiveValue is a double).
        var values = counts.Select(count => solver.Value(count)).ToArray();
        var solution = HedgeSolution.From(items, values);
        return (status, problem == Problem.MinimumCost ? solution.Cost : solution.Benefit);
    }
}
