using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>Exhaustive reference for small hedge problems: every integer point within the depths.</summary>
internal static class HedgeReference
{
    public enum Kind
    {
        MaximumProtection,
        MinimumCost,
        WithinCost
    }

    /// <summary>The tie-broken optimum (B.4.7), or null when no point is feasible.</summary>
    public static HedgeSolution? Solve(IReadOnlyList<HedgeItem> items, long capacity, Kind kind, Int128 rhs, long? aggregateLimit = null)
    {
        HedgeSolution? best = null;
        var counts = new long[items.Count];
        void Visit(int index, long used)
        {
            if (index == items.Count)
            {
                if (aggregateLimit is { } limit && items.Select((item, i) => (item.ContractSymbol, n: counts[i]))
                        .GroupBy(pair => pair.ContractSymbol).Any(group => group.Sum(pair => pair.n) > limit))
                {
                    return;
                }

                var candidate = HedgeSolution.From(items, counts);
                if ((kind == Kind.MinimumCost && candidate.Benefit < rhs) || (kind == Kind.WithinCost && candidate.Cost > rhs))
                {
                    return;
                }

                if (best is null || IsBetter(kind, candidate, best))
                {
                    best = candidate;
                }

                return;
            }

            var item = items[index];
            var most = Math.Min(item.Depth, (capacity - used) / item.Size);
            for (long n = 0; n <= most; n++)
            {
                counts[index] = n;
                Visit(index + 1, used + (n * item.Size));
            }

            counts[index] = 0;
        }

        Visit(0, 0);
        return best;
    }

    public static bool IsBetter(Kind kind, HedgeSolution candidate, HedgeSolution best)
    {
        int primary;
        int secondary;
        if (kind == Kind.MinimumCost)
        {
            primary = best.Cost.CompareTo(candidate.Cost);
            secondary = candidate.Benefit.CompareTo(best.Benefit);
        }
        else
        {
            primary = candidate.Benefit.CompareTo(best.Benefit);
            secondary = best.Cost.CompareTo(candidate.Cost);
        }

        if (primary != 0)
        {
            return primary > 0;
        }

        if (secondary != 0)
        {
            return secondary > 0;
        }

        if (candidate.CoveredShares != best.CoveredShares)
        {
            return candidate.CoveredShares > best.CoveredShares;
        }

        if (candidate.TotalContracts != best.TotalContracts)
        {
            return candidate.TotalContracts < best.TotalContracts;
        }

        for (var i = 0; i < candidate.Contracts.Count; i++)
        {
            if (candidate.Contracts[i] != best.Contracts[i])
            {
                return candidate.Contracts[i] > best.Contracts[i];
            }
        }

        return false;
    }
}

/// <summary>Seeded generator of small chains (no new library, B.11).</summary>
internal sealed class ChainGenerator(int seed)
{
    private static readonly long[] Sizes = [1_000, 1_100, 1_250, 1_500, 2_000];
    private readonly Random _random = new(seed);

    public int Seed { get; } = seed;

    public long Spot { get; private set; } = 1_600;

    public List<HedgePutQuote> Chain(int maxPuts, int maxLevels, long maxDepth, bool mixedSizes)
    {
        Spot = _random.Next(800, 3_000);
        var puts = new List<HedgePutQuote>();
        var count = _random.Next(1, maxPuts + 1);
        for (var p = 0; p < count; p++)
        {
            var strike = (long)(Spot * (0.7 + (_random.NextDouble() * 0.5)));
            var size = mixedSizes ? Sizes[_random.Next(Sizes.Length)] : 1_000;
            var intrinsic = Math.Max(strike - Spot, 0);
            var ask = intrinsic + _random.Next(1, Math.Max(2, (int)(Spot * 0.08)));
            var levels = new List<(long, long)>();
            var levelCount = _random.Next(1, maxLevels + 1);
            for (var l = 0; l < levelCount; l++)
            {
                levels.Add((ask, _random.NextInt64(1, maxDepth + 1)));
                ask += _random.Next(1, 15);
            }

            puts.Add(OptionHedge188GoldenTests.Put($"P{p:D2}", strike, size, levels.ToArray()));
        }

        return puts;
    }

    public long Holding(IReadOnlyList<HedgePutQuote> chain, long maxContracts)
    {
        var size = chain.Min(put => put.ContractSize);
        return _random.NextInt64(0, (maxContracts * size) + 1);
    }

    public int Next(int min, int max) => _random.Next(min, max);

    public long NextLong(long min, long max) => _random.NextInt64(min, max);

    public double NextDouble() => _random.NextDouble();
}
