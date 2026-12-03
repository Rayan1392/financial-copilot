using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;

/// <summary>Feature 180: one structured log line per fund holders answer; no user text.</summary>
internal sealed class FundHoldersTelemetry(ILogger<FundHoldersTelemetry> logger) : IFundHoldersObserver
{
    public void Answered(FundHoldersAnswerLog answer) =>
        logger.LogInformation(
            "Fund holders answer. Capability={Capability} Symbol={Symbol} Measure={Measure} Months={Months} Outcome={Outcome} Funds={Funds} Rows={Rows} DurationMs={DurationMs} CorrelationId={CorrelationId}",
            FundHoldersCapability.Code,
            answer.Symbol,
            answer.Measure,
            answer.Months,
            answer.Outcome,
            answer.Funds,
            answer.Rows,
            Math.Round(answer.DurationMs, 1),
            answer.CorrelationId);
}
