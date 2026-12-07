using System.Diagnostics;
using System.Globalization;
using BenchmarkDotNet.Running;
using FinancialCopilot.Benchmarks.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;

// `p95 [snapshot.json] [runs]`: per-request latency percentiles and result statuses with the production budget (the S1
// numbers of verification.md). Anything else goes to BenchmarkDotNet.
if (args.Length > 0 && args[0] == "p95")
{
    var cases = args.Length > 1 && File.Exists(args[1])
        ? HedgeSnapshot.Load(args[1]).Cases()
        : HedgeBenchmarkChains.SyntheticRepresentative().Append(HedgeBenchmarkChains.WorstCase()).ToList();
    var runs = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 30;
    var optimizer = new ProtectivePutHedgeOptimizer(new BranchAndBoundHedgeSolver());
    var all = new List<double>();
    Console.WriteLine($"{Environment.ProcessorCount} logical CPUs, {RuntimeInformationText()}");
    Console.WriteLine("case | p50 ms | p95 ms | max ms | guard fired | results optimal/within gap/undetermined/infeasible");
    foreach (var item in cases)
    {
        optimizer.Optimize(item.Request, item.Scale, item.Expiries, HedgeBenchmarkChains.ProductionBudget(TimeProvider.System));
        var times = new List<double>();
        var guards = 0;
        HedgePlan? plan = null;
        for (var run = 0; run < runs; run++)
        {
            var watch = Stopwatch.StartNew();
            plan = optimizer.Optimize(item.Request, item.Scale, item.Expiries, HedgeBenchmarkChains.ProductionBudget(TimeProvider.System));
            times.Add(watch.Elapsed.TotalMilliseconds);
            guards += plan.GuardFired ? 1 : 0;
        }

        all.AddRange(times);
        var statuses = Statuses(plan!);
        Console.WriteLine($"{item.Name} | {Percentile(times, 0.5):F0} | {Percentile(times, 0.95):F0} | {times.Max():F0} | {guards}/{runs} | " +
            $"{statuses[HedgeSolveStatus.Optimal]}/{statuses[HedgeSolveStatus.WithinGap]}/{statuses[HedgeSolveStatus.Undetermined]}/{statuses[HedgeSolveStatus.Infeasible]}");
    }

    Console.WriteLine($"all requests | {Percentile(all, 0.5):F0} | {Percentile(all, 0.95):F0} | {all.Max():F0}");
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(HedgeOptimizerBenchmarks).Assembly).Run(args);

static double Percentile(List<double> values, double p)
{
    var sorted = values.Order().ToArray();
    return sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)];
}

static Dictionary<HedgeSolveStatus, int> Statuses(HedgePlan plan)
{
    var counts = Enum.GetValues<HedgeSolveStatus>().ToDictionary(status => status, _ => 0);
    foreach (var expiry in plan.Expiries)
    {
        IEnumerable<HedgeSolveResult?> results = [expiry.MaximumProtection, expiry.BudgetResult, expiry.LossLimitResult, .. expiry.ZeroLoss.Select(zero => zero.Result)];
        foreach (var result in results.OfType<HedgeSolveResult>())
        {
            counts[result.Status]++;
        }

        counts[HedgeSolveStatus.Optimal] += expiry.Frontier.Count(point => point.Certified);
        counts[HedgeSolveStatus.WithinGap] += expiry.Frontier.Count(point => !point.Certified);
        counts[HedgeSolveStatus.Undetermined] += expiry.UndeterminedSamples;
    }

    return counts;
}

static string RuntimeInformationText() =>
    $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}, {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}";
