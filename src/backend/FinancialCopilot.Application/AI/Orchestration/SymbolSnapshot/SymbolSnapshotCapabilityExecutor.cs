using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public sealed class SymbolSnapshotCapabilityExecutor(ISymbolSnapshotUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => SymbolSnapshotCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var result = await useCase.ExecuteAsync(symbol, context.CorrelationId, cancellationToken);
        if (result is null)
            return NoData(frame);
        if (!result.HasData())
            return NoData(frame, result);

        var answered = Success(frame, result);
        return result.IsComplete() ? answered : answered with { Status = CapabilityExecutionStatus.Partial };
    }
}

/// <summary>
/// Change «symbol-card-enrich» (owner, 2026-12-16): a symbol-only card with data costs credits (technical, fundamental,
/// valuation and monthly sales parts); change «card-v2» (owner, 2026-12-16 21:34 UTC) raised it from three to five. It is held before the read, so a short balance gets the insufficient-credit
/// outcome and no card; a card with no data stays free.
/// </summary>
public static class SymbolSnapshotBillingPolicy
{
    public const decimal CreditsPerAnswer = 5m;
    public const string AnsweredStatus = "SymbolSnapshotAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;

    public static decimal? RequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode == SymbolSnapshotCapability.Code ? CreditsPerAnswer : null;
}
