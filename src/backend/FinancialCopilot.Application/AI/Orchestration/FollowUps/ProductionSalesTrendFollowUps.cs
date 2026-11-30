using FinancialCopilot.Application.FinancialData.ProductionSales;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// «روند تولید و فروش X» on the sales chart: only while the production answer is on, the text routes to it, and the
/// company has quantities to show. A failed check loses the button, never the answer.
/// </summary>
public sealed class ProductionSalesTrendFollowUpAction(
    IConversationalCapabilityRegistry registry,
    IProductionSalesTrendMatcher matcher,
    IProductionSalesQuantityReader reader)
{
    public const string RelevanceReason = "production_sales_trend_follow_up";

    public async Task<SuggestedAction?> TryCreateAsync(
        FollowUpSuggestionContext context, string? companySymbol, CancellationToken cancellationToken)
    {
        var symbol = companySymbol?.Trim();
        if (string.IsNullOrEmpty(symbol) || symbol.Length > 120) return null;
        var message = RelatedFollowUpTexts.ProductionSalesTrend(symbol);
        try
        {
            var match = await matcher.MatchAsync(context.Request with { Message = message, Context = null }, cancellationToken);
            if (match is null ||
                RelatedFollowUpActionFactory.Canonical(match.CompanyText) != RelatedFollowUpActionFactory.Canonical(symbol) ||
                await reader.ReadAsync(symbol, cancellationToken) is not { } source ||
                ProductionSalesQuantityPolicy.Compute(source).Status != ProductionSalesStatus.Available)
                return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return RelatedFollowUpActionFactory.Build(
            ProductionSalesTrendCapability.Code, registry.Version, message, symbol, RelevanceReason);
    }
}

/// <summary>
/// The production and sales quantity answer, and its non-answers: the sales chart of the same company first, then (for an
/// answer) the reports every one-company answer offers.
/// </summary>
public sealed class ProductionSalesTrendFollowUpProvider(RelatedFollowUpActionFactory factory) : IFollowUpSuggestionProvider
{
    public int Order => 85;

    public bool CanHandle(FollowUpSuggestionContext context) =>
        context.Intent == DetectedIntent.ProductionSalesTrend &&
        (context.IsAnsweredOrPartial || context.Outcome == DialogueOutcome.NoData) &&
        Symbol(context) is not null;

    public Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken)
    {
        var symbol = Symbol(context)!;
        var candidates = new List<(string Code, string Message)>
        {
            ("monthly_activity_trend", RelatedFollowUpTexts.MonthlySalesChart(symbol))
        };
        if (context.IsAnsweredOrPartial)
            candidates.AddRange(
            [
                ("financial_statement_table", RelatedFollowUpTexts.QuarterlyReport(symbol)),
                ("financial_statement_table", RelatedFollowUpTexts.BalanceSheet(symbol)),
                ("financial_statement_table", RelatedFollowUpTexts.CashFlowStatement(symbol))
            ]);

        IReadOnlyCollection<SuggestedAction> actions = candidates
            .Select(candidate => factory.TryCreate(
                candidate.Code, candidate.Message, symbol, ProductionSalesTrendFollowUpAction.RelevanceReason))
            .OfType<SuggestedAction>()
            .ToArray();
        return Task.FromResult(actions);
    }

    private static string? Symbol(FollowUpSuggestionContext context)
    {
        var symbol = (context.ProductionSalesTrend?.CompanySymbol ??
                      context.Request.SemanticFrame?.Value(QuerySlotType.CompanyOrSymbol))?.Trim();
        return string.IsNullOrEmpty(symbol) || symbol.Length > 120 ? null : symbol;
    }
}
