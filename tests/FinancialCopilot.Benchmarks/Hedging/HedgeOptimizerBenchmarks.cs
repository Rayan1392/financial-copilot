using BenchmarkDotNet.Attributes;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Benchmarks.Hedging;

/// <summary>BenchmarkDotNet view of the optimizer per request, with the production budget (design B.11).</summary>
[MemoryDiagnoser]
[MinColumn, MaxColumn, Q3Column]
public class HedgeOptimizerBenchmarks
{
    private readonly ProtectivePutHedgeOptimizer _optimizer = new(new BranchAndBoundHedgeSolver());

    public static IEnumerable<HedgeBenchmarkCase> Cases() =>
        HedgeBenchmarkChains.SyntheticRepresentative().Append(HedgeBenchmarkChains.WorstCase());

    [ParamsSource(nameof(Cases))]
    public HedgeBenchmarkCase Case { get; set; } = null!;

    [Benchmark]
    public HedgePlan Optimize() =>
        _optimizer.Optimize(Case.Request, Case.Scale, Case.Expiries, HedgeBenchmarkChains.ProductionBudget(TimeProvider.System));
}
