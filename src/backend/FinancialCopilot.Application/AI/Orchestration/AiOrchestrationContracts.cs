using System.Security.Cryptography;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.FinancialData;

namespace FinancialCopilot.Application.AI.Orchestration;

public enum DetectedIntent
{
    Scanner,
    SymbolLookup,
    ComprehensiveAnalysis,
    FinancialStatementPeriodAnalysis,
    FinancialStatementTableLookup,
    ProductRevenueMix,
    MonthlyActivityTrend,
    MonthlyProductComparison,
    MonthlyProductTrend,
    DisclosureListing,
    MonthlySalesQualityRanking,
    PsGaugeVisualization,
    PersonalizedInsightExplanation,
    FinancialStatementValueSearch,
    Clarification,
    Unknown,
    // Persisted as an integer: new members go last.
    SymbolSnapshot,
    // Feature 162: a turn answered by Report Discussion from the conversation's active report.
    ReportDiscussion,
    // Feature 159 change «standalone-valuation-gauge-cards»: standalone valuation gauge cards (V2).
    ValuationGauges,
    // Feature 168: option comparison answers (V2).
    OptionComparison,
    // Feature 170: option contract analytics and underlying volatility (V2).
    OptionContractAnalysis,
    OptionVolatility,
    // Feature 171: option scenarios (V2).
    OptionScenario,
    // Feature 172: option screens (V2).
    OptionScreen,
    // Change 077 «production-sales-quantity-chart»: monthly production and sales quantities (V2).
    ProductionSalesTrend,
    // Feature 179: the monthly portfolio card of one fund (V2).
    FundPortfolio,
    // Feature 180: which funds hold, entered, left, bought or sold one share (V2).
    FundHolders,
    // Feature 182: the major shareholders of one share and what changed (V2).
    MajorShareholders,
    // Change 182 «holder-holdings»: which shares a holder is a major shareholder of (V2).
    ShareholderHoldings,
    // Feature 184: funds that bought today's all-green shares (V2).
    GreenValueFundBuyers,
    GreenValueMajorHolderBuyers,
    // Feature 187: the funds of one category (V2).
    FundCategoryList,
    // Feature 188 part A: the underlyings that have listed options (V2).
    OptionUnderlyings,
    // Feature 188 part B: the protective put hedge optimizer (V2).
    OptionHedge,
    // Feature 196 S2: option contract selection and sizing (V2).
    OptionSelection,
    // Feature 190: the ranking of all-green shares (V2).
    GreenValuationRanking,
    // Feature 205 Slice C: one company's month on the commodity exchange (V2).
    ImeSalesPreview,
    // Feature 208 Slice B: a company's product price on the commodity exchange (V2).
    ImeProductPrice,
    TechnicalOverview,
    TechnicalScreen,
    TechnicalRadar,
    // Feature 212: two or three bare tickers side by side (V2).
    SymbolComparison
}

public sealed record IntentDetectionInput(
    string UserQuery,
    string Language,
    string CorrelationId,
    Guid TenantId);

public sealed record IntentDetectionResult(
    DetectedIntent Intent,
    double Confidence,
    string? Reasoning = null);

// Raw JSON structure returned by the LLM for intent detection.
public sealed record LlmIntentOutput(
    string Intent,
    double Confidence,
    string? Reasoning = null);

public sealed record AiQueryRequest(
    string Message,
    Guid TenantId,
    Guid ActorId,
    string CorrelationId,
    Guid? ConversationId = null,
    Guid? UserId = null,
    Guid? ApiClientId = null,
    string? ExternalUserId = null,
    int ScannerPage = 1,
    int ScannerPageSize = 20,
    int DisclosurePage = 1,
    int DisclosurePageSize = 20,
    ActorType ActorType = ActorType.User,
    AuthenticationMode AuthenticationMode = AuthenticationMode.WebAppUser,
    AiQueryContext? Context = null,
    string? OriginalUserMessage = null,
    ValidatedQueryFrame? SemanticFrame = null,
    ValidatedQueryFrame? SemanticShadowFrame = null,
    string? SuggestedActionId = null,
    string? SemanticRoutingDisposition = null,
    Guid? BillingOperationId = null,
    // Feature 162: set when Report Discussion handed this turn to the normal route; persisted with the answer.
    // Server-derived, so it is excluded from the request fingerprint.
    FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionMarker? ReportDiscussionHandBack = null,
    // Change «sol-deep-analysis-web-search» (FR-4): the caller's depth and web choice. No amount is ever accepted.
    FinancialCopilot.Application.AI.GroundedAnalysis.AnalysisOptionsRequest? AnalysisOptions = null,
    // Feature 178 slice 2: set by the dialogue gate when the turn runs on a rewritten question (Message is then the
    // rewrite and OriginalUserMessage the user's text), and the second attempt's outcome for the log. Server-derived.
    QuestionRewrite? QuestionRewrite = null,
    string? SecondAttemptOutcome = null,
    // Feature 189: why the second attempt ran (SecondAttemptReasons) and how many gate-routed answers the rewrite was
    // offered, for the log. Server-derived.
    string? SecondAttemptReason = null,
    int? RewriteTargetsOffered = null);

public static class AiQueryRequestFingerprint
{
    private sealed record Payload(
        int Version,
        string Message,
        Guid? ConversationId,
        int ScannerPage,
        int ScannerPageSize,
        int DisclosurePage,
        int DisclosurePageSize,
        Guid? InsightEventId,
        Guid? AlertId,
        int? MonthlyActivityTrendReportYear,
        int? MonthlyActivityTrendReportMonth,
        string? SuggestedActionId);

    // Version 2 adds the analysis choice, which changes the price. A request without options keeps the Version 1
    // payload byte for byte, so existing reservations and replays keep their identity.
    private sealed record PayloadV2(
        int Version,
        Payload Base,
        string? AnalysisDepth,
        bool? AnalysisWebSearch,
        string? AnalysisPricingVersion);

    // Hash only the stable caller payload. Correlation IDs, workflow frames, and derived server
    // context are excluded so retries can have a different trace ID without changing billing
    // identity. The raw prompt is never persisted with the reservation.
    public static string Compute(AiQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var payload = new Payload(
            1,
            request.OriginalUserMessage ?? request.Message,
            request.ConversationId,
            request.ScannerPage,
            request.ScannerPageSize,
            request.DisclosurePage,
            request.DisclosurePageSize,
            request.Context?.InsightEventId,
            request.Context?.AlertId,
            request.Context?.MonthlyActivityTrendReportYear,
            request.Context?.MonthlyActivityTrendReportMonth,
            request.SuggestedActionId);
        var bytes = request.AnalysisOptions is { } options
            ? JsonSerializer.SerializeToUtf8Bytes(new PayloadV2(
                2,
                payload,
                options.Depth?.ToString(),
                options.WebSearch,
                options.PricingVersion))
            : JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}

public sealed record AiQueryContext(
    Guid? InsightEventId = null,
    Guid? AlertId = null,
    int? MonthlyActivityTrendReportYear = null,
    int? MonthlyActivityTrendReportMonth = null);

public sealed record AiQueryResponse(
    Guid ConversationId,
    Guid MessageId,
    Guid AssistantMessageId,
    DetectedIntent Intent,
    ScannerQueryPlan? ScannerPlan,
    ScannerTableResult? ScannerTable,
    SymbolLookupTableResult? SymbolLookupTable,
    ExplainableAnswer? ExplainableAnswer,
    ConfidenceScoreResult? ConfidenceScore,
    string? TextAnswer,
    bool ClarificationRequired,
    string? ClarificationMessage,
    UsageAccountingResult? Usage,
    IReadOnlyCollection<MemoryUseDisclosure>? MemoryDisclosures = null,
    string? AiOrchestrationMode = null,
    string? WorkflowVersion = null,
    string? ProviderSelection = null,
    bool? ProviderFallbackOccurred = null,
    string? WorkflowCorrelationId = null,
    ComprehensiveAnalysisQueryResponse? ComprehensiveAnalysisResult = null,
    FinancialStatementAnalysisResponse? FinancialStatementAnalysisResult = null,
    FinancialStatementTableResult? FinancialStatementTableResult = null,
    ProductRevenueMixResponse? ProductRevenueMixResult = null,
    MonthlyActivityTrendResponse? MonthlyActivityTrendResult = null,
    MonthlySalesQualityRankingResponse? MonthlySalesQualityRankingResult = null,
    DisclosureListingResult? DisclosureListingResult = null,
    PsVisualizationResult? PsVisualizationResult = null,
    DialogueOutcome Outcome = DialogueOutcome.Answered,
    string OutcomeReasonCode = DialogueOutcomeReasonCodes.None,
    string ReplyLanguage = "en",
    bool LanguageGuardApplied = false,
    IReadOnlyCollection<SuggestedAction>? SuggestedActions = null,
    string? SemanticCapabilityCode = null,
    int? SemanticRegistryVersion = null,
    MonthlyProductComparisonResponse? MonthlyProductComparisonResult = null,
    FinancialStatementValueSearchResult? FinancialStatementValueSearchResult = null,
    MonthlyProductTrendResult? MonthlyProductTrendResult = null,
    SymbolSnapshotResult? SymbolSnapshotResult = null,
    // Change «sol-deep-analysis-web-search»: prices, defaults and a pending offer (FR-4, FR-7), and the external
    // sources an answer cited (FR-10).
    FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisHint? GroundedAnalysis = null,
    IReadOnlyList<FinancialCopilot.Application.AI.GroundedAnalysis.ExternalSource>? Sources = null,
    FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult? ValuationGaugeCards = null,
    FinancialCopilot.Application.FinancialData.Options.OptionComparison? OptionComparison = null,
    FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? OptionAnalytics = null,
    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult? ProductionSalesTrendResult = null,
    // Feature 178: the mistyped symbol this answer's company was read from.
    EntityCorrection? EntityCorrection = null,
    // Feature 178 slice 2: the rewritten question this answer was computed for.
    QuestionRewrite? QuestionRewrite = null,
    // Feature 179: the fund portfolio card; null on every other turn.
    FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard? FundPortfolioCard = null,
    // Feature 180: the fund holders card; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard? FundHoldersCard = null,
    FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard? MajorShareholdersCard = null,
    // Change 182 «holder-holdings»: the reverse card; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard? ShareholderHoldingsCard = null,
    // Feature 184: buyers of all-green shares; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard? GreenValueBuyersCard = null,
    FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard? FundCategoryListCard = null,
    FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard? GreenValuationRankingCard = null,
    // Feature 212: the comparison card; null on every other turn and on old payloads.
    SymbolComparisonCard? SymbolComparisonCard = null,
    // Feature 205 Slice C: the commodity exchange preview card; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard? ImeSalesPreviewCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard? ImeProductPriceCard = null,
    FinancialCopilot.Application.AI.Orchestration.BaseChartAnswer? BaseChartAnswer = null,
    FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard? TechnicalOverviewCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? TechnicalScreenCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard? TechnicalRadarCard = null);

public sealed record UsageAccountingResult(
    string OperationCode,
    string CompletionStatus,
    decimal CreditsCharged,
    decimal RemainingSpendingCapacity,
    string PricingPolicyVersion,
    bool Cached,
    string? ProviderName = null,
    string? ModelName = null,
    int? PromptTokens = null,
    int? CompletionTokens = null,
    int? TotalTokens = null,
    decimal? EstimatedCost = null,
    string? ExecutionRoute = null,
    // Feature 185: the fair-use line under a fund answer (Enforced mode only); null on every other turn.
    string? FundFairUseNote = null,
    // Change «first-answer-speed»: how long each stage of the turn took; admin log only, never shown to users.
    IReadOnlyList<FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTiming>? StageTimings = null);

// Integration point for mandatory Billing reservation/finalization.
// Story 007 defines this boundary; Story 010 provides the real implementation.
// The no-op implementation allows the orchestrator to compile and be tested
// without billing policy being active.
public sealed record BillingReservationRequest(
    string CorrelationId,
    Guid TenantId,
    Guid ActorId,
    string OperationCode,
    Guid? UserId,
    Guid? ApiClientId,
    string? ExternalUserId = null,
    // The correlation id the turn's model calls are recorded under, when the reservation
    // uses a derived correlation id (for example the Feature 141 fallback reservation).
    string? UsageCorrelationId = null,
    Guid? BillingOperationId = null,
    string? RequestFingerprint = null);

public sealed record BillingReservationHandle(
    string ReservationId,
    string CorrelationId,
    Guid CustomerAccountId,
    Guid TenantId,
    Guid ActorId,
    Guid? ApiClientId,
    string? ExternalUserId,
    string OperationCode,
    string? AllocationSource = null,
    string? AllowanceDateKey = null,
    // The credits held for this turn: the most its finalization may charge.
    decimal ReservedCredits = 0,
    string? UsageCorrelationId = null,
    Guid? BillingOperationId = null,
    string QuotaMode = "Finite",
    Guid? SourceSubscriptionId = null,
    DateTimeOffset? SourceSubscriptionExpiresAtUtc = null);

public sealed record BillingFinalizationRequest(
    string CompletionStatus,
    bool Cached = false,
    string? ProviderName = null,
    string? ModelName = null,
    int? PromptTokens = null,
    int? CompletionTokens = null,
    int? TotalTokens = null,
    decimal? EstimatedCost = null,
    string? ExecutionRoute = null);

public interface IBillingFacadeHook
{
    // Attempts to reserve billing credit before executing the AI workflow.
    // Returns null when billing is not active (no-op phase) or entitlement fails.
    Task<BillingReservationHandle?> TryReserveAsync(
        BillingReservationRequest request,
        CancellationToken cancellationToken);

    // In Enforced mode, increase the existing hold before entering an expensive path.
    // Legacy and Shadow retain their operation-based reservation.
    Task<BillingReservationHandle> EnsureReservedCapacityAsync(
        BillingReservationHandle handle,
        CancellationToken cancellationToken) => Task.FromResult(handle);

    // Reserves a fixed minimum amount before a path whose price is outcome-based.
    // Implementations that do not support targeted holds retain their existing behavior.
    Task<BillingReservationHandle> EnsureReservedCapacityAsync(
        BillingReservationHandle handle,
        decimal requiredCredits,
        CancellationToken cancellationToken) => EnsureReservedCapacityAsync(handle, cancellationToken);

    Task<BillingReservationHandle> EnsureCurrentUsageCapacityAsync(
        BillingReservationHandle handle,
        CancellationToken cancellationToken) => Task.FromResult(handle);

    // Feature 185: raises the hold of a fund turn to the multiplied price once the day's fair-use limit is used up.
    Task<BillingReservationHandle> EnsureFundFairUseCapacityAsync(
        BillingReservationHandle handle,
        CancellationToken cancellationToken) => Task.FromResult(handle);

    // Finalizes the reservation after the workflow completes.
    Task<UsageAccountingResult?> FinalizeAsync(
        BillingReservationHandle handle,
        BillingFinalizationRequest request,
        CancellationToken cancellationToken);

    // Releases the reservation if the workflow was abandoned or failed early.
    Task ReleaseAsync(
        BillingReservationHandle handle,
        CancellationToken cancellationToken);

    // Change «sol-deep-analysis-web-search» (FR-8): the status of the reservation keyed by this billing operation id
    // (Reserved, Committed, Released, Expired), or null when none exists. A 163 offer's derived key is its single
    // arbiter: once claimed by a confirm or a cancel, no later request runs the analysis.
    Task<string?> FindReservationStatusAsync(
        Guid billingOperationId,
        CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

public interface IAiIntentDetector
{
    Task<IntentDetectionResult> DetectAsync(
        IntentDetectionInput input,
        CancellationToken cancellationToken);
}

public interface IAiQueryOrchestrationService
{
    Task<AiQueryResponse> ExecuteAsync(
        AiQueryRequest request,
        CancellationToken cancellationToken);
}
