using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 180: which funds hold, entered, left, bought or sold one share. No model and no provider call: the card is
/// computed from the stored monthly reports. Every no-data answer is one sentence and free (requirement 10).
/// </summary>
public sealed class FundHoldersCapabilityExecutor(
    IGetFundHoldersCardUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver,
    IFundHoldersObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string NotAListedShareReasonCode = "fund_holders_not_a_listed_share";
    public const string NoReportsReasonCode = "fund_holders_no_reports";
    public const string NoFundHoldsReasonCode = "fund_holders_no_fund_holds";

    public string CapabilityCode => FundHoldersCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbolText is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var request = FundHoldersRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet))
                      ?? FundHoldersIntentRules.RequestFrom(frame.Interpretation.OriginalText, frame.Interpretation);
        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null)
        {
            var resolution = await entityResolver.ResolveMentionAsync(symbolText, cancellationToken);
            if (resolution is EntityResolutionResult.Resolved resolved)
                entity = resolved.Entity;
            // BUG-100: a word with close symbols is a typo, not "not a listed share"; the free question asks again.
            else if (resolution is EntityResolutionResult.Ambiguous { IsTypoCandidates: true })
                return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired,
                    DialogueOutcomeReasonCodes.EntityAmbiguous);
        }
        var symbol = entity?.DisplaySymbol ?? symbolText;

        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(entity?.CanonicalId, symbol, request, cancellationToken);
        observer?.Answered(new FundHoldersAnswerLog(
            symbol, FundHoldersMeasures.Code(request.Measure), result.MonthsRead, result.Failure.ToString(), result.FundsOnFile,
            result.Card is { } counted ? counted.Counts.Holders + counted.Counts.Entries + counted.Counts.Exits : 0,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds, context.CorrelationId));

        if (result.Card is { } card) return Success(frame, card);
        return result.Failure switch
        {
            FundHoldersFailure.NoReports => NoDataText(frame, NoReportsReasonCode, FundHoldersTextComposer.NoReportsText),
            FundHoldersFailure.NoFundHolds => NoDataText(frame, NoFundHoldsReasonCode,
                FundHoldersTextComposer.NoFundHolds(symbol, result.FundsOnFile, result.MonthsRead, result.Months)),
            _ => NoDataText(frame, NotAListedShareReasonCode, FundHoldersTextComposer.NotAListedShareText)
        };
    }

    private static CapabilityExecutionResult NoDataText(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Feature 180 (non-functional requirements): what one answer read; no user text.</summary>
public sealed record FundHoldersAnswerLog(
    string Symbol,
    string Measure,
    int Months,
    string Outcome,
    int Funds,
    int Rows,
    double DurationMs,
    string? CorrelationId);

/// <summary>Feature 180: the log of each fund holders answer (implemented in Infrastructure).</summary>
public interface IFundHoldersObserver
{
    void Answered(FundHoldersAnswerLog answer);
}

/// <summary>Feature 180 requirement 11: a card with at least one fund settles at one credit in every usage-based mode; no data is free.</summary>
public static class FundHoldersBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "FundHoldersAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
