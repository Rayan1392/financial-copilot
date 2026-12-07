using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Benchmarks.Hedging;

/// <summary>One optimizer request of a benchmark: the holding, the chain by expiry and its scale.</summary>
public sealed record HedgeBenchmarkCase(string Name, HedgeRequest Request, HedgeScale Scale, IReadOnlyList<HedgeExpiry> Expiries)
{
    public override string ToString() => Name;
}

/// <summary>
/// The chains of the Feature 188 benchmarks (design B.11). The one owner of the worst case: the CI guard test in the
/// unit-test project compiles this file by link.
/// </summary>
public static class HedgeBenchmarkChains
{
    /// <summary>The production defaults of <c>OptionHedge</c> (appsettings): request nodes, nodes per problem, guard.</summary>
    public const long RequestNodeBudget = 200_000;

    public const long MaxSearchNodes = 20_000;

    public static readonly TimeSpan TimeGuard = TimeSpan.FromMilliseconds(250);

    /// <summary>Fees of the benchmarks: 0.1% trade, 0.05% exercise, 0.5% transfer tax on delivered shares.</summary>
    public static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);

    private static readonly long[] MixedSizes = [1000, 1100, 1250, 1500, 2000];

    public static SearchBudget ProductionBudget(TimeProvider clock) => new(RequestNodeBudget, MaxSearchNodes, TimeGuard, clock);

    /// <summary>
    /// Worst case: 8 expiries × 60 puts × 5 ask levels, mixed contract sizes, net floors per share within 1% of each
    /// other, with a budget and a loss limit given. Deterministic for a seed.
    /// </summary>
    public static HedgeBenchmarkCase WorstCase(int seed = 188)
    {
        var random = new Random(seed);
        var scale = HedgeScale.For(Costs);
        const long spot = 10_000;
        var expiries = new List<HedgeExpiry>();
        for (var e = 0; e < 8; e++)
        {
            var quotes = new List<HedgePutQuote>();
            for (var p = 0; p < 60; p++)
            {
                var strike = 8_000 + (p * 60) + random.Next(0, 30);
                // Premium ≈ strike − 7,900 so that the net floor F − p(1 + f) stays near 7,850 for every put.
                var ask = Math.Max(1, strike - 7_900 + random.Next(-40, 40));
                var levels = new List<HedgeAskLevel>();
                for (var level = 0; level < 5; level++)
                {
                    levels.Add(new HedgeAskLevel(ask + (level * random.Next(1, 4)), random.NextInt64(20, 400)));
                }

                quotes.Add(new HedgePutQuote($"W{e}P{p:D2}", strike, MixedSizes[random.Next(MixedSizes.Length)], levels));
            }

            expiries.Add(new HedgeExpiry(new DateOnly(2027, 1, 1).AddDays(30 * e), 20 + (30 * e), HedgeItemSet.Create(scale, quotes)));
        }

        var request = new HedgeRequest(1_000_000, spot, 11_000, 2_000_000_000, HedgeLossLimit.Percent(12, HedgeBaseline.Current));
        return new HedgeBenchmarkCase("worst-case 8×60×5 mixed", request, scale, expiries);
    }

    /// <summary>
    /// Stand-in for the representative benchmark until the owner's production snapshot is available (tasks.md risk):
    /// chains shaped like the listed underlyings (one contract size, 2–5 expiries, 6–20 puts, 1–5 ask levels) and
    /// holdings of 0.1×, 1× and 10× the median put open interest (200 contracts).
    /// </summary>
    public static IReadOnlyList<HedgeBenchmarkCase> SyntheticRepresentative()
    {
        var shapes = new (string Name, int Expiries, int Puts, int Levels)[]
        {
            ("small", 2, 6, 2), ("medium", 3, 10, 3), ("large", 4, 15, 5), ("largest", 5, 20, 5)
        };
        var cases = new List<HedgeBenchmarkCase>();
        var scale = HedgeScale.For(Costs);
        for (var s = 0; s < shapes.Length; s++)
        {
            var shape = shapes[s];
            var random = new Random(1_000 + s);
            long spot = random.Next(800, 30_000);
            var expiries = Enumerable.Range(0, shape.Expiries)
                .Select(e => new HedgeExpiry(
                    new DateOnly(2027, 1, 1).AddDays(30 * e),
                    10 + (30 * e),
                    HedgeItemSet.Create(scale, Chain(random, spot, shape.Puts, shape.Levels, $"{shape.Name}{e}"))))
                .ToList();
            foreach (var multiple in new[] { 20L, 200L, 2_000L })
            {
                var shares = multiple * 1_000;
                var request = new HedgeRequest(shares, spot, spot + (spot / 10), spot * shares / 50, HedgeLossLimit.Percent(10, HedgeBaseline.Current));
                cases.Add(new HedgeBenchmarkCase($"{shape.Name} {shape.Expiries}×{shape.Puts}×{shape.Levels} holding {multiple} contracts", request, scale, expiries));
            }
        }

        return cases;
    }

    private static List<HedgePutQuote> Chain(Random random, long spot, int puts, int levels, string prefix)
    {
        var quotes = new List<HedgePutQuote>();
        for (var p = 0; p < puts; p++)
        {
            var strike = (long)(spot * (0.7 + (0.5 * p / Math.Max(1, puts - 1))));
            var ask = Math.Max(0, strike - spot) + random.Next(1, Math.Max(2, (int)(spot * 0.06)));
            var book = new List<HedgeAskLevel>();
            for (var level = 0; level < levels; level++)
            {
                book.Add(new HedgeAskLevel(ask, random.NextInt64(1, 300)));
                ask += random.Next(1, Math.Max(2, (int)(spot * 0.004)));
            }

            quotes.Add(new HedgePutQuote($"{prefix}P{p:D2}", strike, 1_000, book));
        }

        return quotes;
    }
}
