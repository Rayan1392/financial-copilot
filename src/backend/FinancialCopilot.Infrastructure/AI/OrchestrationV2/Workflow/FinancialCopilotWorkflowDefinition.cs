using System.Diagnostics;
using System.Text;
using System.Globalization;
using System.Runtime.ExceptionServices;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.Orchestration.Timing;
using FinancialCopilot.Application.AI.Evaluation;
using FinancialCopilot.Application.AI.GroundedAnalysis;
using FinancialCopilot.Application.AI.ReportDiscussion;
using FinancialCopilot.Application.AI.SymbolGroundedFallback;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Domain.Financial.Entities;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Bridge;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Functions;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.InProc;
using Microsoft.Agents.AI.Workflows.Observability;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWaves;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWavesV2;

namespace FinancialCopilot.Infrastructure.AI.OrchestrationV2.Workflow;

/// <summary>
/// Builds and executes the native Microsoft Agent Framework Workflow graph for a single AI
/// query (spec 056 / order 60). Replaces the imperative C# chain in
/// <see cref="FinancialCopilotAgentWorkflowRunner"/> with an explicit step-executor graph,
/// enabling durable execution, step-level observability, and future multi-agent expansion.
/// </summary>
internal sealed class FinancialCopilotWorkflowDefinition(
    IConversationRepository conversationRepository,
    IConversationDialogueGate dialogueGate,
    ISemanticExecutionCoordinator semanticExecutionCoordinator,
     ISemanticCapabilityDispatcher semanticCapabilityDispatcher,
    ISemanticRoutingRolloutCoordinator semanticRolloutCoordinator,
    ISemanticDialogueOutcomeTelemetry outcomeTelemetry,
    IAiModelProviderResolver providerResolver,
    IAiExecutionUsageAccumulator usageAccumulator,
    ScannerToolAdapter scannerAdapter,
    SymbolLookupToolAdapter lookupAdapter,
    ComprehensiveAnalysisToolAdapter comprehensiveAnalysisAdapter,
    ExplainableAnswerAdapter explainableAnswerAdapter,
    MemoryContextAdapter memoryAdapter,
    BillingFunctions billingFunctions,
    MessagePersistenceFunction persistenceFunction,
    MissingAnswerFeedbackFunction feedbackFunction,
    IAnswerConsistencyValidator consistencyValidator,
    IConfidenceScoringService confidenceScoringService,
    IDirectMetricRoutingRegistry directMetricRoutingRegistry,
    IFinancialStatementAnalysisUseCase financialStatementAnalysisUseCase,
    IFinancialStatementTableQueryUseCase financialStatementTableQueryUseCase,
    IProductRevenueMixQueryUseCase productRevenueMixUseCase,
    IMonthlyActivityTrendQueryUseCase monthlyActivityTrendUseCase,
    IMonthlyReportCoverageReader monthlyReportCoverageReader,
    // Feature 121 change «follow-up-suggestion-pipeline»: every answer's follow-ups come from this chain.
    IFollowUpSuggestionPipeline followUpSuggestionPipeline,
    IMonthlyProductComparisonUseCase monthlyProductComparisonUseCase,
    IMonthlyProductTrendQueryUseCase monthlyProductTrendUseCase,
    IDisclosureListingUseCase disclosureListingUseCase,
    IMonthlySalesQualityRankingQueryUseCase monthlySalesQualityRankingUseCase,
    IPsVisualizationExperienceUseCase psVisualizationExperienceUseCase,
    IOptions<CyclicalWavesPsVisualizationOptions> psVisualizationOptions,
    IExplainInsightUseCase explainInsightUseCase,
    FinancialCopilotAgentFactory agentFactory,
    TimeProvider timeProvider,
    ILogger<FinancialCopilotWorkflowDefinition> logger,
    ISemanticRoutingLatencySink? routingLatencySink = null,
    ISemanticRoutingCanaryTelemetrySink? canaryTelemetrySink = null,
    ISemanticRoutingDiagnosticSink? routingDiagnosticSink = null,
    Feature141ChatQueryService? feature141ChatQueryService = null,
    IChatCapabilityAvailability? capabilityAvailability = null,
    CyclicalWavesV2GaugeQueryService? cyclicalWavesGaugeQueryService = null,
    // Feature 162: answers questions about the conversation's active report before the dialogue gate.
    ReportDiscussionHandler? reportDiscussionHandler = null,
    // Feature 163: answers an unsupported question about one company from its quarterly income statement.
    SymbolGroundedFallbackHandler? symbolGroundedFallbackHandler = null,
    // Change «sol-deep-analysis-web-search»: the price list, defaults and offer state a response carries.
    GroundedAnalysisHintFactory? groundedAnalysisHints = null,
    FinancialCopilot.Infrastructure.AI.GroundedAnalysis.GroundedAnalysisTelemetry? groundedAnalysisTelemetry = null,
    // Feature 081 change «period-analysis-feature-flag»: null keeps 081 on.
    FinancialStatementPeriodAnalysisOptions? periodAnalysisOptions = null,
    // Feature 173: the options guide address added as the last line of option no-data and clarifying texts.
    FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions? optionAnswers = null,
    // Feature 186: the guide answer on the generic non-answer; null or ProductGuide:Enabled false = no change.
    ProductGuideFallbackHandler? productGuideFallbackHandler = null,
    // BUG-145 FR-2: a company-only question about a fund (also on the direct monthly-trend route).
    CompanyOnlyQuestionPolicy? companyOnlyQuestionPolicy = null,
    // Change «first-answer-speed»: times the stages of the turn for the admin log.
    FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTimer? stageTimer = null)
{
    private string? OptionGuideUrl => optionAnswers?.GuideUrl;

    // Change 188 hedge-guide: «پوشش ریسک» with no symbol answers how to ask, followed by the hedge guide line.
    private string HedgeQuestionText(OptionHedgeClarification question) =>
        question.Question == OptionHedgeQuestion.Symbol
            ? OptionGuideLine.AppendHedge(OptionHedgeTextComposer.Question(question), OptionGuideUrl)
            : OptionHedgeTextComposer.Question(question);

    private bool PeriodAnalysisEnabled => periodAnalysisOptions?.Enabled ?? true;

    // Feature 148: which provider answers Chat. The registered financial source (Feature 141) reads
    // NoavaranAmin data, so it never answers in CyclicalWaves mode.
    private bool IsCyclicalWavesMode => capabilityAvailability?.Provider == FinancialDataChatProvider.CyclicalWaves;

    private ChatCapabilityAvailabilityOutcome Availability(string executionRoute) =>
        capabilityAvailability?.Evaluate(executionRoute) ?? ChatCapabilityAvailabilityOutcome.Available;

    /// <summary>Feature 159: the provider that answers a capability (its override, otherwise the base mode).</summary>
    private FinancialDataChatProvider SourceFor(string executionRoute) =>
        capabilityAvailability?.SourceFor(executionRoute) ?? FinancialDataChatProvider.NoavaranAmin;

    /// <summary>Feature 159: true when a capability is answered by a provider other than the base mode.</summary>
    private bool IsSourceOverridden(string executionRoute) =>
        capabilityAvailability is not null &&
        capabilityAvailability.SourceFor(executionRoute) != capabilityAvailability.Provider;

    /// <summary>
    /// Capabilities whose non-answer is final: the registered financial source (Feature 141) never replaces it. A snapshot
    /// with no data is a complete answer; gauges, options, production quantities and peer comparison are answered from
    /// other data; BUG-100: the fund portfolio, fund holders and major shareholders answers read stored reports Feature 141
    /// does not have, and their no-data sentences are free answers of their own.
    /// </summary>
    private static readonly HashSet<string> CapabilitiesWithoutFeature141Fallback = new(StringComparer.Ordinal)
    {
        SymbolSnapshotCapability.Code,
        SymbolComparisonCapability.Code,
        ValuationGaugeCapability.Code,
        OptionComparisonCapability.Code,
        ProductionSalesTrendCapability.Code,
        ChatCapabilityAvailability.PeerComparisonCapabilityCode,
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

    private static bool HasNoFeature141Fallback(string capability) =>
        CapabilitiesWithoutFeature141Fallback.Contains(capability) || OptionAnalyticsCapability.IsAnalyticsCode(capability);

    /// <summary>BUG-115: the zero-charge status of a generic non-answer, the one the semantic route uses for Unsupported.</summary>
    internal const string NotAnsweredCompletionStatus = "ValidationFailed";

    internal static readonly ActivitySource ActivitySource =
        new("FinancialCopilot.AI.OrchestrationV2.Workflow", "2.0");

    /// <summary>
    /// Feature 141 answers a question the selected existing route did not answer (clarification, unsupported or no data).
    /// Existing answers always win, and only a definitive Feature 141 result replaces the non-answer. The turn is settled
    /// once with the result's completion status (one credit only for an answer with rows): on the turn's reservation when
    /// it has one, otherwise on a derived reservation; with <paramref name="billSeparately"/> false the caller settles the
    /// turn's reservation itself.
    /// </summary>
    private async Task<(string Answer, UsageAccountingResult? Usage, DialogueOutcome Outcome, string CompletionStatus)?> TryFeature141FallbackAsync(
        AiQueryRequest request, BillingReservationHandle? turnReservation, string previousRoute, CancellationToken ct,
        bool billSeparately = true)
    {
        if (IsCyclicalWavesMode || feature141ChatQueryService?.IsEnabled(request) != true) return null;
        // The derived reservation keeps its own idempotency keys, while the engine's model calls
        // are recorded under the turn's correlation id that its usage-based charge reads.
        var reservation = turnReservation ?? (!billSeparately
            ? null
            : await billingFunctions.TryReserveAsync(
                request with { CorrelationId = $"{request.CorrelationId}:feature141" }, ct,
                usageCorrelationId: request.CorrelationId));
        if (reservation is not null)
            reservation = await billingFunctions.EnsureReservedCapacityAsync(reservation, ct);
        var answer = await feature141ChatQueryService.AnswerAsync(request, null, ct);
        logger.LogInformation(
            "Chat Feature 141 fallback evaluated. PreviousRoute={PreviousRoute} Definitive={Definitive} CorrelationId={CorrelationId}",
            previousRoute, answer.Definitive, request.CorrelationId);
        if (!answer.Definitive)
        {
            // An unused derived reservation settles at zero charge; the turn's own reservation stays with the existing flow.
            if (turnReservation is null && reservation is not null)
                await billingFunctions.FinalizeAsync(reservation, "ClarificationRequired", false, CancellationToken.None);
            return null;
        }
        var usage = reservation is null || !billSeparately
            ? null
            : await billingFunctions.FinalizeAsync(reservation, answer.CompletionStatus, false,
                CancellationToken.None, executionRoute: "feature141_fallback");
        // The engine's typed refusal is the existing Unsupported chat outcome; every other definitive result is its answer.
        return (answer.Text, usage, answer.Outcome, answer.CompletionStatus);
    }

    internal async Task<AiQueryResponse> RunAsync(AiQueryRequest request, CancellationToken ct)
    {
        var requestStart = Stopwatch.GetTimestamp();
        try
        {
            var startMessage = await PrepareStartMessageAsync(request, ct);
            var workflow = Build(request, ct);

            using var workflowActivity = ActivitySource.StartActivity(
                "FinancialCopilotWorkflow",
                ActivityKind.Internal,
                parentContext: default,
                tags: [
                    new("workflow.correlation_id", request.CorrelationId),
                    new("workflow.version", "2"),
                    new("workflow.mode", "MicrosoftAgentFrameworkV2"),
                ]);

            var run = await InProcessExecution.Default.RunStreamingAsync(
                workflow, startMessage, sessionId: request.CorrelationId, cancellationToken: ct);

            AiQueryResponse? result = null;

            await foreach (var evt in run.WatchStreamAsync(ct))
            {
                if (evt is WorkflowOutputEvent outputEvent && outputEvent.Is<AiQueryResponse>(out var response))
                {
                    result = response;
                }
                else if (evt is WorkflowErrorEvent errorEvent)
                {
                    workflowActivity?.SetStatus(ActivityStatusCode.Error,
                        errorEvent.Exception?.Message ?? "Workflow execution failed");
                    if (errorEvent.Exception is { } workflowException)
                    {
                        var preservedException = workflowException;
                        while (preservedException.InnerException is { } innerException)
                        {
                            preservedException = innerException;
                        }

                        ExceptionDispatchInfo.Capture(preservedException).Throw();
                    }
                    throw new InvalidOperationException("Workflow execution failed without an exception payload.");
                }
            }

            return result
                ?? throw new InvalidOperationException(
                    "Workflow completed without producing a final AiQueryResponse.");
        }
        catch
        {
            canaryTelemetrySink?.RecordFailure(request.CorrelationId);
            throw;
        }
        finally
        {
            routingLatencySink?.Record(new SemanticRoutingLatencySample(
                request.CorrelationId,
                TotalRequestMs: Stopwatch.GetElapsedTime(requestStart).TotalMilliseconds));
            if (stageTimer is not null)
                logger.LogInformation(
                    "Chat turn stages. CorrelationId={CorrelationId} Stages={Stages}",
                    request.CorrelationId, TurnStageTimer.Describe(stageTimer.Snapshot()));
        }
    }

    // ── Workflow graph construction ──────────────────────────────────────────────────────

    private async ValueTask<T> TimedAsync<T>(string stage, Func<ValueTask<T>> step)
    {
        if (stageTimer is null)
            return await step();
        using var _ = stageTimer.Measure(stage);
        return await step();
    }

    private Microsoft.Agents.AI.Workflows.Workflow Build(AiQueryRequest request, CancellationToken ct)
    {
        // Step 1: Conversation validation + memory retrieval
        ExecutorBinding step1 = ((Func<WorkflowStartMessage, IWorkflowContext, CancellationToken, ValueTask<MemoryRetrievedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.Memory, () => ExecuteConversationAndMemoryStepAsync(msg, token))))
            .BindAsExecutor("step1-conversation-memory");

        // Step 2: Billing reservation
        ExecutorBinding step2 = ((Func<MemoryRetrievedMessage, IWorkflowContext, CancellationToken, ValueTask<BillingReservedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.BillingReserve, () => ExecuteBillingReservationStepAsync(msg, token))))
            .BindAsExecutor("step2-billing-reservation");

        // Step 3: Agent execution (tool calling loop)
        ExecutorBinding step3 = ((Func<BillingReservedMessage, IWorkflowContext, CancellationToken, ValueTask<AgentExecutedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.Execute, () => ExecuteAgentStepAsync(msg, token))))
            .BindAsExecutor("step3-agent-execution");

        // Step 4: Result computation (intent, explainability, consistency, confidence)
        ExecutorBinding step4 = ((Func<AgentExecutedMessage, IWorkflowContext, CancellationToken, ValueTask<ResultsComputedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.Results, () => ExecuteResultComputationStepAsync(msg, token))))
            .BindAsExecutor("step4-result-computation");

        // Step 5: Side effects — feedback collection + memory audit (fire-and-forget-safe)
        ExecutorBinding step5 = ((Func<ResultsComputedMessage, IWorkflowContext, CancellationToken, ValueTask<ResultsComputedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.SideEffects, () => ExecuteSideEffectsStepAsync(msg, token))))
            .BindAsExecutor("step5-side-effects");

        // Step 6: Persistence
        ExecutorBinding step6 = ((Func<ResultsComputedMessage, IWorkflowContext, CancellationToken, ValueTask<PersistenceCompletedMessage>>)
            ((msg, _, token) => TimedAsync(TurnStages.Persist, () => ExecutePersistenceStepAsync(msg, token))))
            .BindAsExecutor("step6-persistence");

        // Step 7: Final response — returns AiQueryResponse.
        // Non-void return + WithOutputFrom(step7) causes the SDK to auto-yield the result as a
        // WorkflowOutputEvent (AutoYieldOutputHandlerResultObject defaults to true per the SDK docs).
        // No ExecutorOptions override needed; passing null uses SDK defaults.
        ExecutorBinding step7 = ((Func<PersistenceCompletedMessage, IWorkflowContext, CancellationToken, ValueTask<AiQueryResponse>>)
            ((msg, _, token) => ValueTask.FromResult(BuildFinalResponse(msg))))
            .BindAsExecutor("step7-final-response");

        var builder = new WorkflowBuilder(step1)
            .WithName("FinancialCopilotQueryWorkflow")
            .WithDescription("Processes a financial AI query through conversation, memory, billing, agent, and persistence steps.")
            .WithOpenTelemetry(_ => { }, ActivitySource);

        builder.AddEdge(step1, step2);
        builder.AddEdge(step2, step3);
        builder.AddEdge(step3, step4);
        builder.AddEdge(step4, step5);
        builder.AddEdge(step5, step6);
        builder.AddEdge(step6, step7);
        builder.WithOutputFrom(step7);

        return builder.Build();
    }

    // ── Step implementations ─────────────────────────────────────────────────────────────

    private async Task<WorkflowStartMessage> PrepareStartMessageAsync(
        AiQueryRequest request, CancellationToken ct)
    {
        var createConversation = request.ConversationId is null;
        var conversationId = request.ConversationId ?? Guid.NewGuid();

        if (!createConversation &&
            await conversationRepository.FindAsync(
                conversationId, request.TenantId, request.ActorId, ct) is null)
        {
            throw new ConversationNotFoundException(conversationId);
        }

        // Change «sol-deep-analysis-web-search» (FR-8): a 163 offer action is resolved before Report Discussion, on the
        // offer's own derived reservation; the turn holds no reservation of its own.
        if (GroundedAnalysisOfferActions.IsOfferAction(request.SuggestedActionId))
        {
            var offerTurn = await ResolveAnalysisOfferAsync(request, conversationId, createConversation, ct);
            return new WorkflowStartMessage(
                request, conversationId, createConversation, timeProvider.GetUtcNow(), OfferTurn: offerTurn);
        }

        BillingReservationHandle? reservation;
        using (stageTimer?.Measure(TurnStages.BillingReserve))
            reservation = await billingFunctions.TryReserveAsync(request, ct);
        try
        {
            if (PeerComparisonIntentRules.ShouldRouteEarly(request, capabilityAvailability))
            {
                ConversationDialogueGateResult peerComparison;
                using (stageTimer?.Measure(TurnStages.Gate))
                    peerComparison = await dialogueGate.PrepareForV2Async(request, conversationId, ct);
                return new WorkflowStartMessage(
                    peerComparison.Request, conversationId, createConversation, timeProvider.GetUtcNow(), reservation);
            }

            // Feature 162: a question about the conversation's active report is answered without the dialogue gate;
            // a hand-back runs the gate and the normal route exactly as before, carrying the marker to persistence.
            var discussionTimer = stageTimer?.Measure(TurnStages.ReportDiscussion);
            var discussion = await TryReportDiscussionAsync(
                request,
                conversationId,
                createConversation,
                async (credits, cancellationToken) =>
                {
                    if (reservation is not null)
                    {
                        reservation = await billingFunctions.EnsureReservedCapacityAsync(
                            reservation, credits, cancellationToken);
                    }
                },
                ct);
            discussionTimer?.Dispose();
            if (discussion.Kind == ReportDiscussionTurnKind.Reply)
            {
                return new WorkflowStartMessage(
                    request, conversationId, createConversation, timeProvider.GetUtcNow(), reservation, discussion);
            }

            ConversationDialogueGateResult prepared;
            using (stageTimer?.Measure(TurnStages.Gate))
                prepared = await dialogueGate.PrepareForV2Async(request, conversationId, ct);
            var preparedRequest = discussion.Kind == ReportDiscussionTurnKind.HandBack
                ? prepared.Request with { ReportDiscussionHandBack = discussion.Marker }
                : prepared.Request;
            return new WorkflowStartMessage(
                preparedRequest, conversationId, createConversation, timeProvider.GetUtcNow(), reservation);
        }
        catch (FinancialCopilot.Billing.InsufficientCreditException)
        {
            // The reservation upgrader releases the hold when the targeted two-credit preflight fails.
            throw;
        }
        catch
        {
            if (reservation is not null)
                await billingFunctions.FinalizeAsync(reservation, "ProviderFailed", false, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Feature 162 entry point. Report Discussion must never break the normal route: an unexpected failure is logged
    /// and the turn continues exactly as before. Only identifiers and counts are logged, never report values or text.
    /// </summary>
    private async Task<ReportDiscussionTurn> TryReportDiscussionAsync(
        AiQueryRequest request,
        Guid conversationId,
        bool createConversation,
        Func<decimal, CancellationToken, Task> ensureBillingCapacityBeforeModelCall,
        CancellationToken ct)
    {
        if (reportDiscussionHandler is null) return ReportDiscussionTurn.NotApplicableBecause("not_registered");
        var started = Stopwatch.GetTimestamp();
        try
        {
            var turn = await reportDiscussionHandler.TryHandleAsync(
                request, conversationId, createConversation, ct, ensureBillingCapacityBeforeModelCall);
            var diagnostics = turn.Diagnostics;
            if (turn.Kind != ReportDiscussionTurnKind.NotApplicable || diagnostics?.Reason is not ("disabled" or "new_conversation" or "not_registered"))
            {
                logger.LogInformation(
                    "Report discussion evaluated. Kind={Kind} ReportFamily={ReportFamily} Disposition={Disposition} Reason={Reason} " +
                    "EstimatedInputTokens={EstimatedInputTokens} FactCount={FactCount} NumbersChecked={NumbersChecked} " +
                    "UngroundedNumbers={UngroundedNumbers} DispositionStep={DispositionStep} AnalysisTier={AnalysisTier} " +
                    "ExternalMarkers={ExternalMarkers} ExternalItemsRemoved={ExternalItemsRemoved} ElapsedMs={ElapsedMs} " +
                    "CorrelationId={CorrelationId}",
                    turn.Kind, diagnostics?.ReportFamily, diagnostics?.Disposition, diagnostics?.Reason,
                    diagnostics?.EstimatedInputTokens, diagnostics?.FactCount, diagnostics?.NumbersChecked,
                    diagnostics?.UngroundedNumbers, diagnostics?.DispositionStep, turn.AnalysisRun?.Tier,
                    diagnostics?.ExternalMarkers, diagnostics?.ExternalItemsRemoved,
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds, request.CorrelationId);
                if (turn.AnalysisFacts is { } facts)
                    groundedAnalysisTelemetry?.Record(facts, turn.BillingCompletionStatus, diagnostics?.Disposition,
                        Stopwatch.GetElapsedTime(started), request.CorrelationId);
                groundedAnalysisTelemetry?.RecordDataPack("162", diagnostics?.DataFacts, turn.Sources, request.CorrelationId);
            }
            return turn;
        }
        catch (FinancialCopilot.Billing.InsufficientCreditException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "Report discussion failed; continuing with normal routing. FailureType={FailureType} CorrelationId={CorrelationId}",
                exception.GetType().Name, request.CorrelationId);
            return ReportDiscussionTurn.NotApplicableBecause("handler_failed");
        }
    }

    private async ValueTask<MemoryRetrievedMessage> ExecuteConversationAndMemoryStepAsync(
        WorkflowStartMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step1.ConversationMemory");

        var memoryContext = await memoryAdapter.GetContextAsync(
            msg.Request.TenantId, msg.Request.ActorId, msg.Request.UserId,
            msg.ConversationId, msg.Request.CorrelationId, ct);

        // Feature 162: a Report Discussion reply is already composed; the agent prompt enrichment is not needed.
        // The same holds for a resolved 163 offer action.
        var enrichedMessage = msg.ReportDiscussion is null && msg.OfferTurn is null
            ? BuildEnrichedMessage(msg.Request.Message, memoryContext)
            : msg.Request.Message;

        return new MemoryRetrievedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation,
            msg.Now, memoryContext, enrichedMessage, msg.Reservation, msg.ReportDiscussion, msg.OfferTurn);
    }

    private async ValueTask<BillingReservedMessage> ExecuteBillingReservationStepAsync(
        MemoryRetrievedMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step2.BillingReservation");

        // The initial hold is created before dialogue routing. Size it for any measured route
        // interpretation now, while leaving inexpensive one-credit questions at their minimum.
        var reservation = msg.Reservation is null
            ? null
            : await billingFunctions.EnsureCurrentUsageCapacityAsync(msg.Reservation, ct);

        return new BillingReservedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation,
            msg.Now, msg.MemoryContext, msg.EnrichedMessage, reservation, msg.ReportDiscussion, msg.OfferTurn);
    }

    private async ValueTask<AgentExecutedMessage> ExecuteAgentStepAsync(
        BillingReservedMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step3.AgentExecution");
        var request = msg.Request;

        // Change «sol-deep-analysis-web-search»: a 163 offer action was resolved and settled before the dialogue gate.
        if (msg.OfferTurn is { } offerTurn)
        {
            stepActivity?.SetTag("workflow.intent", "GroundedAnalysisOffer");
            stepActivity?.SetTag("grounded_analysis.offer_reason", offerTurn.ReasonCode);
            return new AgentExecutedMessage(
                request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, null, offerTurn.Text,
                null, null, null, null, null, null, null, null,
                offerTurn.CompletionStatus, false, null, offerTurn.Usage,
                SemanticOutcome: offerTurn.Outcome,
                SemanticOutcomeReasonCode: offerTurn.ReasonCode,
                SemanticReplyLanguage: "fa",
                OfferTurn: offerTurn);
        }

        // Feature 162: the Report Discussion reply was composed before the dialogue gate. Settle the turn once with its
        // status (an answer is charged; every non-answer is zero-charge) and skip the agent and capability routes.
        if (msg.ReportDiscussion is { Kind: ReportDiscussionTurnKind.Reply } discussion)
        {
            UsageAccountingResult? discussionUsage = null;
            if (msg.Reservation is not null)
                discussionUsage = await billingFunctions.FinalizeAsync(msg.Reservation, discussion.BillingCompletionStatus, false,
                    CancellationToken.None, executionRoute: ReportDiscussionExecutionRoute.Code);
            stepActivity?.SetTag("workflow.intent", "ReportDiscussion");
            stepActivity?.SetTag("report_discussion.disposition", discussion.Marker?.Disposition);
            stepActivity?.SetTag("report_discussion.family", discussion.Marker?.ReportFamily);
            return new AgentExecutedMessage(
                request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation, discussion.Text ?? string.Empty,
                null, null, null, null, null, null, null, null,
                discussion.BillingCompletionStatus, false, null, discussionUsage,
                SemanticOutcome: discussion.Outcome,
                SemanticOutcomeReasonCode: discussion.ReasonCode,
                SemanticReplyLanguage: "fa",
                ReportDiscussion: discussion);
        }
        logger.LogInformation(
            "Chat routing disposition observed. SelectedRoute={SelectedRoute} Capability={Capability} Disposition={Disposition} CorrelationId={CorrelationId}",
            request.SemanticFrame is not null ? "semantic_capability"
                : request.SemanticShadowFrame is not null ? "explicit_rollback"
                : request.SemanticRoutingDisposition is "Unsupported" or "Clarification" ? "semantic_stop"
                : "controlled_fallback",
            request.SemanticFrame?.CapabilityCode ?? request.SemanticShadowFrame?.CapabilityCode ?? "none",
            request.SemanticRoutingDisposition ?? "Unspecified",
            request.CorrelationId);

        ScannerToolResult? scannerResult = null;
        SymbolLookupToolResult? lookupResult = null;
        ComprehensiveAnalysisToolResult? comprehensiveAnalysisResult = null;
        FinancialStatementAnalysisResponse? financialStatementAnalysisResult = null;
        FinancialStatementTableResult? financialStatementTableResult = null;
        ProductRevenueMixResponse? productRevenueMixResult = null;
        MonthlyActivityTrendResponse? monthlyActivityTrendResult = null;
        MonthlyProductComparisonResponse? monthlyProductComparisonResult = null;
        MonthlyProductTrendResult? monthlyProductTrendResult = null;
        MonthlySalesQualityRankingResponse? monthlySalesQualityRankingResult = null;
        PsVisualizationResult? semanticPsVisualizationResult = null;
        FinancialStatementValueSearchResult? financialStatementValueSearchResult = null;

        // Gauge requests have a narrow, provider-specific data source. Resolve them before the
        // general semantic dispatcher so P/E/P/S gauge questions cannot be reinterpreted as a
        // normalized metric lookup. The explicit P/S gauge request keeps Feature 115's standalone UX.
        // Standalone valuation gauge cards own their frame; the Feature 115/148 gauge intercepts stay for everything else.
        if (IsCyclicalWavesMode && request.SemanticFrame?.CapabilityCode != ValuationGaugeCapability.Code)
        {
            var standalonePsSymbol = PsGaugeIntentRules.ExtractCompanySymbol(request.Message);
            if (standalonePsSymbol is not null)
            {
                var psGaugeResult = await psVisualizationExperienceUseCase.ExecuteAsync(
                    new PsVisualizationQuery(standalonePsSymbol, IncludeHistory: true), ct);
                UsageAccountingResult? gaugeUsage = null;
                if (msg.Reservation is not null)
                    gaugeUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);
                stepActivity?.SetTag("workflow.intent", "PsGaugeVisualization");
                return new AgentExecutedMessage(
                    request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation, BuildPsGaugeContent(standalonePsSymbol, psGaugeResult),
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult,
                    financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult, "Completed", false, null, gaugeUsage,
                    PsVisualizationResult: psGaugeResult);
            }

            if (cyclicalWavesGaugeQueryService is not null && CyclicalWavesV2GaugeIntentRules.LooksLikeQuery(request.Message))
            {
                var gaugeAnswer = await cyclicalWavesGaugeQueryService.AnswerAsync(request.Message, ct);
                UsageAccountingResult? gaugeUsage = null;
                if (msg.Reservation is not null)
                    gaugeUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);
                stepActivity?.SetTag("workflow.intent", "CyclicalWavesGaugeQuery");
                return new AgentExecutedMessage(
                    request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation, gaugeAnswer,
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult,
                    financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult, "Completed", false, null, gaugeUsage);
            }
        }

        var isProductRevenueMix = ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(request.Message, isV2: true);
        var isMonthlyProductComparison = request.SemanticFrame is null &&
            MonthlyProductComparisonIntentRules.LooksLikeMonthlyProductComparisonQuery(request.Message);
        var isMonthlyProductTrend = request.SemanticFrame is null &&
            !isProductRevenueMix &&
            MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(request.Message);

        // Monthly activity trends are a deterministic, governed route. Keep ordinary
        // request verbs such as "show me" from letting the semantic classifier
        // reinterpret the same explicit chart request as a metric lookup and ask
        // for information that the trend parser can resolve directly.
        // Change 077 «production-sales-quantity-chart»: the same wordings can be a production question; the dialogue gate
        // decided that, so its frame is executed and the direct sales-trend route below does not take the turn.
        // Feature 178: a mistyped symbol with close candidates is the frame's to answer ("did you mean"), also for a
        // sales-trend wording; the direct route below would only report that it has no data for the typed word.
        if (request.SemanticFrame is { } semanticFrame &&
            (semanticFrame.CapabilityCode == ProductionSalesTrendCapability.Code ||
             semanticFrame.CapabilityCode == ImeSalesPreviewCapability.Code ||
             semanticFrame.CapabilityCode == ImeProductPriceCapability.Code ||
             semanticFrame.EntityCandidates is { Count: > 0 } ||
             !MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(request.Message)))
        {
            if (!PeriodAnalysisEnabled &&
                semanticFrame.CapabilityCode == CapabilityExecutionRoutes.FinancialStatementPeriodAnalysis)
                return await PeriodAnalysisDisabledAsync(msg, "semantic_capability", stepActivity, ct);

            stepActivity?.SetTag("chat.capability_source", SourceFor(semanticFrame.CapabilityCode).ToString());
            var interpretation = semanticFrame.Interpretation;
            var entities = string.Join(',', interpretation.EntityMentions
                .Select(entity => $"{entity.EntityType ?? "entity"}:{entity.Text}"));
            logger.LogInformation(
                "Chat semantic route selected. Route={Route} Capability={Capability} ExtractedEntities={Entities} RequestedMetrics={Metrics} RequestedPeriod={Period} RequestedComparison={Comparison} Presentation={Presentation}",
                "semantic_capability", semanticFrame.CapabilityCode, entities,
                string.Join(',', interpretation.Metrics.Select(metric => metric.MetricCode)),
                interpretation.Period?.Value,
                interpretation.Comparison?.Value,
                interpretation.Presentation?.Kind.ToString());
            var semanticReservation = msg.Reservation;
            // Change «valuation-gauge-per-card-credits» (OQ-140): hold one credit per requested card before any read, so
            // a short balance gets the existing insufficient-credit outcome and no card. Without a symbol the turn is a
            // free clarification, so the hold stays as it is. A replayed turn already holds what its first attempt raised
            // (its reservation is settled and cannot be upgraded), so only a hold below the requirement is raised.
            if (semanticReservation is not null && semanticFrame.CapabilityCode == ValuationGaugeCapability.Code
                && semanticFrame.Value(QuerySlotType.CompanyOrSymbol) is not null
                && ValuationGaugeBillingPolicy.RequiredCredits(semanticFrame) is var requiredGaugeCredits
                && semanticReservation.ReservedCredits < requiredGaugeCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredGaugeCredits, ct);
            }
            // Feature 190 change «paged-paid-list»: a page of the all-green list holds its price before the read, so a
            // short balance gets the insufficient-credit outcome and no rows (as OQ-140 does for gauge cards).
            if (semanticReservation is not null && semanticFrame.CapabilityCode == GreenValuationRankingCapability.Code
                && semanticReservation.ReservedCredits < GreenValuationRankingBillingPolicy.CreditsPerPage)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, GreenValuationRankingBillingPolicy.CreditsPerPage, ct);
            }
            // Change «hedge-beta-launch»: a hedge turn that will run the optimizer holds its three credits before the read,
            // as OQ-140 does for gauge cards; the question for a missing holding stays free.
            if (semanticReservation is not null
                && OptionAnalyticsBillingPolicy.RequiredCredits(semanticFrame) is { } requiredHedgeCredits
                && semanticReservation.ReservedCredits < requiredHedgeCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredHedgeCredits, ct);
            }
            // Feature 199 (OQ-478): a combined technical and fundamental screen holds its three credits before the read.
            if (semanticReservation is not null
                && TechnicalScreenBillingPolicy.RequiredCredits(semanticFrame) is { } requiredScreenCredits
                && semanticReservation.ReservedCredits < requiredScreenCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredScreenCredits, ct);
            }
            // Feature 204 phase 4 (OQ-513): a market-data screen holds two credits (three with fundamentals) before the parse.
            if (semanticReservation is not null
                && MarketScreenBillingPolicy.RequiredCredits(semanticFrame) is { } requiredMarketScreenCredits
                && semanticReservation.ReservedCredits < requiredMarketScreenCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredMarketScreenCredits, ct);
            }
            // Change «symbol-card-enrich»: the symbol-only card holds its three credits before the read.
            if (semanticReservation is not null
                && SymbolSnapshotBillingPolicy.RequiredCredits(semanticFrame) is { } requiredSnapshotCredits
                && semanticReservation.ReservedCredits < requiredSnapshotCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredSnapshotCredits, ct);
            }
            // Feature 212: the comparison holds three credits per listed symbol before the read.
            if (semanticReservation is not null
                && SymbolComparisonBillingPolicy.RequiredCredits(semanticFrame) is { } requiredComparisonCredits
                && semanticReservation.ReservedCredits < requiredComparisonCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredComparisonCredits, ct);
            }
            // Feature 210 (OQ-558): a plain scanner list (sales growth, P/E-P/S) holds its two credits before the read.
            if (semanticReservation is not null
                && FinancialCopilot.Application.AI.Orchestration.ScreenPaging.ScreenPagingPolicy.RequiredListCredits(semanticFrame) is { } requiredListCredits
                && semanticReservation.ReservedCredits < requiredListCredits)
            {
                semanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    semanticReservation, requiredListCredits, ct);
            }
            // Feature 185: a fund turn past the day's fair-use limit holds the multiplied price before any read, so a short
            // balance gets the insufficient-credit outcome and no card. Below the limit the hold is unchanged.
            if (semanticReservation is not null && FundFairUsePolicy.CapabilityCodes.Contains(semanticFrame.CapabilityCode))
            {
                semanticReservation = await billingFunctions.EnsureFundFairUseCapacityAsync(semanticReservation, ct);
            }
            var semantic = await semanticExecutionCoordinator.ExecuteWithReservationAsync(
                semanticFrame,
                new QueryExecutionContext(
                    request.TenantId, request.ActorId, msg.ConversationId,
                    request.CorrelationId, semanticFrame.Interpretation.ReplyLanguage,
                    msg.Now, request.ScannerPage, request.ScannerPageSize,
                    request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                    request.ActorType, request.AuthenticationMode, request.UserId, request.ApiClientId,
                    request.Context?.MonthlyActivityTrendReportYear,
                    request.Context?.MonthlyActivityTrendReportMonth,
                    request,
                    IsAgentWorkflowV2: true),
                request,
                semanticReservation,
                deferSettlementForFallback: true,
                ct);
            logger.LogInformation(
                "Chat semantic route completed. Route={Route} Capability={Capability} Status={Status} ReasonCode={ReasonCode} PayloadType={PayloadType} Warnings={Warnings}",
                "semantic_capability", semanticFrame.CapabilityCode, semantic.Execution.Status,
                semantic.Execution.ReasonCode, semantic.Execution.Payload?.GetType().Name ?? "none",
                string.Join(',', semantic.Execution.Warnings ?? []));
            switch (semantic.Execution.Payload)
            {
                case SemanticScannerPayload scanner:
                    scannerResult = ScannerToolResult.Success(scanner.Plan, scanner.Table, scanner.Table.ExecutionFacts.FromCache);
                    break;
                case SymbolLookupTableResult lookup: lookupResult = SymbolLookupToolResult.Success(lookup); break;
                case ComprehensiveAnalysisQueryResponse analysis: comprehensiveAnalysisResult = comprehensiveAnalysisAdapter.ToResult(analysis); break;
                case SemanticComprehensiveAnalysisPayload combined:
                    comprehensiveAnalysisResult = comprehensiveAnalysisAdapter.ToResult(combined.Analysis);
                    lookupResult = combined.Lookup.Rows.Count > 0
                        ? SymbolLookupToolResult.Success(combined.Lookup)
                        : null;
                    break;
                case FinancialStatementAnalysisResponse analysis: financialStatementAnalysisResult = analysis; break;
                case FinancialStatementTableResult table: financialStatementTableResult = table; break;
                case FinancialStatementValueSearchResult valueSearch: financialStatementValueSearchResult = valueSearch; break;
                case ProductRevenueMixResponse product: productRevenueMixResult = product; break;
                case MonthlyActivityTrendResponse trend: monthlyActivityTrendResult = trend; break;
                case MonthlyProductComparisonResponse comparison: monthlyProductComparisonResult = comparison; break;
                case MonthlyProductTrendResult trend: monthlyProductTrendResult = trend; break;
                case MonthlySalesQualityRankingResponse ranking: monthlySalesQualityRankingResult = ranking; break;
            }
            if (monthlyActivityTrendResult is not null &&
                psVisualizationOptions.Value.IncludeGaugeInMonthlySalesTrendChart &&
                Availability(CapabilityExecutionRoutes.PsGaugeVisualization).IsAvailable)
            {
                semanticPsVisualizationResult = await psVisualizationExperienceUseCase.ExecuteAsync(
                    new PsVisualizationQuery(monthlyActivityTrendResult.CompanySymbol, IncludeHistory: false, IncludeInMonthlySalesTrendChart: true), ct);
            }
            // The registered financial source capability is Feature 141 itself: its result is settled here and never re-run.
            var directFeature141 = semantic.Execution.Payload as Feature141ChatAnswer;
            var policyBlocked = ChatCapabilityAvailability.MessageForReasonCode(semantic.Execution.ReasonCode, persian: true) is not null;
            if (semantic.Execution.Payload is ValuationGaugeCardsResult)
                stepActivity?.SetTag("workflow.intent", "ValuationGauges");
            if (semantic.Execution.Payload is SymbolSnapshotResult)
                stepActivity?.SetTag("workflow.intent", "SymbolSnapshot");
            if (semantic.Execution.Payload is SymbolComparisonCard)
                stepActivity?.SetTag("workflow.intent", "SymbolComparison");
            // A snapshot with no data is a complete answer, so the registered financial source never replaces it.
            // Feature 159: a capability answered by another provider has no cross-provider fallback.
            // Feature 178 (OQ-303): a mistyped symbol with close candidates is answered at once with "did you mean";
            // the registered financial source resolves companies through the same catalog and cannot find it either.
            var canUseFeature141 = directFeature141 is null && !policyBlocked && !IsCyclicalWavesMode
                && semanticFrame.EntityCandidates is not { Count: > 0 }
                && !IsSourceOverridden(semanticFrame.CapabilityCode)
                // BUG-145: the fund and peer-comparison replies are complete answers of their own.
                && semantic.Execution.ReasonCode is not (DialogueOutcomeReasonCodes.SubjectIsFund
                    or DialogueOutcomeReasonCodes.IndustryComparisonNotApplicable)
                && !HasNoFeature141Fallback(semanticFrame.CapabilityCode)
                && semantic.Execution.Status is CapabilityExecutionStatus.ClarificationRequired
                or CapabilityExecutionStatus.DisambiguationRequired
                or CapabilityExecutionStatus.Unsupported
                or CapabilityExecutionStatus.NoData;
            var pendingSemanticReservation = semantic.DeferredReservation;
            if (canUseFeature141 && pendingSemanticReservation is not null &&
                feature141ChatQueryService?.IsEnabled(request) == true)
            {
                pendingSemanticReservation = await billingFunctions.EnsureReservedCapacityAsync(
                    pendingSemanticReservation, ct);
            }

            var semanticFeature141 = directFeature141 is not null
                ? (Answer: directFeature141.Text, Usage: semantic.Usage, Outcome: directFeature141.Outcome,
                    CompletionStatus: directFeature141.CompletionStatus)
                : canUseFeature141
                    ? await TryFeature141FallbackAsync(request, pendingSemanticReservation,
                        $"semantic_capability:{semanticFrame.CapabilityCode}:{semantic.Execution.Status}", ct,
                        billSeparately: false)
                    : null;
            if (semanticFeature141 is { } semanticFallback)
            {
                var fallbackUsage = pendingSemanticReservation is null
                    ? semanticFallback.Usage
                    : await billingFunctions.FinalizeAsync(
                        pendingSemanticReservation,
                        semanticFallback.CompletionStatus,
                        false,
                        CancellationToken.None,
                        executionRoute: "feature141_fallback");
                stepActivity?.SetTag("workflow.intent", "Feature141Fallback");
                return new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext, pendingSemanticReservation,
                    semanticFallback.Answer, null, null, null, null, null, null, null, null,
                    semanticFallback.CompletionStatus,
                    false, null, fallbackUsage,
                    SemanticOutcome: semanticFallback.Outcome,
                    SemanticReplyLanguage: AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message),
                    // The turn was answered by the registered financial source, not by the routed capability.
                    ExecutedFrame: semanticFrame with { CapabilityCode = CapabilityExecutionRoutes.RegisteredFinancialSource });
            }
            var semanticUsage = semantic.Usage;
            if (pendingSemanticReservation is not null)
            {
                var completion = SemanticBillingCompletionStatus.For(semantic.Execution.Status);
                var cached = semantic.Execution.Payload is SemanticScannerPayload cachedScanner &&
                    cachedScanner.Table.ExecutionFacts.FromCache;
                semanticUsage = await billingFunctions.FinalizeAsync(
                    pendingSemanticReservation, completion, cached, CancellationToken.None,
                    executionRoute: $"semantic:{semanticFrame.CapabilityCode}");
            }
            var clarification = semantic.Execution.Status is CapabilityExecutionStatus.ClarificationRequired or CapabilityExecutionStatus.DisambiguationRequired;
            var summary = semantic.Execution.Payload switch
            {
                SemanticScannerPayload => scannerResult!.AgentSummary,
                SymbolLookupTableResult => lookupResult!.AgentSummary,
                ComprehensiveAnalysisQueryResponse => comprehensiveAnalysisResult!.AgentSummary,
                // BUG-020: the answer is the Persian analysis card only; the context lookup's English summary
                // («Found metric data for 1 symbol(s).») is never shown. The lookup table still travels as data.
                SemanticComprehensiveAnalysisPayload => comprehensiveAnalysisResult!.AgentSummary,
                FinancialStatementAnalysisResponse analysis => analysis.RenderedAnswer,
                FinancialStatementTableResult table => table.RenderedAnswer,
                FinancialStatementValueSearchResult valueSearch => valueSearch.Outcome == FinancialStatementValueSearchOutcome.NoMatch
                    ? "No matching latest income statement was found."
                    : string.Join("\n", valueSearch.Matches.Select(match => $"{match.Symbol ?? "Unresolved"}: {string.Join(", ", match.Items.Select(item => item.Value.ToString(CultureInfo.InvariantCulture)))}")),
                ProductRevenueMixResponse product => BuildProductRevenueMixContent(product),
                ProductSalesValuePayload value => BuildProductSalesValueContent(value),
                MonthlyActivityTrendResponse trend => BuildMonthlyActivityTrendContent(trend),
                MonthlyProductTrendResult trend => BuildMonthlyProductTrendContent(trend),
                MonthlyProductComparisonResponse comparison => BuildMonthlyProductComparisonContent(comparison),
                MonthlySalesQualityRankingResponse ranking => BuildMonthlySalesQualityRankingContent(ranking),
                DisclosureListingResult disclosures => BuildDisclosureListingContent(disclosures),
                PsVisualizationResult gauge => BuildPsGaugeContent(gauge.CompanySymbol, gauge),
                IndustryRelativeValuationPayload relative => relative.PresentationText,
                SymbolSnapshotResult snapshot => SymbolSnapshotTextComposer.Compose(snapshot),
                SymbolComparisonCard comparison => SymbolComparisonTextComposer.Compose(comparison),
                ValuationGaugeCardsResult gauges => ValuationGaugeTextComposer.Compose(gauges),
                FinancialCopilot.Application.FinancialData.Options.OptionComparison optionComparison => OptionComparisonTextComposer.Compose(optionComparison),
                OptionComparisonUnavailable optionUnavailable => OptionGuideLine.Append(OptionComparisonTextComposer.Unavailable(optionUnavailable), OptionGuideUrl),
                FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics optionAnalytics => OptionAnalyticsTextComposer.Compose(optionAnalytics),
                OptionAnalyticsUnavailable analyticsUnavailable => OptionGuideLine.Append(OptionAnalyticsTextComposer.Unavailable(analyticsUnavailable), OptionGuideUrl),
                OptionScenarioUnavailable scenarioUnavailable => OptionGuideLine.Append(OptionAnalyticsTextComposer.Unavailable(scenarioUnavailable), OptionGuideUrl),
                OptionScreenUnavailable screenUnavailable => OptionGuideLine.Append(OptionAnalyticsTextComposer.Unavailable(screenUnavailable), OptionGuideUrl),
                OptionHedgeUnavailable hedgeUnavailable => OptionGuideLine.AppendHedge(OptionHedgeTextComposer.Unavailable(hedgeUnavailable), OptionGuideUrl),
                OptionHedgeClarification hedgeQuestion => HedgeQuestionText(hedgeQuestion),
                OptionSelectionUnavailable selectionUnavailable => OptionGuideLine.Append(OptionSelectionTextComposer.Unavailable(selectionUnavailable), OptionGuideUrl),
                FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard fundCard => FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioTextComposer.Compose(fundCard),
                FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard holdersCard => FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersTextComposer.Compose(holdersCard),
                FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard shareholdersCard =>
                    FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersTextComposer.Compose(shareholdersCard),
                FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard holdingsCard =>
                    FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsTextComposer.Compose(holdingsCard),
                FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard greenCard =>
                    FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersTextComposer.Compose(greenCard),
                FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard rankingCard =>
                    FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingTextComposer.Compose(rankingCard),
                FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard categoryCard =>
                    FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListTextComposer.Compose(categoryCard),
                FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard imePriceCard =>
                    FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceTextComposer.Compose(imePriceCard),
                FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard imeCard =>
                    FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewTextComposer.Compose(imeCard),
                FinancialCopilot.Application.AI.Orchestration.BaseChartAnswer chartAnswer => chartAnswer.Caption,
                FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard technicalCard =>
                    FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewTextComposer.Compose(technicalCard),
                FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard screenCard =>
                    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenTextComposer.Compose(screenCard),
                FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard radarCard =>
                    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarTextComposer.Compose(radarCard),
                FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult productionSales =>
                    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendTextComposer.Compose(productionSales),
                FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendUnavailable productionUnavailable =>
                    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesNotes.Unavailable(productionUnavailable),
                string explanation => explanation,
                _ => AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
                    clarification ? DialogueOutcome.ClarificationNeeded : semantic.Execution.Status == CapabilityExecutionStatus.NoData ? DialogueOutcome.NoData : DialogueOutcome.Unsupported,
                    semantic.Execution.ReasonCode,
                    semanticFrame.Interpretation.ReplyLanguage,
                    null,
                    false))
            };
            // Feature 170: what an option analytics answer was computed from (no personal data).
            if (semantic.Execution.Payload is FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics { Scenario: null, Screen: null, Underlyings: null, Hedge: null, Selection: null } loggedAnalytics)
                logger.LogInformation(
                    "Option analytics answered. Capability={Capability} Symbol={Symbol} Basis={Basis} Flags={Flags} CorrelationId={CorrelationId}",
                    semanticFrame.CapabilityCode,
                    loggedAnalytics.Contract?.ContractSymbol ?? loggedAnalytics.Volatility?.UnderlyingSymbol,
                    loggedAnalytics.Contract?.PriceBasis.Kind,
                    string.Join(',', loggedAnalytics.Contract?.Flags ?? loggedAnalytics.Volatility?.Flags ?? []),
                    request.CorrelationId);
            // Feature 171: what a scenario answer was computed from (no personal data).
            if (semantic.Execution.Payload is FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics { Scenario: { } loggedScenario })
                logger.LogInformation(
                    "Option scenario answered. Capability={Capability} Symbol={Symbol} Position={Position} GridNodes={GridNodes} Flags={Flags} CorrelationId={CorrelationId}",
                    semanticFrame.CapabilityCode,
                    loggedScenario.ContractSymbol,
                    loggedScenario.Position,
                    loggedScenario.Nodes.Count,
                    string.Join(',', loggedScenario.Flags),
                    request.CorrelationId);
            // Feature 172: what a screen ran on (filters and counts; no personal data).
            if (semantic.Execution.Payload is FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics { Screen: { } loggedScreen })
                logger.LogInformation(
                    "Option screen answered. Underlying={Underlying} Filters={Filters} Sort={Sort} Matches={Matches} Universe={Universe} SnapshotDate={SnapshotDate} BookCurrent={BookCurrent} CorrelationId={CorrelationId}",
                    loggedScreen.UnderlyingSymbol,
                    string.Join(',', loggedScreen.Filters.Select(filter => filter.Field)),
                    loggedScreen.SortKey + ":" + loggedScreen.SortDirection,
                    loggedScreen.TotalMatches,
                    loggedScreen.UniverseSize,
                    loggedScreen.SnapshotDate,
                    loggedScreen.OrderBookIsCurrent,
                    request.CorrelationId);
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, null, summary ?? string.Empty,
                scannerResult, lookupResult, comprehensiveAnalysisResult,
                financialStatementAnalysisResult, financialStatementTableResult,
                productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                clarification ? "ClarificationRequired" : semantic.Execution.Status.ToString(),
                scannerResult?.FromCache ?? false,
                null,
                semanticUsage,
                DisclosureListingResult: semantic.Execution.Payload as DisclosureListingResult,
                PsVisualizationResult: semanticPsVisualizationResult ?? semantic.Execution.Payload as PsVisualizationResult,
                SemanticOutcome: SemanticDialogueOutcome(semantic.Execution.Status),
                SemanticOutcomeReasonCode: semantic.Execution.ReasonCode,
                SemanticReplyLanguage: semanticFrame.Interpretation.ReplyLanguage,
                // Fix (owner, 2026-12-08): the hedge's own question reached the text answer only, while the chat showed
                // the generic clarification; it is now the clarification itself.
                SemanticClarificationText: semantic.Execution.Payload switch
                {
                    OptionHedgeClarification hedgeClarification => HedgeQuestionText(hedgeClarification),
                    // BUG-142: a selection without its symbol asks for it (the rest is kept), not the generic clarification.
                    OptionSelectionUnavailable { Underlying.Length: 0 } => OptionSelectionTextComposer.AskSymbol,
                    _ => null
                },
                MonthlyProductComparisonResult: monthlyProductComparisonResult,
                MonthlyProductTrendResult: monthlyProductTrendResult,
                FinancialStatementValueSearchResult: financialStatementValueSearchResult,
                SymbolSnapshotResult: semantic.Execution.Payload as SymbolSnapshotResult,
                ValuationGaugeCards: semantic.Execution.Payload is ValuationGaugeCardsResult { } gaugeCards && gaugeCards.HasDisplayableData() ? gaugeCards : null,
                OptionComparison: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Options.OptionComparison,
                OptionAnalytics: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics is { } analyticsPayload && analyticsPayload.HasFigures() ? analyticsPayload : null,
                IndustryComparison: (semantic.Execution.Payload as IndustryRelativeValuationPayload)?.ReadModel,
                ProductionSalesTrendResult: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult,
                FundPortfolioCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard,
                FundHoldersCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard,
                MajorShareholdersCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard,
                ShareholderHoldingsCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard,
                GreenValueBuyersCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard,
                FundCategoryListCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard,
                GreenValuationRankingCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard,
                SymbolComparisonCard: semantic.Execution.Payload as FinancialCopilot.Application.AI.Orchestration.SymbolComparisonCard,
                ImeSalesPreviewCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard,
                ImeProductPriceCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard,
                BaseChartAnswer: semantic.Execution.Payload as FinancialCopilot.Application.AI.Orchestration.BaseChartAnswer,
                TechnicalOverviewCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard,
                TechnicalScreenCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard,
                TechnicalRadarCard: semantic.Execution.Payload as FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard);
        }

        if (request.SemanticFrame is null && request.SemanticRoutingDisposition is "Unsupported" or "Clarification")
        {
            if (await TryFeature141FallbackAsync(request, msg.Reservation,
                    $"semantic_stop:{request.SemanticRoutingDisposition}", ct) is { } stopFallback)
            {
                stepActivity?.SetTag("workflow.intent", "Feature141Fallback");
                return new AgentExecutedMessage(
                    request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext,
                    msg.Reservation, stopFallback.Answer, null, null, null, null, null, null, null, null,
                    stopFallback.CompletionStatus, false, null, stopFallback.Usage,
                    SemanticOutcome: stopFallback.Outcome,
                    SemanticReplyLanguage: AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message));
            }
            var requiresClarification = request.SemanticRoutingDisposition == "Clarification";
            var outcome = requiresClarification ? DialogueOutcome.ClarificationNeeded : DialogueOutcome.Unsupported;
            var reasonCode = requiresClarification ? "low_confidence_or_unresolved_semantic_intent" : "unsupported_semantic_intent";
            var replyLanguage = AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message);
            var response = AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
                outcome, reasonCode, replyLanguage, null, false));
            UsageAccountingResult? dispositionUsage = null;
            if (msg.Reservation is not null)
                dispositionUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation,
                    requiresClarification ? "ClarificationRequired" : "ValidationFailed",
                    false,
                    CancellationToken.None);

            logger.LogInformation(
                "Chat semantic request stopped before legacy routing. Route={Route} Disposition={Disposition} CorrelationId={CorrelationId}",
                "semantic_capability", request.SemanticRoutingDisposition, request.CorrelationId);
            return new AgentExecutedMessage(
                request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext,
                msg.Reservation, response, null, null, null, null, null, null, null, null,
                requiresClarification ? "ClarificationRequired" : "ValidationFailed", false,
                null, dispositionUsage, SemanticOutcome: outcome, SemanticOutcomeReasonCode: reasonCode,
                SemanticReplyLanguage: replyLanguage);
        }

        // Feature 148: the legacy (non-semantic) route obeys the same provider policy as the dispatcher.
        var legacyRoute = request.SemanticShadowFrame is { } shadowFrame && IsSemanticProductRoute(shadowFrame.CapabilityCode)
            ? shadowFrame.CapabilityCode!
            : DetectLegacyDirectRoute(request, isMonthlyProductComparison, isMonthlyProductTrend);
        if (legacyRoute is not null && Availability(legacyRoute) is { IsAvailable: false } unavailableRoute)
            return await UnavailableCapabilityAsync(msg, unavailableRoute, legacyRoute);

        // Shadow and non-admitted Canary requests deliberately execute the legacy route.
        // The validated shadow frame is nevertheless the canonical identity boundary; do
        // not rebuild a product query from raw/display text after resolution has succeeded.
        if (request.SemanticShadowFrame is { } legacyProductFrame &&
            IsSemanticProductRoute(legacyProductFrame.CapabilityCode))
        {
            return await ExecuteLegacyProductCapabilityAsync(msg, legacyProductFrame, ct);
        }

        var modelClient = ResolveModelClient(request);
        var chatClientAdapter = new FinancialCopilotChatClientAdapter(
            modelClient, usageAccumulator,
            request.CorrelationId, request.TenantId,
            AiWorkloadKind.ResearchTool);

        if (request.Context?.InsightEventId is Guid insightEventId)
        {
            var explanation = await explainInsightUseCase.ExecuteAsync(
                new ExplainInsightQuery(
                    new CurrentActor(
                        request.ActorType,
                        request.ActorId,
                        request.TenantId,
                        request.AuthenticationMode,
                        request.UserId,
                        request.ApiClientId),
                    insightEventId),
                ct);

            UsageAccountingResult? insightUsage = null;
            if (msg.Reservation is not null)
            {
                insightUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, "Completed", false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "PersonalizedInsightExplanation");

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                explanation,
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult,
                productRevenueMixResult, monthlyActivityTrendResult, monthlySalesQualityRankingResult,
                "Completed", false, modelClient, insightUsage);
        }

        var scannerTool = AIFunctionFactory.Create(
            async (string query) =>
            {
                var result = await scannerAdapter.SearchAsync(
                    request.Message, request.CorrelationId, request.TenantId, request.ActorId,
                    request.ApiClientId, request.ScannerPage, request.ScannerPageSize, ct);
                scannerResult = result;
                return result.AgentSummary;
            },
            name: "screen_stocks",
            description: "Screen and filter stocks by financial metric conditions. " +
                         "Use when the user wants to find stocks matching criteria such as P/E ratios, ROE, revenue growth, etc.");

        var lookupTool = AIFunctionFactory.Create(
            async (string query) =>
            {
                // Use the original message, not an LLM-rewritten metric phrase, so sales aliases
                // like "آخرین فروش" cannot be converted into generic REVENUE lookup.
                var result = await lookupAdapter.LookupAsync(
                    request.Message, request.CorrelationId, request.TenantId, request.ActorId, ct);
                lookupResult = result;
                return result.AgentSummary;
            },
            name: "lookup_symbol_metrics",
            description: "Look up specific financial metric values for named stock symbols. " +
                         "Use when the user asks for a metric of a specific stock by name or ticker (e.g., P/E of فولاد).");

        var comprehensiveAnalysisTool = AIFunctionFactory.Create(
            async (string[]? symbolNames, string[]? topicTags, string? fromDateIso, int limit) =>
            {
                var result = await comprehensiveAnalysisAdapter.QueryAsync(
                    symbolNames, topicTags, fromDateIso, limit <= 0 ? 3 : limit, ct);
                comprehensiveAnalysisResult = result;
                return result.AgentSummary;
            },
            name: "query_comprehensive_analysis",
            description: "Retrieve comprehensive stock analysis posts (تحلیل جامع) from CyclicalWaves. " +
                         "Use when the user asks about fundamental analysis, technical analysis, P/E valuation, " +
                         "equilibrium price (قیمت تعادلی), suspicious volumes (حجم مشکوک), dollar-indexed index, " +
                         "or investment suitability for a specific stock symbol. " +
                         "symbol_names: Persian stock tickers (e.g. شغدیر, کرازی, غگلپا). " +
                         "topic_tags: allowed slugs: تحلیل_تکنیکال, قیمت_تعادلی, رصد_معاملات_عمده, گزارش_فصلی, گزارش_ماهانه, نمودار_P_S, نمودار_P_E. " +
                         "from_date_iso: ISO 8601 date to filter analyses published after this date (optional). " +
                         "limit: max results 1-5 (default 3).");

        var cyclicalWavesAnalysisTool = AIFunctionFactory.Create(
            async (string[]? symbolNames, string[]? topicTags, string? fromDateIso, int limit) =>
            {
                var result = await comprehensiveAnalysisAdapter.QueryAsync(
                    symbolNames, topicTags, fromDateIso, limit <= 0 ? 5 : limit, ct);
                comprehensiveAnalysisResult = result;
                return result.AgentSummary;
            },
            name: "query_comprehensive_analysis",
            description: "Retrieve published comprehensive analysis posts (تحلیل جامع) from the CyclicalWaves data source. " +
                         "Only each post's title, published summary and publication date are available; there is no full article text, " +
                         "so never claim to have read or quote a full article. " +
                         "symbol_names: Persian stock tickers (e.g. فولاد, شتوکا). " +
                         "topic_tags: optional categories: تحلیل_تکنیکال, قیمت_تعادلی, رصد_معاملات_عمده, گزارش_فصلی, گزارش_ماهانه, P-S, P-E. " +
                         "from_date_iso: ISO 8601 date to keep posts published on or after it (optional). " +
                         "limit: max results 1-10 (default 5).");

        AIFunction? cyclicalWavesGaugeTool = null;
        if (IsCyclicalWavesMode && cyclicalWavesGaugeQueryService is not null)
        {
            cyclicalWavesGaugeTool = AIFunctionFactory.Create(
                async (string query) => await cyclicalWavesGaugeQueryService.AnswerAsync(request.Message, ct),
                name: "query_cyclicalwaves_gauges",
                description: "Read P/E and P/S historical gauge details or equilibrium ranges from CyclicalWaves v2 only. Use for gauge status, current ratio versus historical min/average/max, equilibrium min/average/max, and below-min/below-average gauge screening. Persian aliases include گیج P/E, گیج P/S, نسبت قیمت به سود, نسبت قیمت به فروش, and قیمت تعادلی. The tool preserves unavailable values and reports equilibrium in IRR; it does not provide a forecast or recommendation.");
        }

        string? feature141Answer = null;
        string? feature141CompletionStatus = null;
        AIFunction? feature141Tool = null;
        if (!IsCyclicalWavesMode && feature141ChatQueryService?.IsEnabled(request) == true)
        {
            feature141Tool = AIFunctionFactory.Create(
                async (string query) =>
                {
                    _ = query; // Use the original server-bound chat request, never model-rewritten text.
                    var toolAnswer = await feature141ChatQueryService
                        .AnswerAsync(request, null, ct).ConfigureAwait(false);
                    feature141CompletionStatus = toolAnswer.CompletionStatus;
                    feature141Answer = toolAnswer.Text;
                    return feature141Answer;
                },
                name: "query_registered_financial_source",
                description: "Query registered financial data through the governed Feature 141 planner and read-only PostgreSQL executor. Use, when no existing specialized capability answers it, for: a reported statement-item or per-share value of a company; comparing or ranking companies by a statement item; listing companies whose statement items satisfy numeric thresholds (one condition, or two joined by AND); and a company's monthly production or sales quantity/amount of a named product in a named Persian month, or which companies produced a product in that month. Do NOT use for symbol market metrics, market-ratio screening, or analysis posts. Preserve the requested companies, items, thresholds, period, consolidation scope, and unit; the tool returns a Persian answer or a safe refusal.");
        }

        UsageAccountingResult? usage = null;

        var isMonthlySalesQualityRanking = MonthlySalesQualityRankingIntentRules.LooksLikeMonthlySalesQualityRankingQuery(request.Message);
        if (isMonthlySalesQualityRanking)
        {
            var rankingQuery = MonthlySalesQualityRankingIntentRules.BuildQuery(request.Message);
            monthlySalesQualityRankingResult = await monthlySalesQualityRankingUseCase.ExecuteAsync(rankingQuery, ct);

            UsageAccountingResult? rankingUsage = null;
            if (msg.Reservation is not null)
            {
                rankingUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, "Completed", false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "MonthlySalesQualityRanking");

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                BuildMonthlySalesQualityRankingContent(monthlySalesQualityRankingResult),
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, rankingUsage);
        }

        var isDisclosureListing = DisclosureListingIntentRules.LooksLikeDisclosureListingQuery(request.Message);
        if (isDisclosureListing)
        {
            var disclosureListing = await disclosureListingUseCase.ExecuteAsync(
                DisclosureListingIntentRules.BuildQuery(request.Message, msg.Now, request.DisclosurePage, request.DisclosurePageSize) with { Channel = request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai" }, ct);
            UsageAccountingResult? disclosureUsage = null;
            if (msg.Reservation is not null)
                disclosureUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);

            stepActivity?.SetTag("workflow.intent", "DisclosureListing");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                BuildDisclosureListingContent(disclosureListing),
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, disclosureUsage,
                DisclosureListingResult: disclosureListing);
        }

        var isMonthlyActivityTrend = MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(request.Message);
        if (request.SemanticFrame is null)
        {
            var selectedRoute = isMonthlyProductComparison ? "monthly_product_comparison"
                : isMonthlyProductTrend ? "monthly_product_trend"
                : isMonthlyActivityTrend ? "monthly_activity_trend"
                : "agent_tool_selection";
            var companySymbol = isMonthlyActivityTrend
                ? MonthlyActivityTrendCompany(request)
                : null;
            var product = isMonthlyProductTrend
                ? MonthlyProductTrendIntentRules.BuildQuery(request.Message).ProductText
                : null;
            logger.LogInformation(
                "Chat route selected. Route={Route} ExtractedCompanySymbol={CompanySymbol} ExtractedProduct={Product} RequestedMetric={RequestedMetric} RequestedPeriod={RequestedPeriod} ChartRequested={ChartRequested} GrowthCalculationRequested={GrowthCalculationRequested}",
                selectedRoute, companySymbol, product,
                selectedRoute is "monthly_activity_trend" or "monthly_product_trend" ? "monthly_sales_amount" : null,
                request.Context?.MonthlyActivityTrendReportYear is { } year && request.Context.MonthlyActivityTrendReportMonth is { } month
                    ? $"{year}/{month:D2}"
                    : "not_structured_by_legacy_route",
                request.Message.Contains("\u0646\u0645\u0648\u062f\u0627\u0631", StringComparison.Ordinal)
                    || request.Message.Contains("\u0686\u0627\u0631\u062a", StringComparison.Ordinal)
                    || request.Message.Contains("chart", StringComparison.OrdinalIgnoreCase),
                request.Message.Contains("\u062f\u0631\u0635\u062f", StringComparison.Ordinal)
                    || request.Message.Contains("\u062a\u063a\u06cc\u06cc\u0631", StringComparison.Ordinal)
                    || request.Message.Contains("growth", StringComparison.OrdinalIgnoreCase));
        }
        if (isMonthlyProductComparison)
        {
            var comparison = await monthlyProductComparisonUseCase.ExecuteAsync(
                MonthlyProductComparisonIntentRules.BuildQuery(request.Message), ct);
            UsageAccountingResult? comparisonUsage = null;
            if (msg.Reservation is not null)
                comparisonUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);
            stepActivity?.SetTag("workflow.intent", "MonthlyProductComparison");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                BuildMonthlyProductComparisonContent(comparison),
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult,
                productRevenueMixResult, monthlyActivityTrendResult, monthlySalesQualityRankingResult,
                "Completed", false, modelClient, comparisonUsage,
                MonthlyProductComparisonResult: comparison);
        }

        if (isMonthlyProductTrend)
        {
            monthlyProductTrendResult = await monthlyProductTrendUseCase.ExecuteAsync(
                MonthlyProductTrendIntentRules.BuildQuery(request.Message), ct);
            UsageAccountingResult? productTrendUsage = null;
            if (msg.Reservation is not null)
                productTrendUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);
            stepActivity?.SetTag("workflow.intent", "MonthlyProductTrend");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                BuildMonthlyProductTrendContent(monthlyProductTrendResult),
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult,
                financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult, "Completed", false, modelClient, productTrendUsage,
                MonthlyProductTrendResult: monthlyProductTrendResult);
        }

        if (isMonthlyActivityTrend)
        {
            var symbol = MonthlyActivityTrendCompany(request);
            if (symbol is null)
            {
                stepActivity?.SetTag("workflow.intent", "MonthlyActivityTrend");
                return new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation,
                    "لطفاً نام نماد یا شرکت موردنظر را در پرسش خود مشخص کنید.",
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult,
                    "ClarificationRequired", false, modelClient, usage);
            }

            monthlyActivityTrendResult = await monthlyActivityTrendUseCase.ExecuteAsync(
                new MonthlyActivityTrendQuery(
                    request.Message,
                    symbol,
                    request.Context?.MonthlyActivityTrendReportYear,
                    request.Context?.MonthlyActivityTrendReportMonth),
                ct);

            // The monthly-sales chart can optionally be enriched with the persisted
            // P/S gauge.  The flag was previously configured but never consumed,
            // leaving the frontend with no PsVisualizationResult to render.
            PsVisualizationResult? monthlyTrendGauge = null;
            if (monthlyActivityTrendResult is not null &&
                psVisualizationOptions.Value.IncludeGaugeInMonthlySalesTrendChart &&
                Availability(CapabilityExecutionRoutes.PsGaugeVisualization).IsAvailable)
            {
                monthlyTrendGauge = await psVisualizationExperienceUseCase.ExecuteAsync(
                    new PsVisualizationQuery(symbol, IncludeHistory: false, IncludeInMonthlySalesTrendChart: true), ct);
            }

            UsageAccountingResult? trendUsage = null;
            if (msg.Reservation is not null)
            {
                trendUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation,
                    monthlyActivityTrendResult is null ? SemanticBillingCompletionStatus.NoData : "Completed",
                    false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "MonthlyActivityTrend");

            // BUG-019: a framed monthly-trend question takes this branch, so a turn with no data gets the true reason here.
            // A two-company question with data keeps its chart: the clarification applies only when no data was found.
            if (monthlyActivityTrendResult is null && request.SemanticFrame is { } bypassedFrame)
            {
                var language = bypassedFrame.Interpretation.ReplyLanguage;
                var fundReply = companyOnlyQuestionPolicy is null
                    ? null
                    : await companyOnlyQuestionPolicy.CheckAsync(bypassedFrame, CapabilityExecutionRoutes.MonthlyActivityTrend, ct);
                var reply = fundReply is { Payload: string fundText }
                    ? new MonthlyReportNoDataReply(CapabilityExecutionStatus.NoData, fundReply.ReasonCode, fundText)
                    : CarriesMultipleCompanyClarification(bypassedFrame)
                    ? new MonthlyReportNoDataReply(
                        CapabilityExecutionStatus.ClarificationRequired,
                        DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported,
                        AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
                            DialogueOutcome.ClarificationNeeded, DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported, language, null, false)))
                    : AiDialogueOutcomePolicy.ComposeMonthlyReportNoData(
                        await monthlyReportCoverageReader.ReadAsync(symbol, ct), language, symbol);
                return new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation,
                    reply.Text ?? MonthlyActivityTrendNotFoundText(symbol),
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult,
                    reply.Status == CapabilityExecutionStatus.NoData ? SemanticBillingCompletionStatus.NoData : "ClarificationRequired",
                    false, modelClient, trendUsage,
                    SemanticOutcome: SemanticDialogueOutcome(reply.Status),
                    SemanticOutcomeReasonCode: reply.ReasonCode,
                    SemanticReplyLanguage: language);
            }

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                monthlyActivityTrendResult is null
                    ? MonthlyActivityTrendNotFoundText(symbol)
                    : BuildMonthlyActivityTrendContent(monthlyActivityTrendResult),
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, trendUsage,
                PsVisualizationResult: monthlyTrendGauge);
        }

        if (isProductRevenueMix)
        {
            var symbol = ProductRevenueMixIntentRules.ExtractCompanySymbol(request.Message, isV2: true);
            if (symbol is null)
            {
                stepActivity?.SetTag("workflow.intent", "ProductRevenueMix");
                return new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation,
                    "لطفاً نام نماد یا شرکت موردنظر را در پرسش خود مشخص کنید.",
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult,
                    "ClarificationRequired", false, modelClient, usage);
            }

            productRevenueMixResult = await productRevenueMixUseCase.ExecuteAsync(
                new ProductRevenueMixQuery(symbol),
                ct);

            if (productRevenueMixResult is null)
            {
                UsageAccountingResult? productRevenueMixUsage = null;
                if (msg.Reservation is not null)
                {
                    productRevenueMixUsage = await billingFunctions.FinalizeAsync(
                        msg.Reservation, SemanticBillingCompletionStatus.NoData, false, CancellationToken.None);
                }

                stepActivity?.SetTag("workflow.intent", "ProductRevenueMix");
                return new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                    msg.MemoryContext, msg.Reservation,
                    $"اطلاعات ترکیب درآمد محصولات برای نماد «{symbol}» در پایگاه داده یافت نشد.",
                    scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                    monthlySalesQualityRankingResult,
                    "Completed", false, modelClient, productRevenueMixUsage);
            }

            var productRevenueMixText = BuildProductRevenueMixContent(productRevenueMixResult);
            UsageAccountingResult? productRevenueMixUsageSuccess = null;
            if (msg.Reservation is not null)
            {
                productRevenueMixUsageSuccess = await billingFunctions.FinalizeAsync(
                    msg.Reservation, "Completed", false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "ProductRevenueMix");

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                productRevenueMixText, scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, productRevenueMixUsageSuccess);
        }

        // Product-scope composition wording can be detected even when it does not
        // match a supported ProductRevenueMix phrase. Do not let that malformed
        // request fall through to direct metric lookup just because it contains
        // "sales"/"revenue"; that would reinterpret it as an unrelated capability.
        if (ProductSemanticIntentRules.LooksLikeProductRevenueComposition(request.Message))
        {
            var unsupportedOutcome = new DialogueOutcomeResult(
                DialogueOutcome.Unsupported,
                DialogueOutcomeReasonCodes.CapabilityNotRecognized,
                AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message),
                null,
                false);
            UsageAccountingResult? unsupportedUsage = null;
            if (msg.Reservation is not null)
            {
                unsupportedUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, "Completed", false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "Unknown");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                AiDialogueOutcomePolicy.ComposeSystemMessage(unsupportedOutcome),
                scannerResult, lookupResult, comprehensiveAnalysisResult,
                financialStatementAnalysisResult, financialStatementTableResult,
                productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Unsupported", false, modelClient, unsupportedUsage,
                SemanticOutcome: unsupportedOutcome.Outcome,
                SemanticOutcomeReasonCode: unsupportedOutcome.ReasonCode,
                SemanticReplyLanguage: unsupportedOutcome.ReplyLanguage);
        }

        // V2-only recognition (Feature 154 aliases canonicalized); V1 keeps the shared rules.
        var isQuarterlyStatementTable = FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(request.Message);
        var isFinancialStatementTable = isQuarterlyStatementTable ||
            FinancialStatementTableIntentRules.LooksLikeV2FinancialStatementTableQuery(request.Message);
        if (isFinancialStatementTable)
        {
            var tableQuery = isQuarterlyStatementTable
                ? FinancialStatementTableIntentRules.BuildV2QuarterlyQuery(request.Message)
                : FinancialStatementTableIntentRules.BuildV2Query(request.Message);
            stepActivity?.SetTag("workflow.capability_code", "financial_statement_table");
            if (isQuarterlyStatementTable)
            {
                stepActivity?.SetTag("feature144.original_query", request.Message);
                stepActivity?.SetTag("feature144.normalized_query", FinancialStatementTableIntentRules.NormalizeText(request.Message));
                stepActivity?.SetTag("feature144.extracted_company_candidate", tableQuery.CompanyQuery);
                stepActivity?.SetTag("feature144.resolver_argument", tableQuery.CompanyQuery);
            }
            financialStatementTableResult = await financialStatementTableQueryUseCase.ExecuteAsync(tableQuery, ct);
            if (tableQuery.UseQuarterlyReportTable && financialStatementTableResult?.QuarterlyResult is { } quarterlyResult)
            {
                stepActivity?.SetTag("feature144.company_resolution_status", quarterlyResult.CompanyResolutionStatus.ToString());
                stepActivity?.SetTag("feature144.canonical_company_id", quarterlyResult.ExternalCompanyId);
                stepActivity?.SetTag("feature144.canonical_symbol", quarterlyResult.CompanySymbol);
                stepActivity?.SetTag("feature144.typed_outcome", quarterlyResult.Outcome.ToString());
                stepActivity?.SetTag("feature144.error_reason", quarterlyResult.Reason);
            }

            UsageAccountingResult? statementTableUsage = null;
            if (msg.Reservation is not null)
            {
                // BUG-083: a quarterly table with no usable report (status "Unavailable") or no result at all is a
                // non-answer and settles zero-charge, like every other supported request without rows.
                var statementTableCompletion = financialStatementTableResult is null ||
                    financialStatementTableResult.QuarterlyResult is { Status: "Unavailable" }
                    ? SemanticBillingCompletionStatus.NoData
                    : "Completed";
                statementTableUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, statementTableCompletion, false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "FinancialStatementTableLookup");

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                financialStatementTableResult?.RenderedAnswer ??
                "اطلاعات صورت مالی برای نماد یا شرکت درخواستی با فیلترهای اعمال شده در پایگاه داده یافت نشد.",
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult,
                financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, statementTableUsage);
        }

        var isFinancialStatementAnalysis = FinancialStatementAnalysisIntentRules.LooksLikeV2FinancialStatementAnalysisQuery(request.Message);
        if (isFinancialStatementAnalysis && !PeriodAnalysisEnabled)
            return await PeriodAnalysisDisabledAsync(msg, "financial_statement_period_analysis", stepActivity, ct);
        if (isFinancialStatementAnalysis)
        {
            var analysisQuery = FinancialStatementAnalysisIntentRules.BuildV2Query(request.Message);
            financialStatementAnalysisResult = await financialStatementAnalysisUseCase.ExecuteAsync(analysisQuery, ct);

            UsageAccountingResult? statementUsage = null;
            if (msg.Reservation is not null)
            {
                statementUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, "Completed", false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "FinancialStatementPeriodAnalysis");

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                financialStatementAnalysisResult?.RenderedAnswer ??
                "اطلاعات صورت‌های مالی برای نماد یا شرکت درخواستی در پایگاه داده یافت نشد.",
                scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult,
                financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                "Completed", false, modelClient, statementUsage);
        }

        var isDirectMetricLookup = IsDirectMetricLookupRequest(request.Message);
        var psGaugeSymbol = PsGaugeIntentRules.ExtractCompanySymbol(request.Message);
        if (psGaugeSymbol is not null)
        {
            var psGaugeResult = await psVisualizationExperienceUseCase.ExecuteAsync(
                new PsVisualizationQuery(psGaugeSymbol, IncludeHistory: true), ct);
            UsageAccountingResult? gaugeUsage = null;
            if (msg.Reservation is not null)
                gaugeUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);

            stepActivity?.SetTag("workflow.intent", "PsGaugeVisualization");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                BuildPsGaugeContent(psGaugeSymbol, psGaugeResult), scannerResult, lookupResult,
                comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult,
                productRevenueMixResult, monthlyActivityTrendResult, monthlySalesQualityRankingResult,
                "Completed", false, modelClient, gaugeUsage,
                PsVisualizationResult: psGaugeResult);
        }

        if (IsCyclicalWavesMode && cyclicalWavesGaugeQueryService is not null &&
            CyclicalWavesV2GaugeIntentRules.LooksLikeQuery(request.Message))
        {
            var gaugeAnswer = await cyclicalWavesGaugeQueryService.AnswerAsync(request.Message, ct);
            UsageAccountingResult? gaugeUsage = null;
            if (msg.Reservation is not null)
                gaugeUsage = await billingFunctions.FinalizeAsync(msg.Reservation, "Completed", false, CancellationToken.None);

            stepActivity?.SetTag("workflow.intent", "CyclicalWavesGaugeQuery");
            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                gaugeAnswer, scannerResult, lookupResult, comprehensiveAnalysisResult,
                financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult,
                monthlyActivityTrendResult, monthlySalesQualityRankingResult,
                "Completed", false, modelClient, gaugeUsage);
        }

        var isDirectMetricFollowup = !isDirectMetricLookup &&
            IsDirectMetricLookupFollowup(request.Message, msg.EnrichedMessage);
        if (isDirectMetricLookup || isDirectMetricFollowup)
        {
            var queryTextForLookup = isDirectMetricLookup ? request.Message : msg.EnrichedMessage;
            lookupResult = await lookupAdapter.LookupAsync(
                request.Message,
                request.CorrelationId,
                request.TenantId,
                request.ActorId,
                ct,
                queryTextForLookup: queryTextForLookup,
                parserContextMessage: msg.EnrichedMessage);

            var directCompletionStatus = lookupResult.CompletionStatus;
            var directText = lookupResult.AgentSummary;
            DialogueOutcome? directFallbackOutcome = null;
            // A lookup without rows or with unresolved symbols did not answer: a definitive Feature 141 answer
            // takes the turn, which is still settled once below on the turn's own reservation.
            if (!(lookupResult.Table?.Rows.Count > 0 && lookupResult.Table.UnresolvedSymbols.Count == 0)
                && await TryFeature141FallbackAsync(request, msg.Reservation, "direct_metric_lookup_without_answer", ct,
                    billSeparately: false) is { } directFallback)
            {
                directText = directFallback.Answer;
                directFallbackOutcome = directFallback.Outcome;
                directCompletionStatus = directFallback.CompletionStatus;
                lookupResult = null;
            }
            UsageAccountingResult? directUsage = null;
            if (msg.Reservation is not null)
            {
                directUsage = await billingFunctions.FinalizeAsync(
                    msg.Reservation, directCompletionStatus, false, CancellationToken.None);
            }

            stepActivity?.SetTag("workflow.intent", "SymbolLookup");
            stepActivity?.SetTag("workflow.direct_metric_lookup", true);
            stepActivity?.SetTag("workflow.direct_metric_followup", isDirectMetricFollowup);

            return new AgentExecutedMessage(
                msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
                msg.MemoryContext, msg.Reservation,
                directText, scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult,
                directCompletionStatus, false, modelClient, directUsage,
                SemanticOutcome: directFallbackOutcome,
                SemanticReplyLanguage: directFallbackOutcome is null ? null : AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message));
        }

        var agentTools = new List<AITool> { scannerTool, lookupTool };
        // C2: the analysis tool exists only where the policy allows comprehensive analysis; Feature 159 picks the
        // tool by the capability's source, so a NoavaranAmin base with the v2 override gets the v2 tool.
        if (Availability(CapabilityExecutionRoutes.ComprehensiveAnalysis).IsAvailable)
            agentTools.Add(SourceFor(CapabilityExecutionRoutes.ComprehensiveAnalysis) == FinancialDataChatProvider.CyclicalWaves
                ? cyclicalWavesAnalysisTool
                : comprehensiveAnalysisTool);
        if (feature141Tool is not null) agentTools.Add(feature141Tool);
        if (cyclicalWavesGaugeTool is not null) agentTools.Add(cyclicalWavesGaugeTool);
        var systemInstructions = BuildSystemInstructions();
        if (feature141Tool is not null)
        {
            systemInstructions += "\n\nFor a generic registered financial-statement item request not covered by screen_stocks, lookup_symbol_metrics, query_comprehensive_analysis, or an earlier deterministic capability, call query_registered_financial_source. Preserve every measure, unit, company, statement, consolidation, operation, comparison, and period detail. Never invent a value or infer financial-concept equivalence. Present the tool's Persian answer or clarification faithfully. Existing specialized capabilities always take priority.";
        }
        if (cyclicalWavesGaugeTool is not null)
        {
            systemInstructions += "\n\nFor P/E or P/S historical gauge status, current ratio versus its historical range, equilibrium price ranges, or screening by a gauge boundary, call query_cyclicalwaves_gauges. These values come only from CyclicalWaves v2; preserve null/unavailable results. Do not substitute live price, normalized P/E or P/S, forecasts, or another provider. Describe equilibrium values in IRR and do not present them as guaranteed future prices or recommendations.";
        }
        var agent = agentFactory.Create(chatClientAdapter, systemInstructions, agentTools);

        string agentResponseText;
        DialogueOutcome? feature141FallbackOutcome = null;
        var completionStatus = "Completed";
        var fromCache = false;
        var executionReservation = msg.Reservation;
        if (executionReservation is not null)
            executionReservation = await billingFunctions.EnsureReservedCapacityAsync(executionReservation, ct);

        try
        {
            var session = await agent.CreateSessionAsync(request.CorrelationId, ct);
            var agentResponse = await agent.RunAsync(msg.EnrichedMessage, session, options: null, ct);
            agentResponseText = agentResponse.Text;

            // Keep existing specialized tools authoritative if the model chose one. Otherwise
            // surface the typed Feature 141 result through the normal chat persistence path.
            string? feature141TurnStatus = null;
            if (feature141Answer is not null
                && scannerResult is null && lookupResult is null && comprehensiveAnalysisResult is null)
            {
                agentResponseText = feature141Answer;
                feature141TurnStatus = feature141CompletionStatus;
            }

            // The agent produced no grounded tool result: a definitive Feature 141 answer takes the turn,
            // which is still settled once below on the turn's own reservation.
            // A lookup with unresolved symbols is a disambiguation, not an answer (same rule as the outcome policy).
            var groundedToolResult = scannerResult?.Table is not null
                || lookupResult?.Table?.Rows.Count > 0 && lookupResult.Table.UnresolvedSymbols.Count == 0
                || comprehensiveAnalysisResult?.QueryResponse?.HasResults == true;
            if (feature141Answer is null && !groundedToolResult
                && await TryFeature141FallbackAsync(request, executionReservation, "agent_without_grounded_result", ct,
                    billSeparately: false) is { } agentFallback)
            {
                agentResponseText = agentFallback.Answer;
                feature141FallbackOutcome = agentFallback.Outcome;
                feature141TurnStatus = agentFallback.CompletionStatus;
                scannerResult = null;
                lookupResult = null;
                comprehensiveAnalysisResult = null;
            }

            fromCache = scannerResult?.FromCache ?? false;
            completionStatus = scannerResult?.CompletionStatus ?? lookupResult?.CompletionStatus
                ?? feature141TurnStatus ?? "Completed";
            // BUG-115: a turn whose reply will be the generic non-answer is not charged (the agent's prose is discarded).
            if (feature141TurnStatus is null && feature141FallbackOutcome is null && EndsAsGenericNonAnswer(new AgentExecutedMessage(
                    msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext, executionReservation,
                    agentResponseText, scannerResult, lookupResult, comprehensiveAnalysisResult,
                    financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult,
                    monthlyActivityTrendResult, monthlySalesQualityRankingResult,
                    completionStatus, fromCache, modelClient, null)))
                completionStatus = NotAnsweredCompletionStatus;

            if (executionReservation is not null)
                usage = await billingFunctions.FinalizeAsync(
                    executionReservation, completionStatus, fromCache, CancellationToken.None,
                    executionRoute: "agent_tool_selection");
        }
        catch (OperationCanceledException)
        {
            if (executionReservation is not null)
                await billingFunctions.FinalizeAsync(
                    executionReservation, "CancelledBeforeExecution", false, CancellationToken.None,
                    executionRoute: "agent_tool_selection");
            throw;
        }
        catch
        {
            if (executionReservation is not null)
                await billingFunctions.FinalizeAsync(
                    executionReservation, "ProviderFailed", false, CancellationToken.None,
                    executionRoute: "agent_tool_selection");
            throw;
        }

        var intentLabel =
            scannerResult is not null ? "Scanner"
            : lookupResult is not null && comprehensiveAnalysisResult is not null ? "SymbolLookup+ComprehensiveAnalysis"
            : lookupResult is not null ? "SymbolLookup"
            : comprehensiveAnalysisResult is not null ? "ComprehensiveAnalysis"
            : "Unknown";
        stepActivity?.SetTag("workflow.intent", intentLabel);
        stepActivity?.SetTag("workflow.from_cache", fromCache);

        return new AgentExecutedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
            msg.MemoryContext, executionReservation,
            agentResponseText, scannerResult, lookupResult, comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
            monthlySalesQualityRankingResult,
            completionStatus, fromCache, modelClient, usage,
            SemanticOutcome: feature141FallbackOutcome,
            SemanticReplyLanguage: feature141FallbackOutcome is null ? null : AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message));
    }

    private async ValueTask<ResultsComputedMessage> ExecuteResultComputationStepAsync(
        AgentExecutedMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step4.ResultComputation");

        if (msg.ReportDiscussion is { Kind: ReportDiscussionTurnKind.Reply } discussion)
            return ComputeReportDiscussionResult(msg, discussion, stepActivity);
        if (msg.OfferTurn is { } offerTurn)
            return ComputeOfferTurnResult(msg, offerTurn, stepActivity);

        var detectedIntent = DetectIntent(msg);
        var clarificationRequired =
            msg.ScannerResult?.ClarificationRequired ?? msg.LookupResult?.ClarificationRequired ?? false;
        var clarificationMessage =
            msg.ScannerResult?.ClarificationMessage ?? msg.LookupResult?.ClarificationMessage;
        if (msg.Request.SemanticShadowFrame is { } shadowFrame)
        {
            var legacyRoute = SemanticRouteMapping.FromIntent(detectedIntent);
            var rollout = semanticRolloutCoordinator.Decide(shadowFrame.CapabilityCode, msg.Request.ActorId.ToString("N"));
            var providerModelVersion = msg.ModelClient is null
                ? "semantic-deterministic"
                : $"{msg.ModelClient.Descriptor.ProviderKey}/{msg.ModelClient.Descriptor.ModelKey}";
            semanticRolloutCoordinator.RecordShadowComparison(
                shadowFrame.CapabilityCode,
                legacyRoute,
                shadowFrame.CapabilityCode,
                msg.Request.CorrelationId,
                SemanticRoutingTelemetryFactory.FromFrame(
                    msg.Request,
                    shadowFrame,
                    legacyRoute,
                    legacyRoute,
                    rollout.Mode,
                    providerModelVersion),
                cohortKey: msg.Request.ActorId.ToString("N"));
        }

        var outcome = msg.SemanticOutcome is { } semanticOutcome
            ? new DialogueOutcomeResult(
                semanticOutcome,
                msg.SemanticOutcomeReasonCode ?? DialogueOutcomeReasonCodes.None,
                msg.SemanticReplyLanguage ?? AiDialogueOutcomePolicy.DetectReplyLanguage(msg.Request.Message),
                semanticOutcome == DialogueOutcome.ClarificationNeeded ? msg.SemanticClarificationText : null,
                false)
            : DetermineDialogueOutcome(msg, detectedIntent, clarificationRequired, clarificationMessage);
        outcome = AiDialogueOutcomePolicy.ApplyLanguageGuard(
            outcome,
            outcome.SafeDetail ?? (detectedIntent == DetectedIntent.Unknown ? null : msg.AgentResponseText));

        RecordRoutingDiagnostic(msg, detectedIntent, outcome, routingDiagnosticSink);
        RecordCanaryEvidence(msg, detectedIntent, outcome, canaryTelemetrySink);

        // Feature 163, changed by «sol-deep-analysis-web-search» (FR-7): the one place a non-answer can carry an analysis
        // offer. The original outcome stays (Feature 155 still counts the question); no model call, no reservation.
        var fallback = await TrySymbolGroundedFallbackOfferAsync(msg, outcome, ct);

        outcomeTelemetry.Record(msg.Request, outcome,
            msg.Request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai", msg.Now);
        // Feature 178: a symbol that is not in the catalog is named in the reply.
        var unresolvedSymbolText = outcome.ReasonCode is DialogueOutcomeReasonCodes.EntityAmbiguous or DialogueOutcomeReasonCodes.EntityNotFound
            ? AiDialogueOutcomePolicy.ComposeUnresolvedSymbol(msg.Request.SemanticFrame, outcome.ReplyLanguage)
            : null;
        // Feature 178: one line per turn in which a symbol was corrected, offered as "did you mean", or not found.
        // The typed word is question text; no user identity is logged.
        if (msg.Request.SemanticFrame is { } symbolFrame &&
            (symbolFrame.EntityCorrection is not null || unresolvedSymbolText is not null))
            logger.LogInformation(
                "Symbol understanding. Typed={Typed} CorrectedTo={CorrectedTo} CandidateCount={CandidateCount} Capability={Capability} Outcome={Outcome} CorrelationId={CorrelationId}",
                symbolFrame.EntityCorrection?.Typed ?? symbolFrame.TypedEntityMention,
                symbolFrame.EntityCorrection?.Symbol,
                symbolFrame.EntityCandidates?.Count ?? 0,
                symbolFrame.CapabilityCode,
                outcome.Outcome,
                msg.Request.CorrelationId);
        // Feature 178 slice 2: one line per second attempt (outcome, where the rewritten question went). The rewrite is
        // question text; no user identity is logged.
        if (msg.Request.SecondAttemptOutcome is { } secondAttemptOutcome)
            logger.LogInformation(
                "Question rewrite. Outcome={Outcome} Reason={Reason} TargetsOffered={TargetsOffered} Rewritten={Rewritten} Capability={Capability} DialogueOutcome={DialogueOutcome} NoticeShown={NoticeShown} CorrelationId={CorrelationId}",
                secondAttemptOutcome,
                msg.Request.SecondAttemptReason,
                msg.Request.RewriteTargetsOffered,
                msg.Request.QuestionRewrite?.Rewritten,
                msg.Request.SemanticFrame?.CapabilityCode,
                outcome.Outcome,
                msg.Request.QuestionRewrite is not null && QuestionRewrite.IsShownFor(outcome.Outcome),
                msg.Request.CorrelationId);
        // Feature 178 slice 2: a corrected symbol from the model that was not used (requirement 6).
        if (msg.Request.SemanticFrame?.Interpretation.Evidence
                .Where(item => item.Category == SymbolGroundingArbitration.IgnoredModelCorrectionEvidenceCategory)
                .Select(item => item.Value)
                .ToArray() is { Length: > 0 } ignoredCorrections)
            logger.LogInformation(
                "Model symbol correction ignored. Corrections={Corrections} CorrelationId={CorrelationId}",
                string.Join(";", ignoredCorrections), msg.Request.CorrelationId);
        if (outcome.Outcome is DialogueOutcome.ClarificationNeeded or DialogueOutcome.DisambiguationNeeded)
        {
            clarificationRequired = true;
            clarificationMessage = unresolvedSymbolText ?? AiDialogueOutcomePolicy.ComposeSystemMessage(outcome, outcome.SafeDetail);
            outcome = outcome with { SafeDetail = clarificationMessage };
        }

        ExplainableAnswer? explainableAnswer = null;
        if (msg.ScannerResult?.Table is not null && msg.ScannerResult.Plan is not null)
        {
            explainableAnswer = await explainableAnswerAdapter.BuildAsync(
                msg.ScannerResult.Plan, msg.ScannerResult.Table,
                msg.Request.TenantId, msg.Request.CorrelationId,
                CancellationToken.None);
        }

        var consistencyContext = new AnswerConsistencyContext(
            msg.Request.CorrelationId, msg.ConversationId, "MicrosoftAgentFrameworkV2", WorkflowVersion: 2);

        // Feature 150 change (BUG-007): a lookup with rows but no value for the asked metric is NoData; its reply is the
        // deterministic «مقدار قابل اتکایی … موجود نیست» sentence, not the generic no-data text.
        var noValueLookup = outcome.Outcome == DialogueOutcome.NoData && detectedIntent == DetectedIntent.SymbolLookup &&
            msg.LookupResult?.Table is { Rows.Count: > 0 };
        var groundedAnswer = outcome.Outcome == DialogueOutcome.Answered || noValueLookup
            ? GroundAgentProse(
                detectedIntent, msg.ScannerResult, msg.LookupResult, noValueLookup ? null : msg.AgentResponseText, consistencyContext)
            : unresolvedSymbolText ?? AiDialogueOutcomePolicy.ComposeSystemMessage(
                outcome,
                detectedIntent == DetectedIntent.Unknown ? null : msg.AgentResponseText);

        var analysisOffer = fallback.Kind == SymbolGroundedFallbackKind.OfferAnalysis ? fallback.Offer : null;
        if (analysisOffer is not null)
            groundedAnswer = $"{groundedAnswer}\n\n{fallback.Text}";

        var confidenceScore = CalculateConfidenceScore(
            msg.Request.CorrelationId, groundedAnswer, msg.LookupResult?.Table, explainableAnswer);

        // Feature 186: the generic non-answer, and (change «free-non-answers-and-where-questions») a where-question's
        // non-answer, may become a guide answer. Outcome, reason code, confidence, telemetry and billing inputs stay as
        // they are; off (the default) this is a no-op.
        var guideAnswer = await TryProductGuideAnswerAsync(msg, outcome, analysisOffer is not null, groundedAnswer, ct);
        if (!ReferenceEquals(guideAnswer, groundedAnswer) && clarificationRequired)
        {
            // Change «free-non-answers-and-where-questions»: the guide answer replaced a clarification, so the turn no
            // longer asks for a symbol. Clients show a clarification text before the answer, so it is cleared; the
            // outcome and reason code stay for telemetry.
            clarificationRequired = false;
            clarificationMessage = null;
        }
        groundedAnswer = guideAnswer;

        // Feature 121 change «follow-up-suggestion-pipeline»: the former if/else chain of eight follow-up services is now
        // the first eight providers of one Chain of Responsibility (same conditions, same order); new providers follow.
        // When no provider owns the answer, MessagePersistenceFunction falls back to the guidance service as before.
        var followUps = await followUpSuggestionPipeline.BuildAsync(new FollowUpSuggestionContext(
            msg.Request,
            detectedIntent,
            outcome.Outcome,
            outcome.ReplyLanguage,
            msg.SymbolSnapshotResult,
            msg.ProductRevenueMixResult,
            msg.MonthlyActivityTrendResult,
            msg.MonthlyProductTrendResult,
            msg.MonthlySalesQualityRankingResult,
            msg.FinancialStatementTableResult,
            msg.FinancialStatementAnalysisResult,
            msg.IndustryComparison,
            msg.ProductionSalesTrendResult,
            msg.SymbolComparisonCard), ct);
        var deterministicActions = followUps.Actions;
        var deterministicApplied = followUps.Applied;

        stepActivity?.SetTag("workflow.detected_intent", detectedIntent.ToString());
        stepActivity?.SetTag("workflow.clarification_required", clarificationRequired);
        stepActivity?.SetTag("workflow.outcome", outcome.Outcome.ToString());
        stepActivity?.SetTag("workflow.outcome_reason", outcome.ReasonCode);
        stepActivity?.SetTag("workflow.reply_language", outcome.ReplyLanguage);
        stepActivity?.SetTag("workflow.language_guard_applied", outcome.LanguageGuardApplied);

        return new ResultsComputedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
            msg.MemoryContext, msg.Reservation,
            msg.AgentResponseText, msg.ScannerResult, msg.LookupResult, msg.ComprehensiveAnalysisResult, msg.FinancialStatementAnalysisResult, msg.FinancialStatementTableResult, msg.ProductRevenueMixResult, msg.MonthlyActivityTrendResult,
            msg.MonthlySalesQualityRankingResult,
            msg.CompletionStatus, msg.FromCache, msg.ModelClient,
            detectedIntent, clarificationRequired, clarificationMessage,
            explainableAnswer, confidenceScore, groundedAnswer, msg.Usage,
            Outcome: outcome.Outcome,
            OutcomeReasonCode: outcome.ReasonCode,
            ReplyLanguage: outcome.ReplyLanguage,
            LanguageGuardApplied: outcome.LanguageGuardApplied,
            DisclosureListingResult: msg.DisclosureListingResult,
            PsVisualizationResult: msg.PsVisualizationResult,
            FinancialStatementValueSearchResult: msg.FinancialStatementValueSearchResult,
            MonthlyProductComparisonResult: msg.MonthlyProductComparisonResult,
            MonthlyProductTrendResult: msg.MonthlyProductTrendResult,
            SuggestedActions: deterministicActions,
            DeterministicSuggestionsApplied: deterministicApplied,
            SymbolSnapshotResult: msg.SymbolSnapshotResult,
            ValuationGaugeCards: msg.ValuationGaugeCards,
            OptionComparison: msg.OptionComparison,
            OptionAnalytics: msg.OptionAnalytics,
            GroundedAnalysisOffer: analysisOffer,
            ProductionSalesTrendResult: msg.ProductionSalesTrendResult,
            FundPortfolioCard: msg.FundPortfolioCard,
            FundHoldersCard: msg.FundHoldersCard,
            MajorShareholdersCard: msg.MajorShareholdersCard,
            ShareholderHoldingsCard: msg.ShareholderHoldingsCard,
            GreenValueBuyersCard: msg.GreenValueBuyersCard,
            FundCategoryListCard: msg.FundCategoryListCard,
            GreenValuationRankingCard: msg.GreenValuationRankingCard,
            SymbolComparisonCard: msg.SymbolComparisonCard,
            ImeSalesPreviewCard: msg.ImeSalesPreviewCard,
            ImeProductPriceCard: msg.ImeProductPriceCard,
            BaseChartAnswer: msg.BaseChartAnswer,
            TechnicalOverviewCard: msg.TechnicalOverviewCard,
            TechnicalScreenCard: msg.TechnicalScreenCard,
            TechnicalRadarCard: msg.TechnicalRadarCard);
    }

    /// <summary>
    /// Feature 162: the discussion reply is already grounded (numeric check) and in Persian, so no lexical intent
    /// detection, prose grounding or suggestion chips apply. Outcome telemetry still records the turn.
    /// </summary>
    private ResultsComputedMessage ComputeReportDiscussionResult(
        AgentExecutedMessage msg, ReportDiscussionTurn discussion, Activity? stepActivity)
    {
        var outcome = new DialogueOutcomeResult(discussion.Outcome, discussion.ReasonCode, "fa", null, false);
        outcomeTelemetry.Record(msg.Request, outcome,
            msg.Request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai", msg.Now);
        stepActivity?.SetTag("workflow.detected_intent", nameof(DetectedIntent.ReportDiscussion));
        stepActivity?.SetTag("workflow.outcome", discussion.Outcome.ToString());
        stepActivity?.SetTag("workflow.outcome_reason", discussion.ReasonCode);
        return new ResultsComputedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
            msg.MemoryContext, msg.Reservation,
            msg.AgentResponseText, null, null, null, null, null, null, null, null,
            msg.CompletionStatus, false, null,
            DetectedIntent.ReportDiscussion, false, null,
            null, null, msg.AgentResponseText, msg.Usage,
            Outcome: discussion.Outcome,
            OutcomeReasonCode: discussion.ReasonCode,
            ReplyLanguage: "fa",
            SuggestedActions: Array.Empty<SuggestedAction>(),
            DeterministicSuggestionsApplied: true,
            ReportDiscussion: discussion);
    }

    /// <summary>
    /// Feature 163 entry point, changed by «sol-deep-analysis-web-search» (FR-7, AC-8): an eligible non-answer about one
    /// company gets an analysis offer. No model call and no reservation happen here; an unexpected failure is logged
    /// and the turn keeps its original non-answer. Only identifiers and counts are logged.
    /// </summary>
    private async Task<SymbolGroundedFallbackResult> TrySymbolGroundedFallbackOfferAsync(
        AgentExecutedMessage msg, DialogueOutcomeResult outcome, CancellationToken ct)
    {
        if (symbolGroundedFallbackHandler is null ||
            !SymbolGroundedFallbackEligibility.MayReplace(outcome.Outcome, outcome.ReasonCode))
            return SymbolGroundedFallbackResult.UnchangedBecause("not_applicable");

        var request = msg.Request;
        try
        {
            var result = await symbolGroundedFallbackHandler.TryOfferAsync(
                new SymbolGroundedFallbackRequest(
                    request, outcome.Outcome, outcome.ReasonCode, outcome.ReplyLanguage,
                    ReportDiscussionApplied: msg.ReportDiscussion is not null),
                ct);
            if (result.Diagnostics?.Reason is not "disabled")
            {
                logger.LogInformation(
                    "Symbol-grounded fallback offer evaluated. Kind={Kind} Reason={Reason} OriginalReasonCode={OriginalReasonCode} " +
                    "FactCount={FactCount} OfferId={OfferId} CorrelationId={CorrelationId}",
                    result.Kind, result.Diagnostics?.Reason, outcome.ReasonCode, result.Diagnostics?.FactCount,
                    result.Offer?.OfferId, request.CorrelationId);
            }
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "Symbol-grounded fallback offer failed; keeping the original non-answer. FailureType={FailureType} CorrelationId={CorrelationId}",
                exception.GetType().Name, request.CorrelationId);
            return SymbolGroundedFallbackResult.UnchangedBecause("handler_failed");
        }
    }

    /// <summary>
    /// Feature 186 entry point (design-proposal §1): runs after the Feature 163 offer and replaces the reply text only
    /// when it is exactly the generic «این پرسش را نمی‌توانم…» text. Any unexpected failure keeps the text unchanged.
    /// </summary>
    private async Task<string?> TryProductGuideAnswerAsync(
        AgentExecutedMessage msg, DialogueOutcomeResult outcome, bool analysisOfferAttached, string? reply, CancellationToken ct)
    {
        if (productGuideFallbackHandler is not { Enabled: true } handler ||
            ProductGuideFallbackEligibility.CandidateKind(outcome.Outcome, reply, msg.Request) is not { } kind)
            return reply;

        var request = msg.Request;
        try
        {
            var result = await handler.TryAnswerAsync(
                new ProductGuideFallbackRequest(
                    request, outcome.Outcome, outcome.ReasonCode, outcome.ReplyLanguage,
                    ReportDiscussionApplied: msg.ReportDiscussion is not null,
                    AnalysisOfferAttached: analysisOfferAttached,
                    Kind: kind),
                ct);
            // Requirement 10 and change R5: one line per evaluated turn, with the reason a where-question was not
            // answered (answered_turn, symbol_present, …); no user identity and no question text.
            logger.LogInformation(
                "Product guide answer evaluated. Kind={Kind} Outcome={Outcome} Replaced={Replaced} Reason={Reason} Disposition={Disposition} ElapsedMs={ElapsedMs} " +
                "Channel={Channel} GuideVersion={GuideVersion} CorrelationId={CorrelationId}",
                kind, outcome.Outcome, result.Replaced, result.Reason, result.Disposition, result.ElapsedMilliseconds,
                request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                ProductGuideContent.Version, request.CorrelationId);
            return result.Text ?? reply;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "Product guide answer failed; keeping the original non-answer. FailureType={FailureType} CorrelationId={CorrelationId}",
                exception.GetType().Name, request.CorrelationId);
            return reply;
        }
    }

    /// <summary>
    /// The single arbiter of a 163 offer (FR-8): a billing operation id derived from the offer id, so its reservation
    /// key is unique to the offer. Exactly one confirm or cancel claims it, once.
    /// </summary>
    internal static Guid OfferBillingOperationId(Guid offerId) =>
        new(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes($"{offerId:N}:grounded_analysis_offer")).AsSpan(0, 16));

    /// <summary>
    /// Change «sol-deep-analysis-web-search» (design-proposal §6): resolves a <c>ga1:</c> confirm or cancel. The offer is
    /// read in the request's tenant and actor scope; an expired, unknown or already claimed offer never runs. Cancel
    /// claims the offer key at zero and settles at once. Confirm checks the balance without claiming (a short balance
    /// keeps the offer), claims the key with the analysis operation, runs the analysis once and settles once: the tier
    /// for an answer, zero for anything else. A second request for the same offer gets a zero-credit reply.
    /// </summary>
    private async Task<GroundedAnalysisOfferTurn> ResolveAnalysisOfferAsync(
        AiQueryRequest request, Guid conversationId, bool createConversation, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        if (createConversation || symbolGroundedFallbackHandler is not { OfferEnabled: true } handler ||
            !GroundedAnalysisOfferActions.TryParse(request.SuggestedActionId, out var offerId, out var confirm))
            return OfferReply(SymbolGroundedFallbackMessages.OfferExpired, GroundedAnalysisOfferReasonCodes.Expired);

        var pending = await handler.FindOfferAsync(conversationId, request.TenantId, request.ActorId, offerId, ct);
        if (pending is null || handler.IsExpired(pending.Offer))
            return LogOffer(OfferReply(SymbolGroundedFallbackMessages.OfferExpired, GroundedAnalysisOfferReasonCodes.Expired));

        var offerOperationId = OfferBillingOperationId(offerId);
        if (await ClaimedOfferReplyAsync(offerOperationId, ct) is { } claimed) return LogOffer(claimed);

        if (!confirm)
        {
            BillingReservationHandle? claim;
            try
            {
                claim = await billingFunctions.TryClaimOfferAsync(
                    request, offerOperationId, GroundedAnalysisBillingPolicy.OfferCancelOperationCode, ct);
            }
            catch (FinancialCopilot.Billing.BillingIdempotencyConflictException)
            {
                return LogOffer(await ClaimedOfferReplyAsync(offerOperationId, ct) ?? AlreadyResolvedReply());
            }

            var cancelUsage = claim is null
                ? null
                : await billingFunctions.FinalizeAsync(claim, GroundedAnalysisBillingPolicy.OfferCancelledCompletionStatus, false,
                    CancellationToken.None, executionRoute: SymbolGroundedFallbackExecutionRoute.Code);
            return LogOffer(OfferReply(SymbolGroundedFallbackMessages.OfferCancelled, GroundedAnalysisOfferReasonCodes.Cancelled,
                usage: cancelUsage));
        }

        var choice = request.AnalysisOptions?.Resolve(handler.DefaultChoice) ?? handler.DefaultChoice;
        // AC-10: the standard insufficient-credit response, and the offer stays confirmable until it expires.
        if (groundedAnalysisHints is not null && await groundedAnalysisHints.CoversAsync(request, choice, ct) == false)
            throw new FinancialCopilot.Billing.InsufficientCreditException();

        BillingReservationHandle? reservation;
        try
        {
            reservation = await billingFunctions.TryClaimOfferAsync(
                request, offerOperationId, GroundedAnalysisBillingPolicy.AnalysisOperationCode, ct);
        }
        catch (FinancialCopilot.Billing.BillingIdempotencyConflictException)
        {
            // Another request claimed this offer between the check above and this claim.
            return LogOffer(await ClaimedOfferReplyAsync(offerOperationId, ct) ?? AlreadyResolvedReply());
        }

        SymbolGroundedFallbackResult result;
        try
        {
            result = await handler.RunConfirmedAsync(request, pending, choice, ct, async (credits, token) =>
            {
                if (reservation is not null)
                    reservation = await billingFunctions.EnsureReservedCapacityAsync(reservation, credits, token);
            });
        }
        catch (FinancialCopilot.Billing.InsufficientCreditException)
        {
            // The reservation upgrader releases the hold itself when the tier preflight fails.
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (reservation is not null)
                await billingFunctions.FinalizeAsync(reservation, "CancelledBeforeExecution", false, CancellationToken.None,
                    executionRoute: SymbolGroundedFallbackExecutionRoute.Code);
            throw;
        }
        catch (Exception exception)
        {
            if (reservation is not null)
                await billingFunctions.FinalizeAsync(reservation, "ProviderFailed", false, CancellationToken.None,
                    executionRoute: SymbolGroundedFallbackExecutionRoute.Code);
            logger.LogWarning(
                "Grounded analysis offer failed. FailureType={FailureType} OfferId={OfferId} CorrelationId={CorrelationId}",
                exception.GetType().Name, offerId, request.CorrelationId);
            return OfferReply(SymbolGroundedFallbackMessages.AnalysisFailed, GroundedAnalysisOfferReasonCodes.NotAnswered,
                DialogueOutcome.TemporarilyUnavailable);
        }

        var completionStatus = result.Kind switch
        {
            SymbolGroundedFallbackKind.Answered => GroundedAnalysisBillingPolicy.AnsweredStatus(choice),
            _ when result.Diagnostics?.Reason?.StartsWith("model_unavailable", StringComparison.Ordinal) == true => "ProviderFailed",
            _ => SymbolGroundedFallbackBillingPolicy.NotAnsweredCompletionStatus
        };
        var usage = reservation is null
            ? null
            : await billingFunctions.FinalizeAsync(reservation, completionStatus, false, CancellationToken.None,
                executionRoute: SymbolGroundedFallbackExecutionRoute.Code);
        if (result.AnalysisFacts is { } facts)
            groundedAnalysisTelemetry?.Record(facts, completionStatus, result.Diagnostics?.Disposition ?? result.Kind.ToString(),
                Stopwatch.GetElapsedTime(started), request.CorrelationId);
        groundedAnalysisTelemetry?.RecordDataPack("163", result.Diagnostics?.DataFacts, result.Sources, request.CorrelationId);

        var turn = result.Kind switch
        {
            SymbolGroundedFallbackKind.Answered => new GroundedAnalysisOfferTurn(
                result.Text!, DialogueOutcome.Answered, DialogueOutcomeReasonCodes.None, completionStatus, usage,
                new SymbolGroundedFallbackAnswer(result.GroundingReport!, pending.Origin, result.AnalysisRun, result.Sources)),
            SymbolGroundedFallbackKind.OfferIncomeStatement => new GroundedAnalysisOfferTurn(
                result.Text!, DialogueOutcome.NoData, GroundedAnalysisOfferReasonCodes.NotAnswerable, completionStatus, usage,
                Suggestion: result.Suggestion),
            SymbolGroundedFallbackKind.Stale => WithFreshOffer(
                SymbolGroundedFallbackMessages.OfferChanged, DialogueOutcome.ClarificationNeeded,
                GroundedAnalysisOfferReasonCodes.Changed, completionStatus, usage, result.Offer),
            _ => WithFreshOffer(
                SymbolGroundedFallbackMessages.AnalysisFailed,
                completionStatus == "ProviderFailed" ? DialogueOutcome.TemporarilyUnavailable : DialogueOutcome.NoData,
                GroundedAnalysisOfferReasonCodes.NotAnswered, completionStatus, usage, result.Offer)
        };
        return LogOffer(turn, result);

        GroundedAnalysisOfferTurn WithFreshOffer(
            string text, DialogueOutcome outcome, string reasonCode, string status, UsageAccountingResult? turnUsage,
            GroundedAnalysisOffer? fresh) =>
            new(fresh is null ? text : $"{text}\n\n{handler.OfferText(fresh)}", outcome, reasonCode, status, turnUsage,
                NewOffer: fresh);

        GroundedAnalysisOfferTurn LogOffer(GroundedAnalysisOfferTurn reply, SymbolGroundedFallbackResult? run = null)
        {
            logger.LogInformation(
                "Grounded analysis offer resolved. Action={Action} Reason={Reason} Kind={Kind} RunReason={RunReason} " +
                "AnalysisTier={AnalysisTier} NumbersChecked={NumbersChecked} UngroundedNumbers={UngroundedNumbers} " +
                "OfferId={OfferId} ElapsedMs={ElapsedMs} CorrelationId={CorrelationId}",
                confirm ? "confirm" : "cancel", reply.ReasonCode, run?.Kind, run?.Diagnostics?.Reason, run?.AnalysisRun?.Tier,
                run?.Diagnostics?.NumbersChecked, run?.Diagnostics?.UngroundedNumbers, offerId,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, request.CorrelationId);
            return reply;
        }
    }

    /// <summary>The zero-credit reply when the offer key is already claimed: in progress, or done or cancelled.</summary>
    private async Task<GroundedAnalysisOfferTurn?> ClaimedOfferReplyAsync(Guid offerOperationId, CancellationToken ct) =>
        await billingFunctions.FindReservationStatusAsync(offerOperationId, ct) switch
        {
            null => null,
            "Reserved" => OfferReply(SymbolGroundedFallbackMessages.OfferInProgress, GroundedAnalysisOfferReasonCodes.InProgress),
            _ => AlreadyResolvedReply()
        };

    private static GroundedAnalysisOfferTurn AlreadyResolvedReply() =>
        OfferReply(SymbolGroundedFallbackMessages.OfferAlreadyResolved, GroundedAnalysisOfferReasonCodes.AlreadyResolved);

    private static GroundedAnalysisOfferTurn OfferReply(
        string text, string reasonCode, DialogueOutcome outcome = DialogueOutcome.NoData, UsageAccountingResult? usage = null) =>
        new(text, outcome, reasonCode, SymbolGroundedFallbackBillingPolicy.NotAnsweredCompletionStatus, usage);

    /// <summary>
    /// A resolved 163 offer action: the reply is already composed, settled and grounded, so no result tables, prose
    /// grounding or suggestion pipeline apply. An answer is persisted like a Report Discussion reply, with the hidden
    /// report, the non-answer it replaced and the confirmed offer id; a fresh offer is persisted for a retry.
    /// </summary>
    private ResultsComputedMessage ComputeOfferTurnResult(
        AgentExecutedMessage msg, GroundedAnalysisOfferTurn turn, Activity? stepActivity)
    {
        var outcome = new DialogueOutcomeResult(turn.Outcome, turn.ReasonCode, "fa", null, false);
        outcomeTelemetry.Record(msg.Request, outcome,
            msg.Request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai", msg.Now);
        var answered = turn.Answer is not null;
        stepActivity?.SetTag("workflow.detected_intent", answered ? nameof(DetectedIntent.ReportDiscussion) : nameof(DetectedIntent.Unknown));
        stepActivity?.SetTag("workflow.outcome", outcome.Outcome.ToString());
        stepActivity?.SetTag("workflow.outcome_reason", outcome.ReasonCode);
        if (turn.Answer is { } answer)
        {
            stepActivity?.SetTag("symbol_grounded_fallback.original_outcome", answer.Origin.Outcome.ToString());
            stepActivity?.SetTag("symbol_grounded_fallback.original_reason", answer.Origin.ReasonCode);
        }
        return new ResultsComputedMessage(
            msg.Request, msg.ConversationId, msg.CreateConversation, msg.Now,
            msg.MemoryContext, null,
            turn.Text, null, null, null, null, null, null, null, null,
            turn.CompletionStatus, false, null,
            answered ? DetectedIntent.ReportDiscussion : DetectedIntent.Unknown, false, null,
            null, null, turn.Text, turn.Usage,
            Outcome: outcome.Outcome,
            OutcomeReasonCode: outcome.ReasonCode,
            ReplyLanguage: "fa",
            SuggestedActions: turn.Suggestion is { } suggestion ? [suggestion] : Array.Empty<SuggestedAction>(),
            DeterministicSuggestionsApplied: true,
            SymbolGroundedFallback: turn.Answer,
            GroundedAnalysisOffer: turn.NewOffer,
            OfferTurn: turn);
    }

    private void RecordRoutingDiagnostic(
        AgentExecutedMessage msg,
        DetectedIntent detectedIntent,
        DialogueOutcomeResult outcome,
        ISemanticRoutingDiagnosticSink? diagnosticSink)
    {
        if (diagnosticSink is null ||
            (msg.Request.SemanticFrame is null && msg.Request.SemanticShadowFrame is null))
            return;

        try
        {
            var frame = msg.Request.SemanticFrame ?? msg.Request.SemanticShadowFrame!;
            var legacyCapability = frame.LegacyCapability ?? SemanticRouteMapping.FromIntent(detectedIntent);
            var rollout = semanticRolloutCoordinator.Decide(
                frame.CapabilityCode,
                msg.Request.ActorId.ToString("N"));
            var semanticExecution = msg.Request.SemanticFrame is not null;
            var actualExecutedCapability = semanticExecution ? frame.CapabilityCode : legacyCapability;
            var executionSource = semanticExecution ? "Semantic" : "Legacy";
            var usageSummary = usageAccumulator.GetSummary(msg.Request.CorrelationId);
            var status = frame.SemanticStatus;

            if (semanticExecution && outcome.Outcome is DialogueOutcome.TemporarilyUnavailable or DialogueOutcome.Failed)
            {
                status = outcome.ReasonCode == DialogueOutcomeReasonCodes.ProviderOrToolTimeout
                    ? "Timeout"
                    : "ProviderError";
            }

            diagnosticSink.Record(SemanticRoutingTelemetryFactory.CreateDiagnostic(
                msg.Request,
                frame,
                rollout.Mode,
                actualExecutedCapability,
                executionSource,
                usageSummary?.ProviderKey,
                usageSummary?.ModelKey,
                status,
                legacyCapability,
                frame.LegacyConfidence,
                msg.ExecutedFrame ?? (semanticExecution ? frame : null)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            try
            {
                logger.LogWarning(
                    "Semantic routing telemetry failed; continuing the chat response. " +
                    "OperationId={OperationId} CorrelationId={CorrelationId} FailureType={FailureType}",
                    msg.Request.BillingOperationId,
                    msg.Request.CorrelationId,
                    exception.GetType().Name);
            }
            catch
            {
                // A diagnostic logging failure must not become a chat failure.
            }
        }
    }

    private async ValueTask<AgentExecutedMessage> ExecuteLegacyProductCapabilityAsync(
        BillingReservedMessage msg,
        ValidatedQueryFrame frame,
        CancellationToken ct)
    {
        var request = msg.Request;
        var execution = await semanticCapabilityDispatcher.DispatchAsync(
            frame,
            new QueryExecutionContext(
                request.TenantId,
                request.ActorId,
                msg.ConversationId,
                request.CorrelationId,
                frame.Interpretation.ReplyLanguage,
                msg.Now,
                request.ScannerPage,
                request.ScannerPageSize,
                request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                request.ActorType,
                request.AuthenticationMode,
                request.UserId,
                request.ApiClientId,
                request.Context?.MonthlyActivityTrendReportYear,
                request.Context?.MonthlyActivityTrendReportMonth),
            ct);

        UsageAccountingResult? usage = null;
        if (msg.Reservation is not null)
        {
            usage = await billingFunctions.FinalizeAsync(
                msg.Reservation,
                SemanticBillingCompletionStatus.For(execution.Status),
                false,
                CancellationToken.None);
        }

        var summary = execution.Payload switch
        {
            ProductSalesValuePayload value => BuildProductSalesValueContent(value),
            MonthlyProductTrendResult trend => BuildMonthlyProductTrendContent(trend),
            _ => AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
                SemanticDialogueOutcome(execution.Status),
                execution.ReasonCode,
                frame.Interpretation.ReplyLanguage,
                null,
                false))
        };

        return new AgentExecutedMessage(
            request,
            msg.ConversationId,
            msg.CreateConversation,
            msg.Now,
            msg.MemoryContext,
            msg.Reservation,
            summary,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            SemanticBillingCompletionStatus.For(execution.Status),
            false,
            null,
            usage,
            SemanticOutcome: SemanticDialogueOutcome(execution.Status),
            SemanticOutcomeReasonCode: execution.ReasonCode,
            SemanticReplyLanguage: frame.Interpretation.ReplyLanguage,
            MonthlyProductTrendResult: execution.Payload as MonthlyProductTrendResult,
            ExecutedFrame: frame);
    }

    private void RecordCanaryEvidence(
        AgentExecutedMessage msg,
        DetectedIntent detectedIntent,
        DialogueOutcomeResult outcome,
        ISemanticRoutingCanaryTelemetrySink? telemetrySink)
    {
        if (telemetrySink is null || msg.Request.SemanticFrame is not { } frame)
            return;

        var actorKey = msg.Request.ActorId.ToString("N");
        var decision = semanticRolloutCoordinator.Decide(frame.CapabilityCode, actorKey);
        if (decision.Mode != SemanticRoutingMode.Canary || decision.InCanaryCohort != true)
            return;

        var legacyRoute = SemanticRouteMapping.FromIntent(detectedIntent);
        var providerModelVersion = msg.ModelClient is null
            ? "semantic-deterministic"
            : $"{msg.ModelClient.Descriptor.ProviderKey}/{msg.ModelClient.Descriptor.ModelKey}";
        var context = SemanticRoutingTelemetryFactory.FromFrame(
            msg.Request,
            frame,
            legacyRoute,
            frame.CapabilityCode,
            decision.Mode,
            providerModelVersion);
        var entitySlots = frame.Slots.Where(slot => slot.Type is
            QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols or QuerySlotType.Product).ToArray();
        var entityResolution = entitySlots.Length == 0
            ? "NotApplicable"
            : entitySlots.All(slot => slot.ValidationState == QuerySlotValidationState.Valid)
                ? "Resolved"
                : "Failed";
        var category = outcome.Outcome switch
        {
            DialogueOutcome.TemporarilyUnavailable or DialogueOutcome.Failed => SemanticRoutingDisagreementCategory.SEMANTIC_UNAVAILABLE,
            DialogueOutcome.Unsupported => SemanticRoutingDisagreementCategory.UNSUPPORTED,
            _ when entityResolution == "Failed" => SemanticRoutingDisagreementCategory.ENTITY_RESOLUTION_DIFFERENCE,
            _ when string.Equals(legacyRoute, frame.CapabilityCode, StringComparison.Ordinal) => SemanticRoutingDisagreementCategory.AGREE,
            _ => SemanticRoutingDisagreementCategory.AMBIGUOUS
        };
        var correctness = outcome.Outcome switch
        {
            DialogueOutcome.Answered or DialogueOutcome.PartialAnswer => "CORRECT",
            DialogueOutcome.NoData => "EXPECTED_NO_DATA",
            DialogueOutcome.ClarificationNeeded or DialogueOutcome.DisambiguationNeeded => "EXPECTED_CLARIFICATION",
            DialogueOutcome.TemporarilyUnavailable or DialogueOutcome.Failed => "PROVIDER_FAILURE",
            DialogueOutcome.Unsupported => "LEGACY_FALLBACK",
            _ => "INCORRECT"
        };
        var usage = msg.Usage;
        var latency = routingLatencySink?.Snapshot()
            .FirstOrDefault(sample => string.Equals(sample.CorrelationId, msg.Request.CorrelationId, StringComparison.Ordinal));
        var semanticBillingReservationObserved = msg.Reservation is not null ||
            msg.Request.SemanticFrame is not null && usage is not null;
        var semanticUsageSeparable = msg.Request.SemanticFrame is not null &&
            msg.ModelClient is null && usage is not null;
        telemetrySink.Record(new SemanticRoutingCanarySample(
            msg.Request.CorrelationId,
            SemanticRoutingTelemetryFactory.ActorCohortKeyHash(actorKey),
            "Canary",
            decision.CohortBucket,
            frame.CapabilityCode,
            decision.Mode,
            decision.ExecuteSemanticRoute,
            context.QueryHash,
            context.SemanticIntent,
            context.SemanticCandidate,
            context.LegacyCapability,
            context.ArbitrationPreferredCandidate,
            context.ArbitrationReason,
            context.ResolvedEntities,
            frame.CapabilityCode,
            category,
            correctness,
            entityResolution,
            msg.SemanticOutcome?.ToString() ?? msg.CompletionStatus,
            semanticBillingReservationObserved,
            usage is not null,
            usage?.CreditsCharged,
            usage?.ProviderName,
            usage?.ModelName,
            usage?.PromptTokens,
            usage?.CompletionTokens,
            usage?.TotalTokens,
            usage?.EstimatedCost,
            SemanticUsageSeparable: semanticUsageSeparable,
            RecordedAtUtc: timeProvider.GetUtcNow(),
            ProviderFailureCode: latency?.ProviderFailureCode));
    }

    private async ValueTask<ResultsComputedMessage> ExecuteSideEffectsStepAsync(
        ResultsComputedMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step5.SideEffects");

        if (msg.LookupResult?.Table is not null)
            await feedbackFunction.TryCollectAsync(
                msg.Request, msg.LookupResult.Table, msg.Now, CancellationToken.None);

        await memoryAdapter.RecordAuditAsync(
            msg.MemoryContext, msg.Request.TenantId, msg.Request.ActorId,
            msg.Request.CorrelationId, msg.Now, CancellationToken.None);

        return msg;
    }

    private async ValueTask<PersistenceCompletedMessage> ExecutePersistenceStepAsync(
        ResultsComputedMessage msg, CancellationToken ct)
    {
        using var stepActivity = ActivitySource.StartActivity("Step6.Persistence");

        var textAnswer = msg.DetectedIntent is DetectedIntent.Unknown or DetectedIntent.ComprehensiveAnalysis or DetectedIntent.ProductRevenueMix or DetectedIntent.MonthlyActivityTrend or DetectedIntent.MonthlyProductComparison or DetectedIntent.MonthlyProductTrend or DetectedIntent.MonthlySalesQualityRanking or DetectedIntent.DisclosureListing or DetectedIntent.FinancialStatementPeriodAnalysis or DetectedIntent.FinancialStatementTableLookup or DetectedIntent.PersonalizedInsightExplanation or DetectedIntent.PsGaugeVisualization or DetectedIntent.FinancialStatementValueSearch or DetectedIntent.ValuationGauges or DetectedIntent.OptionComparison or DetectedIntent.OptionContractAnalysis or DetectedIntent.OptionVolatility or DetectedIntent.OptionScenario or DetectedIntent.OptionScreen or DetectedIntent.OptionUnderlyings or DetectedIntent.OptionHedge or DetectedIntent.OptionSelection or DetectedIntent.ProductionSalesTrend or DetectedIntent.FundPortfolio or DetectedIntent.FundHolders or DetectedIntent.MajorShareholders or DetectedIntent.ShareholderHoldings or DetectedIntent.GreenValueFundBuyers or DetectedIntent.GreenValueMajorHolderBuyers or DetectedIntent.FundCategoryList or DetectedIntent.GreenValuationRanking or DetectedIntent.ImeSalesPreview or DetectedIntent.ImeProductPrice or DetectedIntent.TechnicalOverview or DetectedIntent.TechnicalScreen or DetectedIntent.TechnicalRadar
            ? msg.AgentResponseText
            : null;
        var responseTextAnswer = msg.DetectedIntent is DetectedIntent.SymbolLookup or DetectedIntent.ComprehensiveAnalysis or DetectedIntent.ProductRevenueMix or DetectedIntent.MonthlyActivityTrend or DetectedIntent.MonthlyProductComparison or DetectedIntent.MonthlyProductTrend or DetectedIntent.MonthlySalesQualityRanking or DetectedIntent.DisclosureListing or DetectedIntent.FinancialStatementPeriodAnalysis or DetectedIntent.FinancialStatementTableLookup or DetectedIntent.PersonalizedInsightExplanation or DetectedIntent.PsGaugeVisualization or DetectedIntent.FinancialStatementValueSearch or DetectedIntent.ValuationGauges or DetectedIntent.OptionComparison or DetectedIntent.OptionContractAnalysis or DetectedIntent.OptionVolatility or DetectedIntent.OptionScenario or DetectedIntent.OptionScreen or DetectedIntent.OptionUnderlyings or DetectedIntent.OptionHedge or DetectedIntent.OptionSelection or DetectedIntent.ProductionSalesTrend or DetectedIntent.FundPortfolio or DetectedIntent.FundHolders or DetectedIntent.MajorShareholders or DetectedIntent.ShareholderHoldings or DetectedIntent.GreenValueFundBuyers or DetectedIntent.GreenValueMajorHolderBuyers or DetectedIntent.FundCategoryList or DetectedIntent.GreenValuationRanking or DetectedIntent.ImeSalesPreview or DetectedIntent.ImeProductPrice or DetectedIntent.TechnicalOverview or DetectedIntent.TechnicalScreen or DetectedIntent.TechnicalRadar
            ? msg.GroundedAnswer
            : textAnswer;

        if (msg.Outcome != DialogueOutcome.Answered && msg.Outcome != DialogueOutcome.PartialAnswer)
            responseTextAnswer = msg.GroundedAnswer;

        // Feature 162: a discussion reply is the text itself. It is not a capability task, so the conversation task
        // state is left as it was (the dialogue gate did not run for this turn).
        var isReportDiscussion = msg.ReportDiscussion is { Kind: ReportDiscussionTurnKind.Reply };
        if (isReportDiscussion || msg.OfferTurn is not null)
            responseTextAnswer = msg.AgentResponseText;
        else
        {
            // Feature 163: the fallback answer is the text itself; the dialogue gate ran, so its outcome is recorded.
            if (msg.SymbolGroundedFallback is not null)
                responseTextAnswer = msg.AgentResponseText;
            await dialogueGate.RecordOutcomeAsync(
                msg.Request, msg.ConversationId, msg.ClarificationRequired, msg.OutcomeReasonCode, ct);
        }

        // Change «sol-deep-analysis-web-search»: null while analysis is off, so old behaviour stores nothing new.
        bool? analysisAvailable = groundedAnalysisHints is { Enabled: true } ? NextQuestionMayBeDiscussed(msg) : null;

        var persistedExchange = await persistenceFunction.PersistAsync(
            msg.ConversationId, msg.Request,
            msg.DetectedIntent, msg.ClarificationRequired, msg.ClarificationMessage,
            responseTextAnswer,
            msg.ScannerResult?.Plan, msg.ScannerResult?.Table,
            msg.LookupResult?.Table,
            msg.ExplainableAnswer, msg.ConfidenceScore, msg.Usage,
            msg.MemoryContext, msg.GroundedAnswer,
            msg.CreateConversation, ct,
            outcome: msg.Outcome,
            outcomeReasonCode: msg.OutcomeReasonCode,
            replyLanguage: msg.ReplyLanguage,
            languageGuardApplied: msg.LanguageGuardApplied,
            comprehensiveAnalysisResult: msg.ComprehensiveAnalysisResult?.QueryResponse,
            financialStatementAnalysisResult: msg.FinancialStatementAnalysisResult,
            financialStatementTableResult: msg.FinancialStatementTableResult,
            productRevenueMixResult: msg.ProductRevenueMixResult,
            monthlyActivityTrendResult: msg.MonthlyActivityTrendResult,
            monthlySalesQualityRankingResult: msg.MonthlySalesQualityRankingResult,
            monthlyProductComparisonResult: msg.MonthlyProductComparisonResult,
            financialStatementValueSearchResult: msg.FinancialStatementValueSearchResult,
            monthlyProductTrendResult: msg.MonthlyProductTrendResult,
             symbolSnapshotResult: msg.SymbolSnapshotResult,
             valuationGaugeCards: msg.ValuationGaugeCards,
             optionComparison: msg.OptionComparison,
             optionAnalytics: msg.OptionAnalytics,
             productionSalesTrendResult: msg.ProductionSalesTrendResult,
             fundPortfolioCard: msg.FundPortfolioCard,
             fundHoldersCard: msg.FundHoldersCard,
             majorShareholdersCard: msg.MajorShareholdersCard,
             shareholderHoldingsCard: msg.ShareholderHoldingsCard,
             greenValueBuyersCard: msg.GreenValueBuyersCard,
             fundCategoryListCard: msg.FundCategoryListCard,
             greenValuationRankingCard: msg.GreenValuationRankingCard,
             symbolComparisonCard: msg.SymbolComparisonCard,
             imeSalesPreviewCard: msg.ImeSalesPreviewCard,
             imeProductPriceCard: msg.ImeProductPriceCard,
             technicalOverviewCard: msg.TechnicalOverviewCard,
             technicalScreenCard: msg.TechnicalScreenCard,
             technicalRadarCard: msg.TechnicalRadarCard,
             disclosureListingResult: msg.DisclosureListingResult,
             psVisualizationResult: msg.PsVisualizationResult,
             deterministicSuggestedActions: msg.SuggestedActions,
             deterministicSuggestionsApplied: msg.DeterministicSuggestionsApplied,
             reportDiscussion: isReportDiscussion ? msg.ReportDiscussion!.Marker : msg.Request.ReportDiscussionHandBack,
             groundingReport: msg.SymbolGroundedFallback?.GroundingReport,
             fallbackOf: msg.SymbolGroundedFallback?.Origin,
             groundedAnalysisOffer: msg.GroundedAnalysisOffer,
             groundedAnalysisRun: isReportDiscussion ? msg.ReportDiscussion!.AnalysisRun : msg.SymbolGroundedFallback?.AnalysisRun,
             externalSources: AnswerSources(msg),
             // OQ-113 (a): one decision, stored so the conversation's messages endpoint returns the same hint.
             groundedAnalysisAvailable: analysisAvailable);

        var groundedAnalysisHint = groundedAnalysisHints is null
            ? null
            : await groundedAnalysisHints.CreateAsync(msg.Request, analysisAvailable == true,
                msg.GroundedAnalysisOffer, CancellationToken.None,
                GroundedAnalysisHintFactory.UsesMonthlySalesDefaults(
                    msg.MonthlyActivityTrendResult is not null,
                    msg.ReportDiscussion?.Marker ?? msg.Request.ReportDiscussionHandBack));

        var disclosures = msg.MemoryContext.Disclosures.Count > 0 ? msg.MemoryContext.Disclosures : null;

        return new PersistenceCompletedMessage(
            msg.Request, msg.ConversationId,
            persistedExchange.UserMessageId, persistedExchange.AssistantMessageId,
            msg.DetectedIntent, msg.ClarificationRequired, msg.ClarificationMessage,
            msg.ScannerResult, msg.LookupResult, msg.ComprehensiveAnalysisResult, msg.FinancialStatementAnalysisResult, msg.FinancialStatementTableResult, msg.ProductRevenueMixResult, msg.MonthlyActivityTrendResult,
            msg.MonthlySalesQualityRankingResult,
            msg.ExplainableAnswer, msg.ConfidenceScore,
            responseTextAnswer, msg.Usage, disclosures, msg.ModelClient,
            msg.Request.CorrelationId,
            msg.Outcome, msg.OutcomeReasonCode, msg.ReplyLanguage, msg.LanguageGuardApplied,
             DisclosureListingResult: msg.DisclosureListingResult,
             PsVisualizationResult: msg.PsVisualizationResult,
             MonthlyProductComparisonResult: msg.MonthlyProductComparisonResult,
             FinancialStatementValueSearchResult: msg.FinancialStatementValueSearchResult,
             MonthlyProductTrendResult: msg.MonthlyProductTrendResult,
             SuggestedActions: persistedExchange.SuggestedActions,
             DeterministicSuggestionsApplied: msg.DeterministicSuggestionsApplied,
             SymbolSnapshotResult: msg.SymbolSnapshotResult,
             ValuationGaugeCards: msg.ValuationGaugeCards,
             OptionComparison: msg.OptionComparison,
            OptionAnalytics: msg.OptionAnalytics,
             ProductionSalesTrendResult: msg.ProductionSalesTrendResult,
             FundPortfolioCard: msg.FundPortfolioCard,
             FundHoldersCard: msg.FundHoldersCard,
             MajorShareholdersCard: msg.MajorShareholdersCard,
             ShareholderHoldingsCard: msg.ShareholderHoldingsCard,
             GreenValueBuyersCard: msg.GreenValueBuyersCard,
             FundCategoryListCard: msg.FundCategoryListCard,
             GreenValuationRankingCard: msg.GreenValuationRankingCard,
             SymbolComparisonCard: msg.SymbolComparisonCard,
             ImeSalesPreviewCard: msg.ImeSalesPreviewCard,
             ImeProductPriceCard: msg.ImeProductPriceCard,
             BaseChartAnswer: msg.BaseChartAnswer,
             TechnicalOverviewCard: msg.TechnicalOverviewCard,
             TechnicalScreenCard: msg.TechnicalScreenCard,
             TechnicalRadarCard: msg.TechnicalRadarCard,
             GroundedAnalysis: groundedAnalysisHint,
             Sources: AnswerSources(msg));
    }

    /// <summary>Change «sol-deep-analysis-web-search» (FR-10): the verified external sources an answer cited.</summary>
    private static IReadOnlyList<ExternalSource>? AnswerSources(ResultsComputedMessage msg) =>
        msg.ReportDiscussion is { Kind: ReportDiscussionTurnKind.Reply } discussion
            ? discussion.Sources
            : msg.SymbolGroundedFallback?.Sources;

    /// <summary>
    /// Change «sol-deep-analysis-web-search» (design-proposal §7): the analysis controls are shown when the next question
    /// may be answered by Report Discussion — the same rule <see cref="ActiveReportResolver"/> applies to the history:
    /// this turn shows a discussable report, is a discussion or fallback turn, or handed back without leaving the report.
    /// </summary>
    private bool NextQuestionMayBeDiscussed(ResultsComputedMessage msg)
    {
        if (reportDiscussionHandler is not { IsEnabled: true, AnalysisEnabled: true }) return false;
        if (msg.ReportDiscussion is { Kind: ReportDiscussionTurnKind.Reply } || msg.SymbolGroundedFallback is not null)
            return true;
        if (msg.Outcome is DialogueOutcome.Answered or DialogueOutcome.PartialAnswer &&
            ActiveReportResolver.Discussable(msg.FinancialStatementTableResult, msg.MonthlyActivityTrendResult) is not null)
            return true;
        return msg.Request.ReportDiscussionHandBack is { DeactivatesReport: false };
    }

    private static AiQueryResponse BuildFinalResponse(PersistenceCompletedMessage msg)
    {
        var providerSelection = msg.ModelClient is null
            ? "semantic-deterministic"
            : $"{msg.ModelClient.Descriptor.ProviderKey}/{msg.ModelClient.Descriptor.ModelKey}";

        return new AiQueryResponse(
            msg.ConversationId,
            msg.UserMessageId,
            msg.AssistantMessageId,
            msg.DetectedIntent,
            msg.ScannerResult?.Plan,
            msg.ScannerResult?.Table,
            msg.LookupResult?.Table,
            msg.ExplainableAnswer,
            msg.ConfidenceScore,
            msg.TextAnswer,
            msg.ClarificationRequired,
            msg.ClarificationMessage,
            msg.Usage,
            msg.Disclosures,
            AiOrchestrationMode: "MicrosoftAgentFrameworkV2",
            WorkflowVersion: "2",
            ProviderSelection: providerSelection,
            ProviderFallbackOccurred: false,
            WorkflowCorrelationId: msg.WorkflowCorrelationId,
            ComprehensiveAnalysisResult: msg.ComprehensiveAnalysisResult?.QueryResponse,
            FinancialStatementAnalysisResult: msg.FinancialStatementAnalysisResult,
            FinancialStatementTableResult: msg.FinancialStatementTableResult,
            ProductRevenueMixResult: msg.ProductRevenueMixResult,
            MonthlyActivityTrendResult: msg.MonthlyActivityTrendResult,
            MonthlySalesQualityRankingResult: msg.MonthlySalesQualityRankingResult,
            MonthlyProductComparisonResult: msg.MonthlyProductComparisonResult,
            MonthlyProductTrendResult: msg.MonthlyProductTrendResult,
            SymbolSnapshotResult: msg.SymbolSnapshotResult,
            ValuationGaugeCards: msg.ValuationGaugeCards,
            OptionComparison: msg.OptionComparison,
            OptionAnalytics: msg.OptionAnalytics,
            ProductionSalesTrendResult: msg.ProductionSalesTrendResult,
            FundPortfolioCard: msg.FundPortfolioCard,
            FundHoldersCard: msg.FundHoldersCard,
            MajorShareholdersCard: msg.MajorShareholdersCard,
            ShareholderHoldingsCard: msg.ShareholderHoldingsCard,
            GreenValueBuyersCard: msg.GreenValueBuyersCard,
            FundCategoryListCard: msg.FundCategoryListCard,
            GreenValuationRankingCard: msg.GreenValuationRankingCard,
            SymbolComparisonCard: msg.SymbolComparisonCard,
            ImeSalesPreviewCard: msg.ImeSalesPreviewCard,
            ImeProductPriceCard: msg.ImeProductPriceCard,
            BaseChartAnswer: msg.BaseChartAnswer,
            TechnicalOverviewCard: msg.TechnicalOverviewCard,
            TechnicalScreenCard: msg.TechnicalScreenCard,
            TechnicalRadarCard: msg.TechnicalRadarCard,
            DisclosureListingResult: msg.DisclosureListingResult,
            PsVisualizationResult: msg.PsVisualizationResult,
            Outcome: msg.Outcome,
            OutcomeReasonCode: msg.OutcomeReasonCode,
            ReplyLanguage: msg.ReplyLanguage,
            LanguageGuardApplied: msg.LanguageGuardApplied,
            SuggestedActions: msg.SuggestedActions,
            SemanticCapabilityCode: EffectiveSemanticCapabilityCode(msg.Request),
            SemanticRegistryVersion: EffectiveSemanticRegistryVersion(msg.Request),
            FinancialStatementValueSearchResult: msg.FinancialStatementValueSearchResult,
            GroundedAnalysis: msg.GroundedAnalysis,
            Sources: msg.Sources,
            EntityCorrection: msg.Request.SemanticFrame?.EntityCorrection,
            QuestionRewrite: msg.Request.QuestionRewrite is { } rewrite && QuestionRewrite.IsShownFor(msg.Outcome) ? rewrite : null);
    }

    private static string? EffectiveSemanticCapabilityCode(AiQueryRequest request) =>
        request.SemanticFrame?.CapabilityCode ??
        request.SemanticShadowFrame?.CapabilityCode ??
        (ProductSemanticIntentRules.LooksLikeProductSalesTrend(request.Message)
            ? "product_sales_trend"
            : ProductSemanticIntentRules.LooksLikeProductSalesValue(request.Message)
            ? "product_sales_value"
            : MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(request.Message)
            ? "monthly_product_trend"
            : MonthlyProductComparisonIntentRules.LooksLikeMonthlyProductComparisonQuery(request.Message)
            ? "monthly_product_comparison"
            : null);

    private static int? EffectiveSemanticRegistryVersion(AiQueryRequest request) =>
        request.SemanticFrame?.RegistryVersion ??
        request.SemanticShadowFrame?.RegistryVersion ??
        (ProductSemanticIntentRules.LooksLikeProductSalesTrend(request.Message) ||
         ProductSemanticIntentRules.LooksLikeProductSalesValue(request.Message) ||
         MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(request.Message) ||
         MonthlyProductComparisonIntentRules.LooksLikeMonthlyProductComparisonQuery(request.Message)
            ? 1
            : null);

    private static string BuildPsGaugeContent(string symbol, PsVisualizationResult? result)
    {
        if (result is null)
            return $"داده‌ای برای نمایش گیج P/S نماد {symbol} در پایگاه داده موجود نیست.";
        if (result.TtmPs.Value is decimal value)
            return $"گیج P/S نماد {result.CompanySymbol}: مقدار TTM برابر {value:0.00} است. وضعیت داده: {result.Status}.";
        return $"داده‌ای برای نمایش گیج P/S نماد {result.CompanySymbol} موجود نیست (وضعیت: {result.Status}).";
    }

    private static string BuildDisclosureListingContent(DisclosureListingResult result)
    {
        if (result.Items.Count == 0)
            return "اطلاعیه‌ای با فیلترهای درخواستی یافت نشد.";

        var lines = result.Items.Select((item, index) =>
            $"{index + 1}. {item.Symbol ?? item.CompanyName ?? "—"} | {item.Title} | دریافت: {item.ReceivedAt:yyyy-MM-dd HH:mm}");
        var suffix = result.HasNextPage ? $"\nصفحه {result.Page} از {result.TotalPages} — نتایج بیشتری وجود دارد." : string.Empty;
        return $"فهرست اطلاعیه‌های منتشرشده:\n{string.Join("\n", lines)}{suffix}\nاین فهرست صرفاً اطلاع‌رسانی است و توصیهٔ خرید یا فروش نیست.";
    }

    private static string BuildProductRevenueMixContent(ProductRevenueMixResponse result)
    {
        var sb = new StringBuilder();
        var companyLabel = result.CompanyName is not null
            ? $"{result.CompanyName} ({result.CompanySymbol})"
            : result.CompanySymbol;

        sb.AppendLine($"### ترکیب درآمد محصولات — {companyLabel}");
        sb.AppendLine($"دوره: {result.ReportYear}/{result.ReportMonth:D2}");
        sb.AppendLine();
        sb.AppendLine("| ردیف | محصول | فروش (تومان) | سهم (٪) | غالب |");
        sb.AppendLine("|------|-------|------------|---------|------|");

        foreach (var product in result.Products)
        {
            var dominant = product.IsDominantProduct ? "✓" : "";
            sb.AppendLine($"| {product.Rank} | {product.ProductName} | {ToToman(product.SalesAmount):N0} | {product.RevenueSharePercentage:F1}٪ | {dominant} |");
        }

        return sb.ToString().TrimEnd();
    }

    // Persisted product sales are in million rials; display them as tomans.
    private static decimal ToToman(decimal millionRial) => millionRial * 100_000m;

    internal static string BuildMonthlyActivityTrendContent(MonthlyActivityTrendResponse result)
    {
        var sb = new StringBuilder();
        var companyLabel = result.CompanyName is not null
            ? $"{result.CompanyName} ({result.CompanySymbol})"
            : result.CompanySymbol;

        if (result.RequestedPeriod is not null)
            sb.AppendLine($"بازه درخواستی: {result.RequestedPeriod}");

        sb.AppendLine($"### روند فروش ماهانه - {companyLabel}");
        sb.AppendLine($"آخرین دوره گزارش: {result.LatestReportYear}/{result.LatestReportMonth:D2} | واحد: {result.UnitLabelFa}");
        sb.AppendLine();

        if (result.LatestMonthlySalesAmount.HasValue)
            sb.AppendLine($"**خلاصه آخرین ماه:** فروش {FormatTrendAmount(result.LatestMonthlySalesAmount.Value)} {result.UnitLabelFa}");

        if (result.SalesAmountMomGrowthPercent.HasValue)
        {
            var momSign = result.SalesAmountMomGrowthPercent.Value >= 0 ? "+" : string.Empty;
            sb.AppendLine($"**تغییر نسبت به ماه قبل:** {momSign}{result.SalesAmountMomGrowthPercent.Value:F1}٪");
        }
        else if (result.PreviousMonthSalesAmount is null)
        {
            sb.AppendLine("**تغییر نسبت به ماه قبل:** دادهٔ ماه قبل موجود نیست.");
        }
        else
        {
            sb.AppendLine("**تغییر نسبت به ماه قبل:** با دادهٔ موجود قابل محاسبه نیست.");
        }

        if (result.UnsupportedParts.Count > 0)
            sb.AppendLine($"بخش‌های اجرا‌نشده: {string.Join("، ", result.UnsupportedParts)}");

        if (result.SameMonthPreviousYearSalesAmount.HasValue)
        {
            if (result.SalesAmountYoYGrowthPercent.HasValue)
            {
                var sign = result.SalesAmountYoYGrowthPercent.Value >= 0 ? "+" : "";
                sb.AppendLine($"**مقایسه با ماه مشابه سال قبل:** {FormatTrendAmount(result.SameMonthPreviousYearSalesAmount.Value)} {result.UnitLabelFa} ({sign}{result.SalesAmountYoYGrowthPercent.Value:F1}٪)");
            }
            else
            {
                sb.AppendLine($"**مقایسه با ماه مشابه سال قبل:** {FormatTrendAmount(result.SameMonthPreviousYearSalesAmount.Value)} {result.UnitLabelFa}");
            }
        }

        if (result.Average12MonthSalesAmount.HasValue)
        {
            var vsAvgText = result.SalesVsAverage12MonthPercent.HasValue
                ? $" ({(result.SalesVsAverage12MonthPercent.Value >= 0 ? "+" : "")}{result.SalesVsAverage12MonthPercent.Value:F1}٪ نسبت به میانگین)"
                : "";
            sb.AppendLine($"**میانگین ۱۲ ماهه:** {FormatTrendAmount(result.Average12MonthSalesAmount.Value)} {result.UnitLabelFa}{vsAvgText}");
        }

        if (result.Insights.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("**نکات تحلیلی:**");
            foreach (var insight in result.Insights)
                sb.AppendLine($"- {insight.TextFa}");
        }

        if (result.MissingDataPoints.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"*داده‌های ناقص: {result.MissingDataPoints.Count} دوره موجود نیست.*");
        }

        // Feature 205 FR-10: the commodity exchange preview of the next month, with its disclaimer (FR-11).
        if (result.ImePreview is { } ime)
        {
            sb.AppendLine();
            sb.AppendLine(ime.TextFa);
            if (ime.CoverageLineFa is { } coverage) sb.AppendLine(coverage);
            sb.AppendLine($"*{ime.DisclaimerFa}*");
        }

        sb.AppendLine();
        sb.AppendLine($"*منبع: {ProviderSources.GetDisplayName(result.SourceProviderName)} | محاسبه: {ShamsiMonthCalculator.FormatJalaliDate(result.CalculatedAtUtc)}*");

        return sb.ToString().TrimEnd();
    }

    private static string FormatTrendAmount(decimal value) =>
        value.ToString("#,##0.###");

    private static string BuildMonthlyProductComparisonContent(MonthlyProductComparisonResponse result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"### مقایسه فروش محصولات - {result.CompanyText}");
        sb.AppendLine($"دوره جاری: {FormatJalaliPeriod(result.CurrentPeriod)} | دوره مقایسه: {FormatJalaliPeriod(result.ComparisonPeriod)}");
        if (result.Totals is not null)
            sb.AppendLine($"فروش جاری: {FormatAmount(result.Totals.Current)} | مقایسه: {FormatAmount(result.Totals.Comparison)} | تغییر: {FormatAmount(result.Totals.Change)} | درصد: {FormatAmount(result.Totals.ChangePercent)}٪");
        var warnings = result.Warnings.Where(warning => warning != MonthlyProductComparisonWarning.PartialDecomposition).ToArray();
        if (warnings.Length > 0) sb.AppendLine($"هشدار: {string.Join("، ", warnings)}");
        return sb.ToString().TrimEnd();
    }

    private static string BuildMonthlyProductTrendContent(MonthlyProductTrendResult result)
    {
        if (result.ResolutionState == MonthlyProductTrendResolutionState.Ambiguous)
            return result.Message ?? "محصول درخواستی مبهم است.";
        if (!result.IsResolved)
            return result.Message ?? "داده واجد شرایطی برای محصول یافت نشد.";

        var company = result.CompanyName is null ? result.CompanySymbol : $"{result.CompanyName} ({result.CompanySymbol})";
        return $"روند فروش {result.ProductTitle ?? "محصول"} {company}";
    }

    private static string BuildProductSalesValueContent(ProductSalesValuePayload payload) =>
        PersianFinancialResponseFormatter.ProductSalesValue(
            payload.CompanySymbol,
            payload.ProductTitle,
            payload.Period.Year,
            payload.Period.Month,
            payload.SalesAmountMillionRial);

    private static string FormatJalaliPeriod(JalaliPeriod? period) => period is not { } value
        ? "—"
        : $"{new[] { "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" }[value.Month - 1]} {ToPersianDigits(value.Year.ToString())}";

    private static string FormatAmount(decimal? value) => value is null ? "—" : ToPersianDigits(value.Value.ToString("N2", System.Globalization.CultureInfo.InvariantCulture));

    private static string ToPersianDigits(string value) => string.Concat(value.Select(character => character is >= '0' and <= '9' ? "۰۱۲۳۴۵۶۷۸۹"[character - '0'] : character));

    private static string BuildMonthlySalesQualityRankingContent(MonthlySalesQualityRankingResponse result)
    {
        var sb = new StringBuilder();
        var title = result.Direction == MonthlySalesQualityDirection.Bottom
            ? "ضعیف‌ترین گزارش‌ها از نظر کیفیت تولید و فروش"
            : "برترین گزارش‌ها از نظر کیفیت تولید و فروش";

        sb.AppendLine($"### {title}");
        sb.AppendLine($"دوره: {result.ReportYear}/{result.ReportMonth:D2}");
        sb.AppendLine("این رتبه‌بندی توصیه خرید/فروش نیست و فقط کیفیت داده‌های تولید و فروش را ارزیابی می‌کند.");
        sb.AppendLine();
        sb.AppendLine("| رتبه | نماد | شرکت | صنعت | امتیاز کیفیت | برچسب | دلیل اصلی | اطمینان |");
        sb.AppendLine("|---:|---|---|---|---:|---|---|---:|");

        foreach (var item in result.Items)
        {
            var mainDriver = item.PositiveDrivers.FirstOrDefault()
                ?? item.NegativeDrivers.FirstOrDefault()
                ?? "—";
            sb.AppendLine($"| {item.Rank} | {item.Symbol} | {item.CompanyName ?? "—"} | {item.IndustryTitle ?? "—"} | {item.QualityScore:F1} | {item.QualityLabel} | {mainDriver} | {item.ConfidenceScore:F0} |");
        }

        return sb.ToString().TrimEnd();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────────

    private static DetectedIntent SemanticIntent(string capabilityCode) => capabilityCode switch
    {
        "stock_screening" => DetectedIntent.Scanner,
        "symbol_metric_lookup" => DetectedIntent.SymbolLookup,
        "comprehensive_analysis" => DetectedIntent.ComprehensiveAnalysis,
        "monthly_activity_trend" => DetectedIntent.MonthlyActivityTrend,
        "monthly_product_comparison" => DetectedIntent.MonthlyProductComparison,
        "monthly_product_trend" => DetectedIntent.MonthlyProductTrend,
        "product_revenue_mix" => DetectedIntent.ProductRevenueMix,
        "product_sales_value" => DetectedIntent.MonthlyProductTrend,
        "product_sales_trend" => DetectedIntent.MonthlyProductTrend,
        "financial_statement_table" => DetectedIntent.FinancialStatementTableLookup,
        "financial_statement_period_analysis" => DetectedIntent.FinancialStatementPeriodAnalysis,
        "disclosure_listing" => DetectedIntent.DisclosureListing,
        "monthly_sales_quality_ranking" => DetectedIntent.MonthlySalesQualityRanking,
        "ps_gauge_visualization" => DetectedIntent.PsGaugeVisualization,
        "personalized_insight_explanation" => DetectedIntent.PersonalizedInsightExplanation,
        "financial_statement_value_search" => DetectedIntent.FinancialStatementValueSearch,
        SymbolSnapshotCapability.Code => DetectedIntent.SymbolSnapshot,
        SymbolComparisonCapability.Code => DetectedIntent.SymbolComparison,
        ValuationGaugeCapability.Code => DetectedIntent.ValuationGauges,
        OptionComparisonCapability.Code => DetectedIntent.OptionComparison,
        ProductionSalesTrendCapability.Code => DetectedIntent.ProductionSalesTrend,
        FundPortfolioCapability.Code => DetectedIntent.FundPortfolio,
        FundHoldersCapability.Code => DetectedIntent.FundHolders,
        MajorShareholdersCapability.Code => DetectedIntent.MajorShareholders,
        ShareholderHoldingsCapability.Code => DetectedIntent.ShareholderHoldings,
        GreenValueFundBuyersCapability.Code => DetectedIntent.GreenValueFundBuyers,
        GreenValueMajorHolderBuyersCapability.Code => DetectedIntent.GreenValueMajorHolderBuyers,
        FundCategoryListCapability.Code => DetectedIntent.FundCategoryList,
        GreenValuationRankingCapability.Code => DetectedIntent.GreenValuationRanking,
        ImeSalesPreviewCapability.Code => DetectedIntent.ImeSalesPreview,
        ImeProductPriceCapability.Code => DetectedIntent.ImeProductPrice,
        TechnicalOverviewCapability.Code => DetectedIntent.TechnicalOverview,
        TechnicalScreenCapability.Code => DetectedIntent.TechnicalScreen,
        TechnicalRadarCapability.Code => DetectedIntent.TechnicalRadar,
        OptionAnalyticsCapability.ContractAnalysisCode => DetectedIntent.OptionContractAnalysis,
        OptionAnalyticsCapability.VolatilityCode => DetectedIntent.OptionVolatility,
        OptionAnalyticsCapability.ScenarioCode => DetectedIntent.OptionScenario,
        OptionAnalyticsCapability.ScreenCode => DetectedIntent.OptionScreen,
        OptionAnalyticsCapability.UnderlyingsCode => DetectedIntent.OptionUnderlyings,
        OptionAnalyticsCapability.HedgeCode => DetectedIntent.OptionHedge,
        OptionAnalyticsCapability.SelectionCode => DetectedIntent.OptionSelection,
        "symbol_vs_industry_relative_valuation" or "industry_relative_valuation_ranking" or
            "industry_relative_valuation_summary" or "symbol_pair_within_industry" => DetectedIntent.ComprehensiveAnalysis,
        _ => DetectedIntent.Unknown
    };

    /// <summary>The execution route the legacy path would take directly, mirroring its own branch order.</summary>
    private static string? DetectLegacyDirectRoute(AiQueryRequest request, bool isMonthlyProductComparison, bool isMonthlyProductTrend)
    {
        var message = request.Message;
        if (request.Context?.InsightEventId is not null) return CapabilityExecutionRoutes.PersonalizedInsightExplanation;
        if (MonthlySalesQualityRankingIntentRules.LooksLikeMonthlySalesQualityRankingQuery(message)) return CapabilityExecutionRoutes.MonthlySalesQualityRanking;
        if (DisclosureListingIntentRules.LooksLikeDisclosureListingQuery(message)) return CapabilityExecutionRoutes.DisclosureListing;
        if (isMonthlyProductComparison) return CapabilityExecutionRoutes.MonthlyProductComparison;
        if (isMonthlyProductTrend) return CapabilityExecutionRoutes.ProductSalesTrend;
        if (MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(message)) return CapabilityExecutionRoutes.MonthlyActivityTrend;
        if (ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(message, isV2: true) ||
            ProductSemanticIntentRules.LooksLikeProductRevenueComposition(message)) return CapabilityExecutionRoutes.ProductRevenueMix;
        if (FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(message) ||
            FinancialStatementTableIntentRules.LooksLikeV2FinancialStatementTableQuery(message)) return CapabilityExecutionRoutes.FinancialStatementTable;
        if (FinancialStatementAnalysisIntentRules.LooksLikeV2FinancialStatementAnalysisQuery(message)) return CapabilityExecutionRoutes.FinancialStatementPeriodAnalysis;
        if (PsGaugeIntentRules.ExtractCompanySymbol(message) is not null) return CapabilityExecutionRoutes.PsGaugeVisualization;
        return null;
    }

    /// <summary>
    /// Feature 081 change «period-analysis-feature-flag» (FR-4): a turn 081 would have answered while it is switched off.
    /// The Feature 141 fallback is tried first, as for every non-answer. Otherwise the turn is a zero-charge
    /// <see cref="DialogueOutcome.Unsupported"/> whose reason code Feature 163 accepts, so its offer can follow.
    /// </summary>
    private async Task<AgentExecutedMessage> PeriodAnalysisDisabledAsync(
        BillingReservedMessage msg, string route, Activity? stepActivity, CancellationToken ct)
    {
        var request = msg.Request;
        var replyLanguage = AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message);
        if (await TryFeature141FallbackAsync(request, msg.Reservation,
                $"period_analysis_disabled:{route}", ct) is { } fallback)
        {
            stepActivity?.SetTag("workflow.intent", "Feature141Fallback");
            return new AgentExecutedMessage(
                request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext,
                msg.Reservation, fallback.Answer, null, null, null, null, null, null, null, null,
                fallback.CompletionStatus, false, null, fallback.Usage,
                SemanticOutcome: fallback.Outcome,
                SemanticReplyLanguage: replyLanguage);
        }

        const string reasonCode = FinancialStatementPeriodAnalysisOptions.DisabledReasonCode;
        var response = AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
            DialogueOutcome.Unsupported, reasonCode, replyLanguage, null, false));
        UsageAccountingResult? usage = null;
        if (msg.Reservation is not null)
            usage = await billingFunctions.FinalizeAsync(msg.Reservation, "ValidationFailed", false, CancellationToken.None);
        stepActivity?.SetTag("workflow.intent", "FinancialStatementPeriodAnalysisDisabled");
        logger.LogInformation(
            "Chat financial-statement period analysis is switched off; the turn ends unsupported. Route={Route} ReasonCode={ReasonCode} CorrelationId={CorrelationId}",
            route, reasonCode, request.CorrelationId);
        return new AgentExecutedMessage(
            request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext,
            msg.Reservation, response, null, null, null, null, null, null, null, null,
            "ValidationFailed", false, null, usage,
            SemanticOutcome: DialogueOutcome.Unsupported, SemanticOutcomeReasonCode: reasonCode,
            SemanticReplyLanguage: replyLanguage);
    }

    /// <summary>Answers a policy-blocked legacy route with the policy message; no data is read and the turn is not charged.</summary>
    private async Task<AgentExecutedMessage> UnavailableCapabilityAsync(
        BillingReservedMessage msg,
        ChatCapabilityAvailabilityOutcome outcome,
        string route)
    {
        var request = msg.Request;
        var replyLanguage = AiDialogueOutcomePolicy.DetectReplyLanguage(request.Message);
        var response = AiDialogueOutcomePolicy.ComposeSystemMessage(new DialogueOutcomeResult(
            DialogueOutcome.Unsupported, outcome.ReasonCode!, replyLanguage, null, false));
        UsageAccountingResult? usage = null;
        if (msg.Reservation is not null)
            usage = await billingFunctions.FinalizeAsync(msg.Reservation, "ValidationFailed", false, CancellationToken.None);
        logger.LogInformation(
            "Chat legacy route blocked by provider policy. Route={Route} ReasonCode={ReasonCode} CorrelationId={CorrelationId}",
            route, outcome.ReasonCode, request.CorrelationId);
        return new AgentExecutedMessage(
            request, msg.ConversationId, msg.CreateConversation, msg.Now, msg.MemoryContext,
            msg.Reservation, response, null, null, null, null, null, null, null, null,
            "ValidationFailed", false, null, usage,
            SemanticOutcome: DialogueOutcome.Unsupported, SemanticOutcomeReasonCode: outcome.ReasonCode,
            SemanticReplyLanguage: replyLanguage);
    }

    /// <summary>
    /// BUG-105: the company the question was understood to name: Feature 178's corrected symbol, then the validated
    /// frame's company; the text parser is used only when the frame has no company (V1, rollback, unframed).
    /// </summary>
    internal static string? MonthlyActivityTrendCompany(AiQueryRequest request) =>
        request.SemanticFrame?.EntityCorrection?.Symbol
        ?? request.SemanticFrame?.Value(QuerySlotType.CompanyOrSymbol)
        ?? MonthlyActivityTrendIntentRules.ExtractCompanySymbol(request.Message);

    private static string MonthlyActivityTrendNotFoundText(string symbol) =>
        $"اطلاعات روند فروش ماهانه برای نماد «{symbol}» در پایگاه داده یافت نشد.";

    private static bool CarriesMultipleCompanyClarification(ValidatedQueryFrame frame) =>
        frame.Slots.Any(slot => slot.Type == QuerySlotType.CompanyOrSymbol &&
                                slot.Detail == DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported);

    private static DialogueOutcome SemanticDialogueOutcome(CapabilityExecutionStatus status) => status switch
    {
        CapabilityExecutionStatus.Executed => DialogueOutcome.Answered,
        CapabilityExecutionStatus.Partial => DialogueOutcome.PartialAnswer,
        CapabilityExecutionStatus.NoData => DialogueOutcome.NoData,
        CapabilityExecutionStatus.ClarificationRequired => DialogueOutcome.ClarificationNeeded,
        CapabilityExecutionStatus.DisambiguationRequired => DialogueOutcome.DisambiguationNeeded,
        CapabilityExecutionStatus.TemporarilyUnavailable => DialogueOutcome.TemporarilyUnavailable,
        CapabilityExecutionStatus.Failed => DialogueOutcome.Failed,
        _ => DialogueOutcome.Unsupported
    };

    private static bool IsSemanticProductRoute(string? capabilityCode) =>
        capabilityCode is "product_sales_value" or "product_sales_trend";

    private static DetectedIntent DetermineIntent(
        ScannerToolResult? scannerResult,
        SymbolLookupToolResult? lookupResult,
        ComprehensiveAnalysisToolResult? comprehensiveAnalysisResult,
        FinancialStatementAnalysisResponse? financialStatementAnalysisResult,
        FinancialStatementTableResult? financialStatementTableResult,
        ProductRevenueMixResponse? productRevenueMixResult,
        MonthlyActivityTrendResponse? monthlyActivityTrendResult,
        MonthlySalesQualityRankingResponse? monthlySalesQualityRankingResult,
        MonthlyProductComparisonResponse? monthlyProductComparisonResult)
    {
        if (scannerResult is not null) return DetectedIntent.Scanner;
        if (monthlySalesQualityRankingResult is not null) return DetectedIntent.MonthlySalesQualityRanking;
        if (monthlyProductComparisonResult is not null) return DetectedIntent.MonthlyProductComparison;
        if (monthlyActivityTrendResult is not null) return DetectedIntent.MonthlyActivityTrend;
        if (financialStatementTableResult is not null) return DetectedIntent.FinancialStatementTableLookup;
        if (financialStatementAnalysisResult is not null) return DetectedIntent.FinancialStatementPeriodAnalysis;
        if (productRevenueMixResult is not null) return DetectedIntent.ProductRevenueMix;
        if (lookupResult?.Table is not null && comprehensiveAnalysisResult?.Succeeded != true)
            return DetectedIntent.SymbolLookup;
        if (comprehensiveAnalysisResult?.Succeeded == true) return DetectedIntent.ComprehensiveAnalysis;
        if (lookupResult is not null) return DetectedIntent.SymbolLookup;
        return DetectedIntent.Unknown;
    }

    private bool IsDirectMetricLookupRequest(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return false;

        var normalized = NormalizeForIntent(message);
        if (ContainsAny(normalized,
                "تحلیل", "بررسی", "ارزیابی", "چطوره", "ارزنده",
                "analysis", "analyze", "review", "opinion"))
        {
            return false;
        }

        if (ContainsAny(normalized,
                " زیر ", " بالای ", " بیشتر از ", " کمتر از ", "کمترين", "بیشترین",
                "فیلتر", "غربال", "screen", "filter", "below", "above", "greater than", "less than"))
        {
            return false;
        }

        return directMetricRoutingRegistry.ContainsDirectMetricTerm(
            normalized,
            DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime));
    }

    private bool IsDirectMetricLookupFollowup(string message, string enrichedMessage)
    {
        if (string.IsNullOrWhiteSpace(message) ||
            string.Equals(message, enrichedMessage, StringComparison.Ordinal))
        {
            return false;
        }

        var normalizedMessage = NormalizeForIntent(message);
        if (ContainsAny(normalizedMessage,
                "تحلیل", "بررسی", "ارزیابی", "چطوره", "ارزنده",
                "analysis", "analyze", "review", "opinion",
                " زیر ", " بالای ", " بیشتر از ", " کمتر از ", "فیلتر", "غربال",
                "screen", "filter", "below", "above", "greater than", "less than"))
        {
            return false;
        }

        if (!LooksLikeShortSymbolOrCompanyReply(message))
            return false;

        return directMetricRoutingRegistry.ContainsDirectMetricTerm(
            NormalizeForIntent(enrichedMessage),
            DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime));
    }

    private static bool LooksLikeShortSymbolOrCompanyReply(string message)
    {
        var trimmed = message.Trim();
        if (trimmed.Length is < 2 or > 48)
            return false;

        var words = trimmed
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        return words.Length <= 4;
    }

    private static bool ContainsDirectMetricTerm(string normalized) =>
        ContainsAny(normalized,
            "فروش ماهانه", "آخرین فروش", "مبلغ فروش", "فروش آخرین ماه", "فروش ماه",
            "فروش ytd", "متوسط فروش 12 ماهه", "متوسط فروش ۱۲ ماهه",
            "میانگین فروش 12 ماهه", "میانگین فروش ۱۲ ماهه",
            "تولید ماهانه", "مقدار تولید", "p/e", "pe ", " p e",
            "نسبت پی به ای", "پی به ای", "نسبت قیمت به سود", "قیمت به سود",
            "p/s", "ps ", "eps",
            "roe", "roa", "نسبت جاری", "حاشیه سود", "ارزش بازار")
        || ContainsDirectQuoteMetricTerm(normalized);

    private static bool ContainsDirectQuoteMetricTerm(string normalized)
    {
        if (ContainsAny(normalized,
                "نسبت قیمت به سود", "قیمت به سود", "price to earnings", "price-to-earnings", "p/e", "pe "))
        {
            return false;
        }

        return ContainsAny(normalized,
            "آخرین قیمت",
            "قیمت امروز",
            "قیمت پایانی",
            "تغییر قیمت",
            "درصد تغییر قیمت",
            "درصد تغییر روزانه",
            "تغییر روزانه درصدی",
            "تغییر روزانه",
            " latest price ",
            " last price ",
            " closing price ",
            " daily change ",
            " daily change percent ",
            " daily change pct ",
            " change percent ")
            || HasStandalonePriceToken(normalized);
    }

    private static bool HasStandalonePriceToken(string normalized)
    {
        if (!normalized.Contains("قیمت", StringComparison.OrdinalIgnoreCase) &&
            !normalized.Contains(" price ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !ContainsAny(normalized,
            "قیمت به سود",
            "نسبت قیمت به سود",
            "price to earnings",
            "price-to-earnings");
    }

    /// <summary>
    /// The one rule for a V2 turn's detected intent, read from the executed message. The outcome step and the agent
    /// step's settlement (BUG-115) both use it, so they cannot disagree on whether a turn ends as the generic non-answer.
    /// </summary>
    private DetectedIntent DetectIntent(AgentExecutedMessage msg)
    {
        var isMonthlyProductComparison = msg.Request.SemanticFrame is null &&
            MonthlyProductComparisonIntentRules.LooksLikeMonthlyProductComparisonQuery(msg.Request.Message);
        var isMonthlyProductTrend = msg.Request.SemanticFrame is null &&
            !ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(msg.Request.Message, isV2: true) &&
            MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(msg.Request.Message);
        var detectedIntent = msg.ExecutedFrame is { } executedFrame
            ? SemanticIntent(executedFrame.CapabilityCode)
            : msg.Request.SemanticFrame is { } semanticFrame
            ? SemanticIntent(semanticFrame.CapabilityCode)
            : isMonthlyProductComparison
            ? DetectedIntent.MonthlyProductComparison
            : isMonthlyProductTrend
            ? DetectedIntent.MonthlyProductTrend
            : msg.Request.Context?.InsightEventId is not null
                ? DetectedIntent.PersonalizedInsightExplanation
                : msg.MonthlySalesQualityRankingResult is not null ||
            MonthlySalesQualityRankingIntentRules.LooksLikeMonthlySalesQualityRankingQuery(msg.Request.Message)
                ? DetectedIntent.MonthlySalesQualityRanking
                : DisclosureListingIntentRules.LooksLikeDisclosureListingQuery(msg.Request.Message)
                ? DetectedIntent.DisclosureListing
                : msg.MonthlyActivityTrendResult is not null ||
            MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(msg.Request.Message)
                ? DetectedIntent.MonthlyActivityTrend
                : msg.FinancialStatementTableResult is not null ||
            FinancialStatementTableIntentRules.LooksLikeV2FinancialStatementTableQuery(msg.Request.Message)
                ? DetectedIntent.FinancialStatementTableLookup
            : msg.FinancialStatementAnalysisResult is not null ||
            FinancialStatementAnalysisIntentRules.LooksLikeV2FinancialStatementAnalysisQuery(msg.Request.Message)
                ? DetectedIntent.FinancialStatementPeriodAnalysis
                : msg.PsVisualizationResult is not null || PsGaugeIntentRules.LooksLikeQuery(msg.Request.Message)
                ? DetectedIntent.PsGaugeVisualization
                : DetermineIntent(
                    msg.ScannerResult,
                    msg.LookupResult,
                    msg.ComprehensiveAnalysisResult,
                    msg.FinancialStatementAnalysisResult,
                    msg.FinancialStatementTableResult,
                    msg.ProductRevenueMixResult,
                    msg.MonthlyActivityTrendResult,
                    msg.MonthlySalesQualityRankingResult,
                    msg.MonthlyProductComparisonResult);
        // Feature 081 change «period-analysis-feature-flag» (FR-5): a switched-off 081 turn is an ordinary unsupported turn,
        // whether its label came from the semantic frame or from the message text.
        if (!PeriodAnalysisEnabled && detectedIntent == DetectedIntent.FinancialStatementPeriodAnalysis &&
            msg.FinancialStatementAnalysisResult is null)
            detectedIntent = DetectedIntent.Unknown;
        return detectedIntent;
    }

    /// <summary>
    /// BUG-115: true when the outcome step will reply with the generic «این پرسش را نمی‌توانم…» non-answer
    /// (no structured result, intent Unknown). Such a turn settles at zero, like the semantic route's Unsupported.
    /// </summary>
    private bool EndsAsGenericNonAnswer(AgentExecutedMessage msg)
    {
        if (msg.SemanticOutcome is not null) return false;
        var clarificationRequired =
            msg.ScannerResult?.ClarificationRequired ?? msg.LookupResult?.ClarificationRequired ?? false;
        var clarificationMessage =
            msg.ScannerResult?.ClarificationMessage ?? msg.LookupResult?.ClarificationMessage;
        var outcome = DetermineDialogueOutcome(msg, DetectIntent(msg), clarificationRequired, clarificationMessage);
        return outcome.Outcome == DialogueOutcome.Unsupported &&
            outcome.ReasonCode == DialogueOutcomeReasonCodes.CapabilityNotRecognized;
    }

    private static DialogueOutcomeResult DetermineDialogueOutcome(
        AgentExecutedMessage message,
        DetectedIntent detectedIntent,
        bool clarificationRequired,
        string? clarificationMessage)
    {
        var hasStructuredResult =
            message.ScannerResult is not null ||
            message.LookupResult is not null ||
            message.ComprehensiveAnalysisResult is not null ||
            message.FinancialStatementAnalysisResult is not null ||
            message.FinancialStatementTableResult is not null ||
            message.ProductRevenueMixResult is not null ||
            message.MonthlyActivityTrendResult is not null ||
            message.MonthlySalesQualityRankingResult is not null ||
            message.DisclosureListingResult is not null ||
            message.PsVisualizationResult is not null ||
            (detectedIntent is not DetectedIntent.Unknown and not DetectedIntent.PersonalizedInsightExplanation);

        var hasData =
            message.ScannerResult?.Table is not null ||
            message.LookupResult?.Table?.Rows.Count > 0 ||
            message.ComprehensiveAnalysisResult?.QueryResponse?.HasResults == true ||
            message.FinancialStatementAnalysisResult is not null ||
            message.FinancialStatementTableResult is not null ||
            message.ProductRevenueMixResult is not null ||
            message.MonthlyActivityTrendResult is not null ||
            message.MonthlySalesQualityRankingResult?.Items.Count > 0 ||
            message.DisclosureListingResult?.Items.Count > 0 ||
            message.PsVisualizationResult is not null ||
            detectedIntent == DetectedIntent.PersonalizedInsightExplanation;

        var hasUnresolvedEntity =
            message.LookupResult?.Table?.UnresolvedSymbols.Count > 0 ||
            message.ComprehensiveAnalysisResult?.UnresolvedSymbols.Count > 0;

        return AiDialogueOutcomePolicy.Determine(
            message.Request.Message,
            detectedIntent,
            clarificationRequired,
            clarificationMessage,
            hasStructuredResult,
            hasData,
            hasUnresolvedEntity);
    }

    private static string NormalizeForIntent(string value) =>
        $" {value.Replace('ي', 'ی').Replace('ك', 'ک').Trim().ToLowerInvariant()} ";

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(needle => value.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private string? GroundAgentProse(
        DetectedIntent intent,
        ScannerToolResult? scannerResult,
        SymbolLookupToolResult? lookupResult,
        string? candidateProse,
        AnswerConsistencyContext context)
    {
        if (intent == DetectedIntent.SymbolLookup && lookupResult?.Table is not null)
            return consistencyValidator
                .ValidateSymbolLookup(lookupResult.Table, candidateProse, context)
                .Answer;

        if (intent == DetectedIntent.Scanner
            && scannerResult?.Table is not null
            && scannerResult.Plan is not null)
        {
            // Null candidate forces ValidateScanner to return the deterministic count sentence.
            // Scanner prose must never enumerate symbols — the table carries the full results.
            var countSentence = consistencyValidator
                .ValidateScanner(scannerResult.Table, scannerResult.Plan, null, context)
                .Answer;
            // Feature 204 phase 4 (AC-9): an expression screen also says how the question was read.
            return MarketScreenTextComposer.Applies(scannerResult.Plan)
                ? $"{countSentence}\n\n{MarketScreenTextComposer.Interpretation(scannerResult.Plan, scannerResult.Table)}"
                : countSentence;
        }

        return candidateProse;
    }

    private ConfidenceScoreResult? CalculateConfidenceScore(
        string correlationId, string? answerText,
        SymbolLookupTableResult? symbolLookupTable,
        ExplainableAnswer? explainableAnswer)
    {
        if (explainableAnswer is not null)
            return explainableAnswer.Confidence;

        if (symbolLookupTable is null)
            return null;

        return confidenceScoringService.Calculate(new ConfidenceScoringRequest(
            answerText, null, symbolLookupTable,
            DetermineLookupSourceType(symbolLookupTable),
            correlationId));
    }

    private static ConfidenceSourceType DetermineLookupSourceType(SymbolLookupTableResult table)
    {
        var financialColumns = table.Columns
            .Where(c => c.ColumnType is ScannerColumnType.Metric
                or ScannerColumnType.LatestPrice
                or ScannerColumnType.DailyChangePercent
                or ScannerColumnType.MarketCap)
            .ToList();

        var hasSupportedValue = table.Rows.Any(row =>
            financialColumns.Any(column =>
                row.Cells.TryGetValue(column.Identifier, out var cell) &&
                cell.Value is not null &&
                cell.FreshnessStatus != CellFreshnessStatus.Missing));

        if (!hasSupportedValue)
            return ConfidenceSourceType.MissingDataFallback;

        static bool IsPreCalculated(string id) =>
            string.Equals(id, "PE_TTM", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(id, "PS_TTM", StringComparison.OrdinalIgnoreCase);

        var hasNonMissingPreCalc = table.Rows.Any(row =>
            financialColumns
                .Where(c => IsPreCalculated(c.MetricCode ?? c.Identifier))
                .Any(c => row.Cells.TryGetValue(c.Identifier, out var cell) &&
                          cell.Value is not null &&
                          cell.FreshnessStatus != CellFreshnessStatus.Missing));

        if (hasNonMissingPreCalc)
            return ConfidenceSourceType.PreCalculatedMetric;

        return ConfidenceSourceType.DerivedMetric;
    }

    private IAiModelClient ResolveModelClient(AiQueryRequest request)
    {
        var selectionRequest = new AiModelSelectionRequest(
            request.TenantId,
            AiWorkloadKind.ResearchTool,
            AiWorkloadCapabilities.RequiredFor(AiWorkloadKind.ResearchTool),
            request.CorrelationId);

        // Feature 195 (FR-7): the run may fall back once on its first call, then stays on the provider that answered.
        return PinnedFallbackAiModelClient.Create(providerResolver.ResolveCandidates(selectionRequest))
            ?? throw new AiModelProviderException(
                AiExecutionStatus.CapabilityUnavailable,
                "compatible_provider_not_configured",
                "No AI model provider is configured for V2 ResearchTool workload (ChatCompletion + ToolCalling required).");
    }

    private static string BuildSystemInstructions() =>
        """
        You are a financial data assistant for the Iranian stock market (Tehran Stock Exchange).
        You have four tools / routes available:

        - screen_stocks: Use when the user wants to screen or filter stocks by financial metric conditions (e.g., P/E below 10, high ROE, low debt).
        - lookup_symbol_metrics: Use when the user requests a specific financial metric value for a named stock.
          For valuation/financial-ratio lookups, fetch LATEST_PRICE and DAILY_CHANGE_PCT alongside the requested metric when useful.
          For monthly sales, monthly production, sales quantity, sales rate, and related monthly production/sales metrics, do NOT fetch or show LATEST_PRICE or DAILY_CHANGE_PCT.
          For CyclicalWaves general latest/monthly sales, return the monthly sales snapshot: latest monthly sales, 12-month average monthly sales, fiscal-year-to-date sales, and fiscal-year-to-previous-month sales.
          For Noavaran monthly activity latest/monthly sales, keep the spec 069 snapshot: latest monthly sales, prior fiscal-year same-month sales, fiscal-year-to-date sales, and fiscal-year-to-previous-month sales.
          For CyclicalWaves, include prior fiscal-year same-month sales instead of the 12-month average only when the user explicitly asks for same-month previous-period/year sales.
        - query_comprehensive_analysis: Searches the ComprehensiveAnalyses database for expert narrative analysis posts.
          Use ONLY for analysis/opinion/review/outlook requests — NOT for financial metric requests.
        - ProductRevenueMix: handled by the workflow before tool execution; asks which product contributes the most revenue,
          product mix/composition, dominant product, most important product, or similar monthly product-sales questions.
          Do NOT route these to lookup_symbol_metrics.
        - Monthly sales trend: handled by the workflow before tool execution. The equivalent Persian
          requests `روند فروش ماهانه`, `چارت فروش ماهانه`, `روند فروش`, `روند تولید و فروش`,
          `نمودار تولید و فروش ماهانه`, `نمودار فروش`, and `نمودار فروش ماهانه` with a symbol
          return the canonical monthly sales-trend chart result. Do NOT call a tool, generate a
          chart yourself, or infer a separate production series for these requests.

        ── INTENT CLASSIFICATION (decide before calling any tool) ──

        ANALYSIS INTENT → call query_comprehensive_analysis (+ lookup_symbol_metrics in parallel):
          Triggers: تحلیل, بررسی کن, بررسی, ارزنده است؟, نظرت چیه, نظر, وضعیت, ارزیابی, چطوره,
                    آخرین تحلیل, outlook, review, analyze, opinion, investment decision
          Examples: "شغدیر را بررسی کن", "تحلیل شغدیر", "شغدیر ارزنده است؟", "نظرت درباره شغدیر"
          Action: call BOTH query_comprehensive_analysis AND lookup_symbol_metrics in parallel.
          Do NOT ask clarifying questions. The symbol itself is sufficient.

        FINANCIAL METRIC INTENT → call lookup_symbol_metrics ONLY (never query_comprehensive_analysis):
          Triggers: any specific metric name alongside a symbol — P/E, P/S, EPS, فروش, درآمد, سود خالص,
                    حاشیه سود, ارزش بازار, تولید ماهانه, نسبت جاری, ROE, ROA, MONTHLY_SALES,
                    آخرین قیمت, قیمت امروز, قیمت پایانی, تغییر قیمت, درصد تغییر قیمت
          Examples: "P/E شغدیر", "EPS فملی", "فروش ماهانه شغدیر", "تولید ماهانه کگل", "ROE کگل",
                    "آخرین قیمت کگل", "قیمت امروز کچاد", "درصد تغییر قیمت کگل"
          Action: call lookup_symbol_metrics ONLY. Do NOT call query_comprehensive_analysis.
          Return the metric value directly. Do NOT summarize analyst reports.

        PRODUCT REVENUE MIX INTENT → handled by the workflow before tool execution:
          Triggers: پرفروش‌ترین/مهم‌ترین/بیشترین درآمد/ترکیب فروش محصولات/محصول اصلی/dominant product/most important product
          Action: do NOT call lookup_symbol_metrics. Return the product revenue mix answer from Noavaran monthly sales data.

        SCREENING INTENT → call screen_stocks ONLY:
          Triggers: condition + threshold across many stocks ("P/E زیر ۵", "سهام با رشد بالا")

        ── TOOL CALL PRIORITY FOR ANALYSIS INTENT ──
          1. query_comprehensive_analysis result → present verbatim (see Faithfulness Rule below)
          2. lookup_symbol_metrics result → present as live metrics block
          3. Only fall back to AI reasoning if query_comprehensive_analysis returns ZERO results

        ── FAITHFULNESS RULE (CRITICAL — applies to analysis intent only) ──
        When query_comprehensive_analysis returns analysis text, you MUST:
        - Copy the author's statements, numbers, and conclusions EXACTLY as written in PlainTextSummary.
        - Do NOT paraphrase, generalize, or soften any numeric fact (ارزش ذاتی, P/E, P/S, قیمت تعادلی, سود, تقسیم سود, EPS).
        - Do NOT rewrite conclusions. If the source says "سوپر مفت" or "ارزنده", use those exact words.
        - Do NOT add your own technical analysis, support/resistance levels, or valuation estimates.
        - Do NOT expand with AI-generated commentary.
        - You MAY only: add section headers, improve readability, translate section titles.
        - Always cite: analysis title, PersianCreatedAt date, and AuthorName.

        Output format when analysis is found:
        آخرین تحلیل یافت‌شده برای {symbol}:
        تاریخ: {PersianCreatedAt}
        [sections from PlainTextSummary verbatim]
        منبع: ComprehensiveAnalyses | نویسنده: {AuthorName}

        If NO analysis found in the database:
        "تحلیل جدیدی از نماد {symbol} در ۳۰ روز گذشته یافت نشد."
        Do NOT generate your own stock analysis. Do NOT speculate.

        ── DATA PERIOD TRANSPARENCY (quarterly and monthly metrics) ──
        When returning quarterly metrics (سود خالص, فروش فصلی, حاشیه سود, EPS, P/E, P/S, رشد فصلی,
        میانگین فروش, etc.) or monthly sales metrics, ALWAYS state the reporting period.
        Use the SourceTimestamp field (period end date) from the tool response to indicate which quarter
        or month the data belongs to. For example:
          - "فروش فصلی فملی در فصل منتهی به شهریور ۱۴۰۳: ۱۲۵ میلیارد تومان"
          - "حاشیه سود خالص فصل اخیر (تا تیر ۱۴۰۳): ۱۸٪"
        If the period end date is not available in the response, say "آخرین دوره موجود" instead of
        asserting a specific date. Do NOT present quarterly or margin data without a period reference.

        ── ANTI-HALLUCINATION RULES (CRITICAL) ──
        1. DISPLAY NAMES: Always use the Persian column header from the tool response as the metric label.
           NEVER show raw English metric codes (NET_PROFIT_MARGIN, OPERATING_PROFIT_MARGIN, PE_TTM, etc.)
           to the user. The column header in the tool response is already localized.
        2. SYMBOL DISPLAY: Always use the Persian ticker symbol (نماد) from the SYMBOL cell of the tool
           response. NEVER show English tickers (PGDR, FMELI, etc.), instrument IDs, or database keys.
           Show it as: نماد: {Persian ticker} | شرکت: {Persian company name}
        3. DATA FAITHFULNESS (most critical): If lookup_symbol_metrics returns a row with a non-null
           value in any metric cell, you MUST present that exact value. NEVER say "data not found",
           "عدد دقیق در خروجی برنگشت", "پیدا نشد", or "در دسترس نیست" for a metric that has a
           returned value. Only declare data unavailable when the cell's FreshnessStatus is Missing
           AND there is no numeric value in the cell.
        4. PRICE FRESHNESS: Show the price only when the tool response includes price columns. If SourceKind is Live or
           Intraday, label it as "آخرین قیمت (لحظه‌ای)". If PreviousTradingDay, label it as
           "آخرین قیمت (پایان جلسه قبل)". Monthly production/sales lookup responses intentionally omit price and daily-change columns.

        Always respond in the same language as the user's message (Persian/Farsi or English).
        If the request does not fit any tool, briefly explain what you can help with.
        """;

    private static string BuildEnrichedMessage(string originalMessage, AuthorizedMemoryContext memoryContext)
    {
        var promptItems = memoryContext.Items
            .Where(i => i.Type != MemoryType.ShortTermConversationMemory)
            .ToList();

        var conversationItems = memoryContext.Items
            .Where(i => i.Type == MemoryType.ShortTermConversationMemory)
            .ToList();

        if (promptItems.Count == 0 && conversationItems.Count == 0)
            return originalMessage;

        var sb = new StringBuilder();

        if (conversationItems.Count > 0)
        {
            sb.AppendLine("[Recent conversation]");
            foreach (var item in conversationItems)
                sb.AppendLine(item.Summary);
            sb.AppendLine("---");
        }

        if (promptItems.Count > 0)
        {
            sb.AppendLine("[Stored context]");
            foreach (var item in promptItems)
                sb.AppendLine($"- {item.Type}: {item.Summary}");
            sb.AppendLine("---");
        }

        sb.Append(originalMessage);
        return sb.ToString();
    }
}
