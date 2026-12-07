using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Application.FinancialData.Options.Hedging;

/// <summary>
/// Port (Feature 188, OQ-412): turns one planning input into a hedge plan. The in-process planner runs the custom
/// solver; an adapter may send the input to the separate CP-SAT solver service and fall back to the in-process planner.
/// </summary>
public interface IHedgePlanner
{
    Task<HedgePlan> PlanAsync(HedgePlanningInput input, CancellationToken cancellationToken);
}

/// <summary>The in-process planner: the injected solver within the request budget of <see cref="OptionHedgeOptions"/>.</summary>
public sealed class LocalHedgePlanner(IHedgeSolver solver, OptionHedgeOptions options, TimeProvider clock) : IHedgePlanner
{
    public Task<HedgePlan> PlanAsync(HedgePlanningInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var budget = new SearchBudget(
            options.RequestNodeBudget, options.MaxSearchNodes, TimeSpan.FromMilliseconds(options.RequestTimeBudgetMilliseconds), clock);
        return Task.FromResult(input.Plan(solver, budget));
    }
}
