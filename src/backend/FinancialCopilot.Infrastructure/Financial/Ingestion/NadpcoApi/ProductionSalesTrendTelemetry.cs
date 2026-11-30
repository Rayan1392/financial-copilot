using FinancialCopilot.Application.FinancialData.ProductionSales;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;

/// <summary>One structured log entry per computed answer. No user text.</summary>
internal sealed class ProductionSalesTrendTelemetry(ILogger<ProductionSalesTrendTelemetry> logger) : IProductionSalesTrendObserver
{
    public void Computed(ProductionSalesSource? source, ProductionSalesOutcome outcome, string correlationId) =>
        logger.LogInformation(
            "Production and sales quantities computed. Status={Status} CompanyId={CompanyId} Unit={Unit} Months={Months} Rows={Rows} ExcludedSharePercent={ExcludedSharePercent} CorrelationId={CorrelationId}",
            outcome.Status,
            source?.ExternalCompanyId,
            outcome.Result?.Unit,
            outcome.Result?.Months.Count ?? 0,
            source?.Rows.Count ?? 0,
            outcome.Result is { } result ? Math.Round(result.ExcludedUnits.Sum(unit => unit.SharePercent), 2) : null,
            correlationId);
}
