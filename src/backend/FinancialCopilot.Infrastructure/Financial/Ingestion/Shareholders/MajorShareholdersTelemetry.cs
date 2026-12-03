using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>Feature 182: one structured log line per major shareholders answer; no user text.</summary>
internal sealed class MajorShareholdersTelemetry(ILogger<MajorShareholdersTelemetry> logger) : IMajorShareholdersObserver
{
    public void Answered(MajorShareholdersAnswerLog answer) =>
        logger.LogInformation(
            "Major shareholders answer. Capability={Capability} Symbol={Symbol} View={View} Window={Window} Outcome={Outcome} Holders={Holders} Changes={Changes} CapitalChanged={CapitalChanged} DurationMs={DurationMs} CorrelationId={CorrelationId}",
            MajorShareholdersCapability.Code,
            answer.Symbol,
            answer.View,
            answer.Window,
            answer.Outcome,
            answer.Holders,
            answer.Changes,
            answer.CapitalChanged,
            Math.Round(answer.DurationMs, 1),
            answer.CorrelationId);
}
