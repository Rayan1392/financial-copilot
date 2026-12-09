using FinancialCopilot.Application.FinancialData.Options.Analytics;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Why an analytics answer has no figures; rendered as one sentence and not charged.</summary>
public sealed record OptionAnalyticsUnavailable(string Subject, OptionAnalyticsKind Kind, OptionAnalyticsFailure Failure);

/// <summary>
/// Feature 170: the figures of one contract. The dialogue gate looked the contract up and put it in the metricSet slot;
/// the underlying is the company slot. Reads stored data only; no model call produces a figure.
/// </summary>
public sealed class OptionContractAnalysisCapabilityExecutor(IOptionContractAnalyticsUseCase useCase)
    : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.ContractAnalysisCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var (quantity, contractSymbol) = OptionAnalyticsRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet));
        if (contractSymbol is null)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var outcome = await useCase.ExecuteAsync(new OptionContractAnalysisQuery(contractSymbol, quantity), cancellationToken);
        return outcome.Analysis is { } analysis
            ? Success(frame, new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.ContractAnalysis, Contract: analysis))
            : NoData(frame, new OptionAnalyticsUnavailable(contractSymbol, OptionAnalyticsKind.ContractAnalysis, outcome.Failure));
    }
}

/// <summary>Feature 170: HV 30/60/90 and ATM IV per expiry of one resolved underlying.</summary>
public sealed class OptionVolatilityCapabilityExecutor(
    IUnderlyingVolatilityUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.VolatilityCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbolText is null)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
            entity = resolved.Entity;
        var underlying = entity?.DisplaySymbol ?? symbolText;

        var outcome = await useCase.ExecuteAsync(underlying, cancellationToken);
        var payload = outcome.Analysis is { } analysis
            ? new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Volatility, Volatility: analysis)
            : null;
        return payload is not null && payload.HasFigures()
            ? Success(frame, payload)
            : NoData(frame, new OptionAnalyticsUnavailable(
                underlying,
                OptionAnalyticsKind.Volatility,
                outcome.Failure == OptionAnalyticsFailure.None ? OptionAnalyticsFailure.NoOptionContracts : outcome.Failure));
    }
}

/// <summary>
/// Feature 188 part A: the underlyings that have listed options («نمادهای دارای اختیار فروش»), or the row of one named
/// symbol («آیا شگل اختیار فروش دارد؟»). Free (OQ-401): the billing status of a list is an informational reply, and a
/// symbol without options gets the no-options sentence (no data, not charged; AC-A02).
/// </summary>
public sealed class OptionUnderlyingsCapabilityExecutor(
    IOptionUnderlyingsUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.UnderlyingsCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var side = OptionAnalyticsRequest.ParseUnderlyingsSide(frame.Value(QuerySlotType.MetricSet));
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        string? symbol = null;
        if (!string.IsNullOrWhiteSpace(symbolText))
        {
            var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
            if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
                entity = resolved.Entity;
            symbol = entity?.DisplaySymbol ?? symbolText;
        }

        var outcome = await useCase.ExecuteAsync(new OptionUnderlyingsQuery(side, symbol), cancellationToken);
        return outcome.Analysis is { } analysis
            ? Success(frame, new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Underlyings, Underlyings: analysis))
            : NoData(frame, new OptionAnalyticsUnavailable(symbol ?? string.Empty, OptionAnalyticsKind.Underlyings, OptionAnalyticsFailure.NoOptionContracts));
    }
}

/// <summary>
/// OQ-196: an option analytics answer with figures costs one credit, per capability; a hedge answer costs
/// <see cref="HedgeCreditsPerAnswer"/> (change «hedge-beta-launch»). Clarifications and answers without figures are free.
/// </summary>
public static class OptionAnalyticsBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;

    /// <summary>Change «hedge-beta-launch» (owner, 2026-12-08): a hedge answer with contracts costs three credits.</summary>
    public const decimal HedgeCreditsPerAnswer = 3m;
    public const string ContractAnalysisAnsweredStatus = "OptionContractAnalysisAnswered";
    public const string VolatilityAnsweredStatus = "OptionVolatilityAnswered";

    /// <summary>Feature 171: an answer with a scenario grid.</summary>
    public const string ScenarioAnsweredStatus = "OptionScenarioAnswered";

    /// <summary>Feature 172: a screen that returned rows.</summary>
    public const string ScreenAnsweredStatus = "OptionScreenAnswered";

    /// <summary>Feature 188 part B: a hedge with a maximum-protection result (B.4.7 credit rule).</summary>
    public const string HedgeAnsweredStatus = "OptionHedgeAnswered";

    /// <summary>Feature 196 §10 (OQ-455): a selection answer with at least one compared contract costs three credits.</summary>
    public const decimal SelectionCreditsPerAnswer = 3m;

    public const string SelectionAnsweredStatus = "OptionSelectionAnswered";

    public static string AnsweredStatus(OptionAnalyticsKind kind) => kind switch
    {
        OptionAnalyticsKind.Volatility => VolatilityAnsweredStatus,
        OptionAnalyticsKind.Scenario => ScenarioAnsweredStatus,
        OptionAnalyticsKind.Screen => ScreenAnsweredStatus,
        OptionAnalyticsKind.Hedge => HedgeAnsweredStatus,
        OptionAnalyticsKind.Selection => SelectionAnsweredStatus,
        _ => ContractAnalysisAnsweredStatus
    };

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, HedgeAnsweredStatus, StringComparison.OrdinalIgnoreCase)
            ? HedgeCreditsPerAnswer
            : string.Equals(completionStatus, SelectionAnsweredStatus, StringComparison.OrdinalIgnoreCase)
            ? SelectionCreditsPerAnswer
            : string.Equals(completionStatus, ContractAnalysisAnsweredStatus, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(completionStatus, VolatilityAnsweredStatus, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(completionStatus, ScenarioAnsweredStatus, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(completionStatus, ScreenAnsweredStatus, StringComparison.OrdinalIgnoreCase)
                ? CreditsPerAnswer
                : null;

    /// <summary>
    /// The hold before a hedge turn runs the optimizer: its price when the turn names an underlying and a usable holding,
    /// so a short balance gets the insufficient-credit outcome and no plan. A turn that will only ask for its holding is a
    /// free question, so it needs no raised hold (null).
    /// </summary>
    public static decimal? HedgeRequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode == OptionAnalyticsCapability.HedgeCode &&
        !string.IsNullOrWhiteSpace(frame.Value(QuerySlotType.CompanyOrSymbol)) &&
        OptionHedgeSpec.Parse(frame.Value(QuerySlotType.MetricSet)).PendingQuestion() is null
            ? HedgeCreditsPerAnswer
            : null;

    /// <summary>
    /// Feature 196 §10: the hold before a selection turn runs the engine, so a short balance gets the insufficient-credit
    /// outcome and no snapshot. A turn without an underlying only asks (free).
    /// </summary>
    public static decimal? SelectionRequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode == OptionAnalyticsCapability.SelectionCode &&
        !string.IsNullOrWhiteSpace(frame.Value(QuerySlotType.CompanyOrSymbol))
            ? SelectionCreditsPerAnswer
            : null;

    /// <summary>The raised hold of a hedge or selection turn, or null for every other turn.</summary>
    public static decimal? RequiredCredits(ValidatedQueryFrame frame) => HedgeRequiredCredits(frame) ?? SelectionRequiredCredits(frame);
}
