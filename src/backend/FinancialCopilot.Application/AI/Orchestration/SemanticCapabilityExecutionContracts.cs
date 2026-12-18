namespace FinancialCopilot.Application.AI.Orchestration;

using FinancialCopilot.Application.AI.Evaluation;
using FinancialCopilot.Application.Authentication;
using System.Security.Cryptography;
using System.Text;

public enum SemanticRoutingMode { Legacy, Shadow, Canary, SemanticPrimary, Rollback }
public enum CapabilityExecutionStatus { Executed, Partial, ClarificationRequired, DisambiguationRequired, Unsupported, NoData, TemporarilyUnavailable, Failed }

public sealed record ValidatedQueryFrame(
    string CapabilityCode,
    int RegistryVersion,
    IReadOnlyCollection<ResolvedQuerySlot> Slots,
    QueryInterpretation Interpretation,
    string? LegacyCapability = null,
    decimal? LegacyConfidence = null,
    string SemanticStatus = "Completed",
    string? SemanticProvider = null,
    string? SemanticModel = null,
    // Feature 178: symbols close to a typed word (offered as "did you mean"), the word itself, and the
    // replacement made when the correction policy accepted one.
    IReadOnlyList<EntityResolutionCandidate>? EntityCandidates = null,
    string? TypedEntityMention = null,
    EntityCorrection? EntityCorrection = null);

public sealed record QueryExecutionContext(
    Guid TenantId,
    Guid ActorId,
    Guid ConversationId,
    string CorrelationId,
    string ReplyLanguage,
    DateTimeOffset Now = default,
    int Page = 1,
    int PageSize = 20,
    string Channel = "web-ai",
    ActorType ActorType = ActorType.User,
    AuthenticationMode AuthenticationMode = AuthenticationMode.WebAppUser,
    Guid? UserId = null,
    Guid? ApiClientId = null,
    int? MonthlyActivityTrendReportYear = null,
    int? MonthlyActivityTrendReportMonth = null,
    AiQueryRequest? Request = null,
    bool IsAgentWorkflowV2 = false);

public sealed record CapabilityExecutionResult(
    string CapabilityCode,
    int RegistryVersion,
    CapabilityExecutionStatus Status,
    string ReasonCode,
    object? Payload = null,
    IReadOnlyCollection<string>? Warnings = null);

/// <summary>
/// Observes the exact governed frame immediately before a capability executor is invoked.
/// This is diagnostic-only and never participates in routing or execution decisions.
/// </summary>
public interface ISemanticCapabilityExecutionObserver
{
    void BeforeExecute(string capabilityCode, ValidatedQueryFrame frame, QueryExecutionContext context);
}

public sealed class NullSemanticCapabilityExecutionObserver : ISemanticCapabilityExecutionObserver
{
    public void BeforeExecute(string capabilityCode, ValidatedQueryFrame frame, QueryExecutionContext context) { }
}

/// <summary>
/// Receives executor faults that the dispatcher converts into typed failure outcomes, so their cause
/// stays diagnosable. This is diagnostic-only and never changes the returned outcome.
/// </summary>
public interface ISemanticCapabilityFailureObserver
{
    void ExecutionFaulted(string capabilityCode, QueryExecutionContext context, Exception exception);
}

public interface IConversationalCapabilityExecutor
{
    string CapabilityCode { get; }
    Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken);
}

public interface ISemanticCapabilityDispatcher
{
    CapabilityExecutionResult? Validate(ValidatedQueryFrame frame);
    CapabilityExecutionResult? ValidateForExecution(ValidatedQueryFrame frame, QueryExecutionContext context) => Validate(frame);
    Task<CapabilityExecutionResult> DispatchAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken);
}

public sealed class SemanticCapabilityDispatcher(
    IConversationalCapabilityRegistry registry,
    IEnumerable<IConversationalCapabilityExecutor> executors,
    ISemanticCapabilityFailureObserver? failureObserver = null,
    IChatCapabilityAvailability? availability = null,
    CompanyOnlyQuestionPolicy? companyOnlyQuestions = null) : ISemanticCapabilityDispatcher
{
    private readonly IReadOnlyDictionary<string, IConversationalCapabilityExecutor> executors = executors.ToDictionary(item => item.CapabilityCode, StringComparer.Ordinal);

    public CapabilityExecutionResult? Validate(ValidatedQueryFrame frame) => Validate(frame, false);

    public CapabilityExecutionResult? ValidateForExecution(ValidatedQueryFrame frame, QueryExecutionContext context) =>
        Validate(frame, context.IsAgentWorkflowV2);

    private CapabilityExecutionResult? Validate(ValidatedQueryFrame frame, bool isAgentWorkflowV2)
    {
        if (registry.Find(frame.CapabilityCode) is not { } definition || definition.Version != frame.RegistryVersion)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, DialogueOutcomeReasonCodes.CapabilityNotRecognized);
        // BUG-170: a retired capability is disabled in the registry, yet a frame that still names it (an old turn) keeps
        // its capability_retired answer; any other disabled capability is not recognized.
        if (!definition.Enabled)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported,
                ChatCapabilityAvailability.RetiredRoutes.Contains(definition.ExecutionRoute)
                    ? ChatCapabilityAvailability.RetiredReasonCode
                    : DialogueOutcomeReasonCodes.CapabilityNotRecognized);
        // Feature 148: the provider policy decides before any executor (and so any data read) runs.
        var policy = isAgentWorkflowV2
            ? availability?.EvaluateForV2(definition.ExecutionRoute, definition.Code)
            : availability?.Evaluate(definition.ExecutionRoute);
        if (policy is { IsAvailable: false } unavailable)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, unavailable.ReasonCode!);
        if (!executors.ContainsKey(frame.CapabilityCode))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, "executor_not_registered");

        var allowedSlots = definition.RequiredSlots.Concat(definition.OptionalSlots)
            .Select(slot => QuerySlotSchema.TryGetType(slot.Name, out var type) ? type : (QuerySlotType?)null)
            .Where(type => type.HasValue)
            .Select(type => type!.Value)
            .ToHashSet();
        if (frame.Slots.GroupBy(slot => slot.Type).Any(group => group.Count() > 1) ||
            frame.Slots.Any(slot => !allowedSlots.Contains(slot.Type) || slot.Value?.Length > 500))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, "unsupported_slot");

        var requiredSlots = definition.RequiredSlots
            .Select(required => frame.Slots.FirstOrDefault(slot => QuerySlotSchema.Name(slot.Type) == required.Name))
            .ToArray();
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Ambiguous))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired, DialogueOutcomeReasonCodes.EntityAmbiguous);
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Invalid && slot.Detail == "different_industries"))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, "different_industries");
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Invalid && slot.Detail == "invalid_industry_membership"))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, "invalid_industry_membership");
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Invalid && slot.Detail == DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported);
        if (requiredSlots.Any(slot => slot?.ValidationState == QuerySlotValidationState.Invalid && slot.Detail == DialogueOutcomeReasonCodes.EntityNotFound))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.EntityNotFound);
        if (requiredSlots.Any(slot => slot?.ValidationState == QuerySlotValidationState.Invalid && slot.Detail == "product_not_found"))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows);
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Invalid))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.EntityNotFound);
        if (frame.Slots.Any(slot => slot.ValidationState == QuerySlotValidationState.Unsupported))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, "unsupported_slot");

        var missingRequired = definition.RequiredSlots.Any(required =>
            !frame.Slots.Any(slot => QuerySlotSchema.Name(slot.Type) == required.Name && slot.ValidationState == QuerySlotValidationState.Valid && !string.IsNullOrWhiteSpace(slot.Value)));
        return missingRequired
            ? new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.RequiredInputMissing)
            : null;
    }

    public async Task<CapabilityExecutionResult> DispatchAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        if (ValidateForExecution(frame, context) is { } invalid) return invalid;
        var executor = executors[frame.CapabilityCode];
        try
        {
            // BUG-145 FR-2: a company-only question about a fund is answered before any data read.
            if (companyOnlyQuestions is not null && registry.Find(frame.CapabilityCode) is { } definition &&
                await companyOnlyQuestions.CheckAsync(frame, definition.ExecutionRoute, cancellationToken) is { } fundReply)
                return fundReply;
            return await executor.ExecuteAsync(frame, context, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            failureObserver?.ExecutionFaulted(frame.CapabilityCode, context, exception);
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.TemporarilyUnavailable, DialogueOutcomeReasonCodes.ProviderOrToolTimeout);
        }
        catch (Exception exception)
        {
            failureObserver?.ExecutionFaulted(frame.CapabilityCode, context, exception);
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Failed, DialogueOutcomeReasonCodes.ProviderOrToolFailure);
        }
    }

}

public sealed record SemanticOperationResult(
    CapabilityExecutionResult Execution,
    UsageAccountingResult? Usage,
    BillingReservationHandle? DeferredReservation = null);
public interface ISemanticExecutionCoordinator
{
    Task<SemanticOperationResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, AiQueryRequest request, CancellationToken cancellationToken);

    Task<SemanticOperationResult> ExecuteWithReservationAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        AiQueryRequest request,
        BillingReservationHandle? reservation,
        bool deferSettlementForFallback,
        CancellationToken cancellationToken) =>
        ExecuteAsync(frame, context, request, cancellationToken);
}

public sealed class SemanticExecutionCoordinator(
    ISemanticCapabilityDispatcher dispatcher,
    IBillingFacadeHook billingHook,
    ISemanticOutcomeFeedbackCollector feedbackCollector,
    ISemanticDialogueEventSink eventSink) : ISemanticExecutionCoordinator
{
    public async Task<SemanticOperationResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, AiQueryRequest request, CancellationToken cancellationToken)
        => await ExecuteCoreAsync(frame, context, request, reservation: null, reservationAlreadyMade: false,
            deferSettlementForFallback: false, cancellationToken);

    public async Task<SemanticOperationResult> ExecuteWithReservationAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        AiQueryRequest request,
        BillingReservationHandle? reservation,
        bool deferSettlementForFallback,
        CancellationToken cancellationToken) =>
        await ExecuteCoreAsync(frame, context, request, reservation, reservationAlreadyMade: true,
            deferSettlementForFallback, cancellationToken);

    private async Task<SemanticOperationResult> ExecuteCoreAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        AiQueryRequest request,
        BillingReservationHandle? reservation,
        bool reservationAlreadyMade,
        bool deferSettlementForFallback,
        CancellationToken cancellationToken)
    {
        if (dispatcher.ValidateForExecution(frame, context) is { } invalid)
        {
            RecordOutcomeEvent(frame, context, invalid);
            await feedbackCollector.TryCollectAsync(request, frame, invalid, context.Now, CancellationToken.None);
            // The same deferral as an executed frame: a result the Feature 141 fallback can still answer keeps the
            // turn's reservation open, so the answer is settled once on it instead of being recorded as a zero charge.
            if (reservation is not null && deferSettlementForFallback && CanFallback(invalid.Status))
                return new(invalid, null, reservation);
            var invalidUsage = reservation is null
                ? null
                : await billingHook.FinalizeAsync(reservation,
                    new BillingFinalizationRequest("ValidationFailed", ExecutionRoute: $"semantic:{frame.CapabilityCode}"),
                    CancellationToken.None);
            return new(invalid, invalidUsage);
        }
        if (!reservationAlreadyMade)
        {
            reservation = await billingHook.TryReserveAsync(new BillingReservationRequest(
                request.CorrelationId, request.TenantId, request.ActorId, "AiQuery.Scanner",
                request.UserId, request.ApiClientId, request.ExternalUserId,
                BillingOperationId: request.BillingOperationId), cancellationToken);
        }
        try
        {
            var result = await dispatcher.DispatchAsync(frame, context, cancellationToken);
            RecordOutcomeEvent(frame, context, result);
            await feedbackCollector.TryCollectAsync(request, frame, result, context.Now, CancellationToken.None);
            if (reservation is null) return new(result, null);
            if (deferSettlementForFallback && CanFallback(result.Status))
                return new(result, null, reservation);
            var completion = SemanticBillingCompletionStatus.For(result);
            var cached = result.Payload is SemanticScannerPayload scanner && scanner.Table.ExecutionFacts.FromCache;
            var usage = await billingHook.FinalizeAsync(reservation,
                new BillingFinalizationRequest(completion, cached, ExecutionRoute: $"semantic:{frame.CapabilityCode}"),
                cancellationToken);
            return new(result, usage);
        }
        catch (OperationCanceledException)
        {
            if (reservation is not null)
                await billingHook.FinalizeAsync(reservation,
                    new BillingFinalizationRequest("CancelledBeforeExecution", ExecutionRoute: $"semantic:{frame.CapabilityCode}"),
                    CancellationToken.None);
            throw;
        }
    }

    private static bool CanFallback(CapabilityExecutionStatus status) =>
        status is CapabilityExecutionStatus.ClarificationRequired
            or CapabilityExecutionStatus.DisambiguationRequired
            or CapabilityExecutionStatus.Unsupported
            or CapabilityExecutionStatus.NoData;

    private void RecordOutcomeEvent(ValidatedQueryFrame frame, QueryExecutionContext context, CapabilityExecutionResult result)
    {
        var name = result.Status switch
        {
            CapabilityExecutionStatus.ClarificationRequired => SemanticEventName.ClarificationRequested,
            CapabilityExecutionStatus.DisambiguationRequired when result.ReasonCode == DialogueOutcomeReasonCodes.EntityAmbiguous => SemanticEventName.EntityAmbiguous,
            CapabilityExecutionStatus.DisambiguationRequired => SemanticEventName.EntityNotFound,
            CapabilityExecutionStatus.Unsupported => SemanticEventName.CapabilityNotRecognized,
            CapabilityExecutionStatus.NoData => SemanticEventName.SupportedButNoRows,
            CapabilityExecutionStatus.Partial => SemanticEventName.PartialAnswer,
            CapabilityExecutionStatus.TemporarilyUnavailable or CapabilityExecutionStatus.Failed => SemanticEventName.ProviderOrToolFailure,
            _ => SemanticEventName.ExecutionCompleted
        };
        eventSink.Record(new SemanticDialogueEvent(
            name, context.CorrelationId, frame.CapabilityCode, frame.RegistryVersion,
            result.ReasonCode, context.Channel, context.Now, result.Status.ToString()));
    }
}

public static class SemanticBillingCompletionStatus
{
    /// <summary>
    /// A supported request that found no usable rows. The user received no answer, so this
    /// status is zero-charge, like a Feature 141 definitive non-answer.
    /// </summary>
    public const string NoData = "NoData";

    /// <summary>A fixed informational reply (greeting or help). It is answered, but zero-charge by owner decision OQ-017.</summary>
    public const string InformationalReply = "InformationalReply";

    public static string For(CapabilityExecutionResult result) => result switch
    {
        { ReasonCode: DialogueOutcomeReasonCodes.AssistantHelp } => InformationalReply,
        // Change «valuation-gauge-per-card-credits»: a usable gauge answer settles per usable card.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult gauges }
            when ValuationGaugeBillingPolicy.ChargedCards(gauges) > 0
            => ValuationGaugeBillingPolicy.AnsweredStatus(ValuationGaugeBillingPolicy.ChargedCards(gauges)),
        // Feature 212: three credits per column with data; the more-than-three reply is free (OQ-572).
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial, Payload: SymbolComparisonCard { IsOverflow: true } }
            => InformationalReply,
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial, Payload: SymbolComparisonCard comparison }
            when comparison.HasData()
            => SymbolComparisonBillingPolicy.AnsweredStatus(comparison.ChargedColumns()),
        // Change «symbol-card-enrich»: a symbol-only card with data settles at three credits.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial, Payload: SymbolSnapshotResult snapshot }
            when snapshot.HasData()
            => SymbolSnapshotBillingPolicy.AnsweredStatus,
        // Feature 168 (OQ-173): an option comparison that shows rows settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Options.OptionComparison options } when options.HasRows()
            => OptionComparisonBillingPolicy.AnsweredStatus,
        // Feature 188 part A (OQ-401): the list of underlyings with options is free.
        { Payload: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics
            {
                Kind: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Underlyings
            } }
            => InformationalReply,
        // Feature 170 (OQ-196): an option analytics answer with figures settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics analytics } when analytics.HasFigures()
            => OptionAnalyticsBillingPolicy.AnsweredStatus(analytics.Kind),
        // Feature 188 part B (B.4.7): a hedge answer without a maximum-protection hedge, and a free question, are free.
        { Payload: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics
            {
                Kind: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Hedge
            } }
            => InformationalReply,
        // Feature 196 §10: a selection answer without a compared contract is free.
        { Payload: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics
            {
                Kind: FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Selection
            } }
            => InformationalReply,
        // Feature 179 (OQ-307): a fund card with rows settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard fundCard } when fundCard.HasRows()
            => FundPortfolioBillingPolicy.AnsweredStatus,
            // Feature 180: a fund holders card that lists a fund settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard holdersCard } when holdersCard.HasRows()
            => FundHoldersBillingPolicy.AnsweredStatus,
        // Feature 182: a major shareholders card that lists a holder settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard shareholdersCard } when shareholdersCard.HasRows()
            => MajorShareholdersBillingPolicy.AnsweredStatus,
        // Change 182 «holder-holdings»: a card that lists a share settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard holdingsCard } when holdingsCard.HasRows()
            => ShareholderHoldingsBillingPolicy.AnsweredStatus,
        // Feature 184: a card that lists a share settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard greenCard } when greenCard.HasRows()
            => GreenValueBuyersBillingPolicy.AnsweredStatusFor(greenCard.BuyerKind),
        // Feature 211 (OQ-562): the fund types list is answered and free.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard { IsTypesView: true } }
            => InformationalReply,
        // Feature 187 (OQ-394): a category list with a fund settles at one credit (Feature 211: a comparison too).
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard categoryCard } when categoryCard.HasRows()
            => FundCategoryListBillingPolicy.AnsweredStatus,
        // Feature 190: a ranking card that lists a share settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard rankingCard } when rankingCard.HasRows()
            => GreenValuationRankingBillingPolicy.AnsweredStatus,
        // Feature 199 phase 1 (OQ-478): radar counts are free, and so is a technical screen that lists no symbol.
        { Payload: BaseChartAnswer } => InformationalReply,
        { Payload: FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard } => InformationalReply,
        // Feature 214 (OQ-586): the full company products card with rows settles at one credit.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard { Mode: FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCardMode.CompanyProducts } companyProductsCard }
            when companyProductsCard.HasRows()
            => ImeCompanyProductsBillingPolicy.AnsweredStatus,
        // Feature 208 (OQ-543): the commodity exchange product list is free.
        { Payload: FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard { Mode: FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCardMode.ProductList } }
            => InformationalReply,
        { Payload: FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard { Total: 0 } } => InformationalReply,
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial,
            Payload: FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard { IsCombined: true } }
            => TechnicalScreenBillingPolicy.CombinedAnsweredStatus,
        { Payload: FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard }
            => TechnicalScreenBillingPolicy.AnsweredStatus,
        // Feature 204 phase 4 (OQ-513): an expression screen that lists a symbol, 2 credits (3 with fundamentals).
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial, Payload: SemanticScannerPayload scanner }
            when MarketScreenBillingPolicy.StatusFor(scanner) is { } marketScreenStatus
            => marketScreenStatus,
        // Feature 210 (OQ-558): any other scanner list with rows (sales growth, P/E-P/S) costs two credits like the screens.
        { Status: CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial, Payload: SemanticScannerPayload listed }
            when listed.Table.Rows.Count > 0
            => FinancialCopilot.Application.AI.Orchestration.ScreenPaging.ScreenPagingPolicy.ListAnsweredStatus,
        _ => For(result.Status)
    };

    public static string For(CapabilityExecutionStatus status) => status switch
    {
        CapabilityExecutionStatus.Executed or CapabilityExecutionStatus.Partial => "Completed",
        CapabilityExecutionStatus.NoData => NoData,
            CapabilityExecutionStatus.ClarificationRequired or CapabilityExecutionStatus.DisambiguationRequired => "ClarificationRequired",
        CapabilityExecutionStatus.Unsupported => "ValidationFailed",
        CapabilityExecutionStatus.TemporarilyUnavailable or CapabilityExecutionStatus.Failed => "ProviderFailed",
        _ => "ProviderFailed"
    };
}

public sealed record SemanticRoutingOptions(
    IReadOnlyDictionary<string, SemanticRoutingMode>? Capabilities = null,
    SemanticRoutingMode DefaultMode = SemanticRoutingMode.SemanticPrimary,
    int CanaryPercentage = 10,
    int SemanticInterpretationTimeoutMilliseconds = 5000,
    int SemanticInterpretationMaxOutputTokens = SemanticRoutingOptions.DefaultInterpretationMaxOutputTokens,
    string? SemanticInterpretationReasoningEffort = SemanticRoutingOptions.DefaultInterpretationReasoningEffort)
{
    /// <summary>
    /// BUG-124: the cap counts the model's reasoning tokens too; at 384 the reasoning model's answer was cut off
    /// (ModelOutputTruncated) on ordinary questions. Low reasoning effort keeps the call short and inside the cap.
    /// </summary>
    public const int DefaultInterpretationMaxOutputTokens = 1200;

    public const string DefaultInterpretationReasoningEffort = "low";

    public SemanticRoutingOptions() : this((IReadOnlyDictionary<string, SemanticRoutingMode>?)null, SemanticRoutingMode.SemanticPrimary, 10, 5000,
        DefaultInterpretationMaxOutputTokens, DefaultInterpretationReasoningEffort) { }

    public const string SectionName = "SemanticRouting";
    public SemanticRoutingMode ModeFor(string capabilityCode) => Capabilities?.TryGetValue(capabilityCode, out var mode) == true ? mode : DefaultMode;
}

public sealed record SemanticRoutingComparison(
    string CapabilityCode,
    SemanticRoutingMode Mode,
    string LegacyRoute,
    string? SemanticRoute,
    bool Agreement,
    string CorrelationId,
    SemanticRoutingDisagreementCategory Category = SemanticRoutingDisagreementCategory.AMBIGUOUS,
    SemanticRoutingTelemetryContext? Context = null);
public interface ISemanticRoutingTelemetrySink { void Record(SemanticRoutingComparison comparison); }
public sealed class NullSemanticRoutingTelemetrySink : ISemanticRoutingTelemetrySink { public void Record(SemanticRoutingComparison comparison) { } }

public sealed record SemanticRoutingDecision(
    string CapabilityCode,
    SemanticRoutingMode Mode,
    bool ExecuteSemanticRoute,
    bool RunShadowComparison,
    bool? InCanaryCohort = null,
    int? CohortBucket = null);
public interface ISemanticRoutingRolloutCoordinator
{
    SemanticRoutingDecision Decide(string capabilityCode, string? cohortKey = null);
    void RecordShadowComparison(
        string capabilityCode,
        string legacyRoute,
        string? semanticRoute,
        string correlationId,
        SemanticRoutingTelemetryContext? context = null,
        string? cohortKey = null);
}

public sealed class SemanticRoutingRolloutCoordinator(
    SemanticRoutingOptions options,
    ISemanticRoutingTelemetrySink telemetrySink) : ISemanticRoutingRolloutCoordinator
{
    public SemanticRoutingDecision Decide(string capabilityCode, string? cohortKey = null)
    {
        var mode = options.ModeFor(capabilityCode);
        var cohortBucket = mode == SemanticRoutingMode.Canary && !string.IsNullOrWhiteSpace(cohortKey)
            ? CohortBucket(cohortKey)
            : (int?)null;
        var inCanaryCohort = mode == SemanticRoutingMode.Canary &&
            (string.IsNullOrWhiteSpace(cohortKey) || cohortBucket < Math.Clamp(options.CanaryPercentage, 0, 100));
        var rollback = mode is SemanticRoutingMode.Legacy or SemanticRoutingMode.Rollback;
        return new(capabilityCode, mode,
            ExecuteSemanticRoute: !rollback,
            RunShadowComparison: mode == SemanticRoutingMode.Shadow ||
                (mode == SemanticRoutingMode.Canary && !inCanaryCohort),
            InCanaryCohort: mode == SemanticRoutingMode.Canary ? inCanaryCohort : null,
            CohortBucket: cohortBucket);
    }

    public void RecordShadowComparison(
        string capabilityCode,
        string legacyRoute,
        string? semanticRoute,
        string correlationId,
        SemanticRoutingTelemetryContext? context = null,
        string? cohortKey = null)
    {
        var decision = Decide(capabilityCode, cohortKey);
        if (!decision.RunShadowComparison) return;
        var category = context?.Category ?? Categorize(legacyRoute, semanticRoute);
        context ??= new SemanticRoutingTelemetryContext(
            SemanticRoutingTelemetryFactory.QueryHash(correlationId),
            legacyRoute,
            null,
            semanticRoute,
            semanticRoute,
            null,
            [],
            semanticRoute,
            null,
            [],
            legacyRoute,
            decision.Mode,
            "unknown",
            1,
            SemanticArbitrationPolicy.Version,
            category);
        telemetrySink.Record(new SemanticRoutingComparison(
            capabilityCode, decision.Mode, legacyRoute, semanticRoute,
            string.Equals(legacyRoute, semanticRoute, StringComparison.Ordinal), correlationId, category,
            context with { RolloutMode = decision.Mode, Category = category }));
    }

    private static SemanticRoutingDisagreementCategory Categorize(string legacyRoute, string? semanticRoute) =>
        string.Equals(legacyRoute, semanticRoute, StringComparison.Ordinal)
            ? SemanticRoutingDisagreementCategory.AGREE
            : string.IsNullOrWhiteSpace(semanticRoute)
                ? SemanticRoutingDisagreementCategory.SEMANTIC_UNAVAILABLE
                : semanticRoute is "unknown" or "clarification"
                    ? SemanticRoutingDisagreementCategory.UNSUPPORTED
                    : SemanticRoutingDisagreementCategory.AMBIGUOUS;

    private static int CohortBucket(string cohortKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(cohortKey));
        return (int)(BitConverter.ToUInt32(hash, 0) % 100);
    }
}

public static class SemanticRouteMapping
{
    public static string FromIntent(DetectedIntent intent) => intent switch
    {
        DetectedIntent.Scanner => "stock_screening",
        DetectedIntent.SymbolLookup => "symbol_metric_lookup",
        DetectedIntent.ComprehensiveAnalysis => "comprehensive_analysis",
        DetectedIntent.MonthlyActivityTrend => "monthly_activity_trend",
        DetectedIntent.ProductRevenueMix => "product_revenue_mix",
        DetectedIntent.FinancialStatementTableLookup => "financial_statement_table",
        DetectedIntent.FinancialStatementPeriodAnalysis => "financial_statement_period_analysis",
        DetectedIntent.DisclosureListing => "disclosure_listing",
        DetectedIntent.MonthlySalesQualityRanking => "monthly_sales_quality_ranking",
        DetectedIntent.PsGaugeVisualization => "ps_gauge_visualization",
        DetectedIntent.PersonalizedInsightExplanation => "personalized_insight_explanation",
        DetectedIntent.FinancialStatementValueSearch => "financial_statement_value_search",
        DetectedIntent.Clarification => "clarification",
        DetectedIntent.SymbolSnapshot => SymbolSnapshotCapability.Code,
        DetectedIntent.SymbolComparison => SymbolComparisonCapability.Code,
        DetectedIntent.ValuationGauges => ValuationGaugeCapability.Code,
        DetectedIntent.OptionComparison => OptionComparisonCapability.Code,
        DetectedIntent.ProductionSalesTrend => ProductionSalesTrendCapability.Code,
        DetectedIntent.FundPortfolio => FundPortfolioCapability.Code,
        DetectedIntent.FundHolders => FundHoldersCapability.Code,
        DetectedIntent.MajorShareholders => MajorShareholdersCapability.Code,
        DetectedIntent.ShareholderHoldings => ShareholderHoldingsCapability.Code,
        DetectedIntent.GreenValueFundBuyers => GreenValueFundBuyersCapability.Code,
        DetectedIntent.GreenValueMajorHolderBuyers => GreenValueMajorHolderBuyersCapability.Code,
        DetectedIntent.FundCategoryList => FundCategoryListCapability.Code,
        DetectedIntent.GreenValuationRanking => GreenValuationRankingCapability.Code,
        DetectedIntent.ImeSalesPreview => ImeSalesPreviewCapability.Code,
        DetectedIntent.ImeProductPrice => ImeProductPriceCapability.Code,
        DetectedIntent.TechnicalOverview => TechnicalOverviewCapability.Code,
        DetectedIntent.TechnicalScreen => TechnicalScreenCapability.Code,
        DetectedIntent.TechnicalRadar => TechnicalRadarCapability.Code,
        DetectedIntent.OptionContractAnalysis => OptionAnalyticsCapability.ContractAnalysisCode,
        DetectedIntent.OptionVolatility => OptionAnalyticsCapability.VolatilityCode,
        DetectedIntent.OptionScenario => OptionAnalyticsCapability.ScenarioCode,
        DetectedIntent.OptionScreen => OptionAnalyticsCapability.ScreenCode,
        DetectedIntent.OptionUnderlyings => OptionAnalyticsCapability.UnderlyingsCode,
        DetectedIntent.OptionHedge => OptionAnalyticsCapability.HedgeCode,
        DetectedIntent.OptionSelection => OptionAnalyticsCapability.SelectionCode,
        _ => "unknown"
    };
}
