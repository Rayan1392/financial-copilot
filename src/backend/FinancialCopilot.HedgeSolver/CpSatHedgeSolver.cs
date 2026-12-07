using System.Globalization;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using Google.OrTools.Sat;

namespace FinancialCopilot.HedgeSolver;

/// <summary>Settings of the CP-SAT step.</summary>
public sealed class CpSatSettings
{
    /// <summary>Wall-clock cap of one CP-SAT solve (the request's remaining time caps it too).</summary>
    public int ProblemTimeLimitMilliseconds { get; init; } = 300;

    /// <summary>Workers of one solve; 1 keeps results deterministic and one request on one core.</summary>
    public int Workers { get; init; } = 1;

    /// <summary>Fixed random seed (determinism).</summary>
    public int Seed { get; init; } = 7;

    /// <summary>Most tie-improvement rounds after the optimum value is proven.</summary>
    public int MaxTieRounds { get; init; } = 50;

    /// <summary>Tests only: run CP-SAT even when the custom solver finished, so goldens and properties exercise it.</summary>
    internal bool ForceCpSat { get; init; }
}

/// <summary>
/// The hybrid solver of the hedge problems (OQ-412). Each problem first runs the custom branch and bound within the
/// request's per-problem node cap; when that does not finish (<see cref="HedgeSolveStatus.Optimal"/> or
/// <see cref="HedgeSolveStatus.Infeasible"/>), CP-SAT solves the same integer program within the remaining time.
/// </summary>
/// <remarks>
/// <para>Exactness. Coefficients are divided by their greatest common divisor, so every value fits in 64 bits; a problem
/// whose sums could still pass 2^62 keeps the custom result. Every hedge is rebuilt from its counts in exact
/// <see cref="Int128"/> arithmetic; CP-SAT's floating-point objective is never used as a figure.</para>
/// <para>Ties (B.4.7). After CP-SAT proves the optimum value, the objective is fixed at it and CP-SAT is asked for a hedge
/// that wins the tie rules against the incumbent (secondary value, then coverage, then fewer contracts, then the
/// lexicographically larger counts in item order). When that is proven impossible the incumbent is the tie winner
/// (<see cref="HedgeSolveStatus.Optimal"/>); if the time runs out first, the hedge has the optimum value but its tie
/// choice is unproven, so it is reported as <see cref="HedgeSolveStatus.WithinGap"/> with gap 0.</para>
/// <para>Statuses. CP-SAT OPTIMAL → Optimal; FEASIBLE → WithinGap with a gap from its proven bound, rounded outward;
/// INFEASIBLE → Infeasible; UNKNOWN or invalid → the custom result.</para>
/// </remarks>
public sealed class CpSatHedgeSolver(CpSatSettings settings) : IHedgeSolver
{
    private static readonly Int128 SumLimit = (Int128)1 << 62;
    private static readonly TimeSpan MinimumSolveTime = TimeSpan.FromMilliseconds(5);
    private readonly BranchAndBoundHedgeSolver _custom = new();

    private enum Kind
    {
        MaximumBenefit,
        MinimumCost,
        MaximumBenefitWithinCost
    }

    /// <summary>Problems CP-SAT took over (metrics; process-wide).</summary>
    public long CpSatSolves => Interlocked.Read(ref _cpSatSolves);

    private long _cpSatSolves;

    public HedgeSolveResult MaximizeProtection(IReadOnlyList<HedgeItem> items, long capacityShares, ProblemBudget budget)
    {
        var quick = _custom.MaximizeProtection(items, capacityShares, budget);
        return Finished(quick) ? quick : Exact(Kind.MaximumBenefit, items, capacityShares, 0, quick, [], budget);
    }

    public HedgeSolveResult MinimizeCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 targetBenefit, HedgeSolveResult maximumProtection, ProblemBudget budget, IReadOnlyList<HedgeSolution>? seeds = null)
    {
        var quick = _custom.MinimizeCost(items, capacityShares, targetBenefit, maximumProtection, budget, seeds);
        if (Finished(quick))
        {
            return quick;
        }

        var hints = (seeds ?? []).Where(seed => seed.Benefit >= targetBenefit).OrderBy(seed => seed.Cost).Take(1);
        return Exact(Kind.MinimumCost, items, capacityShares, targetBenefit, quick, hints, budget);
    }

    public HedgeSolveResult MaximizeProtectionWithinCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 costLimit, HedgeSolution? seed, ProblemBudget budget)
    {
        var quick = _custom.MaximizeProtectionWithinCost(items, capacityShares, costLimit, seed, budget);
        return Finished(quick)
            ? quick
            : Exact(Kind.MaximumBenefitWithinCost, items, capacityShares, costLimit, quick, seed is null ? [] : [seed], budget);
    }

    private bool Finished(HedgeSolveResult result) =>
        !settings.ForceCpSat && result.Status is HedgeSolveStatus.Optimal or HedgeSolveStatus.Infeasible;

    private HedgeSolveResult Exact(Kind kind, IReadOnlyList<HedgeItem> items, long capacity, Int128 rhs, HedgeSolveResult quick, IEnumerable<HedgeSolution> hints, ProblemBudget budget)
    {
        var problem = ReducedProblem.Create(items, capacity);
        if (problem is null || budget.RemainingTime < MinimumSolveTime)
        {
            return quick;
        }

        long reducedRhs = 0;
        switch (kind)
        {
            case Kind.MinimumCost:
                var needed = CeilingDivide(rhs, problem.BenefitDivisor);
                if (needed > problem.BenefitSum)
                {
                    // Even every item at its bound (capacity ignored) falls short: proven infeasible.
                    return new HedgeSolveResult(HedgeSolveStatus.Infeasible, null, 0, null, quick.Nodes);
                }

                reducedRhs = (long)Int128.Max(needed, 0);
                break;
            case Kind.MaximumBenefitWithinCost:
                if (rhs < 0)
                {
                    return quick;
                }

                reducedRhs = (long)Int128.Min(rhs / problem.CostDivisor, problem.CostSum);
                break;
        }

        Interlocked.Increment(ref _cpSatSolves);
        var deadline = DateTime.UtcNow + Min(budget.RemainingTime, TimeSpan.FromMilliseconds(settings.ProblemTimeLimitMilliseconds));
        var hint = (quick.Solution is { } incumbent ? new[] { incumbent } : []).Concat(hints).FirstOrDefault();

        var primary = Build(problem, kind, reducedRhs);
        if (hint is not null)
        {
            for (var j = 0; j < problem.Count; j++)
            {
                primary.Model.AddHint(primary.Counts[j], hint.Contracts[problem.Index[j]]);
            }
        }

        if (kind == Kind.MinimumCost)
        {
            primary.Model.Minimize(primary.Cost);
        }
        else
        {
            primary.Model.Maximize(primary.Benefit);
        }

        var (status, solver) = Solve(primary.Model, deadline);
        switch (status)
        {
            case CpSolverStatus.Infeasible when kind == Kind.MinimumCost:
                return new HedgeSolveResult(HedgeSolveStatus.Infeasible, null, 0, null, quick.Nodes);
            case CpSolverStatus.Optimal:
                return BreakTies(problem, kind, reducedRhs, Read(problem, primary, solver), deadline, quick.Nodes);
            case CpSolverStatus.Feasible:
                return WithBound(problem, kind, Read(problem, primary, solver), solver.BestObjectiveBound, quick);
            default:
                return quick;
        }
    }

    /// <summary>Fixes the proven optimum value and replaces the incumbent while a hedge wins the tie rules against it.</summary>
    private HedgeSolveResult BreakTies(ReducedProblem problem, Kind kind, long rhs, long[] incumbent, DateTime deadline, long nodes)
    {
        var maximizes = kind != Kind.MinimumCost;
        for (var round = 0; round < settings.MaxTieRounds; round++)
        {
            var solution = problem.ToSolution(incumbent);
            var model = Build(problem, kind, rhs);
            var benefit = (long)(solution.Benefit / problem.BenefitDivisor);
            var cost = (long)(solution.Cost / problem.CostDivisor);
            var (primary, primaryValue, secondary, secondaryValue) = maximizes
                ? (model.Benefit, benefit, model.Cost, cost)
                : (model.Cost, cost, model.Benefit, benefit);
            if (maximizes)
            {
                model.Model.Add(primary >= primaryValue);
            }
            else
            {
                model.Model.Add(primary <= primaryValue);
            }

            AddBetterThan(model, problem, incumbent, secondary, secondaryValue, maximizes, solution);
            var (status, solver) = Solve(model.Model, deadline);
            if (status == CpSolverStatus.Infeasible)
            {
                return Result(problem, HedgeSolveStatus.Optimal, incumbent, nodes, maximizes);
            }

            if (status is not (CpSolverStatus.Feasible or CpSolverStatus.Optimal))
            {
                break;
            }

            incumbent = Read(problem, model, solver);
        }

        // The value is the proven optimum; only the tie choice is unproven.
        return Result(problem, HedgeSolveStatus.WithinGap, incumbent, nodes, maximizes);
    }

    /// <summary>
    /// secondary better ∨ (secondary = s₀ ∧ coverage &gt; c₀) ∨ (… ∧ coverage = c₀ ∧ contracts &lt; t₀) ∨ (… ∧ contracts = t₀ ∧ counts &gt;lex x₀).
    /// For maximization the secondary value is the cost (lower wins); for minimization it is the benefit (higher wins).
    /// </summary>
    private static void AddBetterThan(Built model, ReducedProblem problem, long[] incumbent, LinearExpr secondary, long secondaryValue, bool maximizes, HedgeSolution solution)
    {
        var cp = model.Model;
        var better = Enumerable.Range(0, 4).Select(i => cp.NewBoolVar($"better{i}")).ToArray();
        cp.AddBoolOr(better);

        if (maximizes)
        {
            cp.Add(secondary <= secondaryValue - 1).OnlyEnforceIf(better[0]);
        }
        else
        {
            cp.Add(secondary >= secondaryValue + 1).OnlyEnforceIf(better[0]);
        }

        for (var i = 1; i < 4; i++)
        {
            cp.Add(secondary == secondaryValue).OnlyEnforceIf(better[i]);
        }

        cp.Add(model.Covered >= solution.CoveredShares + 1).OnlyEnforceIf(better[1]);
        cp.Add(model.Covered == solution.CoveredShares).OnlyEnforceIf([better[2], better[3]]);
        cp.Add(model.Total <= solution.TotalContracts - 1).OnlyEnforceIf(better[2]);
        cp.Add(model.Total == solution.TotalContracts).OnlyEnforceIf(better[3]);

        // Lexicographically larger: some position i where every earlier count is equal and this one is larger.
        var prefixEqual = new BoolVar[problem.Count + 1];
        prefixEqual[0] = cp.NewBoolVar("eq0");
        cp.Add(prefixEqual[0] == 1);
        var larger = new List<ILiteral> { better[3].Not() };
        for (var j = 0; j < problem.Count; j++)
        {
            prefixEqual[j + 1] = cp.NewBoolVar($"eq{j + 1}");
            cp.AddImplication(prefixEqual[j + 1], prefixEqual[j]);
            cp.Add(model.Counts[j] == incumbent[j]).OnlyEnforceIf(prefixEqual[j + 1]);
            if (incumbent[j] < problem.Upper[j])
            {
                var here = cp.NewBoolVar($"gt{j}");
                cp.AddImplication(here, prefixEqual[j]);
                cp.Add(model.Counts[j] >= incumbent[j] + 1).OnlyEnforceIf(here);
                larger.Add(here);
            }
        }

        cp.AddBoolOr(larger);
    }

    private HedgeSolveResult WithBound(ReducedProblem problem, Kind kind, long[] counts, double bound, HedgeSolveResult quick)
    {
        var solution = problem.ToSolution(counts);
        if (!double.IsFinite(bound))
        {
            return quick.Solution is null ? new HedgeSolveResult(HedgeSolveStatus.WithinGap, solution, Int128.MaxValue, null, quick.Nodes) : quick;
        }

        // Keep the custom hedge when it is at least as good (it may also carry a tighter gap).
        if (quick.Solution is { } custom && (kind == Kind.MinimumCost ? custom.Cost <= solution.Cost : custom.Benefit >= solution.Benefit))
        {
            return quick;
        }

        var slack = (Math.Abs(bound) * 1e-12) + 1;
        if (kind == Kind.MinimumCost)
        {
            var lower = (Int128)Math.Max(Math.Ceiling(bound - slack), 0) * problem.CostDivisor;
            var lowerBound = Int128.Min(lower, solution.Cost);
            var known = quick.Bound is { } customLower ? Int128.Max(customLower, lowerBound) : lowerBound;
            known = Int128.Min(known, solution.Cost);
            return new HedgeSolveResult(HedgeSolveStatus.WithinGap, solution, solution.Cost - known, known, quick.Nodes);
        }

        var upper = (Int128)Math.Floor(bound + slack) * problem.BenefitDivisor;
        var upperBound = Int128.Max(upper, solution.Benefit);
        var best = quick.Bound is { } customUpper ? Int128.Min(customUpper, upperBound) : upperBound;
        best = Int128.Max(best, solution.Benefit);
        return new HedgeSolveResult(HedgeSolveStatus.WithinGap, solution, best - solution.Benefit, best, quick.Nodes);
    }

    private static HedgeSolveResult Result(ReducedProblem problem, HedgeSolveStatus status, long[] counts, long nodes, bool maximizes)
    {
        var solution = problem.ToSolution(counts);
        return new HedgeSolveResult(status, solution, 0, maximizes ? solution.Benefit : solution.Cost, nodes);
    }

    private (CpSolverStatus Status, CpSolver Solver) Solve(CpModel model, DateTime deadline)
    {
        var left = deadline - DateTime.UtcNow;
        var solver = new CpSolver();
        if (left < MinimumSolveTime)
        {
            return (CpSolverStatus.Unknown, solver);
        }

        solver.StringParameters = string.Create(
            CultureInfo.InvariantCulture,
            $"num_workers:{Math.Max(settings.Workers, 1)},random_seed:{settings.Seed},max_time_in_seconds:{left.TotalSeconds:0.###}");
        return (solver.Solve(model), solver);
    }

    private static long[] Read(ReducedProblem problem, Built model, CpSolver solver) =>
        Enumerable.Range(0, problem.Count).Select(j => solver.Value(model.Counts[j])).ToArray();

    private static Built Build(ReducedProblem problem, Kind kind, long rhs)
    {
        var model = new CpModel();
        var counts = Enumerable.Range(0, problem.Count).Select(j => model.NewIntVar(0, problem.Upper[j], $"n{j}")).ToArray();
        var benefit = LinearExpr.WeightedSum(counts, problem.Benefit);
        var cost = LinearExpr.WeightedSum(counts, problem.Cost);
        var covered = LinearExpr.WeightedSum(counts, problem.Size);
        var total = LinearExpr.Sum(counts);
        model.Add(covered <= problem.Capacity);
        if (kind == Kind.MinimumCost)
        {
            model.Add(benefit >= rhs);
        }
        else if (kind == Kind.MaximumBenefitWithinCost)
        {
            model.Add(cost <= rhs);
        }

        return new Built(model, counts, benefit, cost, covered, total);
    }

    private static Int128 CeilingDivide(Int128 numerator, Int128 denominator)
    {
        var quotient = numerator / denominator;
        return numerator % denominator > 0 ? quotient + 1 : quotient;
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;

    private sealed record Built(CpModel Model, IntVar[] Counts, LinearExpr Benefit, LinearExpr Cost, LinearExpr Covered, LinearExpr Total);

    /// <summary>The useful items (b &gt; 0, depth &gt; 0) with coefficients divided by their gcd, or null when a sum could pass 2^62.</summary>
    private sealed class ReducedProblem
    {
        private ReducedProblem(IReadOnlyList<HedgeItem> all, int[] index, long capacity, long[] upper, long[] benefit, long[] cost, long[] size, Int128 benefitDivisor, Int128 costDivisor, Int128 benefitSum, Int128 costSum)
        {
            All = all;
            Index = index;
            Capacity = capacity;
            Upper = upper;
            Benefit = benefit;
            Cost = cost;
            Size = size;
            BenefitDivisor = benefitDivisor;
            CostDivisor = costDivisor;
            BenefitSum = benefitSum;
            CostSum = costSum;
        }

        public IReadOnlyList<HedgeItem> All { get; }

        public int[] Index { get; }

        public int Count => Index.Length;

        public long Capacity { get; }

        public long[] Upper { get; }

        public long[] Benefit { get; }

        public long[] Cost { get; }

        public long[] Size { get; }

        public Int128 BenefitDivisor { get; }

        public Int128 CostDivisor { get; }

        public Int128 BenefitSum { get; }

        public Int128 CostSum { get; }

        public static ReducedProblem? Create(IReadOnlyList<HedgeItem> items, long capacity)
        {
            var index = Enumerable.Range(0, items.Count).Where(i => items[i].CanLowerLoss && capacity / items[i].Size > 0).ToArray();
            if (index.Length == 0)
            {
                return null;
            }

            var benefitDivisor = index.Select(i => items[i].Benefit).Aggregate(Gcd);
            var costDivisor = index.Select(i => items[i].Cost).Aggregate(Gcd);
            if (benefitDivisor <= 0 || costDivisor <= 0)
            {
                return null;
            }

            var upper = index.Select(i => Math.Min(items[i].Depth, capacity / items[i].Size)).ToArray();
            Int128 benefitSum = 0, costSum = 0, sizeSum = 0, totalSum = 0;
            var benefit = new long[index.Length];
            var cost = new long[index.Length];
            var size = new long[index.Length];
            for (var j = 0; j < index.Length; j++)
            {
                var item = items[index[j]];
                var b = item.Benefit / benefitDivisor;
                var k = item.Cost / costDivisor;
                if (b > SumLimit || k > SumLimit)
                {
                    return null;
                }

                benefitSum += b * upper[j];
                costSum += k * upper[j];
                sizeSum += (Int128)item.Size * upper[j];
                totalSum += upper[j];
                if (benefitSum > SumLimit || costSum > SumLimit || sizeSum > SumLimit || totalSum > SumLimit)
                {
                    return null;
                }

                benefit[j] = (long)b;
                cost[j] = (long)k;
                size[j] = item.Size;
            }

            return new ReducedProblem(items, index, capacity, upper, benefit, cost, size, benefitDivisor, costDivisor, benefitSum, costSum);
        }

        public HedgeSolution ToSolution(long[] counts)
        {
            var full = new long[All.Count];
            for (var j = 0; j < Count; j++)
            {
                full[Index[j]] = counts[j];
            }

            return HedgeSolution.From(All, full);
        }

        private static Int128 Gcd(Int128 left, Int128 right)
        {
            left = Int128.Abs(left);
            right = Int128.Abs(right);
            while (right != 0)
            {
                (left, right) = (right, left % right);
            }

            return left;
        }
    }
}
