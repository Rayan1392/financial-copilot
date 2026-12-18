using System.Diagnostics;

namespace FinancialCopilot.Application.AI.Orchestration;

using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.AI.Evaluation;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Semantics.Intent;

public enum PendingDialogueActionKind { Clarification, Disambiguation }

public enum ConversationTaskStateTransitionKind { Answered, ClarificationRequested, ClarificationResolved, ClarificationAbandoned, TaskSwitched, Expired, Replay }

public sealed record ConversationTaskSlot(
    QuerySlotType Type,
    string Value,
    Guid? CanonicalEntityId,
    QueryValueProvenance Provenance,
    decimal Confidence,
    Guid? OriginatingMessageId,
    long OriginatingStateVersion);

public sealed record PendingDialogueAction(
    PendingDialogueActionKind Kind,
    QuerySlotType ExpectedSlot,
    IReadOnlyList<ConversationTaskSlot> Candidates,
    string ReasonCode,
    Guid OriginatingMessageId,
    long OriginatingStateVersion);

public sealed record ConversationTaskState(
    Guid ConversationId,
    Guid TenantId,
    Guid ActorId,
    long Version,
    string? ActiveCapability,
    IReadOnlyList<ConversationTaskSlot> Slots,
    PendingDialogueAction? PendingAction,
    int TurnCount,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt,
    string? LastCorrelationId = null)
{
    public ConversationTaskSlot? FindSlot(QuerySlotType type) =>
        Slots.FirstOrDefault(slot => slot.Type == type);
}

public sealed record ConversationTaskStateScope(Guid ConversationId, Guid TenantId, Guid ActorId);

public sealed record ConversationTaskStateWriteResult(bool Succeeded, ConversationTaskState? State, bool IsReplay = false);

public interface IConversationTaskStateRepository
{
    Task<ConversationTaskState?> FindAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken);
    Task<ConversationTaskStateWriteResult> TryWriteAsync(ConversationTaskState state, long? expectedVersion, CancellationToken cancellationToken);
    Task DeleteAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken);
}

public sealed record ConversationTaskStateOptions(
    int ExpiryMinutes = 20,
    int MaximumTurns = 6,
    decimal MinimumCarryOverConfidence = 0.85m)
{
    public ConversationTaskStateOptions() : this(20, 6, 0.85m) { }

    public const string SectionName = "ConversationTaskState";

    public void Validate()
    {
        if (ExpiryMinutes is < 1 or > 240) throw new InvalidOperationException("Conversation task-state expiry must be between 1 and 240 minutes.");
        if (MaximumTurns is < 1 or > 30) throw new InvalidOperationException("Conversation task-state maximum turns must be between 1 and 30.");
        if (MinimumCarryOverConfidence is < 0m or > 1m) throw new InvalidOperationException("Conversation task-state confidence must be between zero and one.");
    }
}

public sealed record ConversationTaskStateTransition(
    ConversationTaskStateTransitionKind Kind,
    ConversationTaskState? Previous,
    ConversationTaskState? Current,
    string ReasonCode);

public interface IConversationTaskStateService
{
    Task<ConversationTaskState?> GetActiveAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken);
    Task<ConversationTaskStateTransition> RecordAnsweredAsync(ConversationTaskStateScope scope, string capabilityCode, IReadOnlyCollection<ConversationTaskSlot> validatedSlots, Guid messageId, string correlationId, CancellationToken cancellationToken);
    Task<ConversationTaskStateTransition> RecordPendingAsync(ConversationTaskStateScope scope, string? capabilityCode, IReadOnlyCollection<ConversationTaskSlot> validatedSlots, PendingDialogueAction pendingAction, string correlationId, CancellationToken cancellationToken);
    Task<ConversationTaskStateTransition> ResolveFollowUpAsync(ConversationTaskStateScope scope, string? requestedCapability, IReadOnlyCollection<ConversationTaskSlot> explicitSlots, Guid messageId, string correlationId, CancellationToken cancellationToken);
}

public interface IConversationTaskStateTelemetrySink
{
    void Record(ConversationTaskStateTransition transition, ConversationTaskStateScope scope);
}

/// <summary>
/// Feature 178: what the frame tells the reply about a mistyped symbol. Each fact is reported only while the
/// frame's company slot still shows it; a company taken from the conversation or another resolver hides it.
/// </summary>
public static class EntityFrameFacts
{
    public static IReadOnlyList<EntityResolutionCandidate>? Candidates(
        EntityResolutionResult entity,
        IReadOnlyDictionary<QuerySlotType, ResolvedQuerySlot> slots) =>
        entity is EntityResolutionResult.Ambiguous { IsTypoCandidates: true } typo &&
        CompanySlot(slots)?.ValidationState == QuerySlotValidationState.Ambiguous
            ? typo.Candidates
            : null;

    public static string? TypedMention(
        EntityResolutionResult entity,
        IReadOnlyDictionary<QuerySlotType, ResolvedQuerySlot> slots) =>
        entity switch
        {
            EntityResolutionResult.Ambiguous { IsTypoCandidates: true } typo
                when CompanySlot(slots)?.ValidationState == QuerySlotValidationState.Ambiguous => typo.TypedMention,
            EntityResolutionResult.NotFound notFound
                when CompanySlot(slots) is { ValidationState: QuerySlotValidationState.Invalid, Detail: DialogueOutcomeReasonCodes.EntityNotFound } =>
                notFound.DisplayMention,
            _ => null
        };

    public static EntityCorrection? Correction(
        EntityResolutionResult entity,
        IReadOnlyDictionary<QuerySlotType, ResolvedQuerySlot> slots) =>
        entity is EntityResolutionResult.Resolved { Evidence: { MatchKind: EntityResolutionMatchKinds.TypoCorrected, TypedMention: { } typed } } corrected &&
        CompanySlot(slots) is { ValidationState: QuerySlotValidationState.Valid, CanonicalEntity: { } slotEntity } &&
        slotEntity.CanonicalId == corrected.Entity.CanonicalId
            ? new EntityCorrection(typed, corrected.Entity.DisplaySymbol, corrected.Entity.CompanyName)
            : null;

    private static ResolvedQuerySlot? CompanySlot(IReadOnlyDictionary<QuerySlotType, ResolvedQuerySlot> slots) =>
        slots.TryGetValue(QuerySlotType.CompanyOrSymbol, out var slot) ? slot : null;
}

public sealed record ConversationDialogueGateResult(AiQueryRequest Request, ConversationTaskStateTransition? Transition, IReadOnlyCollection<ConversationTaskSlot> Slots);
public interface IConversationDialogueGate
{
    Task<ConversationDialogueGateResult> PrepareAsync(AiQueryRequest request, Guid conversationId, CancellationToken cancellationToken);

    Task<ConversationDialogueGateResult> PrepareForV2Async(AiQueryRequest request, Guid conversationId, CancellationToken cancellationToken) =>
        PrepareAsync(request, conversationId, cancellationToken);
    Task RecordOutcomeAsync(AiQueryRequest request, Guid conversationId, bool clarificationRequired, string? clarificationReason, CancellationToken cancellationToken);
}

public sealed class ConversationDialogueGate(
    IConversationTaskStateService stateService,
    ICapabilityInterpreter interpreter,
    ICanonicalQueryEntityResolver entityResolver,
    ICapabilitySlotValidator slotValidator,
    IDirectMetricRoutingRegistry directMetricRegistry,
    ISemanticRoutingRolloutCoordinator rolloutCoordinator,
    IMessageRepository messageRepository,
    TimeProvider timeProvider,
    ISemanticDialogueEventSink? eventSink = null,
    ISemanticQueryFrameEnricher? frameEnricher = null,
    IIndustryRelativeValuationSemanticResolver? industryRelativeValuationResolver = null,
    HybridCapabilityInterpreter? hybridInterpreter = null,
    ICanonicalQueryProductResolver? productResolver = null,
    ISemanticRoutingLatencySink? latencySink = null,
    ISemanticRoutingCanaryTelemetrySink? canaryTelemetrySink = null,
    Feature154RoutingScope? feature154 = null,
    IEligibleSymbolResolver? eligibleSymbolResolver = null,
    SymbolSnapshotOptions? symbolSnapshotOptions = null,
    IConversationalCapabilityRegistry? capabilityRegistry = null,
    IChatCapabilityAvailability? capabilityAvailability = null,
    Feature161CashFlowRoutingScope? feature161 = null,
    FinancialCopilot.Application.FinancialData.Options.IOptionMarketSnapshotReader? optionMarket = null,
    IProductionSalesTrendMatcher? productionSalesMatcher = null,
    ISymbolCatalog? symbolCatalog = null,
    CanonicalEntityResolutionOptions? entityResolutionOptions = null,
    QuestionUnderstandingOptions? understandingOptions = null,
    IQuestionRewriteProvider? questionRewriteProvider = null,
    IFundPortfolioMatcher? fundPortfolioMatcher = null,
    IFundHoldersMatcher? fundHoldersMatcher = null,
    IMajorShareholdersMatcher? majorShareholdersMatcher = null,
    IShareholderHoldingsMatcher? shareholderHoldingsMatcher = null,
    IGreenValueBuyersMatcher? greenValueBuyersMatcher = null,
    IFundCategoryMatcher? fundCategoryMatcher = null,
    FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentCoordinator? semanticIntent = null,
    IImeSalesPreviewMatcher? imeSalesPreviewMatcher = null,
    IImeProductPriceMatcher? imeProductPriceMatcher = null,
    FinancialCopilot.Application.Scanner.ChatScreenerOptions? chatScreener = null) : IConversationDialogueGate
{
    private readonly Feature154RoutingScope _scope = feature154 ?? Feature154RoutingScope.V2;
    private bool _feature154 => _scope.IsActive;
    private readonly Feature161CashFlowRoutingScope _cashFlowScope = feature161 ?? new(false, Feature154RoutingScope.V2);
    private bool _feature161 => _cashFlowScope.IsActive;

    public async Task<ConversationDialogueGateResult> PrepareAsync(AiQueryRequest request, Guid conversationId, CancellationToken cancellationToken) =>
        (await PrepareAsync(request, conversationId, isV2: false, cancellationToken))!;

    public async Task<ConversationDialogueGateResult> PrepareForV2Async(AiQueryRequest request, Guid conversationId, CancellationToken cancellationToken) =>
        (await PrepareAsync(request, conversationId, isV2: true, cancellationToken))!;

    /// <param name="secondAttempt">
    /// Feature 178 slice 2: the turn runs on a rewritten question. The model is not asked again (the rewrite was the
    /// one extra call, OQ-302) and no further rewrite is tried.
    /// </param>
    /// <param name="requiredTargets">
    /// Feature 189 (owner, 2026-12-07): a screener question's rewrite is kept only when one of these gate-routed answers
    /// takes it by its fixed rules; otherwise this returns null before anything is written, and the first reading stands.
    /// Null for every other turn, which never returns null.
    /// </param>
    /// <param name="requireResolvedCompany">
    /// BUG-145: the rewrite of a fixed-rule question whose share was not found is kept only when the rewritten question
    /// names a known company; otherwise this returns null before anything is written, and the first reading stands.
    /// </param>
    private async Task<ConversationDialogueGateResult?> PrepareAsync(AiQueryRequest request, Guid conversationId, bool isV2,
        CancellationToken cancellationToken, bool secondAttempt = false, IReadOnlyCollection<string>? requiredTargets = null,
        bool requireResolvedCompany = false)
    {
        var scope = new ConversationTaskStateScope(conversationId, request.TenantId, request.ActorId);
        // Feature 199 change "index gauges": «تحلیل تکنیکال شاخص کل» before every company rule, which would read «کل»
        // or an industry word («خودرو») as a share. Off (TechnicalAnalysis:IndexOverviewEnabled), nothing changes.
        if ((requiredTargets is null || requiredTargets.Contains(TechnicalOverviewCapability.Code)) &&
            await TryPrepareTechnicalIndexOverviewAsync(request, scope, cancellationToken) is { } indexOverview)
            return indexOverview;
        // Feature 178: the company mentions the symbol catalog finds in the message, computed once per turn.
        var resolutionOptions = entityResolutionOptions ?? new CanonicalEntityResolutionOptions();
        var snapshot = isV2 && symbolCatalog is not null ? await symbolCatalog.GetSnapshotAsync(cancellationToken) : null;
        var grounding = snapshot is null
            ? null
            : SymbolMentionGrounder.Ground(request.Message, snapshot, resolutionOptions, _scope.IsActive);
        // Feature 178 slice 2: what the catalog knows about this message, for the model (requirement 3).
        var promptFacts = snapshot is null
            ? null
            : SymbolPromptFacts.Build(grounding, snapshot, resolutionOptions, _scope.IsActive,
                understandingOptions?.ModelCorrectionEnabled ?? false);
        // Feature 184: «which funds bought the all-green shares» names gauges («عقربه», «P/E») and no share, so it is
        // taken before every other fixed rule (the gauge rules would otherwise ask for a share).
        var greenValueBuyersCode = isV2 && capabilityRegistry is not null ? greenValueBuyersMatcher?.Match(request) : null;
        var greenValueBuyers = greenValueBuyersCode is not null;
        // Feature 187: «فهرست صندوق‌های درآمد ثابت» before the fund portfolio rules, whose BUG-100 typo path would read
        // «درآمد ثابت» as a mistyped fund name. The rule matches only category words with framing words around them.
        var fundCategory = isV2 && !greenValueBuyers && capabilityRegistry is not null && fundCategoryMatcher is not null
            ? await fundCategoryMatcher.MatchAsync(request, cancellationToken)
            : null;
        var otherRules = isV2 && !greenValueBuyers && fundCategory is null;
        var gaugeRequest = otherRules ? TryMatchValuationGauges(request) : null;
        // Feature 170: analytics wordings («تحلیل ضمخا9021», «نوسان اخابر», follow-ups) are tried before Feature 168's rules.
        var analyticsRequest = otherRules && gaugeRequest is null
            ? await TryMatchOptionAnalyticsAsync(request, scope, cancellationToken)
            : null;
        var optionRequest = otherRules && gaugeRequest is null && analyticsRequest is null ? TryMatchOptionComparison(request) : null;
        // Feature 196: the Semantic Intent Layer reads option questions the fixed rules cannot (or read only in part).
        // Off: nothing runs. Shadow: a reading is queued and today's route answers. Canary/Primary: an executable primary
        // step replaces the request; a simple question a fixed rule matched keeps the fixed rule (fast path).
        var intentDecision = isV2 && otherRules && gaugeRequest is null && !secondAttempt
            ? await DecideSemanticIntentAsync(request, scope, analyticsRequest is not null || optionRequest is not null, handover: false, cancellationToken)
            : null;
        if (intentDecision is { Decides: true } &&
            await RouteSemanticIntentAsync(intentDecision, analyticsRequest, optionRequest, cancellationToken) is { } intentRoute)
        {
            analyticsRequest = intentRoute.Analytics;
            optionRequest = intentRoute.Comparison;
        }
        // A question that names one option contract («ضمخا9021») is about that contract's underlying:
        // the entity resolver knows companies, not contracts, so the contract is looked up here.
        if (optionRequest is not null)
            optionRequest = await WithOptionContractAsync(optionRequest, cancellationToken);
        // Feature 205 Slice C: «فروش بورس کالای فولاد», «پیش‌بینی گزارش ماهانه فولاد»; before the production and sales
        // rules, which own «فروش» and «گزارش ماهانه». Off (ImeSalesPreview:Enabled), the matcher returns null (AC-10).
        // Feature 208 Slice B: «روند قیمت گندله کگهر در بورس کالا», «محصولات کگهر در بورس کالا»; needs «بورس کالا» and a
        // price or product-list word. Off (ImeProductPrice:Enabled), the matcher returns null (AC-6).
        var imePriceRequest = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                              imeProductPriceMatcher is not null && capabilityRegistry is not null
            ? await imeProductPriceMatcher.MatchAsync(request, cancellationToken)
            : null;
        var imeRequest = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                         imePriceRequest is null && imeSalesPreviewMatcher is not null && capabilityRegistry is not null
            ? await imeSalesPreviewMatcher.MatchAsync(request, cancellationToken)
            : null;
        // Change 077 «production-sales-quantity-chart»: a «تولید» question, tried before the sales trend rules below.
        var productionRequest = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                                imeRequest is null && imePriceRequest is null && productionSalesMatcher is not null && capabilityRegistry is not null
            ? await productionSalesMatcher.MatchAsync(request, cancellationToken)
            : null;
        // Feature 179: a fund portfolio question, after the option rules and before the symbol snapshot («اهرم» alone).
        var fundRequest = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                          productionRequest is null && imeRequest is null && imePriceRequest is null && fundPortfolioMatcher is not null && capabilityRegistry is not null
            ? await fundPortfolioMatcher.MatchAsync(request, cancellationToken)
            : null;
        // Feature 182: a major shareholders question, after the fund card and before the peer comparison and the sales
        // rules, which own «فروش» («خرید و فروش سهامداران عمده فولاد»). No model call for these wordings.
        // Change 182 «holder-holdings»: the reverse question («سازمان توسعه سهامدار چه سهم‌هایی است؟»), before the share
        // rules of Feature 182: its holder text names no share, so those rules would leave it to the model.
        var holdingsMatch = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                            productionRequest is null && imeRequest is null && imePriceRequest is null && fundRequest is null && capabilityRegistry is not null
            ? shareholderHoldingsMatcher?.Match(request)
            : null;
        var shareholdersMatch = otherRules && gaugeRequest is null && analyticsRequest is null && optionRequest is null &&
                                productionRequest is null && imeRequest is null && imePriceRequest is null && fundRequest is null && holdingsMatch is null &&
                                majorShareholdersMatcher is not null && capabilityRegistry is not null
            ? await majorShareholdersMatcher.MatchAsync(request, cancellationToken)
            : null;
        // c9103364: an explicit sales-report request is interpreted without the model, so its company mentions are
        // the interpreter's own (UserExplicit) spans rather than model-proposed ones.
        QueryInterpretation? salesReportInterpretation = null;
        string? symbolComparisonRequest = null;
        var earlyInterpretation = (!greenValueBuyers || capabilityRegistry is null
                ? null
                : GreenValueBuyersIntentRules.BuildInterpretation(request.Message, greenValueBuyersCode!, capabilityRegistry.Version))
            ?? (fundCategory is null || capabilityRegistry is null
                ? null
                : FundCategoryIntentRules.BuildInterpretation(request.Message, capabilityRegistry.Version))
            ?? (gaugeRequest is null || capabilityRegistry is null
                ? null
                : ValuationGaugeIntentRules.BuildInterpretation(request.Message, gaugeRequest, capabilityRegistry.Version))
            ?? (analyticsRequest is null || capabilityRegistry is null
                ? null
                : OptionAnalyticsIntentRules.BuildInterpretation(request.Message, analyticsRequest, capabilityRegistry.Version))
            ?? (optionRequest is null || capabilityRegistry is null
                ? null
                : OptionComparisonIntentRules.BuildInterpretation(request.Message, optionRequest, capabilityRegistry.Version))
            ?? (imePriceRequest is null || capabilityRegistry is null
                ? null
                : ImeProductPriceIntentRules.BuildInterpretation(request.Message, imePriceRequest, capabilityRegistry.Version))
            ?? (imeRequest is null || capabilityRegistry is null
                ? null
                : ImeSalesPreviewIntentRules.BuildInterpretation(request.Message, imeRequest, capabilityRegistry.Version))
            ?? (productionRequest is null || capabilityRegistry is null
                ? null
                : ProductionSalesTrendIntentRules.BuildInterpretation(request.Message, productionRequest, capabilityRegistry.Version))
            ?? (fundRequest is null || capabilityRegistry is null
                ? null
                : FundPortfolioIntentRules.BuildInterpretation(request.Message, fundRequest, capabilityRegistry.Version))
            ?? (holdingsMatch is null || capabilityRegistry is null
                ? null
                : ShareholderHoldingsIntentRules.BuildInterpretation(request.Message, capabilityRegistry.Version))
            ?? (shareholdersMatch is null || capabilityRegistry is null
                ? null
                : MajorShareholdersIntentRules.BuildInterpretation(request.Message, shareholdersMatch, capabilityRegistry.Version))
            ?? (isV2 ? TryInterpretPeerComparison(request) : null)
            ?? (isV2 && SalesReportIntentRules.IsExplicitDataRequest(request)
                ? salesReportInterpretation = interpreter.Interpret(request.Message, grounding)
                : null)
            ?? await TryInterpretSymbolSnapshotAsync(request, scope, cancellationToken)
            ?? ((symbolComparisonRequest = await TryMatchSymbolComparisonAsync(request, scope, cancellationToken)) is null ||
                capabilityRegistry is null
                ? null
                : SymbolComparisonIntentRules.BuildInterpretation(request.Message, capabilityRegistry.Version))
            ?? await TryInterpretTechnicalAnalysisAsync(request, scope, cancellationToken);
        if (requiredTargets is not null &&
            (earlyInterpretation?.CapabilityCandidates.FirstOrDefault()?.CapabilityCode is not { } routedCode ||
             !requiredTargets.Contains(routedCode)))
            return null;
        if (earlyInterpretation is null &&
            await TryPrepareUnavailableTopicAsync(request, scope, cancellationToken) is { } unavailableTopic)
            return unavailableTopic;
        if (earlyInterpretation is null &&
            await TryPrepareAssistantHelpAsync(request, scope, cancellationToken) is { } assistantHelp)
            return assistantHelp;
        // Feature 178 change «bare-symbol-typo» (BUG-088): after help and unavailable topics, so their words keep
        // their replies; before the model, so a bare symbol costs no interpretation call.
        earlyInterpretation ??= await TryInterpretMistypedSymbolSnapshotAsync(
            request, scope, snapshot, resolutionOptions, cancellationToken);
        // BUG-100: a fund holders question whose share word is a mistyped symbol («کدام صندوق‌ها شکل دارند؟») is taken
        // here, before the model: the model cannot read the typo, and its proposal would win over the fallback below and
        // end the turn in the generic unsupported reply. The entity resolver then corrects the word or asks "did you
        // mean". An exact share or a free wording keeps Feature 180's order: the model first, the fixed rules as fallback.
        FundHoldersMatch? holdersMatch = null;
        if (isV2 && earlyInterpretation is null && fundHoldersMatcher is not null && capabilityRegistry is not null &&
            await fundHoldersMatcher.MatchMistypedShareAsync(request, cancellationToken) is { } mistypedHolders)
        {
            holdersMatch = mistypedHolders;
            earlyInterpretation = FundHoldersIntentRules.BuildInterpretation(request.Message, mistypedHolders, capabilityRegistry.Version);
        }
        var hybridResult = hybridInterpreter is null || earlyInterpretation is not null || secondAttempt
            ? null
            : await hybridInterpreter.InterpretAsync(request.Message, request.TenantId, request.CorrelationId, cancellationToken, grounding, promptFacts);
        var interpretation = earlyInterpretation ?? hybridResult?.Interpretation ?? interpreter.Interpret(request.Message, grounding);
        // Feature 180 requirement 3: the fixed fund holders rules are the fallback when the model gave no proposal.
        if (isV2 && earlyInterpretation is null && hybridResult?.ModelProposalUsed != true &&
            fundHoldersMatcher is not null && capabilityRegistry is not null &&
            await fundHoldersMatcher.MatchAsync(request, cancellationToken) is { } fallbackMatch)
        {
            holdersMatch = fallbackMatch;
            interpretation = FundHoldersIntentRules.BuildInterpretation(request.Message, fallbackMatch, capabilityRegistry.Version);
        }
        // Feature 196 (OQ-461): the general interpretation handed the turn to the options pack.
        if (isV2 && earlyInterpretation is null && capabilityRegistry is not null &&
            interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode ==
            FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionsDomainHandover.Code)
        {
            // BUG-140 (OQ-464): one model reading per turn. When the detector entry already read (or queued) this message,
            // the handover uses that reading instead of calling the model again.
            if (intentDecision is not { Outcome: FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOutcome.Planned or
                    FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOutcome.ShadowQueued })
                intentDecision = await DecideSemanticIntentAsync(request, scope, gateMatched: false, handover: true, cancellationToken);
            var handed = intentDecision is { Decides: true }
                ? await RouteSemanticIntentAsync(intentDecision, null, null, cancellationToken)
                : null;
            var handedComparison = handed?.Comparison is { } comparison ? await WithOptionContractAsync(comparison, cancellationToken) : null;
            interpretation = handed?.Analytics is { } handedAnalytics
                ? OptionAnalyticsIntentRules.BuildInterpretation(request.Message, handedAnalytics, capabilityRegistry.Version)
                : handedComparison is not null
                    ? OptionComparisonIntentRules.BuildInterpretation(request.Message, handedComparison, capabilityRegistry.Version)
                    : interpreter.Interpret(request.Message, grounding);
            if (handed is not null)
            {
                earlyInterpretation = interpretation;
                // BUG-140: the handed request is this turn's option request, so its inputs (the selection spec: capital,
                // months, shares) travel in the frame exactly as on the detector path.
                analyticsRequest = handed.Value.Analytics;
                optionRequest = handedComparison;
            }
        }
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        var detectedCapability = request.Context?.InsightEventId is not null
            ? "personalized_insight_explanation"
            : interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode;
        // Feature 154 (V2, spec §4.4): inside an active statement-table task, «همین را برای X» repeats the active
        // report for X (only when no other capability was detected), and a bare baseline/comparison cue with no other
        // subject continues an active balance-sheet report (F154-R-14: anything with its own subject keeps its route).
        if (_feature154 && request.Context?.InsightEventId is null &&
            string.Equals(active?.ActiveCapability, "financial_statement_table", StringComparison.Ordinal) &&
            (FinancialStatementTableIntentRules.LooksLikeRepeatForCompany(request.Message) &&
             detectedCapability is null or "financial_statement_table" ||
             FinancialStatementTableCapabilityExecutor.ParseStatementTypeSlot(active!.FindSlot(QuerySlotType.StatementType)?.Value, out var activeReport) is not null &&
             activeReport == FinancialStatementTableCapabilityExecutor.Feature154ReportMarker &&
             FinancialStatementTableIntentRules.LooksLikeBalanceSheetFollowUpCue(request.Message) ||
             FinancialStatementTableCapabilityExecutor.ParseStatementTypeSlot(active!.FindSlot(QuerySlotType.StatementType)?.Value, out var activeCashFlowReport) is not null &&
             activeCashFlowReport == FinancialStatementTableCapabilityExecutor.Feature161ReportMarker && _feature161 &&
             FinancialStatementTableIntentRules.ResolveV2StatementType(request.Message) is null &&
             (FinancialStatementTableIntentRules.LooksLikeRepeatForCompany(request.Message) ||
              FinancialStatementTableIntentRules.LooksLikeCashFlowFollowUpCue(request.Message))))
            detectedCapability = "financial_statement_table";
        var capability = detectedCapability ?? (active?.PendingAction is not null ? active.ActiveCapability : null);
        if (!string.IsNullOrWhiteSpace(request.SuggestedActionId) && request.SuggestedActionId.Length <= 160)
        {
            var selected = await FindSelectedActionAsync(conversationId, request.SuggestedActionId, cancellationToken);
            var selection = selected.GetValueOrDefault();
            var expired = selected is null ||
                !string.Equals(selection.Action.Message.Trim(), request.Message.Trim(), StringComparison.Ordinal) ||
                timeProvider.GetUtcNow() - selection.CreatedAt > TimeSpan.FromMinutes(30);
            eventSink?.Record(new SemanticDialogueEvent(
                expired ? SemanticEventName.SuggestionExpired : SemanticEventName.SuggestionSelected,
                request.CorrelationId,
                selected?.Action.CapabilityCode ?? capability,
                selected?.Action.RegistryVersion ?? interpretation.RegistryVersion,
                expired ? "suggested_action_expired_or_invalid" : "suggested_action_selected",
                request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                timeProvider.GetUtcNow(),
                request.SuggestedActionId));
            if (expired) request = request with { SuggestedActionId = null };
        }
        eventSink?.Record(new SemanticDialogueEvent(
            SemanticEventName.InterpretationCompleted,
            request.CorrelationId,
            capability,
            interpretation.RegistryVersion,
            capability is null ? DialogueOutcomeReasonCodes.CapabilityNotRecognized : DialogueOutcomeReasonCodes.None,
            request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
            timeProvider.GetUtcNow()));
        var entityStart = Stopwatch.GetTimestamp();
        var entity = await entityResolver.ResolveFromInterpretationAsync(interpretation, cancellationToken);
        var isCashFlowRequest = _feature161 && FinancialStatementTableIntentRules.LooksLikeCashFlowReportQuery(request.Message);
        var isQuarterlyRequest = _feature154
            ? FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(request.Message)
            : FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(request.Message);
        var companyHint = isCashFlowRequest
            ? FinancialStatementTableIntentRules.BuildV2Query(request.Message, true).CompanyQuery
            : (_feature154 ? FinancialStatementTableIntentRules.BuildV2QuarterlyQuery(request.Message)
                : FinancialStatementTableIntentRules.BuildQuarterlyQuery(request.Message)).CompanyQuery;
        if (capability == "financial_statement_table" && (isQuarterlyRequest || isCashFlowRequest) &&
            entity is not EntityResolutionResult.Resolved && !string.IsNullOrWhiteSpace(companyHint))
        {
            // A product mention can consume or truncate a ticker in semantic interpretation.
            // Resolve the governed table parser's company hint through the canonical catalog.
            var quarterlyEntity = await entityResolver.ResolveMentionAsync(companyHint, cancellationToken);
            if (quarterlyEntity is EntityResolutionResult.Resolved or EntityResolutionResult.Ambiguous)
                entity = quarterlyEntity;
        }
        if (requireResolvedCompany && entity is not EntityResolutionResult.Resolved)
            return null;
        if (capability == SymbolSnapshotCapability.Code && eligibleSymbolResolver is not null &&
            entity is EntityResolutionResult.Ambiguous { IsTypoCandidates: true } cardTypo)
            entity = await KeepCardCandidatesAsync(cardTypo, cancellationToken);
        // Feature 178 slice 2 (requirements 7–10): one rewrite when the question was not understood. It runs before
        // any task state is written, so only the turn that is finally answered changes the conversation's state.
        // Feature 196: the rewrite is not used for an option question the layer planned (it squeezed it into the table, W2).
        if (isV2 && !secondAttempt && snapshot is not null && intentDecision is not { Decides: true } &&
            SecondAttemptReason(request, earlyInterpretation, hybridResult, capability, entity, active, interpretation, grounding) is { } secondAttemptReason)
        {
            // Feature 189: the gate-routed answers available now are offered to the rewrite; their fixed rules decide.
            var offered = OfferedRewriteTargets();
            // A screener question, or one whose first reading still needs input, keeps its first reading unless the
            // rewrite reaches a gate-routed answer.
            var screener = secondAttemptReason is SecondAttemptReasons.Screener or SecondAttemptReasons.NeedsInput;
            var (rewrite, outcome) = screener && offered.Count == 0
                ? (null, SecondAttemptOutcomes.NoProposal)
                : await TryRewriteQuestionAsync(request, promptFacts, snapshot, resolutionOptions, offered, cancellationToken);
            if (rewrite is not null &&
                await PrepareAsync(
                    request with
                    {
                        Message = rewrite.Rewritten,
                        OriginalUserMessage = request.OriginalUserMessage ?? request.Message,
                        QuestionRewrite = rewrite,
                        SecondAttemptOutcome = outcome,
                        SecondAttemptReason = secondAttemptReason,
                        RewriteTargetsOffered = offered.Count
                    },
                    conversationId, isV2, cancellationToken, secondAttempt: true,
                    requiredTargets: screener ? offered : null,
                    requireResolvedCompany: secondAttemptReason == SecondAttemptReasons.FixedRuleShareNotFound) is { } rewritten)
                return rewritten;
            if (rewrite is not null && secondAttemptReason == SecondAttemptReasons.FixedRuleShareNotFound)
                outcome = SecondAttemptOutcomes.Discarded("share_still_not_found");
            if (rewrite is not null && screener)
                outcome = SecondAttemptOutcomes.Discarded("not_a_rewrite_target");
            request = request with
            {
                SecondAttemptOutcome = outcome,
                SecondAttemptReason = secondAttemptReason,
                RewriteTargetsOffered = offered.Count
            };
        }
        // Feature 178 slice 2 (requirement 6): the model's symbol for an ambiguous typed word becomes the first button.
        if (entity is EntityResolutionResult.Ambiguous { TypedMention: { } typedWord } ambiguousTypo &&
            SymbolGroundingArbitration.PreferredSymbol(interpretation, typedWord) is { } preferredSymbol)
            entity = ambiguousTypo with
            {
                Candidates = ambiguousTypo.Candidates
                    .OrderByDescending(item => SymbolCatalogSnapshot.NormalizeIdentity(item.Entity.DisplaySymbol) == preferredSymbol)
                    .ToArray()
            };
        latencySink?.Record(new SemanticRoutingLatencySample(
            request.CorrelationId,
            EntityResolutionMs: Stopwatch.GetElapsedTime(entityStart).TotalMilliseconds));
        var entityEvent = entity switch
        {
            EntityResolutionResult.Resolved => SemanticEventName.EntityResolved,
            EntityResolutionResult.Ambiguous => SemanticEventName.EntityAmbiguous,
            EntityResolutionResult.NotFound => SemanticEventName.EntityNotFound,
            _ => (SemanticEventName?)null
        };
        if (entityEvent is { } eventName)
            eventSink?.Record(new SemanticDialogueEvent(eventName, request.CorrelationId, capability, interpretation.RegistryVersion,
                entity is EntityResolutionResult.Ambiguous ? DialogueOutcomeReasonCodes.EntityAmbiguous : entity is EntityResolutionResult.NotFound ? DialogueOutcomeReasonCodes.EntityNotFound : DialogueOutcomeReasonCodes.None,
                request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai", timeProvider.GetUtcNow()));
        var productMention = interpretation.EntityMentions
            .FirstOrDefault(item => string.Equals(item.EntityType, "product", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(item.Scope, "product", StringComparison.OrdinalIgnoreCase))?.Text;
        ProductResolutionResult? productResolution = productMention is null || productResolver is null
            ? null
            : entity is EntityResolutionResult.Resolved resolvedCompany
                ? await productResolver.ResolveAsync(resolvedCompany.Entity.DisplaySymbol, productMention, cancellationToken)
                : new ProductResolutionResult.Missing("Product");
        var validatedFrameSlots = capability is null
            ? Array.Empty<ResolvedQuerySlot>()
            : slotValidator.Validate(capability, interpretation, entity, productResolution).Slots.ToArray();
        if (request.Context?.InsightEventId is Guid insightEventId && capability == "personalized_insight_explanation")
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.Insight)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.Insight,
                    insightEventId.ToString("D"),
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        if (capability is not null && frameEnricher is not null)
            validatedFrameSlots = frameEnricher.Enrich(
                capability,
                interpretation,
                validatedFrameSlots,
                timeProvider.GetUtcNow()).ToArray();
        // Feature 212: the listed tickers travel in metricSet (the card has no single company slot).
        if (symbolComparisonRequest is not null && capability == SymbolComparisonCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    symbolComparisonRequest,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Standalone valuation gauges: the requested kinds travel in the task state, so a clarified symbol keeps them.
        if (gaugeRequest is not null && capability == ValuationGaugeCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    gaugeRequest.KindsSlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Option comparison: view, quantity and expiry travel in the task state, so a clarified symbol keeps them.
        if (optionRequest is not null && capability == OptionComparisonCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    optionRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Option analytics: the contract and quantity travel in the task state, so a follow-up keeps them.
        if (analyticsRequest is not null && capability == analyticsRequest.CapabilityCode)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    analyticsRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Feature 205 Slice C: the named month travels in the task state, so a clarified share keeps it.
        // Feature 208 Slice B: the product and window travel in the task state, so a clarified share keeps them.
        if (imePriceRequest is not null && capability == ImeProductPriceCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    imePriceRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        if (imeRequest is not null && capability == ImeSalesPreviewCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    imeRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Production and sales quantities: the asked window travels in the task state, so a clarified symbol keeps it.
        if (productionRequest is not null && capability == ProductionSalesTrendCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    productionRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Feature 179: the fund and month travel in the task state; they are the conversation's active fund (requirement 24).
        if (fundRequest is not null && capability == FundPortfolioCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    fundRequest.SlotValue,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        // Feature 182: the view and the period travel in the task state, so a clarified share keeps them. A turn that
        // only answers a clarification keeps the request stored with the task.
        if (detectedCapability == MajorShareholdersCapability.Code && capability == MajorShareholdersCapability.Code)
        {
            var shareholdersRequest = shareholdersMatch?.Request ?? MajorShareholdersIntentRules.RequestFrom(request.Message, interpretation);
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    shareholdersRequest.SlotValue,
                    shareholdersMatch is null ? QueryValueProvenance.ModelProposed : QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        }

        // Change 182 «holder-holdings»: the holder's name travels in the task state.
        if (holdingsMatch is not null && capability == ShareholderHoldingsCapability.Code)
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    ShareholderHoldingsCapability.SlotValue(holdingsMatch.HolderText),
                    QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();

        // Feature 180: the measure and the window travel in the task state, so a clarified share keeps them. A turn that
        // only answers a clarification keeps the request stored with the task.
        if (detectedCapability == FundHoldersCapability.Code && capability == FundHoldersCapability.Code)
        {
            var holdersRequest = holdersMatch?.Request ?? FundHoldersIntentRules.RequestFrom(request.Message, interpretation);
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.MetricSet)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.MetricSet,
                    holdersRequest.SlotValue,
                    holdersMatch is null ? QueryValueProvenance.ModelProposed : QueryValueProvenance.UserExplicit,
                    1m,
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        }
        IndustryRelativeValuationResolution? relativeResolution = null;
        PendingDialogueAction? pendingCompanyAction = null;
        if (industryRelativeValuationResolver is not null && IsIndustryRelativeValuationCapability(capability))
        {
            relativeResolution = await industryRelativeValuationResolver.ResolveAsync(capability!, interpretation, cancellationToken);
            if ((relativeResolution.Status is IndustryRelativeValuationResolutionStatus.Resolved or
                    IndustryRelativeValuationResolutionStatus.DifferentIndustries or
                    IndustryRelativeValuationResolutionStatus.InvalidIndustryMembership) &&
                relativeResolution.CompanyIds is { Count: 2 } &&
                capability == "symbol_vs_industry_relative_valuation")
            {
                capability = "symbol_pair_within_industry";
                validatedFrameSlots = slotValidator.Validate(capability, interpretation, entity, productResolution).Slots.ToArray();
            }
            if (relativeResolution.Status == IndustryRelativeValuationResolutionStatus.Resolved)
            {
                validatedFrameSlots = validatedFrameSlots
                    .Where(slot => slot.Type is not QuerySlotType.Industry and not QuerySlotType.IndustryGroup and not QuerySlotType.CompanyOrSymbol and not QuerySlotType.CompaniesOrSymbols)
                    .Concat(capability == "symbol_pair_within_industry"
                        ? []
                        : new[] { new ResolvedQuerySlot(QuerySlotType.IndustryGroup, relativeResolution.GroupId!.Value.ToString("D"), QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, capability, relativeResolution.GroupTitle) })
                    .Concat(relativeResolution.CompanyIds is { Count: 1 } ? [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, relativeResolution.CompanyIds[0].ToString("D"), QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, capability, relativeResolution.Symbols?.FirstOrDefault())] : [])
                    .Concat(relativeResolution.CompanyIds is { Count: > 1 } ? [new ResolvedQuerySlot(QuerySlotType.CompaniesOrSymbols, string.Join(',', relativeResolution.CompanyIds), QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, capability, string.Join(',', relativeResolution.Symbols ?? []))] : [])
                    .ToArray();
            }
            else
            {
                var companyIssue = relativeResolution.Status is IndustryRelativeValuationResolutionStatus.DifferentIndustries or IndustryRelativeValuationResolutionStatus.InvalidIndustryMembership;
                var expected = companyIssue
                    ? QuerySlotType.CompaniesOrSymbols
                    : relativeResolution.Detail is "Industry" or "IndustryGroup" || capability is "industry_relative_valuation_ranking" or "industry_relative_valuation_summary"
                        ? QuerySlotType.IndustryGroup
                        : QuerySlotType.CompanyOrSymbol;
                var validation = relativeResolution.Status == IndustryRelativeValuationResolutionStatus.Ambiguous
                    ? QuerySlotValidationState.Ambiguous
                    : relativeResolution.Status == IndustryRelativeValuationResolutionStatus.Missing
                        ? QuerySlotValidationState.Missing
                        : QuerySlotValidationState.Invalid;
                var reason = relativeResolution.Status switch
                {
                    IndustryRelativeValuationResolutionStatus.Ambiguous => DialogueOutcomeReasonCodes.EntityAmbiguous,
                    IndustryRelativeValuationResolutionStatus.NotFound => DialogueOutcomeReasonCodes.EntityNotFound,
                    IndustryRelativeValuationResolutionStatus.DifferentIndustries => DialogueOutcomeReasonCodes.DifferentIndustries,
                    IndustryRelativeValuationResolutionStatus.InvalidIndustryMembership => DialogueOutcomeReasonCodes.InvalidIndustryMembership,
                    _ => DialogueOutcomeReasonCodes.RequiredInputMissing
                };
                validatedFrameSlots = validatedFrameSlots
                    .Where(slot => slot.Type != expected)
                    .Append(new ResolvedQuerySlot(expected, null, QueryValueProvenance.UserExplicit, 0m, validation, capability, reason))
                    .ToArray();
                var candidateSlots = (relativeResolution.CandidateIds ?? [])
                    .Select((id, index) => new ConversationTaskSlot(
                        expected,
                        id.ToString("D"),
                        id,
                        QueryValueProvenance.UserExplicit,
                        1m,
                        Guid.Empty,
                        0))
                    .ToArray();
                pendingCompanyAction = new(
                    validation == QuerySlotValidationState.Ambiguous ? PendingDialogueActionKind.Disambiguation : PendingDialogueActionKind.Clarification,
                    expected,
                    candidateSlots,
                    reason,
                    Guid.Empty,
                    0);
            }
        }
        if (pendingCompanyAction is null &&
            await TryBuildMultipleCompanyClarificationAsync(capability, interpretation,
                salesReportInterpretation is not null && ReferenceEquals(interpretation, salesReportInterpretation),
                cancellationToken) is { } multipleCompanies)
        {
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.CompanyOrSymbol)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.CompanyOrSymbol,
                    null,
                    QueryValueProvenance.UserExplicit,
                    0m,
                    QuerySlotValidationState.Invalid,
                    capability,
                    DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported))
                .ToArray();
            pendingCompanyAction = multipleCompanies;
        }
        var resolvedEntities = capability == "symbol_metric_lookup"
            ? await entityResolver.ResolveAllFromInterpretationAsync(interpretation, cancellationToken)
            : [];
        if (resolvedEntities.Count > 1)
        {
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type != QuerySlotType.CompaniesOrSymbols)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.CompaniesOrSymbols,
                    string.Join(',', resolvedEntities.Select(item => item.Entity.DisplaySymbol)),
                    QueryValueProvenance.UserExplicit,
                    resolvedEntities.Min(item => item.Evidence.Confidence),
                    QuerySlotValidationState.Valid,
                    capability))
                .ToArray();
        }
        var slots = validatedFrameSlots
            .Where(slot => slot.ValidationState == QuerySlotValidationState.Valid && !string.IsNullOrWhiteSpace(slot.Value))
            .Select(slot => new ConversationTaskSlot(
                slot.Type,
                slot.Value!,
                slot.CanonicalEntity?.CanonicalId ??
                    (entity is EntityResolutionResult.Resolved resolved && slot.Type == QuerySlotType.CompanyOrSymbol
                        ? resolved.Entity.CanonicalId
                        : null),
                slot.Provenance,
                slot.Confidence,
                null,
                0)).ToArray();
        var governedMetrics = capability == "symbol_metric_lookup"
            ? directMetricRegistry.ResolveAll(
                request.Message,
                DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime))
            : [];
        if (capability == "symbol_metric_lookup" && governedMetrics.Count > 0)
        {
            var governedMetric = governedMetrics.FirstOrDefault();
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type is not QuerySlotType.Metric and not QuerySlotType.Metrics and not QuerySlotType.Period)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.Metric,
                    governedMetric?.MetricCode.Value,
                    QueryValueProvenance.UserExplicit,
                    governedMetric is null ? 0m : 1m,
                    governedMetric is null ? QuerySlotValidationState.Invalid : QuerySlotValidationState.Valid,
                    capability,
                    governedMetric is null ? "metric_not_resolved" : null))
                .Concat(governedMetrics.Count > 1
                    ? new[]
                    {
                        new ResolvedQuerySlot(
                            QuerySlotType.Metrics,
                            string.Join(',', governedMetrics.Select(item => item.MetricCode.Value)),
                            QueryValueProvenance.UserExplicit,
                            1m,
                            QuerySlotValidationState.Valid,
                            capability)
                    }
                    : [])
                .Concat(governedMetric?.PeriodSelector is null
                    ? []
                    : new[]
                    {
                        new ResolvedQuerySlot(
                            QuerySlotType.Period,
                            governedMetric.PeriodSelector.Value.ToString(),
                            QueryValueProvenance.UserExplicit,
                            1m,
                            QuerySlotValidationState.Valid,
                            capability)
                    })
                .ToArray();
            slots = slots.Where(slot => slot.Type is not QuerySlotType.Metric and not QuerySlotType.Metrics and not QuerySlotType.Period)
                .Concat(governedMetric is null
                    ? []
                    : new[]
                    {
                        new ConversationTaskSlot(
                            QuerySlotType.Metric,
                            governedMetric.MetricCode.Value,
                            null,
                            QueryValueProvenance.UserExplicit,
                            1m,
                            null,
                            0)
                    })
                .Concat(governedMetrics.Count > 1
                    ? new[]
                    {
                        new ConversationTaskSlot(
                            QuerySlotType.Metrics,
                            string.Join(',', governedMetrics.Select(item => item.MetricCode.Value)),
                            null,
                            QueryValueProvenance.UserExplicit,
                            1m,
                            null,
                            0)
                    }
                    : [])
                .Concat(governedMetric?.PeriodSelector is null
                    ? []
                    : new[]
                    {
                        new ConversationTaskSlot(
                            QuerySlotType.Period,
                            governedMetric.PeriodSelector.Value.ToString(),
                            null,
                            QueryValueProvenance.UserExplicit,
                            1m,
                            null,
                            0)
                    })
                .ToArray();
        }
        else if (detectedCapability == "symbol_metric_lookup" && interpretation.Metrics.Count > 0)
        {
            validatedFrameSlots = validatedFrameSlots
                .Where(slot => slot.Type is not QuerySlotType.Metric and not QuerySlotType.Metrics and not QuerySlotType.Period)
                .Append(new ResolvedQuerySlot(
                    QuerySlotType.Metric,
                    null,
                    QueryValueProvenance.UserExplicit,
                    0m,
                    QuerySlotValidationState.Invalid,
                    capability,
                    "metric_not_resolved"))
                .ToArray();
            slots = slots.Where(slot => slot.Type is not QuerySlotType.Metric and not QuerySlotType.Metrics and not QuerySlotType.Period).ToArray();
        }
        var hasExplicitUnresolvedEntity = pendingCompanyAction is not null || validatedFrameSlots.Any(slot =>
            (slot.Type is QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols or QuerySlotType.Product or QuerySlotType.Industry or QuerySlotType.IndustryGroup) &&
            slot.ValidationState is QuerySlotValidationState.Ambiguous or QuerySlotValidationState.Invalid or QuerySlotValidationState.Missing);
        ConversationTaskStateTransition? transition;
        if (pendingCompanyAction is not null)
        {
            // First let Feature 120 apply task-switch semantics, then persist the complete
            // Feature-125 pending action and its canonical candidates.
            var switched = await stateService.ResolveFollowUpAsync(scope, capability, slots, Guid.Empty, request.CorrelationId + ":switch", cancellationToken);
            transition = await stateService.RecordPendingAsync(
                scope,
                capability,
                switched.Current?.Slots ?? slots,
                pendingCompanyAction,
                request.CorrelationId + ":pending",
                cancellationToken);
        }
        else
        {
            transition = hasExplicitUnresolvedEntity
                ? null
                : await stateService.ResolveFollowUpAsync(scope, capability, slots, Guid.Empty, request.CorrelationId, cancellationToken);
        }
        var state = transition?.Current ?? active;
        var effectiveSlots = state?.Slots ?? slots;
        var effectiveCapability = detectedCapability ?? state?.ActiveCapability ?? capability;
        var frameSlotsByType = validatedFrameSlots.ToDictionary(slot => slot.Type);
        // A question about a set of companies is never narrowed to the company of an earlier turn.
        var populationQuestion = ProductSemanticIntentRules.AsksForCompanyPopulation(request.OriginalUserMessage ?? request.Message);
        foreach (var slot in effectiveSlots)
        {
            if (populationQuestion && slot.Provenance == QueryValueProvenance.ConversationInferred
                && slot.Type is QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols)
                continue;
            if (frameSlotsByType.TryGetValue(slot.Type, out var current) &&
                current.ValidationState is QuerySlotValidationState.Ambiguous or QuerySlotValidationState.Invalid or QuerySlotValidationState.Unsupported)
                continue;
            // What this turn states explicitly («فروش YTD چقدر بوده؟» → MONTHLY_SALES_YTD) is never replaced by the
            // earlier turn's value; the earlier task only fills what this turn leaves missing (the company here).
            if (current is { ValidationState: QuerySlotValidationState.Valid, Provenance: QueryValueProvenance.UserExplicit } &&
                !string.IsNullOrWhiteSpace(current.Value))
                continue;
            frameSlotsByType[slot.Type] = frameSlotsByType.TryGetValue(slot.Type, out var preserved)
                ? preserved with
                {
                    Value = slot.Value,
                    Provenance = slot.Provenance,
                    Confidence = slot.Confidence,
                    ValidationState = QuerySlotValidationState.Valid,
                    CapabilityCode = effectiveCapability
                }
                : new ResolvedQuerySlot(
                    slot.Type,
                    slot.Value,
                    slot.Provenance,
                    slot.Confidence,
                    QuerySlotValidationState.Valid,
                    effectiveCapability);
        }
        var frame = effectiveCapability is null
            ? null
            : new ValidatedQueryFrame(
                effectiveCapability,
                interpretation.RegistryVersion,
                frameSlotsByType.Values.ToArray(),
                interpretation,
                hybridResult?.LegacyCapability ?? interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                hybridResult?.LegacyConfidence ?? interpretation.CapabilityCandidates.FirstOrDefault()?.Confidence,
                hybridResult?.SemanticStatus ?? "Completed",
                EntityCandidates: EntityFrameFacts.Candidates(entity, frameSlotsByType),
                TypedEntityMention: EntityFrameFacts.TypedMention(entity, frameSlotsByType),
                EntityCorrection: EntityFrameFacts.Correction(entity, frameSlotsByType));
        // BUG-100: a mistyped fund name carries Feature 178's facts: the correction notice, or "did you mean" funds.
        if (frame is not null) frame = FundNameCorrection.ApplyTo(frame, fundRequest);
        var routing = frame is null ? null : rolloutCoordinator.Decide(frame.CapabilityCode, request.ActorId.ToString("N"));
        var modelUnsupported = hybridResult?.ModelProposalUsed == true && hybridResult.SemanticStatus == "Unsupported";
        var unresolvedSlots = validatedFrameSlots.Any(slot => slot.ValidationState is
            QuerySlotValidationState.Missing or QuerySlotValidationState.Ambiguous or
            QuerySlotValidationState.Invalid or QuerySlotValidationState.Unsupported);
        var explicitRollback = routing?.Mode is SemanticRoutingMode.Legacy or SemanticRoutingMode.Rollback;
        var deterministicFallback = hybridResult is { ModelProposalUsed: false } &&
            hybridResult.SemanticStatus is "Timeout" or "ProviderError" or "InvalidStructuredOutput" or "Unavailable";
        var disposition = modelUnsupported ? "Unsupported"
            : unresolvedSlots ? "Clarification"
            : explicitRollback ? "Rollback"
            : deterministicFallback ? "DeterministicFallback"
            : frame is not null ? "SemanticPrimary"
            : "Unsupported";
        var routedRequest = request with
        {
            OriginalUserMessage = request.OriginalUserMessage ?? request.Message,
            SemanticFrame = routing?.ExecuteSemanticRoute == true && !modelUnsupported ? frame : null,
            SemanticShadowFrame = explicitRollback ? frame : null,
            SemanticRoutingDisposition = disposition
        };

        if (canaryTelemetrySink is not null && frame is not null && routing is
            { Mode: SemanticRoutingMode.Canary, ExecuteSemanticRoute: true, InCanaryCohort: true })
        {
            var context = SemanticRoutingTelemetryFactory.FromFrame(
                routedRequest, frame, frame.CapabilityCode, frame.CapabilityCode, routing.Mode);
            var entitySlots = frame.Slots.Where(slot => slot.Type is
                QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols or QuerySlotType.Product).ToArray();
            var entityResolution = entitySlots.Length == 0
                ? "NotApplicable"
                : entitySlots.All(slot => slot.ValidationState == QuerySlotValidationState.Valid)
                    ? "Resolved"
                    : "Failed";
            canaryTelemetrySink.Record(new SemanticRoutingCanarySample(
                routedRequest.CorrelationId,
                SemanticRoutingTelemetryFactory.ActorCohortKeyHash(routedRequest.ActorId.ToString("N")),
                "Canary",
                routing.CohortBucket,
                frame.CapabilityCode,
                routing.Mode,
                true,
                context.QueryHash,
                context.SemanticIntent,
                context.SemanticCandidate,
                context.LegacyCapability,
                context.ArbitrationPreferredCandidate,
                context.ArbitrationReason,
                context.ResolvedEntities,
                frame.CapabilityCode,
                SemanticRoutingDisagreementCategory.AGREE,
                "PENDING",
                entityResolution,
                "Started",
                false,
                false,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                false,
                timeProvider.GetUtcNow()));
        }

        return new(
            routedRequest,
            transition,
            effectiveSlots);
    }

    /// <summary>
    /// Standalone valuation gauge cards (V2): an explicit gauge request while the route is available (flag on and
    /// effective source CyclicalWaves). Otherwise the message keeps today's routing, including Feature 115/148 gauges.
    /// </summary>
    private ValuationGaugeRequest? TryMatchValuationGauges(AiQueryRequest request) =>
        capabilityRegistry is null || capabilityAvailability is null || request.Context?.InsightEventId is not null ||
        !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.ValuationGauges, ValuationGaugeCapability.Code).IsAvailable
            ? null
            : ValuationGaugeIntentRules.TryMatch(request.Message);

    /// <summary>
    /// Option comparison (Feature 168, V2): an explicit option question while OptionAnswers:Enabled is on.
    /// Otherwise the message keeps today's routing.
    /// </summary>
    /// <summary>
    /// A question that names one option contract («ضمخا9021») is about that contract's underlying: the entity resolver
    /// knows companies, not contracts, so the contract is looked up here.
    /// </summary>
    private async Task<OptionComparisonRequest> WithOptionContractAsync(OptionComparisonRequest optionRequest, CancellationToken cancellationToken)
    {
        if (optionRequest.CompanyText is not { } optionText || optionMarket is null || !optionText.Any(char.IsAsciiDigit) ||
            await optionMarket.FindContractAsync(optionText, cancellationToken) is not { } optionContract)
            return optionRequest;
        return optionRequest with
        {
            CompanyText = optionContract.UnderlyingSymbol,
            ContractSymbol = optionContract.ContractSymbol,
            ExpiryDate = optionContract.ExpiryDate,
            ExpiryMonth = null,
            NearestExpiryOnly = false,
            View = optionContract.Side == FinancialCopilot.Application.FinancialData.Options.OptionSide.Put
                ? FinancialCopilot.Application.FinancialData.Options.OptionComparisonView.Put
                : optionRequest.View == FinancialCopilot.Application.FinancialData.Options.OptionComparisonView.Put
                    ? FinancialCopilot.Application.FinancialData.Options.OptionComparisonView.Call
                    : optionRequest.View
        };
    }

    /// <summary>Feature 196: runs the layer for this turn with the active option task as the previous frame.</summary>
    private async Task<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentDecision?> DecideSemanticIntentAsync(
        AiQueryRequest request, ConversationTaskStateScope scope, bool gateMatched, bool handover, CancellationToken cancellationToken)
    {
        if (semanticIntent is null || semanticIntent.Mode == FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentMode.Off ||
            capabilityRegistry is null || request.Context?.InsightEventId is not null || !string.IsNullOrWhiteSpace(request.SuggestedActionId))
            return null;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        var frame = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionDecisionFrame.FromTaskState(
            active?.ActiveCapability,
            active?.FindSlot(QuerySlotType.CompanyOrSymbol)?.Value,
            active?.FindSlot(QuerySlotType.MetricSet)?.Value);
        var turn = new FinancialCopilot.Application.AI.SemanticIntent.IntentTurnContext(
            request.OriginalUserMessage ?? request.Message,
            request.CorrelationId,
            request.TenantId,
            request.ActorId,
            DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime),
            active?.ActiveCapability,
            frame?.Text,
            gateMatched,
            handover,
            scope.ConversationId,
            timeProvider.GetUtcNow());
        // BUG-142: the listed underlyings (both names) let the fixed-rule reading find «وبملت» anywhere in the question when
        // the model reading fails. One read, only for turns the options pack takes.
        if (optionMarket is not null &&
            (handover || FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionDomainDetector.Detect(turn).InDomain))
            turn = turn with { KnownSubjects = await optionMarket.ListUnderlyingNamesAsync(cancellationToken) };
        return await semanticIntent.DecideAsync(turn, cancellationToken);
    }

    /// <summary>
    /// Feature 196: the request of the plan's primary step when it can run now (its switch on, its subject listed); null
    /// keeps today's route. A fixed rule that already matched the same answer keeps its own request (its fields win).
    /// Only the primary step runs in slice 1; the rest stay in the plan and the log (slice 2 renders them).
    /// </summary>
    private async Task<(OptionAnalyticsRequest? Analytics, OptionComparisonRequest? Comparison)?> RouteSemanticIntentAsync(
        FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentDecision decision,
        OptionAnalyticsRequest? gateAnalytics,
        OptionComparisonRequest? gateComparison,
        CancellationToken cancellationToken)
    {
        if (decision.Analysis?.Plan.PrimaryStep is not
            {
                Status: FinancialCopilot.Application.AI.SemanticIntent.IntentStepStatus.Execute,
                Payload: FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionStepPayload payload,
                CapabilityCode: { } code
            } || capabilityRegistry?.Find(code) is not { } definition || capabilityAvailability is null ||
            !capabilityAvailability.EvaluateForV2(definition.ExecutionRoute, code).IsAvailable)
            return null;
        if (gateAnalytics?.CapabilityCode == code || gateComparison is not null && code == OptionComparisonCapability.Code)
            return (gateAnalytics, gateComparison);
        if (payload.Comparison is { } comparison)
            return (null, comparison);
        if (payload.Analytics is not { } analytics || optionMarket is null)
            return null;
        switch (analytics.Kind)
        {
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.ContractAnalysis:
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Scenario:
                return await WithListedContractAsync(analytics, analytics.SubjectText, cancellationToken) is { } listed ? (listed, null) : null;
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Selection when analytics.SubjectText.Length == 0:
                // BUG-142: no symbol yet; the selection answer asks for it and keeps the rest.
                return (analytics, null);
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Volatility:
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Selection:
                return await HasListedOptionsAsync(analytics.SubjectText, cancellationToken) ? (analytics, null) : null;
            case FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Screen:
                return analytics.SubjectText.Length == 0 || await HasListedOptionsAsync(analytics.SubjectText, cancellationToken)
                    ? (analytics, null)
                    : null;
            default:
                return (analytics, null);
        }
    }

    private OptionComparisonRequest? TryMatchOptionComparison(AiQueryRequest request) =>
        capabilityRegistry is null || capabilityAvailability is null || request.Context?.InsightEventId is not null ||
        !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.OptionComparison, OptionComparisonCapability.Code).IsAvailable
            ? null
            : OptionComparisonIntentRules.TryMatch(request.Message);

    /// <summary>
    /// Option analytics (Feature 170, V2), each capability behind its own switch. A contract question needs a listed,
    /// unexpired contract; a volatility question needs an underlying with listed options; a short follow-up uses the
    /// contract or underlying of the active option task. Anything else keeps today's routing.
    /// </summary>
    private async Task<OptionAnalyticsRequest?> TryMatchOptionAnalyticsAsync(
        AiQueryRequest request, ConversationTaskStateScope scope, CancellationToken cancellationToken)
    {
        if (capabilityRegistry is null || capabilityAvailability is null || optionMarket is null ||
            request.Context?.InsightEventId is not null)
            return null;
        var contractOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionContractAnalysis, OptionAnalyticsCapability.ContractAnalysisCode).IsAvailable;
        var volatilityOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionVolatility, OptionAnalyticsCapability.VolatilityCode).IsAvailable;
        var scenarioOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionScenario, OptionAnalyticsCapability.ScenarioCode).IsAvailable;
        var screenOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionScreen, OptionAnalyticsCapability.ScreenCode).IsAvailable;
        var underlyingsOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionUnderlyings, OptionAnalyticsCapability.UnderlyingsCode).IsAvailable;
        var hedgeOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionHedge, OptionAnalyticsCapability.HedgeCode).IsAvailable;
        var selectionOn = capabilityAvailability.EvaluateForV2(
            CapabilityExecutionRoutes.OptionSelection, OptionAnalyticsCapability.SelectionCode).IsAvailable;
        if (!contractOn && !volatilityOn && !scenarioOn && !screenOn && !underlyingsOn && !hedgeOn && !selectionOn)
            return null;

        // Feature 188 part B: «پوشش ریسک شستا»، «۱۰۰ هزار سهم فملی دارم؛ با اختیار فروش جلوی ضرر را بگیرم». Before every
        // other option wording, so «اختیار فروش X» with a hedge word never reaches Feature 168. A hedge word routes even a
        // symbol without options (its answer says so); the weaker form needs an underlying with listed options.
        if (hedgeOn && OptionHedgeIntentRules.TryMatch(request.Message) is { } hedge &&
            (hedge.Strong || hedge.SymbolText.Length == 0 || await HasListedOptionsAsync(hedge.SymbolText, cancellationToken)))
            return OptionHedgeIntentRules.ToRequest(hedge.SymbolText, hedge.Spec);
        if (hedgeOn && await TryMatchHedgeFollowUpAsync(request, scope, cancellationToken) is { } hedgeFollowUp)
            return hedgeFollowUp;
        if (selectionOn && await TryMatchSelectionSymbolAnswerAsync(request, scope, cancellationToken) is { } selectionAnswer)
            return selectionAnswer;

        // Feature 171: scenario wording («سود و زیان ضمخا9021 در سررسید») is tried before the analysis wordings.
        if (scenarioOn && OptionScenarioIntentRules.TryMatch(request.Message) is { } scenario &&
            await WithListedContractAsync(scenario, scenario.SubjectText, cancellationToken) is { } listedScenario)
            return listedScenario;

        // Feature 172: a screen carries a filter, an order or a screen word and names no contract, so it is tried
        // before the analysis and Feature 168 wordings. A named underlying must have listed options; otherwise the
        // message keeps today's routing.
        if (screenOn && OptionScreenIntentRules.TryMatch(request.Message) is { } screen &&
            (screen.SubjectText.Length == 0 || await HasListedOptionsAsync(screen.SubjectText, cancellationToken)))
            return screen;

        // Feature 188 part A: «نمادهای دارای اختیار فروش»، «آیا شگل اختیار فروش دارد؟». Before the analysis and Feature 168
        // wordings; a named symbol without options gets the no-options sentence (AC-A02), so it is not checked here.
        if (underlyingsOn && OptionUnderlyingsIntentRules.TryMatch(request.Message) is { } underlyingsMatch)
            return OptionUnderlyingsIntentRules.ToRequest(underlyingsMatch);

        if (OptionAnalyticsIntentRules.TryMatch(request.Message) is { } direct)
        {
            if (direct.Kind == FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.ContractAnalysis)
                return contractOn ? await WithListedContractAsync(direct, direct.SubjectText, cancellationToken) : null;
            return volatilityOn && await HasListedOptionsAsync(direct.SubjectText, cancellationToken) ? direct : null;
        }

        if (OptionAnalyticsIntentRules.TryMatchFollowUp(request.Message) is not { } followUp)
            return scenarioOn ? await TryMatchScenarioFollowUpAsync(request, scope, cancellationToken) : null;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active is null || !(OptionAnalyticsCapability.IsAnalyticsCode(active.ActiveCapability) ||
                                active.ActiveCapability == OptionComparisonCapability.Code))
            return null;

        var underlying = active.FindSlot(QuerySlotType.CompanyOrSymbol)?.Value;
        var (quantity, contract) = OptionAnalyticsRequest.ParseSlot(active.FindSlot(QuerySlotType.MetricSet)?.Value);
        var wantsContract = followUp == OptionAnalyticsFollowUp.ContractFigure ||
                            followUp == OptionAnalyticsFollowUp.ImpliedVolatility && contract is not null;
        if (wantsContract)
            return contractOn && contract is not null
                ? await WithListedContractAsync(
                    new OptionAnalyticsRequest(FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.ContractAnalysis, contract, quantity),
                    contract,
                    cancellationToken)
                : null;
        return volatilityOn && !string.IsNullOrWhiteSpace(underlying)
            ? new OptionAnalyticsRequest(FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Volatility, underlying)
            : null;
    }

    /// <summary>
    /// Feature 171: a scenario follow-up («اگر ۲۰ روز بگذرد؟»، «در سررسید؟») after a contract-analysis or scenario
    /// answer, on the contract of the active task. The position (stance, entry price) of an earlier scenario is kept.
    /// </summary>
    private async Task<OptionAnalyticsRequest?> TryMatchScenarioFollowUpAsync(
        AiQueryRequest request, ConversationTaskStateScope scope, CancellationToken cancellationToken)
    {
        if (OptionScenarioIntentRules.TryMatchFollowUp(request.Message) is not { } followUp)
            return null;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active is null || active.ActiveCapability is not (OptionAnalyticsCapability.ContractAnalysisCode or OptionAnalyticsCapability.ScenarioCode))
            return null;
        var slot = active.FindSlot(QuerySlotType.MetricSet)?.Value;
        var (quantity, contract) = OptionAnalyticsRequest.ParseSlot(slot);
        if (contract is null)
            return null;
        var earlier = active.ActiveCapability == OptionAnalyticsCapability.ScenarioCode ? OptionScenarioSpec.Parse(slot) : OptionScenarioSpec.Default;
        return await WithListedContractAsync(
            new OptionAnalyticsRequest(
                FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Scenario,
                contract,
                followUp.Quantity ?? quantity,
                null,
                earlier.FollowedBy(followUp.Spec)),
            contract,
            cancellationToken);
    }

    /// <summary>
    /// Feature 188 part B: a follow-up to a hedge answer or question («۱۰۰ هزار سهم»، «با بودجهٔ ۵ میلیون تومان»، «فقط
    /// سررسید اسفند»، «تومان»), applied to the inputs kept in the task state.
    /// </summary>
    private async Task<OptionAnalyticsRequest?> TryMatchHedgeFollowUpAsync(
        AiQueryRequest request, ConversationTaskStateScope scope, CancellationToken cancellationToken)
    {
        var followUp = OptionHedgeIntentRules.TryMatchFollowUp(request.Message);
        var symbolAnswer = followUp is null ? OptionHedgeIntentRules.TryMatchSymbolAnswer(request.Message) : null;
        if (followUp is null && symbolAnswer is null)
            return null;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.ActiveCapability != OptionAnalyticsCapability.HedgeCode)
            return null;
        var underlying = active.FindSlot(QuerySlotType.CompanyOrSymbol)?.Value;
        var earlier = OptionHedgeSpec.Parse(active.FindSlot(QuerySlotType.MetricSet)?.Value);
        if (string.IsNullOrWhiteSpace(underlying))
        {
            // BUG-131: the symbol answers a hedge question asked without one; the earlier holding and targets are kept.
            return symbolAnswer is { } answer && earlier.HasHolding
                ? OptionHedgeIntentRules.ToRequest(answer.SymbolText, earlier.FollowedBy(answer.Spec))
                : null;
        }

        followUp ??= OptionHedgeIntentRules.TryMatchFollowUpNaming(request.Message, underlying);
        return followUp is null ? null : OptionHedgeIntentRules.ToRequest(underlying, earlier.FollowedBy(followUp));
    }

    /// <summary>
    /// BUG-142: the bare symbol («وبملت») answering a selection question that was asked without one; the kept selection
    /// (capital, months, move, shares) runs for it. Another wording or a symbol without listed options keeps today's route.
    /// </summary>
    private async Task<OptionAnalyticsRequest?> TryMatchSelectionSymbolAnswerAsync(
        AiQueryRequest request, ConversationTaskStateScope scope, CancellationToken cancellationToken)
    {
        if (OptionHedgeIntentRules.TryMatchSymbolAnswer(request.Message) is not { } answer || !answer.Spec.IsEmpty)
            return null;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.ActiveCapability != OptionAnalyticsCapability.SelectionCode ||
            !string.IsNullOrWhiteSpace(active.FindSlot(QuerySlotType.CompanyOrSymbol)?.Value) ||
            active.FindSlot(QuerySlotType.MetricSet)?.Value is not { Length: > 0 } slot ||
            !await HasListedOptionsAsync(answer.SymbolText, cancellationToken))
            return null;
        return new OptionAnalyticsRequest(
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Selection,
            answer.SymbolText,
            Selection: OptionSelectionSpec.Parse(slot));
    }

    /// <summary>The request about a listed, unexpired contract, with its underlying as the subject; null otherwise.</summary>
    private async Task<OptionAnalyticsRequest?> WithListedContractAsync(
        OptionAnalyticsRequest request, string contractText, CancellationToken cancellationToken) =>
        await optionMarket!.FindContractAsync(contractText, cancellationToken) is { } contract
            ? request with { SubjectText = contract.UnderlyingSymbol, ContractSymbol = contract.ContractSymbol }
            : null;

    private async Task<bool> HasListedOptionsAsync(string subject, CancellationToken cancellationToken)
    {
        // BUG-140: by either name; many underlyings carry a Latin TSE symbol («BMLT» for «وبملت»).
        return await optionMarket!.IsListedUnderlyingAsync(subject, cancellationToken);
    }

    private QueryInterpretation? TryInterpretPeerComparison(AiQueryRequest request)
    {
        const string capability = ChatCapabilityAvailability.PeerComparisonCapabilityCode;
        if (!PeerComparisonIntentRules.ShouldRouteEarly(request, capabilityAvailability))
            return null;

        var interpretation = interpreter.Interpret(request.Message);
        var evidence = new InterpretationEvidence(capability, "explicit-peer-comparison", QueryValueProvenance.UserExplicit);
        return interpretation with
        {
            CapabilityCandidates = [new(capability, interpretation.RegistryVersion, 1m, [evidence])],
            Confidence = 1m,
            ConfidenceBand = InterpretationConfidenceBand.High,
            Evidence = [.. interpretation.Evidence, evidence]
        };
    }

    /// <summary>
    /// Feature 212: a message that is only two to six eligible tickers (after an optional «نماد»/«سهم»), unless it
    /// answers a pending question. Returns the metricSet value (tickers in typed order) or null. No model call.
    /// </summary>
    private async Task<string?> TryMatchSymbolComparisonAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (symbolSnapshotOptions is not { Enabled: true, ComparisonEnabled: true } || eligibleSymbolResolver is null ||
            capabilityRegistry is null || request.Context?.InsightEventId is not null ||
            capabilityRegistry.Find(SymbolComparisonCapability.Code) is not { Enabled: true } ||
            capabilityAvailability?.Evaluate(CapabilityExecutionRoutes.SymbolComparison).IsAvailable == false)
            return null;

        if (SymbolComparisonIntentRules.Words(request.Message) is not { } words)
            return null;

        var symbols = await SymbolComparisonIntentRules.SplitAsync(
            words,
            (key, token) => eligibleSymbolResolver.ResolveAsync(key, token),
            symbol => SymbolSnapshotIntentRules.CompactKey(symbol.Symbol),
            cancellationToken);
        if (symbols is not { Count: >= 2 })
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        return active?.PendingAction is not null
            ? null
            : SymbolComparisonIntentRules.SlotValue(symbols.Select(symbol => symbol.Symbol));
    }

    /// <summary>Feature 156: a message that is only an eligible ticker, unless it answers a pending question.</summary>
    private async Task<QueryInterpretation?> TryInterpretSymbolSnapshotAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (symbolSnapshotOptions?.Enabled != true || eligibleSymbolResolver is null || capabilityRegistry is null ||
            request.Context?.InsightEventId is not null)
            return null;

        var key = SymbolSnapshotIntentRules.ExtractCompactKey(request.Message);
        if (key is null)
            return null;

        var eligible = await eligibleSymbolResolver.ResolveAsync(key, cancellationToken);
        if (eligible is null)
            return null;

        // Feature 178 change «bare-symbol-typo» (BUG-089): a symbol that answers the card's own "did you mean" opens
        // the card; any other pending question keeps the symbol for itself.
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        return active?.PendingAction is not null &&
               !string.Equals(active.ActiveCapability, SymbolSnapshotCapability.Code, StringComparison.Ordinal)
            ? null
            : SymbolSnapshotIntentRules.BuildInterpretation(request.Message, eligible.Symbol, capabilityRegistry.Version);
    }

    /// <summary>
    /// Feature 178 change «bare-symbol-typo» (BUG-088): a message that is one mistyped word close to a ticker that has
    /// a card. The typed word is the mention, so the entity resolver applies slice 1's correction rule: one clear slip
    /// is corrected (with the notice), anything less certain asks "did you mean". No model call is made.
    /// </summary>
    private async Task<QueryInterpretation?> TryInterpretMistypedSymbolSnapshotAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        SymbolCatalogSnapshot? snapshot,
        CanonicalEntityResolutionOptions options,
        CancellationToken cancellationToken)
    {
        if (snapshot is null || symbolSnapshotOptions?.Enabled != true || eligibleSymbolResolver is null ||
            capabilityRegistry is null || request.Context?.InsightEventId is not null)
            return null;

        var typed = SymbolSnapshotIntentRules.ExtractSingleWord(request.Message) is { } word
            ? SymbolCatalogSnapshot.NormalizeIdentity(word)
            : null;
        if (typed is null || typed.Length < SymbolCorrectionPolicy.MinimumTypedLength ||
            PersianRequestWords.Contains(typed) || DeterministicCapabilityInterpreter.IsNonEntityWord(typed) ||
            SymbolCatalogMatcher.MatchKnown(snapshot, typed, options, _scope.IsActive) is not null)
            return null;

        var decision = SymbolCorrectionPolicy.Evaluate(snapshot, typed, options.AutoCorrectEnabled);
        var closeToACard = decision.Decision switch
        {
            SymbolCorrectionDecision.Accept => await HasCardAsync(decision.AcceptedSymbol!, cancellationToken),
            SymbolCorrectionDecision.Ask => await HasCardWithinOneEditAsync(snapshot, typed, cancellationToken),
            _ => false
        };
        if (!closeToACard)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        return active?.PendingAction is not null
            ? null
            : SymbolSnapshotIntentRules.BuildInterpretation(request.Message, typed, capabilityRegistry.Version);
    }

    private async Task<bool> HasCardAsync(string symbol, CancellationToken cancellationToken) =>
        await eligibleSymbolResolver!.ResolveAsync(SymbolSnapshotIntentRules.CompactKey(symbol), cancellationToken) is not null;

    /// <summary>An unclear typo asks only when a ticker with a card is one edit away, so ordinary words keep their route.</summary>
    private async Task<bool> HasCardWithinOneEditAsync(SymbolCatalogSnapshot snapshot, string typed, CancellationToken cancellationToken)
    {
        foreach (var symbol in snapshot.TradingSymbols)
        {
            if (Math.Abs(symbol.Normalized.Length - typed.Length) <= 1 &&
                SymbolSimilarity.EditDistance(typed, symbol.Normalized) <= 1 &&
                await HasCardAsync(symbol.Normalized, cancellationToken))
                return true;
        }

        return false;
    }

    /// <summary>Feature 178 change «bare-symbol-typo»: the card's "did you mean" offers only tickers that have a card.</summary>
    private async Task<EntityResolutionResult> KeepCardCandidatesAsync(
        EntityResolutionResult.Ambiguous typo,
        CancellationToken cancellationToken)
    {
        var candidates = new List<EntityResolutionCandidate>();
        foreach (var candidate in typo.Candidates)
            if (await HasCardAsync(candidate.Entity.DisplaySymbol, cancellationToken))
                candidates.Add(candidate);

        return candidates.Count > 0
            ? typo with { Candidates = candidates }
            : new EntityResolutionResult.NotFound(typo.TypedMention!);
    }

    /// <summary>
    /// Feature 178 slice 2 (requirement 7): the question was not understood (no capability) or names a company the
    /// catalog does not know and has no close symbol for. Never during a pending question, on a button reply, after an
    /// early matcher recognized the question, or when the model could not be asked on the first try.
    /// </summary>
    /// <returns>
    /// The reason the second attempt runs (<see cref="SecondAttemptReasons"/>), or null when it does not: no capability
    /// was detected or its share was not found (Feature 178), or the detected capability needs a share and the question
    /// names none (Feature 189 requirement 6).
    /// </returns>
    private string? SecondAttemptReason(
        AiQueryRequest request,
        QueryInterpretation? earlyInterpretation,
        HybridInterpretationResult? hybridResult,
        string? capability,
        EntityResolutionResult entity,
        ConversationTaskState? active,
        QueryInterpretation interpretation,
        SymbolGrounding? grounding)
    {
        if (questionRewriteProvider is null ||
            understandingOptions is not { SecondAttemptEnabled: true } ||
            request.QuestionRewrite is not null ||
            !string.IsNullOrWhiteSpace(request.SuggestedActionId) ||
            request.Context?.InsightEventId is not null ||
            active?.PendingAction is not null ||
            hybridResult is { ModelProposalUsed: false, SemanticStatus: "Timeout" or "ProviderError" or "InvalidStructuredOutput" or "Unavailable" } &&
            !IsTruncatedAnswer(hybridResult))
            return null;
        // BUG-145: a fixed rule answered the shape of the question, but the words it kept as the share are no share
        // («اطلس نداره»). One rewrite may name it; it is kept only when the rewritten question names a known company.
        if (earlyInterpretation is not null)
            return entity is EntityResolutionResult.NotFound ? SecondAttemptReasons.FixedRuleShareNotFound : null;
        if (capability is null || entity is EntityResolutionResult.NotFound)
            return SecondAttemptReasons.NotUnderstood;
        if (capability == ScreenerCapabilityCode)
            return SecondAttemptReasons.Screener;
        if (entity is EntityResolutionResult.Missing &&
            capabilityRegistry?.Find(capability)?.RequiredSlots.Any(slot => slot.Name == "symbol") == true)
            return SecondAttemptReasons.MissingShare;
        // BUG-117: the first reading would end in a question back to the user (a required input missing, or a word
        // read as a mistyped share) and the message names no exact share. The rewrite is kept only when a gate-routed
        // answer takes it, so a real typo or a real "which share?" is unchanged.
        if (grounding?.HasExactCompany == true)
            return null;
        try
        {
            return slotValidator.Validate(capability, interpretation, entity, null).Slots.Any(slot =>
                    slot.ValidationState is QuerySlotValidationState.Missing or QuerySlotValidationState.Ambiguous)
                ? SecondAttemptReasons.NeedsInput
                : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// BUG-124: the model answered but its answer was cut off at the output-token limit. The model is reachable, so the
    /// one short rewrite call is still worth making; screener and needs-input rewrites are kept only when a rewrite target
    /// takes them, so a question that the deterministic reading answers is unchanged.
    /// </summary>
    private static bool IsTruncatedAnswer(HybridInterpretationResult hybridResult) =>
        hybridResult is { SemanticStatus: "InvalidStructuredOutput", ProviderFailureCode: "ModelOutputTruncated" };

    /// <summary>Feature 189: the stock screener reads any «کدام سهام …» question, so a paraphrase of a gate-routed answer lands there.</summary>
    private const string ScreenerCapabilityCode = "stock_screening";

    /// <summary>Feature 189 requirement 3: rewrite targets whose answer is available now (switches on).</summary>
    private IReadOnlyCollection<string> OfferedRewriteTargets()
    {
        if (capabilityRegistry is null || capabilityAvailability is null)
            return [];
        return capabilityRegistry.GetRewriteTargets()
            .Where(definition => capabilityAvailability.EvaluateForV2(definition.ExecutionRoute, definition.Code).IsAvailable)
            .Select(definition => definition.Code)
            .ToArray();
    }

    /// <summary>One rewrite call within its time limit, validated (requirement 8). No retry.</summary>
    private async Task<(QuestionRewrite? Rewrite, string Outcome)> TryRewriteQuestionAsync(
        AiQueryRequest request,
        SymbolPromptFacts? facts,
        SymbolCatalogSnapshot snapshot,
        CanonicalEntityResolutionOptions resolutionOptions,
        IReadOnlyCollection<string> offeredTargets,
        CancellationToken cancellationToken)
    {
        var options = understandingOptions!;
        QuestionRewriteProposal? proposal;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(options.RewriteTimeoutMilliseconds);
            try
            {
                proposal = await questionRewriteProvider!.RewriteAsync(
                    new QuestionRewriteRequest(request.Message, request.TenantId, request.CorrelationId, facts, offeredTargets), timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, SecondAttemptOutcomes.TimedOut);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return (null, SecondAttemptOutcomes.ProviderError);
            }
        }

        if (proposal is null)
            return (null, SecondAttemptOutcomes.NoProposal);
        var rejected = QuestionRewriteValidator.Reject(
            request.Message, proposal, facts, snapshot, resolutionOptions, _scope.IsActive, options.RewriteMinimumConfidence);
        return rejected is null
            ? (new QuestionRewrite(request.OriginalUserMessage ?? request.Message, proposal.RewrittenQuestion.Trim()), SecondAttemptOutcomes.Rewritten)
            : (null, SecondAttemptOutcomes.Discarded(rejected));
    }

    /// <summary>
    /// The company of a topic question: an exact ticker first; otherwise the deterministic interpreter's mention in the
    /// message without its topic words (Noavaran rows often carry the symbol in TseSymbol/CompanySymbol, not Ticker).
    /// </summary>
    private async Task<EntityResolutionResult> ResolveTopicCompanyAsync(string message, CancellationToken cancellationToken)
    {
        var exact = await entityResolver.ResolveExactTickerFromTextAsync(message, cancellationToken);
        if (exact is not EntityResolutionResult.Missing)
            return exact;

        var remaining = UnavailableTopicCatalog.WithoutTopicWords(message);
        return remaining.Length == 0
            ? exact
            : await entityResolver.ResolveFromInterpretationAsync(interpreter.Interpret(remaining), cancellationToken);
    }

    /// <summary>
    /// BUG-020 (owner, 2026-11-11; V2, NoavaranAmin base provider): while comprehensive analysis is available, a
    /// technical-analysis question («تکنیکال X», «پیوت X», «تحلیل تکنیکال X») about one exact ticker goes to comprehensive
    /// analysis with the technical topic, through the normal frame path. Without an exact ticker, or while comprehensive
    /// analysis is unavailable, the unavailable-topic refusal below still answers. Never during a pending question.
    /// </summary>
    private async Task<QueryInterpretation?> TryInterpretTechnicalAnalysisAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (await TryInterpretTechnicalScreenAsync(request, scope, cancellationToken) is { } screen)
            return screen;

        if (await TryInterpretTechnicalRadarAsync(request, scope, cancellationToken) is { } radar)
            return radar;

        if (await TryInterpretTechnicalOverviewAsync(request, scope, cancellationToken) is { } overview)
            return overview;

        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            capabilityAvailability.Provider != FinancialDataChatProvider.NoavaranAmin ||
            request.Context?.InsightEventId is not null)
            return null;

        // BUG-022: «تحلیل X» / «تحلیل جامع X» / «تحلیل بنیادی X» (only analysis words and one company) are routed here
        // too, so the model cannot send them elsewhere. Anything else in the message keeps today's routing.
        // A valuation or advice word («تحلیل ارزش ذاتی X») is not a plain analysis request: C3 / OQ-072 keep its route.
        var topic = UnavailableTopicCatalog.Match(request.Message);
        var technical = topic?.ReasonCode == UnavailableTopicCatalog.TechnicalAnalysisReasonCode;
        var analysisCompanyText = topic is null ? UnavailableTopicCatalog.AnalysisRequestCompanyText(request.Message) : null;
        if (!technical && analysisCompanyText is null ||
            !capabilityAvailability.Evaluate(CapabilityExecutionRoutes.ComprehensiveAnalysis).IsAvailable)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.PendingAction is not null)
            return null;

        EntityResolutionResult entity;
        try
        {
            entity = technical
                ? await ResolveTopicCompanyAsync(request.Message, cancellationToken)
                : await entityResolver.ResolveMentionAsync(analysisCompanyText!, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }

        if (entity is not EntityResolutionResult.Resolved resolved)
            return null;
        return technical
            ? UnavailableTopicCatalog.BuildTechnicalAnalysisInterpretation(request.Message, resolved.Entity.DisplaySymbol, capabilityRegistry.Version)
            : UnavailableTopicCatalog.BuildAnalysisRequestInterpretation(request.Message, resolved.Entity.DisplaySymbol, capabilityRegistry.Version);
    }

    /// <summary>
    /// Feature 199 phase 1 D4 (OQ-479, V2): while <c>TechnicalAnalysis:OverviewEnabled</c> is on, a technical-analysis
    /// question («تحلیل/وضعیت تکنیکال X», «تکنیکال X», «پیوت X») about one resolved symbol answers with the overview card,
    /// for every base provider, before comprehensive analysis (BUG-020) and the unavailable-topic reply. Off, or without
    /// exactly one symbol, or during a pending question, nothing changes.
    /// </summary>
    /// <summary>
    /// Feature 199 phase 1 G2: while <c>TechnicalAnalysis:ScreenerEnabled</c> is on, a fixed technical screen phrasing
    /// («سهم‌های با RSI زیر ۳۰», «نمادهایی که امروز تقاطع طلایی داشته‌اند») answers with a list from stored snapshots, before
    /// the overview and the unavailable-topic reply. Off, or during a pending question, nothing changes.
    /// </summary>
    private async Task<QueryInterpretation?> TryInterpretTechnicalScreenAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            !TechnicalScreenGate.Matches(request, chatScreener?.ExpressionsEnabled == true) ||
            !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.TechnicalScreen, TechnicalScreenCapability.Code).IsAvailable)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        return BlocksMarketScreen(active?.PendingAction)
            ? null
            : TechnicalScreenCapability.BuildInterpretation(request.Message, capabilityRegistry.Version);
    }

    /// <summary>Feature 199 phase 1 H: «رادار تکنیکال بازار» while <c>TechnicalAnalysis:RadarEnabled</c> is on.</summary>
    private async Task<QueryInterpretation?> TryInterpretTechnicalRadarAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            request.Context?.InsightEventId is not null || !TechnicalRadarIntentRules.Matches(request.Message) ||
            !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.TechnicalRadar, TechnicalRadarCapability.Code).IsAvailable)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        return BlocksMarketScreen(active?.PendingAction)
            ? null
            : TechnicalRadarCapability.BuildInterpretation(request.Message, capabilityRegistry.Version);
    }

    /// <summary>
    /// BUG-159: a market screen or radar question names no company, so it cannot answer a pending "which company?"
    /// question; it starts a new task instead of falling to the guide answer. Any other pending question still wins.
    /// </summary>
    private static bool BlocksMarketScreen(PendingDialogueAction? pending) =>
        pending is not null && pending.ExpectedSlot != QuerySlotType.CompanyOrSymbol;

    private async Task<QueryInterpretation?> TryInterpretTechnicalOverviewAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            request.Context?.InsightEventId is not null ||
            (BaseChartIntent.Parse(request.Message) is null &&
             UnavailableTopicCatalog.Match(request.Message)?.ReasonCode != UnavailableTopicCatalog.TechnicalAnalysisReasonCode) ||
            !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.TechnicalOverview, TechnicalOverviewCapability.Code).IsAvailable)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.PendingAction is not null)
            return null;

        EntityResolutionResult entity;
        try
        {
            entity = BaseChartIntent.Parse(request.Message) is { } chart
                ? await entityResolver.ResolveMentionAsync(chart.Symbol, cancellationToken)
                : await ResolveTopicCompanyAsync(request.Message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }

        return entity is EntityResolutionResult.Resolved resolved
            ? TechnicalOverviewCapability.BuildInterpretation(request.Message, resolved.Entity.DisplaySymbol, capabilityRegistry.Version)
            : null;
    }

    /// <summary>
    /// Feature 199 change "index gauges" (task 4): a technical question about a market index («تحلیل تکنیکال شاخص کل»,
    /// «وضعیت تکنیکال شاخص هم وزن», «تکنیکال شاخص خودرو») answers with the overview card of that index. The index name
    /// travels in the symbol slot with no company entity; the executor reads it back with the same rule. Only while the
    /// overview and <c>TechnicalAnalysis:IndexOverviewEnabled</c> are on, never during a pending question.
    /// </summary>
    private async Task<ConversationDialogueGateResult?> TryPrepareTechnicalIndexOverviewAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            request.Context?.InsightEventId is not null || !capabilityAvailability.TechnicalIndexOverviewEnabled ||
            UnavailableTopicCatalog.Match(request.Message)?.ReasonCode != UnavailableTopicCatalog.TechnicalAnalysisReasonCode ||
            TechnicalIndexIntentRules.Match(request.Message) is not { } index ||
            !capabilityAvailability.EvaluateForV2(CapabilityExecutionRoutes.TechnicalOverview, TechnicalOverviewCapability.Code).IsAvailable)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.PendingAction is not null)
            return null;

        var interpretation = TechnicalOverviewCapability.BuildInterpretation(request.Message, index.Text, capabilityRegistry.Version);
        eventSink?.Record(new SemanticDialogueEvent(
            SemanticEventName.InterpretationCompleted,
            request.CorrelationId,
            TechnicalOverviewCapability.Code,
            interpretation.RegistryVersion,
            "technical-index-overview",
            request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
            timeProvider.GetUtcNow()));
        var frame = new ValidatedQueryFrame(
            TechnicalOverviewCapability.Code,
            interpretation.RegistryVersion,
            [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, index.Text, QueryValueProvenance.UserExplicit, 1m,
                QuerySlotValidationState.Valid, TechnicalOverviewCapability.Code)],
            interpretation,
            TechnicalOverviewCapability.Code,
            interpretation.Confidence);
        return new ConversationDialogueGateResult(
            request with
            {
                OriginalUserMessage = request.OriginalUserMessage ?? request.Message,
                SemanticFrame = frame,
                SemanticShadowFrame = null,
                SemanticRoutingDisposition = "SemanticPrimary"
            },
            null,
            []);
    }

    /// <summary>
    /// Feature 150 change «unavailable-capability-refusals-and-answer-correctness» (V2 only, NoavaranAmin base provider):
    /// a technical-analysis, valuation, or advice question gets a fixed refusal before any model call, instead of an
    /// unrelated capability. It never answers a pending question and never writes task state.
    /// <list type="bullet">
    /// <item>Off when the base provider is CyclicalWaves: that mode answers the equilibrium range itself (OQ-068).</item>
    /// <item>Gate B C1–C3 / OQ-072: when the deterministic interpreter would pick comprehensive analysis and that
    /// capability is available (for example «تحلیل تکنیکال فولاد» with the CyclicalWaves analysis source), today's route stays.</item>
    /// <item>The company slot is filled only for one exact ticker; otherwise it stays empty and nothing is asked.</item>
    /// <item>Rollout mode Legacy or Rollback for <c>unavailable_topic</c> turns the rule off.</item>
    /// </list>
    /// </summary>
    private async Task<ConversationDialogueGateResult?> TryPrepareUnavailableTopicAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || capabilityAvailability is null ||
            capabilityAvailability.Provider != FinancialDataChatProvider.NoavaranAmin ||
            request.Context?.InsightEventId is not null)
            return null;

        var topic = UnavailableTopicCatalog.Match(request.Message);
        if (topic is null)
            return null;

        if (interpreter.Interpret(request.Message).CapabilityCandidates.FirstOrDefault()?.CapabilityCode ==
                CapabilityExecutionRoutes.ComprehensiveAnalysis &&
            capabilityAvailability.Evaluate(CapabilityExecutionRoutes.ComprehensiveAnalysis).IsAvailable)
            return null;

        if (!rolloutCoordinator.Decide(UnavailableTopicCapability.Code, request.ActorId.ToString("N")).ExecuteSemanticRoute)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.PendingAction is not null)
            return null;

        var interpretation = UnavailableTopicCatalog.BuildInterpretation(request.Message, topic, capabilityRegistry.Version);
        EntityResolutionResult entity;
        try
        {
            entity = await ResolveTopicCompanyAsync(request.Message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The refusal does not depend on the company; without it the follow-ups show the catalog example.
            entity = new EntityResolutionResult.Missing("CompanyOrSymbol");
        }

        ResolvedQuerySlot[] slots = entity is EntityResolutionResult.Resolved resolved
            ? [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, resolved.Entity.DisplaySymbol, QueryValueProvenance.UserExplicit,
                resolved.Evidence.Confidence, QuerySlotValidationState.Valid, UnavailableTopicCapability.Code, CanonicalEntity: resolved.Entity)]
            : [];
        eventSink?.Record(new SemanticDialogueEvent(
            SemanticEventName.InterpretationCompleted,
            request.CorrelationId,
            UnavailableTopicCapability.Code,
            interpretation.RegistryVersion,
            topic.ReasonCode,
            request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
            timeProvider.GetUtcNow()));
        var frame = new ValidatedQueryFrame(
            UnavailableTopicCapability.Code,
            interpretation.RegistryVersion,
            slots,
            interpretation,
            UnavailableTopicCapability.Code,
            interpretation.Confidence);
        return new ConversationDialogueGateResult(
            request with
            {
                OriginalUserMessage = request.OriginalUserMessage ?? request.Message,
                SemanticFrame = frame,
                SemanticShadowFrame = null,
                SemanticRoutingDisposition = "SemanticPrimary"
            },
            null,
            []);
    }

    /// <summary>
    /// Feature 121 change (V2 only): a whole-message greeting or help question. It never answers a pending question
    /// and never writes conversation task state, so the next turn can still use the earlier company and metric.
    /// </summary>
    private async Task<ConversationDialogueGateResult?> TryPrepareAssistantHelpAsync(
        AiQueryRequest request,
        ConversationTaskStateScope scope,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capabilityRegistry is null || request.Context?.InsightEventId is not null ||
            !AssistantHelpIntentRules.IsMatch(request.Message))
            return null;

        if (!rolloutCoordinator.Decide(AssistantHelpCapability.Code, request.ActorId.ToString("N")).ExecuteSemanticRoute)
            return null;

        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        if (active?.PendingAction is not null)
            return null;

        var interpretation = AssistantHelpIntentRules.BuildInterpretation(request.Message, capabilityRegistry.Version);
        eventSink?.Record(new SemanticDialogueEvent(
            SemanticEventName.InterpretationCompleted,
            request.CorrelationId,
            AssistantHelpCapability.Code,
            interpretation.RegistryVersion,
            DialogueOutcomeReasonCodes.None,
            request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
            timeProvider.GetUtcNow()));
        var frame = new ValidatedQueryFrame(
            AssistantHelpCapability.Code,
            interpretation.RegistryVersion,
            [],
            interpretation,
            AssistantHelpCapability.Code,
            interpretation.Confidence);
        return new ConversationDialogueGateResult(
            request with
            {
                OriginalUserMessage = request.OriginalUserMessage ?? request.Message,
                SemanticFrame = frame,
                SemanticShadowFrame = null,
                SemanticRoutingDisposition = "SemanticPrimary"
            },
            null,
            []);
    }

    private async Task<(SuggestedAction Action, DateTimeOffset CreatedAt)?> FindSelectedActionAsync(
        Guid conversationId,
        string actionId,
        CancellationToken cancellationToken)
    {
        var messages = await messageRepository.ListByConversationAsync(conversationId, cancellationToken);
        return messages
            .Where(message => message.Role == MessageRole.Assistant && message.AssistantPayload?.SuggestedActions is { Count: > 0 })
            .OrderByDescending(message => message.CreatedAt)
            .SelectMany(message => message.AssistantPayload!.SuggestedActions!
                .Where(action => string.Equals(action.Id, actionId, StringComparison.Ordinal))
                .Select(action => ((SuggestedAction Action, DateTimeOffset CreatedAt)?)(action, message.CreatedAt)))
            .FirstOrDefault();
    }

    /// <summary>
    /// Feature 158 (V2 only): a capability that answers for one company cannot serve two companies named exactly.
    /// Only model-proposed mentions count: deterministic mentions are every non-stop-word token, and a month name
    /// that is also a ticker («دی», «مهر») must not turn an ordinary period question into a clarification.
    /// </summary>
    private async Task<PendingDialogueAction?> TryBuildMultipleCompanyClarificationAsync(
        string? capability,
        QueryInterpretation interpretation,
        bool countInterpreterMentions,
        CancellationToken cancellationToken)
    {
        if (!_scope.IsActive || capability is null || IsIndustryRelativeValuationCapability(capability) ||
            capabilityRegistry?.Find(capability) is not { } definition)
            return null;

        var slotNames = definition.RequiredSlots.Concat(definition.OptionalSlots).Select(slot => slot.Name).ToArray();
        if (!slotNames.Contains("symbol", StringComparer.Ordinal) || slotNames.Contains("symbols", StringComparer.Ordinal))
            return null;

        var mentions = interpretation.EntityMentions
            .Where(mention => (mention.Provenance == QueryValueProvenance.ModelProposed ||
                               countInterpreterMentions && mention.Provenance == QueryValueProvenance.UserExplicit) &&
                              SemanticRoutingTelemetryFactory.IsCompanyMention(mention) &&
                              !QueryNormalization.IsEntityDistractor(mention.Text) &&
                              !PersianReportingPeriodNormalizer.IsMonthName(QueryNormalization.Normalize(mention.Text)))
            .OrderBy(mention => mention.Start)
            .ToArray();
        if (mentions.Length < 2)
            return null;

        var companies = await ResolveExactCompaniesFromSeparateSpansAsync(mentions, cancellationToken);
        if (companies.Count < 2)
            return null;

        return new PendingDialogueAction(
            PendingDialogueActionKind.Disambiguation,
            QuerySlotType.CompanyOrSymbol,
            companies.Select(company => new ConversationTaskSlot(
                    QuerySlotType.CompanyOrSymbol,
                    company.DisplaySymbol,
                    company.CanonicalId,
                    QueryValueProvenance.UserExplicit,
                    1m,
                    Guid.Empty,
                    0))
                .ToArray(),
            DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported,
            Guid.Empty,
            0);
    }

    /// <summary>
    /// Exact companies named by separate parts of the message. Adjacent mentions are tried as one phrase first, with
    /// the resolver's own window and adjacency, and the longest span wins, so one multi-word company name or two
    /// overlapping model spans never count as two companies.
    /// </summary>
    private async Task<IReadOnlyList<CanonicalQueryEntity>> ResolveExactCompaniesFromSeparateSpansAsync(
        IReadOnlyList<EntityMention> mentions,
        CancellationToken cancellationToken)
    {
        const int maximumPhraseMentions = 4;
        const int maximumAdjacentGap = 2;

        var spans = new List<(int Start, int End, CanonicalQueryEntity Company)>();
        for (var length = Math.Min(maximumPhraseMentions, mentions.Count); length >= 1; length--)
        for (var start = 0; start + length <= mentions.Count; start++)
        {
            var window = mentions.Skip(start).Take(length).ToArray();
            if (!window.Zip(window.Skip(1), (left, right) => right.Start - (left.Start + left.Length) <= maximumAdjacentGap).All(adjacent => adjacent))
                continue;
            var text = string.Join(' ', window.Select(mention => mention.Text));
            if (await entityResolver.ResolveMentionAsync(text, cancellationToken) is EntityResolutionResult.Resolved match &&
                EntityResolutionMatchKinds.IsExact(match.Evidence.MatchKind))
                spans.Add((window[0].Start, window.Max(mention => mention.Start + mention.Length), match.Entity));
        }

        var selected = new List<(int Start, int End, CanonicalQueryEntity Company)>();
        foreach (var span in spans.OrderByDescending(item => item.End - item.Start).ThenBy(item => item.Start))
        {
            if (!selected.Any(other => span.Start < other.End && other.Start < span.End))
                selected.Add(span);
        }

        return selected
            .OrderBy(span => span.Start)
            .Select(span => span.Company)
            .DistinctBy(company => company.CanonicalId)
            .ToArray();
    }

    private static bool IsIndustryRelativeValuationCapability(string? capability) =>
        capability is "symbol_vs_industry_relative_valuation" or
            "industry_relative_valuation_ranking" or
            "industry_relative_valuation_summary" or
            "symbol_pair_within_industry";

    /// <summary>
    /// Capabilities the gate routes by its own rules, so their turn is recorded under the routed capability rather than
    /// the legacy interpreter's reading of the message, which is another capability. That keeps a pending question
    /// («منظورتان …؟», "which share?") and the follow-ups on the routed answer. A new capability whose fixed rules can
    /// end in such a question is added here.
    /// <list type="bullet">
    /// <item>Feature 170 option analytics (<see cref="OptionAnalyticsCapability.IsAnalyticsCode"/>): «تحلیل ضمخا9021» reads as a company analysis.</item>
    /// <item>Change 077 production: reads as the sales trend.</item>
    /// <item>Feature 178 change «bare-symbol-typo» (BUG-089): the symbol card's "did you mean".</item>
    /// <item>BUG-100: the fund portfolio, fund holders and major shareholders "did you mean".</item>
    /// </list>
    /// </summary>
    private static readonly HashSet<string> RecordedAsRoutedCapabilities = new(StringComparer.Ordinal)
    {
        ProductionSalesTrendCapability.Code,
        SymbolSnapshotCapability.Code,
        FundPortfolioCapability.Code,
        FundHoldersCapability.Code,
        MajorShareholdersCapability.Code,
        ShareholderHoldingsCapability.Code,
        GreenValueFundBuyersCapability.Code,
        GreenValueMajorHolderBuyersCapability.Code,
        FundCategoryListCapability.Code,
        GreenValuationRankingCapability.Code,
        ImeSalesPreviewCapability.Code,
        ImeProductPriceCapability.Code,
        TechnicalOverviewCapability.Code,
        TechnicalScreenCapability.Code,
        TechnicalRadarCapability.Code
    };

    private static bool IsRecordedAsRouted(string? capability) =>
        capability is not null &&
        (RecordedAsRoutedCapabilities.Contains(capability) || OptionAnalyticsCapability.IsAnalyticsCode(capability));

    public async Task RecordOutcomeAsync(AiQueryRequest request, Guid conversationId, bool clarificationRequired, string? clarificationReason, CancellationToken cancellationToken)
    {
        // The help reply is not a task, so it leaves the conversation state as it found it.
        if (request.SemanticFrame?.CapabilityCode == AssistantHelpCapability.Code)
            return;

        var scope = new ConversationTaskStateScope(conversationId, request.TenantId, request.ActorId);
        var interpretation = interpreter.Interpret(request.OriginalUserMessage ?? request.Message);
        var capability = IsRecordedAsRouted(request.SemanticFrame?.CapabilityCode)
            ? request.SemanticFrame!.CapabilityCode
            : interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode;
        var active = await stateService.GetActiveAsync(scope, cancellationToken);
        var retainedSlots = active?.Slots ?? [];
        if (clarificationRequired)
        {
            // Feature-specific adapters may already have persisted a candidate-bearing
            // Feature 120 pending action. Do not overwrite it with the legacy empty action.
            if (active?.PendingAction is not null &&
                string.Equals(active.PendingAction.ReasonCode, clarificationReason, StringComparison.Ordinal))
                return;
            // «فروش YTD چقدر بوده؟» without a company: keep what this turn stated (the metric) with the pending
            // question, so the company-only reply («چادرملو») completes the same lookup.
            if (request.SemanticFrame is { } askedFrame)
            {
                var statedSlots = askedFrame.Slots
                    .Where(slot => slot is { ValidationState: QuerySlotValidationState.Valid, Provenance: QueryValueProvenance.UserExplicit } &&
                                   !string.IsNullOrWhiteSpace(slot.Value))
                    .Select(slot => new ConversationTaskSlot(slot.Type, slot.Value!, slot.CanonicalEntity?.CanonicalId,
                        slot.Provenance, slot.Confidence, null, 0))
                    .ToArray();
                retainedSlots = retainedSlots
                    .Where(slot => statedSlots.All(stated => stated.Type != slot.Type))
                    .Concat(statedSlots)
                    .ToArray();
            }
            var productReason = clarificationReason is "product_not_found" or "product_ambiguous";
            var entityReason = clarificationReason is DialogueOutcomeReasonCodes.EntityAmbiguous or DialogueOutcomeReasonCodes.EntityNotFound;
            var expected = productReason
                ? QuerySlotType.Product
                : entityReason || interpretation.MissingSlots.Contains("symbol", StringComparer.Ordinal)
                ? QuerySlotType.CompanyOrSymbol
                : QuerySlotType.Metric;
            var kind = clarificationReason is DialogueOutcomeReasonCodes.EntityAmbiguous or "product_ambiguous"
                ? PendingDialogueActionKind.Disambiguation
                : PendingDialogueActionKind.Clarification;
            await stateService.RecordPendingAsync(scope, capability ?? active?.ActiveCapability, retainedSlots, new(kind, expected, [], clarificationReason ?? "clarification_required", Guid.Empty, 0), request.CorrelationId + ":outcome", cancellationToken);
            return;
        }
        await stateService.RecordAnsweredAsync(scope, capability ?? active?.ActiveCapability ?? "unknown", retainedSlots, Guid.Empty, request.CorrelationId + ":outcome", cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.SuggestedActionId) && request.SuggestedActionId.Length <= 160)
            eventSink?.Record(new SemanticDialogueEvent(
                SemanticEventName.SuggestionResolved,
                request.CorrelationId,
                capability ?? active?.ActiveCapability,
                interpretation.RegistryVersion,
                "suggested_action_resolved",
                request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                timeProvider.GetUtcNow(),
                request.SuggestedActionId));
    }
}

public sealed class NullConversationTaskStateTelemetrySink : IConversationTaskStateTelemetrySink
{
    public void Record(ConversationTaskStateTransition transition, ConversationTaskStateScope scope) { }
}

public sealed class ConversationTaskStateService(
    IConversationTaskStateRepository repository,
    TimeProvider timeProvider,
    ConversationTaskStateOptions options,
    IConversationTaskStateTelemetrySink? telemetrySink = null) : IConversationTaskStateService
{
    public async Task<ConversationTaskState?> GetActiveAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken)
    {
        var state = await repository.FindAsync(scope, cancellationToken);
        if (state is null) return null;
        var now = timeProvider.GetUtcNow();
        if (state.ExpiresAt > now && state.TurnCount < options.MaximumTurns) return state;
        await repository.DeleteAsync(scope, cancellationToken);
        telemetrySink?.Record(new(ConversationTaskStateTransitionKind.Expired, state, null, "state_expired"), scope);
        return null;
    }

    public Task<ConversationTaskStateTransition> RecordAnsweredAsync(ConversationTaskStateScope scope, string capabilityCode, IReadOnlyCollection<ConversationTaskSlot> validatedSlots, Guid messageId, string correlationId, CancellationToken cancellationToken) =>
        WriteAsync(scope, capabilityCode, validatedSlots, null, messageId, correlationId, ConversationTaskStateTransitionKind.Answered, cancellationToken);

    public Task<ConversationTaskStateTransition> RecordPendingAsync(ConversationTaskStateScope scope, string? capabilityCode, IReadOnlyCollection<ConversationTaskSlot> validatedSlots, PendingDialogueAction pendingAction, string correlationId, CancellationToken cancellationToken) =>
        WriteAsync(scope, capabilityCode, validatedSlots, pendingAction, pendingAction.OriginatingMessageId, correlationId, ConversationTaskStateTransitionKind.ClarificationRequested, cancellationToken);

    public async Task<ConversationTaskStateTransition> ResolveFollowUpAsync(ConversationTaskStateScope scope, string? requestedCapability, IReadOnlyCollection<ConversationTaskSlot> explicitSlots, Guid messageId, string correlationId, CancellationToken cancellationToken)
    {
        var previous = await GetActiveAsync(scope, cancellationToken);
        if (previous?.LastCorrelationId == correlationId)
            return new(ConversationTaskStateTransitionKind.Replay, previous, previous, "correlation_replay");

        var isSwitch = !string.IsNullOrWhiteSpace(requestedCapability) &&
            !string.Equals(requestedCapability, previous?.ActiveCapability, StringComparison.Ordinal);
        var compatibleRefinement = isSwitch &&
            string.Equals(previous?.ActiveCapability, "symbol_metric_lookup", StringComparison.Ordinal) &&
            string.Equals(requestedCapability, "monthly_activity_trend", StringComparison.Ordinal) &&
            explicitSlots.Any(slot => slot.Type == QuerySlotType.Presentation);
        var capability = requestedCapability ?? previous?.ActiveCapability;
        var slots = explicitSlots.ToDictionary(slot => slot.Type);
        if ((!isSwitch || compatibleRefinement) && previous is not null)
        {
            foreach (var slot in previous.Slots.Where(slot => slot.Confidence >= options.MinimumCarryOverConfidence))
            {
                if (!slots.ContainsKey(slot.Type))
                    slots[slot.Type] = slot with { Provenance = QueryValueProvenance.ConversationInferred, OriginatingStateVersion = previous.Version };
            }
        }

        var pending = previous?.PendingAction;
        if (pending is not null && !isSwitch && slots.ContainsKey(pending.ExpectedSlot))
            pending = null;
        var kind = isSwitch ? ConversationTaskStateTransitionKind.TaskSwitched : pending is null && previous?.PendingAction is not null
            ? ConversationTaskStateTransitionKind.ClarificationResolved : ConversationTaskStateTransitionKind.Answered;
        return await WriteAsync(scope, capability, slots.Values.ToArray(), pending, messageId, correlationId, kind, cancellationToken, previous);
    }

    private async Task<ConversationTaskStateTransition> WriteAsync(ConversationTaskStateScope scope, string? capabilityCode, IReadOnlyCollection<ConversationTaskSlot> slots, PendingDialogueAction? pending, Guid messageId, string correlationId, ConversationTaskStateTransitionKind kind, CancellationToken cancellationToken, ConversationTaskState? knownPrevious = null)
    {
        options.Validate();
        var previous = knownPrevious ?? await GetActiveAsync(scope, cancellationToken);
        if (previous?.LastCorrelationId == correlationId)
            return new(ConversationTaskStateTransitionKind.Replay, previous, previous, "correlation_replay");
        var now = timeProvider.GetUtcNow();
        var current = new ConversationTaskState(scope.ConversationId, scope.TenantId, scope.ActorId, (previous?.Version ?? 0) + 1, capabilityCode, slots.ToArray(), pending, (previous?.TurnCount ?? 0) + 1, now, now.AddMinutes(options.ExpiryMinutes), correlationId);
        var written = await repository.TryWriteAsync(current, previous?.Version, cancellationToken);
        if (!written.Succeeded) throw new InvalidOperationException("Conversation task state changed concurrently; retry with the latest version.");
        var transition = new ConversationTaskStateTransition(kind, previous, written.State!, pending?.ReasonCode ?? "state_updated");
        telemetrySink?.Record(transition, scope);
        return transition;
    }
}
