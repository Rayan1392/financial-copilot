namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>Status of one solved problem (design B.4.5).</summary>
public enum HedgeSolveStatus
{
    /// <summary>The search finished: the hedge is optimal under the tie rules.</summary>
    Optimal,

    /// <summary>Stopped by the budget with a feasible hedge; the optimum lies within <see cref="HedgeSolveResult.Gap"/>.</summary>
    WithinGap,

    /// <summary>Stopped by the budget without a feasible hedge, or feasibility could not be decided. Never shown as infeasible.</summary>
    Undetermined,

    /// <summary>Proven: no hedge reaches the target.</summary>
    Infeasible
}

/// <summary>
/// A hedge: contracts per item, in the order of the <see cref="HedgeItemSet"/>, with its exact scaled benefit and cost.
/// </summary>
public sealed class HedgeSolution
{
    private readonly long[] _contracts;

    internal HedgeSolution(long[] contracts, Int128 benefit, Int128 cost, long coveredShares, long totalContracts)
    {
        _contracts = contracts;
        Benefit = benefit;
        Cost = cost;
        CoveredShares = coveredShares;
        TotalContracts = totalContracts;
    }

    /// <summary>Contracts per item of the set.</summary>
    public IReadOnlyList<long> Contracts => _contracts;

    /// <summary>Σ b n, scaled.</summary>
    public Int128 Benefit { get; }

    /// <summary>Σ k n (required budget), scaled.</summary>
    public Int128 Cost { get; }

    /// <summary>Σ w n.</summary>
    public long CoveredShares { get; }

    /// <summary>Σ n.</summary>
    public long TotalContracts { get; }

    /// <summary>A hedge with zero contracts is not a hedge (design B.4.7).</summary>
    public bool IsEmpty => TotalContracts == 0;

    /// <summary>Builds a solution from contract counts and checks it against the items.</summary>
    public static HedgeSolution From(IReadOnlyList<HedgeItem> items, IReadOnlyList<long> contracts)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(contracts);
        if (items.Count != contracts.Count)
        {
            throw new ArgumentException("One count per item is required.", nameof(contracts));
        }

        var copy = new long[items.Count];
        Int128 benefit = 0;
        Int128 cost = 0;
        long covered = 0;
        long total = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var n = contracts[i];
            if (n < 0 || n > items[i].Depth)
            {
                throw new ArgumentOutOfRangeException(nameof(contracts), "A count is outside the item's depth.");
            }

            copy[i] = n;
            benefit = checked(benefit + items[i].Benefit * n);
            cost = checked(cost + items[i].Cost * n);
            covered = checked(covered + items[i].Size * n);
            total = checked(total + n);
        }

        return new HedgeSolution(copy, benefit, cost, covered, total);
    }

    /// <summary>The empty hedge.</summary>
    public static HedgeSolution None(int itemCount) => new(new long[itemCount], 0, 0, 0, 0);
}

/// <summary>
/// Outcome of one problem. <see cref="Gap"/> is direction-specific and ≥ 0 (B.4.5): for maximization the best open
/// upper bound minus the hedge's benefit, for minimization the hedge's cost minus the best open lower bound. A finished
/// search has gap 0. <see cref="Bound"/> is the proven bound on the optimum (upper for maximization, lower for
/// minimization) when one is known.
/// </summary>
public sealed record HedgeSolveResult(HedgeSolveStatus Status, HedgeSolution? Solution, Int128 Gap, Int128? Bound, long Nodes)
{
    public bool HasHedge => Solution is not null;
}

/// <summary>
/// The solver port of the hedge problems (design B.4.1, OQ-412). The custom branch and bound implements it in the
/// Domain; a CP-SAT adapter can replace it without touching callers. Capacity is in shares; values are scaled (B.4.2).
/// </summary>
public interface IHedgeSolver
{
    /// <summary>P1: max Σ b n s.t. Σ w n ≤ Q and the depths.</summary>
    HedgeSolveResult MaximizeProtection(IReadOnlyList<HedgeItem> items, long capacityShares, ProblemBudget budget);

    /// <summary>
    /// P2(T): min Σ k n s.t. Σ b n ≥ T, Σ w n ≤ Q and the depths. <paramref name="maximumProtection"/> is the P1 result
    /// of the same items: it proves infeasibility and seeds the incumbent. <paramref name="seeds"/> are known hedges
    /// (for example neighbouring frontier points); those that reach the target start the search.
    /// </summary>
    HedgeSolveResult MinimizeCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 targetBenefit, HedgeSolveResult maximumProtection, ProblemBudget budget, IReadOnlyList<HedgeSolution>? seeds = null);

    /// <summary>P3(B): max Σ b n s.t. Σ k n ≤ B, Σ w n ≤ Q and the depths. <paramref name="seed"/> is a known feasible hedge.</summary>
    HedgeSolveResult MaximizeProtectionWithinCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 costLimit, HedgeSolution? seed, ProblemBudget budget);
}
