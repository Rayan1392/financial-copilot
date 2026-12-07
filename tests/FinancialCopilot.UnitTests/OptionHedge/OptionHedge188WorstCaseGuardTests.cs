using System.Diagnostics;
using FinancialCopilot.Benchmarks.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 T5 CI guard (design B.11 worst case): 8 expiries × 60 puts × 5 levels with mixed sizes, near-equal net
/// floors, a budget and a loss limit, on the production budget and the real clock. The request stops within the time
/// guard, every status is honest, and no allocation grows with the holding.
/// </summary>
public sealed class OptionHedge188WorstCaseGuardTests
{
    // The guard is checked between steps of the search; CI machines are noisy, so the stop is allowed this much past it.
    private static readonly TimeSpan StopTolerance = TimeSpan.FromMilliseconds(150);

    [Fact]
    public void TheWorstCase_StopsWithinTheGuard_WithHonestStatuses()
    {
        var worst = HedgeBenchmarkChains.WorstCase();
        var optimizer = new ProtectivePutHedgeOptimizer(new BranchAndBoundHedgeSolver());
        optimizer.Optimize(worst.Request, worst.Scale, worst.Expiries, HedgeBenchmarkChains.ProductionBudget(TimeProvider.System));

        var watch = Stopwatch.StartNew();
        var plan = optimizer.Optimize(worst.Request, worst.Scale, worst.Expiries, HedgeBenchmarkChains.ProductionBudget(TimeProvider.System));
        watch.Stop();

        Assert.True(watch.Elapsed <= HedgeBenchmarkChains.TimeGuard + StopTolerance, $"Stopped after {watch.ElapsedMilliseconds} ms.");
        Assert.True(plan.NodesUsed <= HedgeBenchmarkChains.RequestNodeBudget);
        Assert.Equal(8, plan.Expiries.Count);
        foreach (var expiry in plan.Expiries)
        {
            var maximum = expiry.MaximumProtection;
            // P1 first in the allocation order: always a hedge, Optimal or with a valid gap.
            Assert.NotNull(maximum.Solution);
            Assert.True(maximum.Status is HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap);

            // No Infeasible without proof: zero loss is infeasible only when P1's proven upper bound misses the target.
            foreach (var zero in expiry.ZeroLoss.Where(zero => zero.Result.Status == HedgeSolveStatus.Infeasible))
            {
                var target = worst.Scale.HoldingValue(worst.Request.HoldingShares, worst.Request.PriceOf(zero.Baseline)!.Value);
                Assert.True(maximum.Bound is { } upper && upper < target);
            }

            // A budget result always exists (no contracts is feasible); a gap is never negative.
            Assert.NotNull(expiry.BudgetResult);
            Assert.NotEqual(HedgeSolveStatus.Infeasible, expiry.BudgetResult!.Status);
            foreach (var result in new[] { expiry.BudgetResult, expiry.LossLimitResult }.OfType<HedgeSolveResult>())
            {
                Assert.True(result.Gap >= 0);
            }

            Assert.All(expiry.Frontier, point => Assert.True(point.CostGap >= 0 && point.BenefitGap >= 0));
        }
    }

    [Fact]
    public void Allocations_DoNotGrowWithTheHolding()
    {
        var worst = HedgeBenchmarkChains.WorstCase();
        var optimizer = new ProtectivePutHedgeOptimizer(new BranchAndBoundHedgeSolver());
        long Allocated(long shares)
        {
            var request = new HedgeRequest(shares, worst.Request.CurrentPriceRial);
            // A node budget without a clock: the same amount of search for both holdings.
            var budget = new SearchBudget(20_000, 2_000, TimeSpan.MaxValue, TimeProvider.System);
            optimizer.Optimize(request, worst.Scale, worst.Expiries, new SearchBudget(20_000, 2_000, TimeSpan.MaxValue, TimeProvider.System));
            var before = GC.GetAllocatedBytesForCurrentThread();
            optimizer.Optimize(request, worst.Scale, worst.Expiries, budget);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var small = Allocated(100_000);
        var large = Allocated(100_000_000);

        Assert.True(large <= 3 * small, $"{large:N0} bytes for 1,000× the holding against {small:N0}.");
    }
}
