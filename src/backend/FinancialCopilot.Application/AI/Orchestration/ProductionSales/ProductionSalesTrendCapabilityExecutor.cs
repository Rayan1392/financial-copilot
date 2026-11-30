using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Monthly production and sales quantities of one company. No model call: figures and text come from the stored product
/// reports. A company without usable quantities gets one sentence and no charge.
/// </summary>
public sealed class ProductionSalesTrendCapabilityExecutor(
    IProductionSalesQuantityReader reader,
    IMonthlyReportCoverageReader coverageReader,
    IProductionSalesTrendObserver observer) : IConversationalCapabilityExecutor
{
    /// <summary>Reason code of a non-answer that has its own sentence.</summary>
    public const string NoQuantitiesReasonCode = "production_sales_no_quantities";

    public string CapabilityCode => ProductionSalesTrendCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var (lastMonths, notSupported) = ProductionSalesTrendRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet));
        var source = await reader.ReadAsync(symbol, cancellationToken);
        var outcome = source is null
            ? new ProductionSalesOutcome(ProductionSalesStatus.NoProductReport, null)
            : ProductionSalesQuantityPolicy.Compute(source, lastMonths, notSupported);
        observer.Computed(source, outcome, context.CorrelationId);

        if (outcome.Result is { } result) return Success(frame, result);
        if (source is not null && (outcome.Status != ProductionSalesStatus.NoProductReport || source.HasServiceReports))
            return new(
                frame.CapabilityCode,
                frame.RegistryVersion,
                CapabilityExecutionStatus.NoData,
                NoQuantitiesReasonCode,
                new ProductionSalesTrendUnavailable(source.CompanySymbol, outcome.Status));

        // Feature 158: tell the customer why no monthly data can exist, when that is known.
        var coverage = await coverageReader.ReadAsync(symbol, cancellationToken);
        var reply = AiDialogueOutcomePolicy.ComposeMonthlyReportNoData(coverage, frame.Interpretation.ReplyLanguage, symbol);
        return new(frame.CapabilityCode, frame.RegistryVersion, reply.Status, reply.ReasonCode, reply.Text);
    }
}
