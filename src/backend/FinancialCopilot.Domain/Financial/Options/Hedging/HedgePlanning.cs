using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>The executable put quotes of one expiry, before they become items.</summary>
public sealed record HedgeExpiryQuotes(DateOnly Expiry, int DaysToExpiry, IReadOnlyList<HedgePutQuote> Quotes);

/// <summary>
/// Everything one hedge plan depends on: the request, the trading costs and the quotes per expiry. It is the single input
/// of every planner (in process or the separate solver service), so both build the same scale and the same items from it.
/// </summary>
public sealed record HedgePlanningInput(
    HedgeRequest Request,
    OptionTradingCosts Costs,
    IReadOnlyList<HedgeExpiryQuotes> Expiries,
    long? PositionLimitContracts)
{
    /// <summary>The scale of the costs and the items of every expiry, in a deterministic order (B.2, B.4.2).</summary>
    public (HedgeScale Scale, IReadOnlyList<HedgeExpiry> Expiries) Build()
    {
        var scale = HedgeScale.For(Costs);
        var expiries = Expiries
            .Select(expiry => new HedgeExpiry(expiry.Expiry, expiry.DaysToExpiry, HedgeItemSet.Create(scale, expiry.Quotes, PositionLimitContracts)))
            .ToList();
        return (scale, expiries);
    }

    /// <summary>Builds the items (counted in the budget's time guard) and runs the optimizer with the given solver.</summary>
    public HedgePlan Plan(IHedgeSolver solver, SearchBudget budget)
    {
        ArgumentNullException.ThrowIfNull(solver);
        ArgumentNullException.ThrowIfNull(budget);
        var (scale, expiries) = Build();
        budget.CheckTime();
        return new ProtectivePutHedgeOptimizer(solver).Optimize(Request, scale, expiries, budget);
    }
}
