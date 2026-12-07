using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>
/// The custom exact solver of the hedge problems (design B.4.3–B.4.5, OQ-412): a depth-first branch and bound over box
/// nodes with Dantzig and Lagrangian bounds in exact integer arithmetic. P1 with one contract size is the exact greedy.
/// </summary>
/// <remarks>
/// <para>Bounds. P1: the continuous single-constraint knapsack (Dantzig), rounded up. P3: UB(λ) = λB + max Σ (b − λk) x over
/// capacity and the node box; P2: LB(μ) = μT + min Σ (k − μb) x. Multipliers are rationals a ÷ <see cref="MultiplierDenominator"/>,
/// so every reduced value is an integer and every bound an exact rational, rounded up (UB) or down (LB). Any multiplier
/// gives a valid bound (weak duality); the search over multipliers only affects speed. The root runs a bisection on the
/// subgradient over the whole multiplier range; a child starts at its parent's multiplier and moves along the subgradient
/// for a few steps. A bound whose arithmetic would overflow is replaced by the trivial valid bound.</para>
/// <para>Closing rules (B.4.4): (1) the node's integer set is empty; (2) its bound is strictly worse than the incumbent
/// (equality never closes); (3) a single point, evaluated exactly; (4) the inner solution is integral, satisfies the
/// dualized constraint and meets complementary slackness, so it is optimal for the node. Children partition the parent's
/// integer set and are strictly smaller, so the search is finite and complete.</para>
/// </remarks>
public sealed class BranchAndBoundHedgeSolver : IHedgeSolver
{
    /// <summary>Denominator of the Lagrangian multipliers.</summary>
    public const long MultiplierDenominator = 1L << 20;

    public HedgeSolveResult MaximizeProtection(IReadOnlyList<HedgeItem> items, long capacityShares, ProblemBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var problem = HedgeProblem.Create(items, capacityShares);
        if (problem.IsTrivial)
        {
            return Finished(problem, null, HedgeSolveStatus.Optimal);
        }

        if (problem.HasOneSize)
        {
            if (!budget.CheckTime())
            {
                return new HedgeSolveResult(HedgeSolveStatus.Undetermined, null, 0, null, 0);
            }

            return Finished(problem, problem.GreedyOneSize(), HedgeSolveStatus.Optimal);
        }

        return new Search(problem, SearchKind.MaximumBenefit, 0, budget).Run(problem.GreedyByBenefitPerShare());
    }

    public HedgeSolveResult MinimizeCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 targetBenefit, HedgeSolveResult maximumProtection, ProblemBudget budget, IReadOnlyList<HedgeSolution>? seeds = null)
    {
        ArgumentNullException.ThrowIfNull(maximumProtection);
        ArgumentNullException.ThrowIfNull(budget);
        var problem = HedgeProblem.Create(items, capacityShares);
        if (targetBenefit <= 0)
        {
            return Finished(problem, null, HedgeSolveStatus.Optimal);
        }

        // Proven infeasibility from P1 (B.4.5).
        if (maximumProtection.Status == HedgeSolveStatus.Optimal && (maximumProtection.Solution?.Benefit ?? 0) < targetBenefit)
        {
            return new HedgeSolveResult(HedgeSolveStatus.Infeasible, null, 0, null, 0);
        }

        if (maximumProtection.Bound is { } upper && upper < targetBenefit)
        {
            return new HedgeSolveResult(HedgeSolveStatus.Infeasible, null, 0, null, 0);
        }

        var starts = new List<long[]>();
        if (maximumProtection.Solution is { } p1 && p1.Benefit >= targetBenefit)
        {
            starts.Add(problem.Restrict(p1));
        }

        if (problem.GreedyTowardsTarget(targetBenefit) is { } greedy)
        {
            starts.Add(greedy);
        }

        foreach (var known in seeds ?? [])
        {
            if (known.Benefit >= targetBenefit && known.Contracts.Count == items.Count)
            {
                starts.Add(problem.Restrict(known));
            }
        }

        return new Search(problem, SearchKind.MinimumCost, targetBenefit, budget).Run(starts.ToArray());
    }

    public HedgeSolveResult MaximizeProtectionWithinCost(IReadOnlyList<HedgeItem> items, long capacityShares, Int128 costLimit, HedgeSolution? seed, ProblemBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        if (costLimit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(costLimit), "A cost limit must not be negative.");
        }

        var problem = HedgeProblem.Create(items, capacityShares);
        if (problem.IsTrivial)
        {
            return Finished(problem, null, HedgeSolveStatus.Optimal);
        }

        var seeds = new List<long[]> { new long[problem.Count], problem.GreedyWithinCost(costLimit) };
        if (seed is not null && seed.Cost <= costLimit)
        {
            seeds.Add(problem.Restrict(seed));
        }

        return new Search(problem, SearchKind.MaximumBenefitWithinCost, costLimit, budget).Run(seeds.ToArray());
    }

    private static HedgeSolveResult Finished(HedgeProblem problem, long[]? counts, HedgeSolveStatus status)
    {
        var solution = problem.ToSolution(counts ?? new long[problem.Count]);
        return new HedgeSolveResult(status, solution, 0, solution.Benefit, 0);
    }

    private enum SearchKind
    {
        MaximumBenefit,
        MinimumCost,
        MaximumBenefitWithinCost
    }

    /// <summary>The useful items (b &gt; 0, depth &gt; 0) of one problem as arrays, with their index in the item set.</summary>
    private sealed class HedgeProblem
    {
        private HedgeProblem(IReadOnlyList<HedgeItem> all, int[] index, long capacity)
        {
            All = all;
            Index = index;
            Capacity = capacity;
            Count = index.Length;
            W = new long[Count];
            B = new Int128[Count];
            K = new Int128[Count];
            U = new long[Count];
            for (var j = 0; j < Count; j++)
            {
                var item = all[index[j]];
                W[j] = item.Size;
                B[j] = item.Benefit;
                K[j] = item.Cost;
                U[j] = Math.Min(item.Depth, capacity / item.Size);
            }

            HasOneSize = Count > 0 && W.All(size => size == W[0]);
            IsTrivial = U.All(depth => depth == 0);
            Orders = PreparedOrders.For(all);
        }

        /// <summary>Reduced values and orders by multiplier, shared by every problem over the same item list.</summary>
        public PreparedOrders Orders { get; }

        public IReadOnlyList<HedgeItem> All { get; }

        public int[] Index { get; }

        public long Capacity { get; }

        public int Count { get; }

        public long[] W { get; }

        public Int128[] B { get; }

        public Int128[] K { get; }

        public long[] U { get; }

        public bool HasOneSize { get; }

        public bool IsTrivial { get; }

        public static HedgeProblem Create(IReadOnlyList<HedgeItem> items, long capacity)
        {
            ArgumentNullException.ThrowIfNull(items);
            HedgeScale.RequireShares(capacity);
            for (var i = 1; i < items.Count; i++)
            {
                if (HedgeItemSet.Compare(items[i - 1], items[i]) > 0)
                {
                    throw new ArgumentException("Items must be in the fixed order of their item set.", nameof(items));
                }
            }

            var index = Enumerable.Range(0, items.Count).Where(i => items[i].CanLowerLoss).ToArray();
            return new HedgeProblem(items, index, capacity);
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

        public long[] Restrict(HedgeSolution solution)
        {
            var counts = new long[Count];
            for (var j = 0; j < Count; j++)
            {
                counts[j] = solution.Contracts[Index[j]];
            }

            return counts;
        }

        /// <summary>P1 with one size: the N = ⌊Q ÷ z⌋ largest benefits with multiplicity; equal benefits by lower cost.</summary>
        public long[] GreedyOneSize()
        {
            var order = Enumerable.Range(0, Count)
                .OrderByDescending(j => B[j])
                .ThenBy(j => K[j])
                .ThenBy(j => j)
                .ToArray();
            return Fill(order);
        }

        /// <summary>An integer pass by benefit per share (the item order).</summary>
        public long[] GreedyByBenefitPerShare()
        {
            var order = Enumerable.Range(0, Count).ToArray();
            Array.Sort(order, (left, right) =>
            {
                var byRatio = (B[right] * W[left]).CompareTo(B[left] * W[right]);
                return byRatio != 0 ? byRatio : left.CompareTo(right);
            });
            return Fill(order);
        }

        /// <summary>An integer pass by benefit per rial of cost within a cost limit.</summary>
        public long[] GreedyWithinCost(Int128 costLimit)
        {
            var counts = new long[Count];
            var capacity = Capacity;
            var budget = costLimit;
            foreach (var j in ByBenefitPerCost())
            {
                var n = Math.Min(U[j], capacity / W[j]);
                var affordable = budget / K[j];
                if (affordable < n)
                {
                    n = (long)affordable;
                }

                counts[j] = n;
                capacity -= n * W[j];
                budget -= K[j] * n;
            }

            return counts;
        }

        /// <summary>An integer pass by benefit per rial of cost until the target is reached; null when it is not.</summary>
        public long[]? GreedyTowardsTarget(Int128 target)
        {
            var counts = new long[Count];
            var capacity = Capacity;
            Int128 reached = 0;
            foreach (var j in ByBenefitPerCost())
            {
                if (reached >= target)
                {
                    break;
                }

                var n = Math.Min(U[j], capacity / W[j]);
                var needed = (target - reached + B[j] - 1) / B[j];
                if (needed < n)
                {
                    n = (long)needed;
                }

                counts[j] = n;
                capacity -= n * W[j];
                reached += B[j] * n;
            }

            return reached >= target ? counts : null;
        }

        private int[] ByBenefitPerCost()
        {
            var order = Enumerable.Range(0, Count).ToArray();
            Array.Sort(order, (left, right) =>
            {
                var byRatio = (B[right] * K[left]).CompareTo(B[left] * K[right]);
                return byRatio != 0 ? byRatio : left.CompareTo(right);
            });
            return order;
        }

        private long[] Fill(int[] order)
        {
            var counts = new long[Count];
            var capacity = Capacity;
            foreach (var j in order)
            {
                var n = Math.Min(U[j], capacity / W[j]);
                counts[j] = n;
                capacity -= n * W[j];
            }

            return counts;
        }
    }

    /// <summary>An open node: the box and the bound inherited from its parent (valid for every point of the box).</summary>
    private sealed record Node(long[] Lower, long[] Upper, Int128 InheritedBound, long Multiplier);

    /// <summary>Reduced values of one multiplier and the positive items in decreasing value per share.</summary>
    private sealed record Prepared(Int128[] Reduced, int[] Order);

    /// <summary>
    /// A bounded cache of <see cref="Prepared"/> by kind and multiplier for one item list. The reduced values and their
    /// order depend only on the items (never on capacity, target or node), and every solve of a frontier starts its
    /// multiplier bisection on the same grid, so the solves of one request share it. The list is the key of a weak
    /// table: the cache lives as long as the request's item set. Pure memoization: results are unchanged.
    /// </summary>
    private sealed class PreparedOrders
    {
        private const int Capacity = 2048;
        private static readonly ConditionalWeakTable<IReadOnlyList<HedgeItem>, PreparedOrders> Tables = new();
        private readonly Dictionary<(SearchKind Kind, long Multiplier), Prepared> _entries = [];
        private readonly Lock _gate = new();

        public static PreparedOrders For(IReadOnlyList<HedgeItem> items) => Tables.GetValue(items, _ => new PreparedOrders());

        public bool TryGet(SearchKind kind, long multiplier, [NotNullWhen(true)] out Prepared? prepared)
        {
            lock (_gate)
            {
                return _entries.TryGetValue((kind, multiplier), out prepared);
            }
        }

        public void Add(SearchKind kind, long multiplier, Prepared prepared)
        {
            lock (_gate)
            {
                if (_entries.Count >= Capacity)
                {
                    _entries.Clear();
                }

                _entries[(kind, multiplier)] = prepared;
            }
        }
    }

    /// <summary>The continuous inner solution of one bound evaluation.</summary>
    private sealed class Inner
    {
        public Inner(int count) => Counts = new long[count];

        public long[] Counts { get; }

        public int Fractional { get; set; } = -1;

        public long Remainder { get; set; }

        public Int128 Bound { get; set; }

        public long Multiplier { get; set; }

        public int Direction { get; set; }

        /// <summary>Integer part of the inner LP value.</summary>
        public Int128 Integral { get; set; }

        /// <summary>Fractional part's numerator over w_f.</summary>
        public Int128 FractionalValue { get; set; }

        /// <summary>
        /// With no fractional item and the capacity exactly used: the item that sets the capacity price (the item left
        /// strictly inside its bounds, else the last one filled to its upper bound); −1 when none.
        /// </summary>
        public int LastTaken { get; set; } = -1;

        /// <summary>Capacity left unused by the inner solution.</summary>
        public long CapacityLeft { get; set; }

        public void CopyFrom(Inner other)
        {
            Integral = other.Integral;
            FractionalValue = other.FractionalValue;
            LastTaken = other.LastTaken;
            CapacityLeft = other.CapacityLeft;
            Array.Copy(other.Counts, Counts, Counts.Length);
            Fractional = other.Fractional;
            Remainder = other.Remainder;
            Bound = other.Bound;
            Multiplier = other.Multiplier;
            Direction = other.Direction;
        }
    }

    private sealed class Search
    {
        private const int ChildMultiplierSteps = 4;
        private const int RootMultiplierIterations = 128;
        private const long BenefitKey = -1;

        private readonly ProblemBudget _budget;
        private readonly Inner _best;
        private readonly Inner _current;
        private readonly SearchKind _kind;
        private readonly HedgeProblem _p;
        private readonly Int128 _rhs;
        private Int128 _incumbentBenefit;
        private long _incumbentContracts;
        private Int128 _incumbentCost;
        private long _incumbentCovered;
        private long[]? _incumbent;
        private bool _found;

        public Search(HedgeProblem problem, SearchKind kind, Int128 rhs, ProblemBudget budget)
        {
            _p = problem;
            _kind = kind;
            _rhs = rhs;
            _budget = budget;
            _best = new Inner(problem.Count);
            _current = new Inner(problem.Count);
        }

        private bool Maximizes => _kind != SearchKind.MinimumCost;

        public HedgeSolveResult Run(params long[][] seeds)
        {
            foreach (var seed in seeds)
            {
                Offer(seed);
            }

            var rootBound = Maximizes ? TrivialUpperBound() : 0;
            var stack = new Stack<Node>();
            stack.Push(new Node(new long[_p.Count], (long[])_p.U.Clone(), rootBound, -1));
            var stopped = false;
            while (stack.Count > 0)
            {
                if (!_budget.TryTakeNode())
                {
                    stopped = true;
                    break;
                }

                Process(stack.Pop(), stack);
            }

            return stopped ? Stopped(stack) : Finished();
        }

        private HedgeSolveResult Finished()
        {
            if (_incumbent is null)
            {
                // Only P2 can end without a hedge: the search proved that no point reaches the target.
                return new HedgeSolveResult(HedgeSolveStatus.Infeasible, null, 0, null, _budget.Used);
            }

            var solution = _p.ToSolution(_incumbent);
            return new HedgeSolveResult(HedgeSolveStatus.Optimal, solution, 0, Maximizes ? solution.Benefit : solution.Cost, _budget.Used);
        }

        private HedgeSolveResult Stopped(Stack<Node> open)
        {
            Int128 openBound = Maximizes ? Int128.MinValue : Int128.MaxValue;
            foreach (var node in open)
            {
                openBound = Maximizes ? Int128.Max(openBound, node.InheritedBound) : Int128.Min(openBound, node.InheritedBound);
            }

            if (_incumbent is null)
            {
                return new HedgeSolveResult(HedgeSolveStatus.Undetermined, null, 0, open.Count > 0 ? openBound : null, _budget.Used);
            }

            var solution = _p.ToSolution(_incumbent);
            if (open.Count == 0)
            {
                return new HedgeSolveResult(HedgeSolveStatus.Optimal, solution, 0, Maximizes ? solution.Benefit : solution.Cost, _budget.Used);
            }

            Int128 gap;
            Int128 bound;
            if (Maximizes)
            {
                gap = openBound > solution.Benefit ? openBound - solution.Benefit : 0;
                bound = Int128.Max(openBound, solution.Benefit);
            }
            else
            {
                gap = openBound < solution.Cost ? solution.Cost - openBound : 0;
                bound = Int128.Min(openBound, solution.Cost);
            }

            return new HedgeSolveResult(HedgeSolveStatus.WithinGap, solution, gap, bound, _budget.Used);
        }

        private void Process(Node node, Stack<Node> stack)
        {
            var lower = node.Lower;
            var upper = node.Upper;
            long used = 0;
            Int128 fixedCost = 0;
            var free = -1;
            for (var j = 0; j < _p.Count; j++)
            {
                used += _p.W[j] * lower[j];
                fixedCost += _p.K[j] * lower[j];
                if (free < 0 && lower[j] < upper[j])
                {
                    free = j;
                }
            }

            // Rule 1: empty integer set.
            if (used > _p.Capacity || (_kind == SearchKind.MaximumBenefitWithinCost && fixedCost > _rhs))
            {
                return;
            }

            // Rule 3: a single point.
            if (free < 0)
            {
                Offer(lower);
                return;
            }

            // Rule 1 for P2: even the most protective point of the box (Dantzig, rounded up) misses the target.
            if (_kind == SearchKind.MinimumCost && EvaluateBenefitOnly(lower, upper) && _current.Bound < _rhs)
            {
                return;
            }

            var hasInner = Bound(node, lower, upper);
            Int128 bound;
            if (hasInner)
            {
                bound = _best.Bound;
            }
            else
            {
                bound = Maximizes ? node.InheritedBound : Int128.Max(node.InheritedBound, fixedCost);
            }

            if (!Maximizes && bound < fixedCost)
            {
                bound = fixedCost;
            }

            if (Maximizes && bound > node.InheritedBound)
            {
                bound = node.InheritedBound;
            }

            if (!Maximizes && bound < node.InheritedBound)
            {
                bound = node.InheritedBound;
            }

            // Rule 2: strictly worse than the incumbent (equality never closes).
            if (_incumbent is not null && (Maximizes ? bound < _incumbentBenefit : bound > _incumbentCost))
            {
                return;
            }

            if (hasInner && _incumbent is not null && FixByReducedValues(lower, upper))
            {
                // The box shrank: points it lost are proven strictly worse than the incumbent.
                free = -1;
                for (var j = 0; j < _p.Count; j++)
                {
                    if (lower[j] < upper[j])
                    {
                        free = j;
                        break;
                    }
                }

                if (free < 0)
                {
                    Offer(lower);
                    return;
                }
            }

            if (hasInner)
            {
                var inner = _best;
                var rounded = (long[])inner.Counts.Clone();
                Offer(rounded);
                if (inner.Fractional >= 0 && rounded[inner.Fractional] < upper[inner.Fractional])
                {
                    rounded[inner.Fractional]++;
                    Offer(rounded);
                }

                // Rule 4: integral inner solution, feasible for the dualized constraint, complementary slackness.
                if (inner.Fractional < 0 && MeetsRuleFour(inner))
                {
                    return;
                }

                if (inner.Fractional >= 0)
                {
                    var j = inner.Fractional;
                    var split = inner.Counts[j];
                    var roundUp = 2 * inner.Remainder >= _p.W[j];
                    Branch(stack, lower, upper, j, split, roundUp, bound, inner.Multiplier);
                    return;
                }

                var value = inner.Counts[free];
                var middle = lower[free] + ((upper[free] - lower[free]) / 2);
                Branch(stack, lower, upper, free, middle, value > middle, bound, inner.Multiplier);
                return;
            }

            var mid = lower[free] + ((upper[free] - lower[free]) / 2);
            Branch(stack, lower, upper, free, mid, false, bound, node.Multiplier);
        }

        /// <summary>Pushes the children n_j ≤ s and n_j ≥ s + 1; the one holding the rounded inner value is popped first.</summary>
        private static void Branch(Stack<Node> stack, long[] lower, long[] upper, int j, long split, bool upFirst, Int128 bound, long multiplier)
        {
            var downUpper = (long[])upper.Clone();
            downUpper[j] = split;
            var upLower = (long[])lower.Clone();
            upLower[j] = split + 1;
            var down = new Node(lower, downUpper, bound, multiplier);
            var up = new Node(upLower, upper, bound, multiplier);
            if (upFirst)
            {
                stack.Push(down);
                stack.Push(up);
            }
            else
            {
                stack.Push(up);
                stack.Push(down);
            }
        }

        /// <summary>
        /// Reduced-value fixing (a consequence of closing rule 2): with the inner LP's capacity price ν, an item at its
        /// upper bound with reduced value d_j &gt; 0 loses at least d_j·δ of the bound when lowered by δ (and symmetrically
        /// at its lower bound). Values of δ that would push the bound strictly below the incumbent are removed from the
        /// box; equal points are kept for the tie rules. Exact integer arithmetic; on overflow nothing is fixed.
        /// Returns true when the box changed. The node's arrays are its own (children copy them).
        /// </summary>
        private bool FixByReducedValues(long[] lower, long[] upper)
        {
            var inner = _best;
            try
            {
                var prepared = _kind == SearchKind.MaximumBenefit ? Prepare(0) : Prepare(inner.Multiplier);
                var reduced = prepared.Reduced;
                Int128 d = MultiplierDenominator;
                Int128 a = inner.Multiplier;
                var f = inner.Fractional;
                Int128 gw = f >= 0 ? _p.W[f] : 1;
                var slack = _kind switch
                {
                    SearchKind.MaximumBenefit => checked((inner.Integral * gw) + inner.FractionalValue - (_incumbentBenefit * gw)),
                    SearchKind.MaximumBenefitWithinCost => checked((((a * _rhs) + inner.Integral) * gw) + inner.FractionalValue - (d * _incumbentBenefit * gw)),
                    _ => checked((d * _incumbentCost * gw) - (((a * _rhs) - inner.Integral) * gw) + inner.FractionalValue)
                };
                if (slack < 0)
                {
                    return false;
                }

                // Capacity price ν = priceNum ÷ dw: the fractional item's ratio, else the last item filled when the
                // capacity is exactly used, else 0.
                Int128 priceNum = 0;
                Int128 dw = 1;
                if (f >= 0)
                {
                    priceNum = reduced[f];
                    dw = _p.W[f];
                }
                else if (inner.CapacityLeft == 0 && inner.LastTaken >= 0)
                {
                    priceNum = reduced[inner.LastTaken];
                    dw = _p.W[inner.LastTaken];
                }

                var changed = false;
                var counts = inner.Counts;
                for (var j = 0; j < _p.Count; j++)
                {
                    if (lower[j] >= upper[j] || j == f)
                    {
                        continue;
                    }

                    var dnum = checked((reduced[j] * dw) - (priceNum * _p.W[j]));
                    if (dnum == 0)
                    {
                        continue;
                    }

                    var magnitude = dnum > 0 ? dnum : -dnum;
                    var room = (Int128)(upper[j] - lower[j]);
                    var allowed = checked(slack * dw) / checked(magnitude * gw);
                    if (allowed >= room)
                    {
                        continue;
                    }

                    if (dnum > 0 && counts[j] == upper[j])
                    {
                        lower[j] = upper[j] - (long)allowed;
                        changed = true;
                    }
                    else if (dnum < 0 && counts[j] == lower[j])
                    {
                        upper[j] = lower[j] + (long)allowed;
                        changed = true;
                    }
                }

                return changed;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private bool MeetsRuleFour(Inner inner)
        {
            var counts = inner.Counts;
            switch (_kind)
            {
                case SearchKind.MaximumBenefit:
                    return true;
                case SearchKind.MaximumBenefitWithinCost:
                {
                    var cost = Sum(_p.K, counts);
                    return cost <= _rhs && (inner.Multiplier == 0 || cost == _rhs);
                }

                default:
                {
                    var benefit = Sum(_p.B, counts);
                    return benefit >= _rhs && (inner.Multiplier == 0 || benefit == _rhs);
                }
            }
        }

        /// <summary>
        /// Computes the node's bound into <see cref="_best"/>. P1: Dantzig. P3/P2: the best Lagrangian bound over the
        /// multipliers tried. Returns false when every evaluation overflowed (the caller keeps the inherited bound).
        /// </summary>
        private bool Bound(Node node, long[] lower, long[] upper)
        {
            if (_kind == SearchKind.MaximumBenefit)
            {
                return TryEvaluate(0, lower, upper, _best);
            }

            _found = false;
            if (node.Multiplier < 0)
            {
                RootMultiplierSearch(lower, upper);
                return _found;
            }

            if (!Consider(node.Multiplier, lower, upper))
            {
                return false;
            }

            var step = Math.Max(1, node.Multiplier / 8);
            for (var i = 0; i < ChildMultiplierSteps && _best.Direction != 0; i++)
            {
                var before = _best.Bound;
                if (!Consider(Math.Max(0, _best.Multiplier + (_best.Direction * step)), lower, upper) || _best.Bound == before)
                {
                    break;
                }

                step *= 2;
            }

            return true;
        }

        /// <summary>Evaluates multiplier a into <see cref="_current"/> and keeps it in <see cref="_best"/> when its bound is tighter.</summary>
        private bool Consider(long a, long[] lower, long[] upper)
        {
            if (a < 0 || !TryEvaluate(a, lower, upper, _current))
            {
                return false;
            }

            if (!_found || (Maximizes ? _current.Bound < _best.Bound : _current.Bound > _best.Bound))
            {
                _best.CopyFrom(_current);
                _found = true;
            }

            return true;
        }

        /// <summary>Bisection on the subgradient's sign over the multiplier grid (the bound is convex in the multiplier).</summary>
        private void RootMultiplierSearch(long[] lower, long[] upper)
        {
            if (!Consider(0, lower, upper) || _current.Direction <= 0)
            {
                return;
            }

            long low = 0;
            var high = InitialUpperMultiplier();
            var iterations = 0;
            while (true)
            {
                if (!Consider(high, lower, upper))
                {
                    return;
                }

                if (_current.Direction <= 0)
                {
                    break;
                }

                if (++iterations >= RootMultiplierIterations || high > long.MaxValue / 4 || !_budget.CheckTime())
                {
                    return;
                }

                low = high;
                high *= 2;
            }

            while (_current.Direction != 0 && high - low > 1 && ++iterations < RootMultiplierIterations && _budget.CheckTime())
            {
                var middle = low + ((high - low) / 2);
                if (!Consider(middle, lower, upper))
                {
                    return;
                }

                if (_current.Direction > 0)
                {
                    low = middle;
                }
                else if (_current.Direction < 0)
                {
                    high = middle;
                }
            }
        }

        private long InitialUpperMultiplier()
        {
            // P3: beyond max b/k every reduced value is negative; P2: beyond max k/b every reduced value is positive.
            Int128 high = 1;
            for (var j = 0; j < _p.Count; j++)
            {
                var ratio = _kind == SearchKind.MaximumBenefitWithinCost
                    ? (_p.B[j] * MultiplierDenominator / _p.K[j]) + 1
                    : (_p.K[j] * MultiplierDenominator / _p.B[j]) + 1;
                high = Int128.Max(high, ratio);
            }

            return high > long.MaxValue / 4 ? long.MaxValue / 4 : (long)high;
        }

        private bool EvaluateBenefitOnly(long[] lower, long[] upper)
        {
            try
            {
                var prepared = Prepare(BenefitKey);
                Relax(lower, upper, prepared, _current, out var integral, out var fractionalValue);
                var wf = _current.Fractional >= 0 ? _p.W[_current.Fractional] : 1;
                _current.Bound = CeilingDivide(checked((integral * wf) + fractionalValue), wf);
                return true;
            }
            catch (OverflowException)
            {
                _current.Bound = Int128.MaxValue;
                return false;
            }
        }

        /// <summary>
        /// The reduced values of multiplier a and the items with a positive reduced value in decreasing order of reduced
        /// value per share. The order depends only on the multiplier, never on the node, so it is computed once per
        /// multiplier and reused by every node (a bounded cache).
        /// </summary>
        private Prepared Prepare(long a)
        {
            var kind = a == BenefitKey ? SearchKind.MaximumBenefit : _kind;
            if (_p.Orders.TryGet(kind, a, out var cached))
            {
                return cached;
            }

            Int128 d = MultiplierDenominator;
            var reduced = new Int128[_p.Count];
            var positive = new List<int>(_p.Count);
            for (var j = 0; j < _p.Count; j++)
            {
                reduced[j] = a == BenefitKey || _kind == SearchKind.MaximumBenefit
                    ? _p.B[j]
                    : _kind == SearchKind.MaximumBenefitWithinCost
                        ? checked((d * _p.B[j]) - (a * _p.K[j]))
                        : checked((a * _p.B[j]) - (d * _p.K[j]));
                if (reduced[j] > 0)
                {
                    positive.Add(j);
                }
            }

            var sizes = _p.W;
            var order = positive.ToArray();
            Array.Sort(order, Comparer<int>.Create((left, right) =>
            {
                var byRatio = checked(reduced[right] * sizes[left]).CompareTo(checked(reduced[left] * sizes[right]));
                return byRatio != 0 ? byRatio : left.CompareTo(right);
            }));

            var prepared = new Prepared(reduced, order);
            _p.Orders.Add(kind, a, prepared);
            return prepared;
        }

        /// <summary>Evaluates the bound of multiplier a ÷ D exactly; false on overflow.</summary>
        private bool TryEvaluate(long a, long[] lower, long[] upper, Inner into)
        {
            try
            {
                Int128 d = MultiplierDenominator;
                var prepared = Prepare(a);
                Relax(lower, upper, prepared, into, out var integral, out var fractionalValue);
                into.Multiplier = a;
                var f = into.Fractional;
                Int128 wf = f >= 0 ? _p.W[f] : 1;
                switch (_kind)
                {
                    case SearchKind.MaximumBenefit:
                        into.Bound = CeilingDivide(checked((integral * wf) + fractionalValue), wf);
                        into.Direction = 0;
                        break;
                    case SearchKind.MaximumBenefitWithinCost:
                    {
                        into.Bound = CeilingDivide(checked((((a * _rhs) + integral) * wf) + fractionalValue), checked(d * wf));
                        var slack = checked(((_rhs - Sum(_p.K, into.Counts)) * wf) - (f >= 0 ? _p.K[f] * into.Remainder : 0));
                        into.Direction = slack < 0 ? 1 : slack > 0 ? -1 : 0;
                        break;
                    }

                    default:
                    {
                        into.Bound = FloorDivide(checked((((a * _rhs) - integral) * wf) - fractionalValue), checked(d * wf));
                        var shortfall = checked(((_rhs - Sum(_p.B, into.Counts)) * wf) - (f >= 0 ? _p.B[f] * into.Remainder : 0));
                        into.Direction = shortfall > 0 ? 1 : shortfall < 0 ? -1 : 0;
                        break;
                    }
                }

                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        /// <summary>
        /// Dantzig's fractional greedy: max Σ r x s.t. Σ w x ≤ Q, lower ≤ x ≤ upper. Writes the integer part of x to
        /// <paramref name="into"/>; the value is <paramref name="integral"/> + <paramref name="fractionalValue"/> ÷ w_f.
        /// </summary>
        private void Relax(long[] lower, long[] upper, Prepared prepared, Inner into, out Int128 integral, out Int128 fractionalValue)
        {
            var counts = into.Counts;
            var reduced = prepared.Reduced;
            var sizes = _p.W;
            Int128 value = 0;
            var capacity = _p.Capacity;
            for (var j = 0; j < _p.Count; j++)
            {
                counts[j] = lower[j];
                if (lower[j] != 0)
                {
                    value = checked(value + (reduced[j] * lower[j]));
                    capacity -= sizes[j] * lower[j];
                }
            }

            into.Fractional = -1;
            into.Remainder = 0;
            into.LastTaken = -1;
            fractionalValue = 0;
            foreach (var j in prepared.Order)
            {
                if (capacity <= 0)
                {
                    break;
                }

                var room = upper[j] - lower[j];
                if (room <= 0)
                {
                    continue;
                }

                var whole = Math.Min(room, capacity / sizes[j]);
                counts[j] += whole;
                value = checked(value + (reduced[j] * whole));
                capacity -= whole * sizes[j];
                if (whole == room)
                {
                    into.LastTaken = j;
                }

                if (whole < room)
                {
                    if (capacity > 0)
                    {
                        into.Fractional = j;
                        into.Remainder = capacity;
                        fractionalValue = checked(reduced[j] * capacity);
                    }
                    else
                    {
                        // Exactly used, with this item strictly inside its bounds: it is the basic item, so the
                        // capacity price must be its ratio (reduced-value fixing relies on that).
                        into.LastTaken = j;
                    }

                    break;
                }
            }

            integral = value;
            into.Integral = value;
            into.FractionalValue = fractionalValue;
            into.CapacityLeft = into.Fractional >= 0 ? 0 : capacity;
        }

        private void Offer(long[] counts)
        {
            long covered = 0;
            long total = 0;
            Int128 benefit = 0;
            Int128 cost = 0;
            for (var j = 0; j < _p.Count; j++)
            {
                if (counts[j] < 0 || counts[j] > _p.U[j])
                {
                    return;
                }

                covered += _p.W[j] * counts[j];
                total += counts[j];
                benefit += _p.B[j] * counts[j];
                cost += _p.K[j] * counts[j];
            }

            if (covered > _p.Capacity
                || (_kind == SearchKind.MaximumBenefitWithinCost && cost > _rhs)
                || (_kind == SearchKind.MinimumCost && benefit < _rhs))
            {
                return;
            }

            if (_incumbent is not null && !IsBetter(counts, benefit, cost, covered, total))
            {
                return;
            }

            _incumbent = (long[])counts.Clone();
            _incumbentBenefit = benefit;
            _incumbentCost = cost;
            _incumbentCovered = covered;
            _incumbentContracts = total;
        }

        /// <summary>Tie rules (B.4.7): the objective, then lower cost, lower loss, higher coverage, fewer contracts, item order.</summary>
        private bool IsBetter(long[] counts, Int128 benefit, Int128 cost, long covered, long total)
        {
            int primary;
            int secondary;
            if (Maximizes)
            {
                primary = benefit.CompareTo(_incumbentBenefit);
                secondary = _incumbentCost.CompareTo(cost);
            }
            else
            {
                primary = _incumbentCost.CompareTo(cost);
                secondary = benefit.CompareTo(_incumbentBenefit);
            }

            if (primary != 0)
            {
                return primary > 0;
            }

            if (secondary != 0)
            {
                return secondary > 0;
            }

            if (covered != _incumbentCovered)
            {
                return covered > _incumbentCovered;
            }

            if (total != _incumbentContracts)
            {
                return total < _incumbentContracts;
            }

            for (var j = 0; j < counts.Length; j++)
            {
                if (counts[j] != _incumbent![j])
                {
                    return counts[j] > _incumbent[j];
                }
            }

            return false;
        }

        private Int128 TrivialUpperBound()
        {
            // The Dantzig bound of P1 bounds P1 and P3 at the root; on overflow, the sum of all positive benefits.
            if (EvaluateBenefitOnly(new long[_p.Count], _p.U))
            {
                return _current.Bound;
            }

            return Int128.MaxValue;
        }

        private static Int128 Sum(Int128[] values, long[] counts)
        {
            Int128 sum = 0;
            for (var j = 0; j < counts.Length; j++)
            {
                sum = checked(sum + (values[j] * counts[j]));
            }

            return sum;
        }

        private static Int128 CeilingDivide(Int128 numerator, Int128 denominator)
        {
            var quotient = numerator / denominator;
            return numerator % denominator > 0 ? quotient + 1 : quotient;
        }

        private static Int128 FloorDivide(Int128 numerator, Int128 denominator)
        {
            var quotient = numerator / denominator;
            return numerator % denominator < 0 ? quotient - 1 : quotient;
        }
    }
}
