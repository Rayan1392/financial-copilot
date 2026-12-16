using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.FinancialData;

namespace FinancialCopilot.Application.Conversations;

public enum MessageRole { User, Assistant }

public sealed record ConversationSummary(
    Guid ConversationId,
    Guid TenantId,
    Guid ActorId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    int MessageCount,
    string Title,
    // Feature 213: what the conversation is about (null for conversations stored before it).
    ConversationKind? Kind = null);

public sealed record ConversationDetail(
    Guid ConversationId,
    Guid TenantId,
    Guid ActorId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyCollection<MessageRecord> Messages);

public sealed record MessageRecord(
    Guid MessageId,
    Guid ConversationId,
    MessageRole Role,
    string Content,
    string? ScannerQueryPlanJson,
    DateTimeOffset CreatedAt,
    AssistantMessagePayload? AssistantPayload = null);

public sealed record AssistantMessagePayload(
    int Version,
    DetectedIntent Intent,
    bool ClarificationRequired,
    string? ClarificationMessage,
    string? TextAnswer,
    ScannerQueryPlan? ScannerPlan,
    ScannerTableResult? ScannerTable,
    SymbolLookupTableResult? SymbolLookupTable,
    ExplainableAnswer? ExplainableAnswer,
    ConfidenceScoreResult? ConfidenceScore,
    UsageAccountingResult? Usage,
    IReadOnlyCollection<MemoryUseDisclosure>? MemoryDisclosures,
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
    // Feature 162: set on turns Report Discussion answered or handed back; null on every other turn and on old payloads.
    FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionMarker? ReportDiscussion = null,
    // Feature 163: the quarterly income statement a symbol-grounded fallback answer was written from. It was never
    // shown to the user and no client renders it; Report Discussion reads it as the conversation's active report.
    FinancialStatementTableResult? GroundingReport = null,
    // Feature 163: the non-answer the fallback replaced, so unmet demand stays measurable (Feature 155).
    FinancialCopilot.Application.AI.SymbolGroundedFallback.FallbackOrigin? FallbackOf = null,
    // Change «sol-deep-analysis-web-search»: a pending 163 offer (FR-7), what an answered analysis ran (FR-11) and the
    // external sources it cited (FR-10). Null on every other turn and on old payloads.
    FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisOffer? GroundedAnalysisOffer = null,
    FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisRun? GroundedAnalysisRun = null,
    IReadOnlyList<FinancialCopilot.Application.AI.GroundedAnalysis.ExternalSource>? ExternalSources = null,
    // OQ-113 (a): whether the next question about this answer may be a priced analysis, as decided when the turn ran,
    // so a reloaded conversation shows the same settings bar. Null when analysis is off and on old payloads.
    bool? GroundedAnalysisAvailable = null,
    // Feature 159 change «standalone-valuation-gauge-cards»: the cards exactly as answered, replayed from history.
    // Null on every other turn and on old payloads; stays readable after the feature flag is turned off.
    FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult? ValuationGaugeCards = null,
    FinancialCopilot.Application.FinancialData.Options.OptionComparison? OptionComparison = null,
    // Feature 170: option analytics answer; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? OptionAnalytics = null,
    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult? ProductionSalesTrendResult = null,
    // Feature 178: the mistyped symbol this answer's company was read from; null on every other turn and on old payloads.
    EntityCorrection? EntityCorrection = null,
    // Feature 178 slice 2: the rewritten question this answer was computed for; null on every other turn.
    QuestionRewrite? QuestionRewrite = null,
    // Feature 179: the fund portfolio card as answered; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard? FundPortfolioCard = null,
    // Feature 180: the fund holders card; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard? FundHoldersCard = null,
    FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard? MajorShareholdersCard = null,
    FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard? ShareholderHoldingsCard = null,
    // Feature 184: buyers of all-green shares; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard? GreenValueBuyersCard = null,
    // Feature 187: the funds of one category; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard? FundCategoryListCard = null,
    FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard? GreenValuationRankingCard = null,
    // Feature 212: the comparison card; null on every other turn and on old payloads.
    FinancialCopilot.Application.AI.Orchestration.SymbolComparisonCard? SymbolComparisonCard = null,
    // Feature 205 Slice C: the commodity exchange preview card; null on every other turn and on old payloads.
    FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard? ImeSalesPreviewCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard? ImeProductPriceCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard? TechnicalOverviewCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? TechnicalScreenCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard? TechnicalRadarCard = null);

public sealed record ConversationExchange(
    Guid ConversationId,
    Guid TenantId,
    Guid ActorId,
    DateTimeOffset CreatedAt,
    string Title,
    string UserContent,
    string AssistantContent,
    string? ScannerQueryPlanJson,
    AssistantMessagePayload AssistantPayload,
    // Feature 213: kind and list visibility from ConversationTitle; a greeting-only exchange is not substantive.
    ConversationKind? Kind = null,
    bool IsSubstantive = true);

public sealed record PersistedConversationExchange(
    Guid UserMessageId,
    Guid AssistantMessageId,
    IReadOnlyCollection<SuggestedAction>? SuggestedActions = null);

public sealed class ConversationNotFoundException(Guid conversationId)
    : Exception($"Conversation '{conversationId}' was not found.")
{
}

public interface IConversationRepository
{
    Task<Guid> CreateAsync(
        Guid tenantId,
        Guid actorId,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken);

    Task<Guid> CreateEmptyAsync(
        Guid tenantId,
        Guid actorId,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken);

    Task<ConversationSummary?> FindAsync(
        Guid conversationId,
        Guid tenantId,
        Guid actorId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<ConversationSummary>> ListByActorAsync(
        Guid tenantId,
        Guid actorId,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Feature 213 FR-19: the conversation list, without greeting-only conversations except <paramref name="includeId"/>
    /// (the open one). The default (fakes) lists everything.
    /// </summary>
    Task<IReadOnlyCollection<ConversationSummary>> ListVisibleByActorAsync(
        Guid tenantId,
        Guid actorId,
        int limit,
        Guid? includeId,
        CancellationToken cancellationToken) =>
        ListByActorAsync(tenantId, actorId, limit, cancellationToken);

    Task TouchAsync(
        Guid conversationId,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        Guid conversationId,
        Guid tenantId,
        Guid actorId,
        CancellationToken cancellationToken);

    Task<PersistedConversationExchange> PersistExchangeAsync(
        ConversationExchange exchange,
        bool createConversation,
        CancellationToken cancellationToken);
}

public interface IMessageRepository
{
    Task<Guid> AppendAsync(
        Guid conversationId,
        MessageRole role,
        string content,
        string? scannerQueryPlanJson,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(
        Guid conversationId,
        CancellationToken cancellationToken);

    /// <summary>
    /// One message of a conversation, or null when the conversation has no such message. The caller checks who owns the
    /// conversation. The default reads the whole conversation; the stored repository reads the one row.
    /// </summary>
    async Task<MessageRecord?> FindAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken) =>
        (await ListByConversationAsync(conversationId, cancellationToken))
        .FirstOrDefault(message => message.MessageId == messageId);
}
