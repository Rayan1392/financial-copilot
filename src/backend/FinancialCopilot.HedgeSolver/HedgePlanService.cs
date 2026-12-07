using System.Diagnostics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver.Contracts;

namespace FinancialCopilot.HedgeSolver;

/// <summary>Settings of the service (section <c>HedgeSolver</c>).</summary>
public sealed class HedgeSolverServiceOptions
{
    public const string SectionName = "HedgeSolver";

    /// <summary>Upper cap on the time budget a caller may ask for.</summary>
    public int MaxTimeBudgetMilliseconds { get; init; } = 5_000;

    /// <summary>Node budget of one request for the custom solver's first attempts.</summary>
    public long RequestNodeBudget { get; init; } = 5_000_000;

    /// <summary>Custom solver nodes per problem before CP-SAT takes over.</summary>
    public long QuickNodesPerProblem { get; init; } = 5_000;

    /// <summary>Plans computed at once (bulkhead); 0 = processor count.</summary>
    public int MaxConcurrentPlans { get; init; }

    /// <summary>How long a request may wait for a free slot before the service answers 503.</summary>
    public int QueueWaitMilliseconds { get; init; } = 250;

    /// <summary>Largest request body accepted.</summary>
    public long MaxRequestBytes { get; init; } = 4 * 1024 * 1024;

    public CpSatSettings CpSat { get; init; } = new();
}

/// <summary>The outcome of one plan call.</summary>
public enum HedgePlanCallStatus
{
    Planned,
    Busy
}

/// <summary>
/// Runs one plan: input → items → the Domain optimizer with the hybrid solver within the caller's time budget (capped).
/// A bulkhead bounds concurrent plans; a full service answers Busy at once so the API can plan in process instead.
/// It logs metrics only, never the holding or the quotes.
/// </summary>
public sealed class HedgePlanService : IDisposable
{
    private readonly HedgeSolverServiceOptions _options;
    private readonly CpSatHedgeSolver _solver;
    private readonly SemaphoreSlim _slots;
    private readonly ILogger<HedgePlanService> _logger;

    public HedgePlanService(HedgeSolverServiceOptions options, ILogger<HedgePlanService> logger)
    {
        _options = options;
        _logger = logger;
        _solver = new CpSatHedgeSolver(options.CpSat);
        var slots = options.MaxConcurrentPlans > 0 ? options.MaxConcurrentPlans : Environment.ProcessorCount;
        _slots = new SemaphoreSlim(slots, slots);
    }

    public async Task<(HedgePlanCallStatus Status, HedgePlanResponseDto? Response)> PlanAsync(HedgePlanRequestDto request, CancellationToken cancellationToken)
    {
        var input = HedgePlanWireMapper.FromWire(request);
        if (!await _slots.WaitAsync(TimeSpan.FromMilliseconds(_options.QueueWaitMilliseconds), cancellationToken))
        {
            _logger.LogWarning("Hedge plan refused: every slot is busy");
            return (HedgePlanCallStatus.Busy, null);
        }

        try
        {
            var started = Stopwatch.GetTimestamp();
            var time = Math.Clamp(request.Budget.TimeMilliseconds, 10, _options.MaxTimeBudgetMilliseconds);
            var budget = new SearchBudget(
                _options.RequestNodeBudget, _options.QuickNodesPerProblem, TimeSpan.FromMilliseconds(time), TimeProvider.System);
            var before = _solver.CpSatSolves;
            var plan = input.Plan(_solver, budget);
            var elapsed = Stopwatch.GetElapsedTime(started);
            _logger.LogInformation(
                "Hedge plan: {Expiries} expiries, {Items} items, {Nodes} nodes, {CpSatSolves} CP-SAT solves, {Undetermined} undetermined samples, guard {GuardFired}, {ElapsedMs} ms of {BudgetMs} ms",
                plan.Expiries.Count,
                plan.Expiries.Sum(expiry => expiry.Items.Items.Count),
                plan.NodesUsed,
                _solver.CpSatSolves - before,
                plan.Expiries.Sum(expiry => expiry.UndeterminedSamples),
                plan.GuardFired,
                (long)elapsed.TotalMilliseconds,
                time);
            return (HedgePlanCallStatus.Planned, HedgePlanWireMapper.ToWire(plan));
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}
