namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>Baseline of a signed loss: the entry price E or today's price S (design B.3).</summary>
public enum HedgeBaseline
{
    Current,
    Entry
}

/// <summary>An optional acceptable loss: a percent of the holding's value on a baseline, or an amount in rial.</summary>
public sealed record HedgeLossLimit
{
    private HedgeLossLimit(HedgeBaseline baseline, int? basisPoints, long? amountRial)
    {
        Baseline = baseline;
        BasisPoints = basisPoints;
        AmountRial = amountRial;
    }

    public HedgeBaseline Baseline { get; }

    /// <summary>The percent in basis points (1% = 100), when given as a percent.</summary>
    public int? BasisPoints { get; }

    public long? AmountRial { get; }

    /// <summary>A percent in [0, 100] with at most two decimals.</summary>
    public static HedgeLossLimit Percent(decimal percent, HedgeBaseline baseline)
    {
        var basisPoints = percent * 100;
        if (percent < 0 || percent > 100 || basisPoints != decimal.Truncate(basisPoints))
        {
            throw new ArgumentOutOfRangeException(nameof(percent), "A loss limit percent must be in [0, 100] with at most two decimals.");
        }

        return new HedgeLossLimit(baseline, (int)basisPoints, null);
    }

    /// <summary>An amount of whole rial ≥ 0.</summary>
    public static HedgeLossLimit Amount(long rial, HedgeBaseline baseline)
    {
        if (rial < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rial), "A loss limit must not be negative.");
        }

        return new HedgeLossLimit(baseline, null, rial);
    }
}

/// <summary>The holding and the optional constraints of one request (design B.1). Only the holding is required.</summary>
public sealed record HedgeRequest
{
    public HedgeRequest(long holdingShares, long currentPriceRial, long? entryPriceRial = null, long? budgetRial = null, HedgeLossLimit? lossLimit = null)
    {
        HedgeScale.RequireShares(holdingShares);
        HedgeScale.RequirePrice(currentPriceRial, nameof(currentPriceRial));
        if (entryPriceRial is { } entry)
        {
            HedgeScale.RequirePrice(entry, nameof(entryPriceRial));
        }

        if (budgetRial is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(budgetRial), "A budget must not be negative.");
        }

        if (lossLimit is { Baseline: HedgeBaseline.Entry } && entryPriceRial is null)
        {
            throw new ArgumentException("A loss limit on the entry price needs the entry price.", nameof(lossLimit));
        }

        HoldingShares = holdingShares;
        CurrentPriceRial = currentPriceRial;
        EntryPriceRial = entryPriceRial;
        BudgetRial = budgetRial;
        LossLimit = lossLimit;
    }

    /// <summary>Q.</summary>
    public long HoldingShares { get; }

    /// <summary>S.</summary>
    public long CurrentPriceRial { get; }

    /// <summary>E, optional.</summary>
    public long? EntryPriceRial { get; }

    /// <summary>B, optional; never asked.</summary>
    public long? BudgetRial { get; }

    /// <summary>ℓ, optional; never asked.</summary>
    public HedgeLossLimit? LossLimit { get; }

    public long? PriceOf(HedgeBaseline baseline) => baseline == HedgeBaseline.Current ? CurrentPriceRial : EntryPriceRial;

    public IEnumerable<HedgeBaseline> Baselines =>
        EntryPriceRial is null ? [HedgeBaseline.Current] : [HedgeBaseline.Current, HedgeBaseline.Entry];
}

/// <summary>The eligible puts of one expiry, as items (design B.2).</summary>
public sealed record HedgeExpiry(DateOnly Expiry, int DaysToExpiry, HedgeItemSet Items);

/// <summary>The zero-loss result of one baseline: P2 with T = Q·X; when infeasible, the minimum loss comes from P1.</summary>
public sealed record ZeroLossResult(HedgeBaseline Baseline, HedgeSolveResult Result);

/// <summary>
/// One point of the Sampled Pareto Frontier (B.4.6): the P3 hedge at the P2 minimum cost. Certified only when both
/// steps are <see cref="HedgeSolveStatus.Optimal"/>; otherwise approximate with its cost gap (P2) and benefit gap (P3).
/// </summary>
public sealed record FrontierPoint(int SamplePercent, bool IsMaximumProtectionSample, HedgeSolution Hedge, bool Certified, Int128 CostGap, Int128 BenefitGap);

/// <summary>The results of one expiry. Expiries are never ranked against each other.</summary>
public sealed record ExpiryHedgePlan(
    DateOnly Expiry,
    int DaysToExpiry,
    HedgeItemSet Items,
    HedgeSolveResult MaximumProtection,
    IReadOnlyList<ZeroLossResult> ZeroLoss,
    IReadOnlyList<FrontierPoint> Frontier,
    int UndeterminedSamples,
    HedgeSolveResult? BudgetResult,
    HedgeSolveResult? LossLimitResult)
{
    /// <summary>True when this expiry has a maximum-protection hedge with contracts and a status that carries a figure.</summary>
    public bool HasHedge =>
        MaximumProtection is { Solution.IsEmpty: false, Status: HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap };
}

/// <summary>Why a request has no hedge at all (design B.4.7).</summary>
public enum HedgeEmptiness
{
    None,

    /// <summary>No put with a current book and an ask in any expiry.</summary>
    NoItems,

    /// <summary>⌊Q ÷ z⌋ = 0 for every contract size.</summary>
    HoldingBelowOneContract,

    /// <summary>Every net floor e ≤ 0: no put lowers the loss at today's prices.</summary>
    NoPutLowersLoss
}

/// <summary>The whole answer of the optimizer.</summary>
public sealed record HedgePlan(
    HedgeRequest Request,
    HedgeScale Scale,
    IReadOnlyList<ExpiryHedgePlan> Expiries,
    DateOnly? OpenExpiry,
    HedgeEmptiness Emptiness,
    long NodesUsed,
    bool GuardFired)
{
    /// <summary>Credit rule (B.4.7): at least one expiry has a maximum-protection hedge with contracts, Optimal or WithinGap.</summary>
    public bool IsChargeable => Emptiness == HedgeEmptiness.None && Expiries.Any(expiry => expiry.HasHedge);

    /// <summary>Signed maximum net loss L_X = Q·X − Σ b n, scaled (positive = loss, negative = gain).</summary>
    public Int128 SignedLoss(HedgeSolution? hedge, HedgeBaseline baseline)
    {
        var price = Request.PriceOf(baseline) ?? throw new InvalidOperationException("The baseline has no price.");
        return Scale.HoldingValue(Request.HoldingShares, price) - (hedge?.Benefit ?? 0);
    }
}

/// <summary>
/// The Protective Put Hedge Optimizer (Feature 188 part B, design B.3–B.4.7). Per expiry: maximum protection (P1), zero
/// loss per baseline (P2 with T = Q·X), the optional budget (P3) and loss-limit (P2) results, and the Sampled Pareto
/// Frontier. One request budget covers every problem in the allocation order of B.4.5.
/// </summary>
public sealed class ProtectivePutHedgeOptimizer(IHedgeSolver solver)
{
    /// <summary>The open expiry is the nearest with at least this many days (B.7).</summary>
    public const int OpenExpiryMinimumDays = 14;

    private static readonly int[] SamplePercents = BuildSamplePercents();

    public HedgePlan Optimize(HedgeRequest request, HedgeScale scale, IReadOnlyList<HedgeExpiry> expiries, SearchBudget budget)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scale);
        ArgumentNullException.ThrowIfNull(expiries);
        ArgumentNullException.ThrowIfNull(budget);

        var ordered = expiries.OrderBy(expiry => expiry.Expiry).ToList();
        var emptiness = EmptinessOf(request, ordered);
        var openExpiry = OpenExpiryOf(ordered);
        var q = request.HoldingShares;
        var currentValue = scale.HoldingValue(q, request.CurrentPriceRial);

        // (1) P1 for every expiry.
        var maximum = ordered.Select(expiry => solver.MaximizeProtection(expiry.Items.Items, q, budget.StartProblem())).ToList();

        // (2) Zero loss for every expiry and baseline.
        var zeroLoss = ordered.Select((expiry, index) => request.Baselines
            .Select(baseline => new ZeroLossResult(baseline, solver.MinimizeCost(
                expiry.Items.Items, q, scale.HoldingValue(q, request.PriceOf(baseline)!.Value), maximum[index], budget.StartProblem())))
            .ToList()).ToList();

        // (3) The user's budget and loss-limit results.
        var budgetResults = new HedgeSolveResult?[ordered.Count];
        var lossLimitResults = new HedgeSolveResult?[ordered.Count];
        for (var index = 0; index < ordered.Count; index++)
        {
            var items = ordered[index].Items.Items;
            if (request.BudgetRial is { } budgetRial)
            {
                budgetResults[index] = solver.MaximizeProtectionWithinCost(items, q, scale.FromRial(budgetRial), null, budget.StartProblem());
            }

            if (request.LossLimit is { } limit)
            {
                var baselineValue = scale.HoldingValue(q, request.PriceOf(limit.Baseline)!.Value);
                var allowed = limit.BasisPoints is { } bp ? baselineValue * bp / 10_000 : scale.FromRial(limit.AmountRial!.Value);
                lossLimitResults[index] = solver.MinimizeCost(items, q, baselineValue - allowed, maximum[index], budget.StartProblem());
            }
        }

        // (4) Frontier of the open expiry, coarse to fine; (5) the other expiries.
        var frontiers = new FrontierBuilder[ordered.Count];
        for (var index = 0; index < ordered.Count; index++)
        {
            frontiers[index] = new FrontierBuilder(solver, ordered[index].Items.Items, q, currentValue, maximum[index]);
        }

        var openIndex = openExpiry is null ? -1 : ordered.FindIndex(expiry => expiry.Expiry == openExpiry);
        if (openIndex >= 0)
        {
            frontiers[openIndex].Run(budget);
        }

        for (var index = 0; index < ordered.Count; index++)
        {
            if (index != openIndex)
            {
                frontiers[index].Run(budget);
            }
        }

        var plans = ordered.Select((expiry, index) => new ExpiryHedgePlan(
            expiry.Expiry,
            expiry.DaysToExpiry,
            expiry.Items,
            maximum[index],
            zeroLoss[index],
            frontiers[index].Points(),
            frontiers[index].UndeterminedSamples,
            budgetResults[index],
            lossLimitResults[index])).ToList();
        return new HedgePlan(request, scale, plans, openExpiry, emptiness, budget.UsedNodes, budget.GuardFired);
    }

    /// <summary>The nearest expiry with at least 14 days; otherwise the farthest one.</summary>
    public static DateOnly? OpenExpiryOf(IReadOnlyList<HedgeExpiry> expiries)
    {
        var withItems = expiries.Where(expiry => expiry.Items.Items.Count > 0).OrderBy(expiry => expiry.Expiry).ToList();
        if (withItems.Count == 0)
        {
            return null;
        }

        return (withItems.FirstOrDefault(expiry => expiry.DaysToExpiry >= OpenExpiryMinimumDays) ?? withItems[^1]).Expiry;
    }

    /// <summary>Why the request has no hedge at all, from the request and the items only (B.4.7).</summary>
    public static HedgeEmptiness EmptinessOf(HedgeRequest request, IReadOnlyList<HedgeExpiry> expiries)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(expiries);
        var items = expiries.SelectMany(expiry => expiry.Items.Items).Where(item => item.Depth > 0).ToList();
        if (items.Count == 0)
        {
            return HedgeEmptiness.NoItems;
        }

        if (items.All(item => request.HoldingShares / item.Size == 0))
        {
            return HedgeEmptiness.HoldingBelowOneContract;
        }

        return items.Any(item => item.CanLowerLoss && request.HoldingShares / item.Size > 0)
            ? HedgeEmptiness.None
            : HedgeEmptiness.NoPutLowersLoss;
    }

    /// <summary>0, 10, 20 … 90, then 5, 15 … 95, then the remaining whole percents (coarse to fine, B.4.5).</summary>
    private static int[] BuildSamplePercents()
    {
        var tens = Enumerable.Range(0, 10).Select(i => i * 10);
        var fives = Enumerable.Range(0, 10).Select(i => (i * 10) + 5);
        var rest = Enumerable.Range(1, 99).Where(p => p % 5 != 0);
        return tens.Concat(fives).Concat(rest).ToArray();
    }

    /// <summary>Builds one expiry's Sampled Pareto Frontier (B.4.6) within the request budget.</summary>
    private sealed class FrontierBuilder(IHedgeSolver solver, IReadOnlyList<HedgeItem> items, long holding, Int128 currentValue, HedgeSolveResult maximum)
    {
        private readonly List<FrontierPoint> _points = [];

        public int UndeterminedSamples { get; private set; }

        public void Run(SearchBudget budget)
        {
            if (maximum.Solution is not { IsEmpty: false } best)
            {
                return;
            }

            // Sample at the maximum-protection loss, then every 1% of Q·S above it (excluding 100%: no hedge).
            var maximumLoss = currentValue - best.Benefit;
            Sample(budget, best.Benefit, -1);
            foreach (var percent in SamplePercents)
            {
                var allowed = currentValue * percent / 100;
                if (allowed > maximumLoss)
                {
                    Sample(budget, currentValue - allowed, percent);
                }
            }
        }

        public IReadOnlyList<FrontierPoint> Points()
        {
            var certified = _points.Where(point => point.Certified).ToList();
            var kept = new List<FrontierPoint>();
            foreach (var point in _points.OrderBy(point => point.Hedge.Cost).ThenByDescending(point => point.Hedge.Benefit).ThenBy(point => point.SamplePercent))
            {
                if (kept.Any(other => Same(other.Hedge, point.Hedge)))
                {
                    continue;
                }

                var dominators = point.Certified ? certified : certified.Concat(kept);
                if (dominators.Any(other => !ReferenceEquals(other, point) && Dominates(other.Hedge, point.Hedge)))
                {
                    continue;
                }

                kept.Add(point);
            }

            return kept;
        }

        private void Sample(SearchBudget budget, Int128 target, int percent)
        {
            if (target <= 0)
            {
                return;
            }

            // Once the request's guard has fired or its nodes are spent, no further problem is built: the sample is
            // counted as not determined, so the request stops within its time guard (AC-G4, B.11 worst case).
            if (budget.IsExhausted)
            {
                UndeterminedSamples++;
                return;
            }

            // Every point found so far that reaches this target is a feasible start (the cheapest of them is kept).
            var seeds = _points.Select(point => point.Hedge).Where(hedge => hedge.Benefit >= target).ToList();
            var cheapest = solver.MinimizeCost(items, holding, target, maximum, budget.StartProblem(), seeds);
            if (cheapest.Status == HedgeSolveStatus.Infeasible)
            {
                return;
            }

            if (cheapest.Solution is null)
            {
                UndeterminedSamples++;
                return;
            }

            // Step 2 is implied when step 1 is Optimal: a hedge with cost ≤ C* and more benefit (or equal benefit and
            // lower cost) than the P2 winner would reach the target more cheaply, or would win P2's own tie rules (lower
            // cost, then lower loss, coverage, contracts, order are P3's rules once cost and benefit are fixed). So P3
            // at C* returns the P2 winner, and the point is certified without a second solve.
            if (cheapest.Status == HedgeSolveStatus.Optimal)
            {
                _points.Add(new FrontierPoint(Math.Max(percent, 0), percent < 0, cheapest.Solution, true, 0, 0));
                return;
            }

            var richest = solver.MaximizeProtectionWithinCost(items, holding, cheapest.Solution.Cost, cheapest.Solution, budget.StartProblem());
            var hedge = richest.Solution is { } better && better.Benefit >= cheapest.Solution.Benefit ? better : cheapest.Solution;
            var certified = cheapest.Status == HedgeSolveStatus.Optimal && richest.Status == HedgeSolveStatus.Optimal;
            _points.Add(new FrontierPoint(Math.Max(percent, 0), percent < 0, hedge, certified, cheapest.Gap, richest.Gap));
        }

        private static bool Same(HedgeSolution left, HedgeSolution right) => left.Contracts.SequenceEqual(right.Contracts);

        private static bool Dominates(HedgeSolution left, HedgeSolution right) =>
            left.Cost <= right.Cost && left.Benefit >= right.Benefit && (left.Cost < right.Cost || left.Benefit > right.Benefit);
    }
}
