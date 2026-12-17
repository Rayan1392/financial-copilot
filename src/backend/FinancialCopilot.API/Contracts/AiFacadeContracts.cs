using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData;

namespace FinancialCopilot.API.Contracts;

public sealed record AiQueryHttpRequest(
    string Message,
    Guid? ConversationId = null,
    int ScannerPage = 1,
    int ScannerPageSize = 20,
    int DisclosurePage = 1,
    AiQueryContextHttpRequest? Context = null,
    string? SuggestedActionId = null,
    Guid? IdempotencyKey = null,
    AnalysisOptionsHttpRequest? AnalysisOptions = null,
    // Feature 210: the web chat shows filter answers ten rows at a time and opens more through the screen-pages endpoint.
    bool ScreenPaging = false);

/// <summary>Feature 210: how far a filter answer is opened, and what the next ten rows cost.</summary>
public sealed record ScreenPageHttpResponse(
    int RowsShown,
    int StoredRows,
    int TotalMatches,
    bool HasMore,
    bool Expired,
    decimal CreditsPerPage,
    int PageSize);

/// <summary>Feature 210: the body of a request for the next ten rows; the key makes a retry charge once.</summary>
public sealed record ScreenPageHttpRequest(Guid IdempotencyKey);

/// <summary>Owner 2026-12-16: the picture the web is about to make; the same key is charged once per person.</summary>
/// <param name="MessageId">Change «card-v2»: the stored answer the picture is made from; a comparison card costs one credit per symbol.</param>
public sealed record AnswerPictureChargeHttpRequest(string PictureKey, Guid? MessageId = null);

/// <param name="Credits">Change «card-v2»: what this picture cost (one per symbol of a comparison card).</param>
public sealed record AnswerPictureChargeHttpResponse(decimal CreditsPerPicture, decimal Credits);

/// <summary>Feature 210: the next rows of one filter answer (one of the two tables is set) and its new paging state.</summary>
public sealed record ScreenPageRowsHttpResponse(
    Guid AssistantMessageId,
    int RankFrom,
    ScreenPageHttpResponse ScreenPage,
    ScannerTableResponse? ScannerTable = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? TechnicalScreenCard = null);

/// <summary>
/// The analysis choice (change «sol-deep-analysis-web-search», FR-4). <c>depth</c> is <c>simple</c> or <c>deep</c>.
/// There is deliberately no amount: the backend is the only price source; <c>pricingVersion</c> is the version of the
/// price list the client showed.
/// </summary>
public sealed record AnalysisOptionsHttpRequest(
    string? Depth = null,
    bool? WebSearch = null,
    string? PricingVersion = null);

public sealed record GroundedAnalysisPriceHttpResponse(string Depth, bool WebSearch, decimal Credits);

public sealed record GroundedAnalysisOfferHttpResponse(
    Guid OfferId,
    string Symbol,
    DateTimeOffset ExpiresAt,
    bool SufficientBalance,
    string ConfirmActionId,
    string CancelActionId);

public sealed record GroundedAnalysisHttpResponse(
    bool Available,
    string PricingVersion,
    IReadOnlyList<GroundedAnalysisPriceHttpResponse> Prices,
    string DefaultDepth,
    bool DefaultWebSearch,
    bool Unlimited,
    GroundedAnalysisOfferHttpResponse? Offer = null,
    bool UseReportDefaults = false);

public sealed record ExternalSourceHttpResponse(string Id, string Title, string Url, string PublishedAt);

public sealed record ChatCapabilityAvailabilityHttpResponse(
    bool ValuationGaugeCards,
    bool OptionComparison = false,
    // Change «option-starter-card-switch»: the new-chat option card, behind OptionAnswers:StarterCardEnabled.
    bool OptionComparisonStarterCard = false,
    // Feature 170: option contract analytics and underlying volatility, each behind its OptionAnalytics switch.
    bool OptionContractAnalysis = false,
    bool OptionVolatility = false,
    // Feature 171: option scenarios, behind OptionAnalytics:ScenarioEnabled.
    bool OptionScenario = false,
    // Feature 172: option screens, behind OptionAnalytics:ScreenEnabled.
    bool OptionScreen = false,
    // Change 077: monthly production and sales quantities, behind ProductionSalesTrend:Enabled.
    bool ProductionSalesTrend = false,
    // Feature 174: the option practice page, behind OptionPractice:Enabled.
    bool OptionPractice = false,
    // Change 168 «option-answer-refresh»: the «به‌روزرسانی» button of option cards (OptionAnswers:RefreshEnabled) and
    // the seconds a card waits between two refreshes.
    bool OptionAnswerRefresh = false,
    int OptionAnswerRefreshGapSeconds = 0,
    // Feature 179: the fund portfolio card, behind FundPortfolioAnswers:Enabled.
    bool FundPortfolio = false,
    // Feature 182: the major shareholders answer, behind MajorShareholdersAnswers:Enabled.
    bool MajorShareholders = false,
    // Feature 188 part A: the underlyings list, behind OptionAnswers:UnderlyingsListEnabled.
    bool OptionUnderlyings = false,
    // Feature 188 part B: the hedge optimizer, behind OptionAnalytics:HedgeEnabled.
    bool OptionHedge = false,
    // Change «symbol-card-enrich»: the symbol menu offers «تحلیل تکنیکال X», behind TechnicalAnalysis:OverviewEnabled.
    bool TechnicalOverview = false);

/// <summary>
/// Change 168 «option-answer-refresh»: the option payload of a message computed from the data stored now; the member
/// that is set is the one the message carries.
/// </summary>
public sealed record OptionAnswerRefreshHttpResponse(
    FinancialCopilot.Application.FinancialData.Options.OptionComparison? OptionComparison = null,
    FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? OptionAnalytics = null);

/// <summary>
/// Feature 196 C4: what the selection card changed. Allocation in rial; a scenario is a move (fraction) or a price
/// (rial), never both. Inputs travel only in the body and are never logged.
/// </summary>
public sealed record OptionSelectionRecalculateHttpRequest(decimal? AllocationRial = null, decimal? ScenarioMove = null, decimal? ScenarioPrice = null)
{
    public override string ToString() => nameof(OptionSelectionRecalculateHttpRequest) + " { redacted }";
}

/// <summary>The whole card recomputed on the stored snapshot, and the leaders that changed («تغییر کرد»).</summary>
public sealed record OptionSelectionRecalculateHttpResponse(
    FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionAnalysis Selection,
    IReadOnlyList<FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionChange> Changes);

public sealed record CapabilityStarterPromptHttpResponse(
    string CapabilityCode,
    string Label,
    string Example,
    int RegistryVersion);

public sealed record AiQueryContextHttpRequest(
    Guid? InsightEventId = null,
    Guid? AlertId = null);

public sealed record AiQueryHttpResponse(
    Guid ConversationId,
    Guid MessageId,
    Guid AssistantMessageId,
    string Intent,
    bool ClarificationRequired,
    string? ClarificationMessage,
    string? TextAnswer,
    ScannerPlanResponse? ScannerPlan,
    ScannerTableResponse? ScannerTable = null,
    ScannerTableResponse? SymbolLookupTable = null,
    ExplainableAnswerResponse? ExplainableAnswer = null,
    ConfidenceScoreResponse? ConfidenceScore = null,
    UsageAccountingResponse? Usage = null,
    IReadOnlyCollection<MemoryDisclosureResponse>? MemoryDisclosures = null,
    string? AiOrchestrationMode = null,
    string? WorkflowVersion = null,
    string? ProviderSelection = null,
    bool? ProviderFallbackOccurred = null,
    string? WorkflowCorrelationId = null,
    ComprehensiveAnalysisResultResponse? ComprehensiveAnalysisResult = null,
    FinancialStatementAnalysisHttpResponse? FinancialStatementAnalysisResult = null,
    FinancialStatementTableHttpResponse? FinancialStatementTableResult = null,
    MonthlyActivityTrendChartResponse? MonthlyActivityTrendResult = null,
    MonthlySalesQualityRankingHttpResponse? MonthlySalesQualityRankingResult = null,
    DisclosureListingResult? DisclosureListingResult = null,
    PsVisualizationResult? PsVisualizationResult = null,
    string Outcome = "Answered",
    string OutcomeReasonCode = "none",
    string ReplyLanguage = "en",
    bool LanguageGuardApplied = false,
    IReadOnlyCollection<SuggestedActionHttpResponse>? SuggestedActions = null,
    string? SemanticCapabilityCode = null,
    int? SemanticRegistryVersion = null,
    MonthlyProductComparisonHttpResponse? MonthlyProductComparisonResult = null,
    FinancialStatementValueSearchResult? FinancialStatementValueSearchResult = null,
    MonthlyProductTrendHttpResponse? MonthlyProductTrendResult = null,
    SymbolSnapshotResult? SymbolSnapshotResult = null,
    GroundedAnalysisHttpResponse? GroundedAnalysis = null,
    IReadOnlyList<ExternalSourceHttpResponse>? Sources = null,
    // Feature 159 change «standalone-valuation-gauge-cards»: present only when at least one card is usable.
    FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult? ValuationGaugeCards = null,
    FinancialCopilot.Application.FinancialData.Options.OptionComparison? OptionComparison = null,
    FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? OptionAnalytics = null,
    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult? ProductionSalesTrendResult = null,
    // Feature 178: the mistyped symbol this answer's company was read from; absent when nothing was corrected.
    EntityCorrectionHttpResponse? EntityCorrection = null,
    // Feature 178 slice 2: the rewritten question this answer was computed for.
    QuestionRewriteHttpResponse? QuestionRewrite = null,
    // Feature 179: the fund portfolio card; absent on every other answer.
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
    FinancialCopilot.Application.AI.Orchestration.SymbolComparisonCard? SymbolComparisonCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard? ImeSalesPreviewCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard? ImeProductPriceCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard? TechnicalOverviewCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? TechnicalScreenCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard? TechnicalRadarCard = null,
    // Feature 210: present when a filter answer has more rows than it shows.
    ScreenPageHttpResponse? ScreenPage = null);

public sealed record MonthlyProductTrendHttpResponse(
    string ResultDiscriminator,
    int ResultVersion,
    string ResolutionState,
    string CompanyText,
    string? ExternalCompanyId,
    string? CompanyName,
    string? CompanySymbol,
    string? ProductKey,
    string? ProviderProductCode,
    long? ProviderProductId,
    string? ProductTitle,
    string? ProductUnit,
    IReadOnlyList<MonthlyProductTrendHttpPoint> Points,
    IReadOnlyList<MonthlyProductTrendHttpCandidate> Candidates,
    IReadOnlyCollection<MonthlyProductComparisonHttpEvidence> Evidence,
    string? BlockingReason = null,
    string? Message = null);

public sealed record MonthlyProductTrendHttpPoint(
    string Period,
    string FiscalLabel,
    string ProductKey,
    string ProductTitle,
    string? ProductUnit,
    decimal? ProductionQuantity,
    decimal? SaleQuantity,
    decimal? SalesValueMillionRial,
    decimal? SalesValueBillionToman,
    decimal? CalculatedSaleRateToman,
    string RateStatus,
    bool IsGap);

public sealed record MonthlyProductTrendHttpCandidate(
    string DisplayTitle,
    string? Unit,
    string ProductKey,
    string? ProviderProductCode,
    long? ProviderProductId);

public sealed record MonthlyProductComparisonHttpResponse(
    string State,
    string CompanyText,
    string? ExternalCompanyId,
    string? CurrentPeriod,
    string? ComparisonPeriod,
    decimal? CurrentTotalSales,
    decimal? ComparisonTotalSales,
    decimal? SalesChange,
    decimal? SalesChangePercent,
    string? PrimaryDriver,
    IReadOnlyList<MonthlyProductComparisonHttpItem> Products,
    IReadOnlyCollection<string> Warnings,
    IReadOnlyCollection<MonthlyProductComparisonHttpEvidence> Evidence,
    string? BlockingReason = null,
    string? ClarificationMessage = null);

public sealed record MonthlyProductComparisonHttpItem(
    string Title,
    string? Unit,
    string Lifecycle,
    decimal? CurrentSales,
    decimal? ComparisonSales,
    decimal? SalesChange,
    decimal? ContributionPercent,
    decimal? QuantityEffect,
    decimal? PriceEffect,
    decimal? Residual,
    string Driver,
    IReadOnlyCollection<string> Warnings);

public sealed record MonthlyProductComparisonHttpEvidence(Guid ReportId, Guid RowId, string ProviderName, string ExternalReportId, string Period);

public sealed record EntityCorrectionHttpResponse(string Typed, string Symbol, string CompanyName);

public sealed record QuestionRewriteHttpResponse(string Original, string Rewritten);

public sealed record SuggestedActionHttpResponse(
    string Id,
    string Kind,
    string Label,
    string Message,
    string CapabilityCode,
    IReadOnlyDictionary<string, string> PresetSlots,
    string RelevanceReason,
    int RegistryVersion);

public sealed record UsageAccountingResponse(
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
    // Feature 185: the fund fair-use line under a fund answer; absent on every other turn.
    string? FundFairUseNote = null);

public sealed record ScannerPlanResponse(
    Guid PlanId,
    int ConditionCount,
    bool ClarificationRequired,
    string? ClarificationMessage,
    IReadOnlyCollection<string> ColumnOverflowWarnings,
    // Feature 204 phase 4: the Market Filter Expressions the screen ran (shown as a chip); null when none.
    IReadOnlyCollection<ScannerExpressionResponse>? Expressions = null);

public sealed record ScannerExpressionResponse(
    string Expression,
    string LanguageVersion,
    string Universe,
    DateOnly? AsOf,
    string PriceBasis);

public sealed record ScannerExpressionExplanationResponse(
    string Expression,
    DateOnly AsOf,
    string PriceBasis,
    IReadOnlyDictionary<string, double?> Values);

public sealed record ScannerTableColumnResponse(
    string Identifier,
    string DisplayName,
    string ColumnType,
    string? MetricCode);

public sealed record ScannerTableCellResponse(
    decimal? Value,
    string? FormattedValue,
    string FreshnessStatus,
    DateTimeOffset? SourceTimestamp,
    DateOnly? TradingDate = null,
    string? TradingDatePersian = null,
    string? SourceLabel = null);

public sealed record ScannerTableRowResponse(
    string SymbolCode,
    string? CompanyName,
    IReadOnlyDictionary<string, ScannerTableCellResponse> Cells,
    double Score,
    IReadOnlyCollection<string> MatchedConditionMetrics,
    SalesGrowthRowMetadataResponse? SalesGrowthMetadata = null,
    // Feature 204 phase 4: the values behind each expression condition for this symbol; null when none.
    IReadOnlyList<ScannerExpressionExplanationResponse>? ExpressionExplanations = null);

public sealed record SalesGrowthEvidenceResponse(
    string ExternalCompanyId,
    int PeriodYear,
    int PeriodMonth,
    decimal? SalesAmount,
    string SourceName,
    string EvidenceId,
    DateTimeOffset? ObservedAtUtc);

public sealed record SalesGrowthRowMetadataResponse(
    DateOnly CurrentPeriod,
    DateOnly? BaselinePeriod,
    IReadOnlyCollection<DateOnly> BaselineWindow,
    string Unit,
    string Scale,
    IReadOnlyCollection<SalesGrowthEvidenceResponse> Evidence,
    DateTimeOffset? LatestObservedAtUtc,
    string? FreshnessSource,
    decimal? Threshold,
    string Operator,
    string Origin,
    string TargetPeriodPolicyVersion,
    string CalculationPolicyVersion,
    string MatchReason);

public sealed record SalesGrowthTableMetadataResponse(
    DateOnly TargetCommonPeriod,
    int CoverageNumerator,
    int CoverageDenominator,
    decimal CoveragePercent,
    string SelectionStatus,
    string TargetPeriodPolicyVersion,
    string CalculationPolicyVersion,
    bool MixedPeriods,
    string? SelectionReason,
    bool TargetPeriodRequested = false,
    DateOnly? NewestCompleteCommonPeriod = null);

public sealed record ScannerExecutionFactsResponse(
    DateTimeOffset ExecutedAt,
    TimeSpan Duration,
    int TotalSymbolsEvaluated,
    int MatchingSymbolCount,
    bool FromCache,
    int Page,
    int PageSize,
    int TotalPages,
    int EligibleSymbolCount = 0,
    int EvaluatedSymbolCount = 0,
    IReadOnlyDictionary<string, int>? ExcludedByReason = null);

public sealed record ScannerTableResponse(
    Guid PlanId,
    IReadOnlyCollection<ScannerTableColumnResponse> Columns,
    IReadOnlyCollection<ScannerTableRowResponse> Rows,
    ScannerExecutionFactsResponse ExecutionFacts,
    IReadOnlyCollection<string> MissingDataWarnings,
    SalesGrowthTableMetadataResponse? SalesGrowthMetadata = null);

public sealed record ConditionFilterChipResponse(
    string MetricCode,
    string MetricDisplayName,
    string OperatorSymbol,
    string OperatorLabel,
    decimal Threshold,
    string ThresholdFormatted,
    string FilterOrigin,
    bool IsInferred,
    string? InferredReason);

public sealed record MetricEvidenceSummaryResponse(
    string MetricCode,
    string MetricVersion,
    string CalculationPolicyVersion,
    string MetricDisplayName,
    string Unit,
    decimal? ActualValue,
    string? FormattedValue,
    string PeriodType,
    DateTimeOffset? ObservedAt);

public sealed record DataCitationResponse(
    string SymbolCode,
    string MetricCode,
    DateTimeOffset? ObservedAt,
    string FreshnessStatus,
    string? SourceProvider = null);

public sealed record ConfidenceFactorsResponse(
    double InterpretationCertainty,
    double EvidenceCompleteness,
    double SourceFreshness,
    double WarningPenalty);

public sealed record ConfidenceScoreResponse(
    double Score,
    ConfidenceFactorsResponse Factors,
    string PolicyVersion);

public sealed record ExplainableAnswerResponse(
    IReadOnlyCollection<ConditionFilterChipResponse> FilterChips,
    IReadOnlyCollection<MetricEvidenceSummaryResponse> MetricEvidence,
    IReadOnlyCollection<DataCitationResponse> DataCitations,
    ConfidenceScoreResponse Confidence,
    IReadOnlyCollection<string> SuggestedFollowUpQuestions,
    string? ExplanationText);

public sealed record ConversationSummaryResponse(
    Guid ConversationId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    int MessageCount,
    string Title,
    // Feature 213: Symbol, Fund, Screener, Statements, Options, Market, Help or General; null before it.
    string? Kind = null);

public sealed record ConversationDetailResponse(
    Guid ConversationId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyCollection<MessageResponse> Messages);

public sealed record MessageResponse(
    Guid MessageId,
    string Role,
    string Content,
    bool HasScannerPlan,
    DateTimeOffset CreatedAt,
    AssistantMessageContentResponse? AssistantContent = null);

public sealed record AssistantMessageContentResponse(
    int Version,
    string Intent,
    bool ClarificationRequired,
    string? ClarificationMessage,
    string? TextAnswer,
    ScannerPlanResponse? ScannerPlan,
    ScannerTableResponse? ScannerTable,
    ScannerTableResponse? SymbolLookupTable,
    ExplainableAnswerResponse? ExplainableAnswer,
    ConfidenceScoreResponse? ConfidenceScore,
    UsageAccountingResponse? Usage,
    IReadOnlyCollection<MemoryDisclosureResponse>? MemoryDisclosures,
    ComprehensiveAnalysisResultResponse? ComprehensiveAnalysisResult = null,
    FinancialStatementAnalysisHttpResponse? FinancialStatementAnalysisResult = null,
    FinancialStatementTableHttpResponse? FinancialStatementTableResult = null,
    MonthlyActivityTrendChartResponse? MonthlyActivityTrendResult = null,
    MonthlySalesQualityRankingHttpResponse? MonthlySalesQualityRankingResult = null,
    DisclosureListingResult? DisclosureListingResult = null,
    PsVisualizationResult? PsVisualizationResult = null,
    string Outcome = "Answered",
    string OutcomeReasonCode = "none",
    string ReplyLanguage = "en",
    bool LanguageGuardApplied = false,
    IReadOnlyCollection<SuggestedActionHttpResponse>? SuggestedActions = null,
    string? SemanticCapabilityCode = null,
    int? SemanticRegistryVersion = null,
    MonthlyProductComparisonHttpResponse? MonthlyProductComparisonResult = null,
    FinancialStatementValueSearchResult? FinancialStatementValueSearchResult = null,
    MonthlyProductTrendHttpResponse? MonthlyProductTrendResult = null,
    SymbolSnapshotResult? SymbolSnapshotResult = null,
    IReadOnlyList<ExternalSourceHttpResponse>? Sources = null,
    // OQ-113 (a): only on the conversation's latest assistant message, with current prices and balance.
    GroundedAnalysisHttpResponse? GroundedAnalysis = null,
    FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult? ValuationGaugeCards = null,
    FinancialCopilot.Application.FinancialData.Options.OptionComparison? OptionComparison = null,
    FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? OptionAnalytics = null,
    FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult? ProductionSalesTrendResult = null,
    // Feature 178: the mistyped symbol this answer's company was read from; absent when nothing was corrected.
    EntityCorrectionHttpResponse? EntityCorrection = null,
    // Feature 178 slice 2: the rewritten question this answer was computed for.
    QuestionRewriteHttpResponse? QuestionRewrite = null,
    // Feature 179: the fund portfolio card; absent on every other answer.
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
    FinancialCopilot.Application.AI.Orchestration.SymbolComparisonCard? SymbolComparisonCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard? ImeSalesPreviewCard = null,
    FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard? ImeProductPriceCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard? TechnicalOverviewCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? TechnicalScreenCard = null,
    FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard? TechnicalRadarCard = null,
    // Feature 210: present when a filter answer has more rows than it shows.
    ScreenPageHttpResponse? ScreenPage = null);

public sealed record ComprehensiveAnalysisResultResponse(
    IReadOnlyCollection<ComprehensiveAnalysisItemResponse> Items,
    IReadOnlyList<string> UnresolvedSymbols,
    bool HasResults);

public sealed record ComprehensiveAnalysisItemResponse(
    long AnalysisId,
    string Title,
    string PersianCreatedAt,
    string AuthorName,
    string PlainTextSummary,
    IReadOnlyList<string> TagNames,
    DateTimeOffset SyncedAt);

public sealed record FinancialStatementAnalysisHttpResponse(
    string CompanySymbol,
    string? CompanyName,
    int SelectedPeriodMonths,
    string SelectedPeriodType,
    string? JalaliPeriodEnd,
    string? JalaliFiscalYearEnd,
    string SelectedVariant,
    bool? SelectedAuditedStatus,
    IReadOnlyList<string> SummaryBullets,
    IReadOnlyList<FinancialStatementAnalysisSectionResponse> Sections,
    IReadOnlyList<FinancialStatementSourceReferenceResponse> SourceReferences,
    IReadOnlyList<string> Warnings,
    double ConfidenceScore,
    DateTimeOffset GeneratedAtUtc);

public sealed record FinancialStatementAnalysisSectionResponse(
    string TitleFa,
    IReadOnlyList<string> SummaryBullets,
    IReadOnlyList<FinancialStatementMetricComparisonResponse> Metrics);

public sealed record FinancialStatementMetricComparisonResponse(
    string MetricCode,
    string LabelFa,
    decimal? CurrentValue,
    string? CurrentFormattedValue,
    decimal? PreviousValue,
    string? PreviousFormattedValue,
    decimal? ChangePercent,
    string? ChangeDirectionFa,
    string? Indicator,
    bool IsUnavailable,
    string? Warning);

public sealed record FinancialStatementSourceReferenceResponse(
    string StatementType,
    Guid StatementId,
    string ExternalStatementId,
    string ProviderName,
    string PeriodType,
    int PeriodMonths,
    string? JalaliPeriodEnd,
    string? JalaliFiscalYearEnd,
    string? JalaliAnnouncementDate,
    bool IsAudited,
    bool IsRepresented,
    bool IsComposing);

public sealed record FinancialStatementTableHttpResponse(
    FinancialStatementTableSourceHttpResponse? Source,
    IReadOnlyList<FinancialStatementTableLineItemHttpResponse> LineItems,
    IReadOnlyList<BalanceSheetTableRowHttpResponse> BalanceSheetRows,
    IReadOnlyList<string> Warnings,
    DateTimeOffset GeneratedAtUtc,
    QuarterlyFinancialReportTableResult? QuarterlyResult = null,
    BalanceSheetReportResult? BalanceSheetReport = null,
    CashFlowReportResult? CashFlowReport = null);

public sealed record FinancialStatementTableSourceHttpResponse(
    Guid StatementId,
    string ExternalStatementId,
    string ProviderName,
    string ExternalCompanyId,
    string CompanySymbol,
    string? CompanyName,
    string StatementType,
    string PeriodType,
    int PeriodMonths,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    DateTimeOffset? AnnouncementDate,
    string? JalaliPeriodEnd,
    string? JalaliFiscalYearEnd,
    string? JalaliAnnouncementDate,
    bool IsAudited,
    bool IsRepresented,
    bool IsComposing,
    string? Unit);

public sealed record FinancialStatementTableLineItemHttpResponse(
    int RowNumber,
    int? SourceItemId,
    string? TitleFa,
    string? TitleEn,
    string? MetricCode,
    decimal? Value,
    string? FormattedValue,
    string? Unit,
    string Side);

public sealed record BalanceSheetTableRowHttpResponse(
    FinancialStatementTableLineItemHttpResponse? Asset,
    FinancialStatementTableLineItemHttpResponse? LiabilityOrEquity);

// ---------------------------------------------------------------------------
// Monthly Activity Trend chart response (spec 077)
// ---------------------------------------------------------------------------

public sealed record MonthlyActivityTrendChartResponse(
    string CompanySymbol,
    string? CompanyName,
    int LatestReportYear,
    int LatestReportMonth,
    string UnitLabelFa,
    decimal? LatestMonthlySalesAmount,
    decimal? SameMonthPreviousYearSalesAmount,
    decimal? Average12MonthSalesAmount,
    decimal? SalesAmountYoYGrowthPercent,
    decimal? SalesVsAverage12MonthPercent,
    decimal? YtdSalesAmount,
    decimal? YtdPreviousMonthSalesAmount,
    IReadOnlyList<MonthlyActivityTrendChartPointResponse> ChartPoints,
    IReadOnlyList<MonthlyActivityTrendInsightResponse> Insights,
    IReadOnlyList<MonthlyActivityTrendMissingDataPointResponse> MissingDataPoints,
    string SourceProviderName,
    DateTimeOffset CalculatedAtUtc,
    // Added for the answer's summary cards; optional so earlier stored answers still deserialize.
    decimal? PreviousMonthSalesAmount = null,
    decimal? SalesAmountMomGrowthPercent = null,
    // Feature 205 FR-10: the commodity-exchange row for the month after the latest Codal report; null when none.
    FinancialCopilot.Application.FinancialData.Ime.ImeMonthlyPreviewRow? ImePreview = null);

public sealed record MonthlyActivityTrendChartPointResponse(
    int FiscalMonthIndex,
    string FiscalMonthNameFa,
    int? PreviousFiscalYear,
    decimal? PreviousFiscalYearSalesAmount,
    int? CurrentFiscalYear,
    decimal? CurrentFiscalYearSalesAmount,
    decimal? Average12MonthSalesAmount,
    bool IsCurrentYearReported,
    bool IsPreviousYearReported);

public sealed record MonthlyActivityTrendInsightResponse(
    string Kind,
    string TextFa);

public sealed record MonthlyActivityTrendMissingDataPointResponse(
    int Year,
    int Month,
    string ReasonFa);

/// <summary>
/// Feature 171: a scenario request. <c>position</c> is <c>long</c> (default), <c>short</c> or <c>covered_call</c>; the
/// call or put comes from the contract. <c>moves</c> are fractions (0.1 = +10%), <c>days</c> calendar days from
/// today, <c>volatilityShifts</c> points; each is added to the defaults within the caps of the scenario grid.
/// </summary>
public sealed record OptionScenarioHttpRequest(
    string? Contract,
    string? Position = null,
    int? Quantity = null,
    decimal? EntryPrice = null,
    IReadOnlyList<decimal>? Moves = null,
    IReadOnlyList<decimal>? TargetPrices = null,
    IReadOnlyList<int>? Days = null,
    IReadOnlyList<decimal>? VolatilityShifts = null);

/// <summary>
/// Feature 188 part B: the body of <c>POST /api/v1/market/options/{underlying}/hedge-plan</c> (design B.8). Only
/// <c>holding</c> is required: <c>{ "shares": n }</c> or <c>{ "amountRial": a, "reading": "marketValue" | "acquisitionCost" }</c>.
/// <c>maxLoss</c> is <c>{ "percent": p }</c> or <c>{ "amountRial": a }</c> with <c>"baseline": "entry" | "current"</c>.
/// Personal values travel only in the body and are never logged or echoed.
/// </summary>
public sealed record OptionHedgeHttpRequest(
    OptionHedgeHoldingHttp? Holding,
    long? EntryPriceRial = null,
    long? BudgetRial = null,
    OptionHedgeMaxLossHttp? MaxLoss = null,
    IReadOnlyList<DateOnly>? Expiries = null)
{
    /// <summary>Redacted: MVC's trace log prints action arguments, and a holding is personal (B.8).</summary>
    public override string ToString() => nameof(OptionHedgeHttpRequest) + " { redacted }";
}

public sealed record OptionHedgeHoldingHttp(long? Shares = null, long? AmountRial = null, string? Reading = null)
{
    public override string ToString() => nameof(OptionHedgeHoldingHttp) + " { redacted }";
}

public sealed record OptionHedgeMaxLossHttp(decimal? Percent = null, long? AmountRial = null, string? Baseline = null)
{
    public override string ToString() => nameof(OptionHedgeMaxLossHttp) + " { redacted }";
}

/// <summary>
/// Feature 172: the query of <c>GET /api/v1/market/options/screener</c>. Every filter is optional. <c>side</c> is
/// <c>call</c> or <c>put</c>; <c>moneyness</c> a comma list of <c>in_the_money</c>, <c>at_the_money</c>,
/// <c>out_of_the_money</c>; spreads, volatilities and differences are fractions (0.05 = 5%); <c>sort</c> one of
/// <c>open_interest</c> (default), <c>difference</c>, <c>implied_to_historical</c>, <c>effective_leverage</c>,
/// <c>theta_to_price</c>, <c>relative_spread</c>, <c>days_to_expiry</c>; <c>limit</c> 1–50 (default 20).
/// </summary>
public sealed class OptionScreenHttpQuery
{
    public string? Underlying { get; init; }
    public string? Side { get; init; }
    public int? MinDaysToExpiry { get; init; }
    public int? MaxDaysToExpiry { get; init; }
    public string? Moneyness { get; init; }
    public decimal? MinAbsoluteDelta { get; init; }
    public decimal? MaxAbsoluteDelta { get; init; }
    public long? MinOpenInterest { get; init; }
    public decimal? MinTradeValue { get; init; }
    public decimal? MaxRelativeSpread { get; init; }
    public long? MinDepth { get; init; }
    public decimal? MinImpliedVolatility { get; init; }
    public decimal? MaxImpliedVolatility { get; init; }
    public decimal? MinImpliedToHistorical { get; init; }
    public decimal? MaxImpliedToHistorical { get; init; }
    public decimal? MinDifference { get; init; }
    public decimal? MaxDifference { get; init; }
    public string? Sort { get; init; }
    public string? Direction { get; init; }
    public int? Limit { get; init; }
}

/// <summary>Feature 183: the questions the assistant answers now. Texts mark the slot with <c>SlotToken</c>.</summary>
public sealed record AskableQuestionCatalogHttpResponse(
    int QuestionCount,
    int TopicCount,
    int NewQuestionCount,
    string SlotToken,
    IReadOnlyList<AskableTopicHttpResponse> Topics)
{
    public static AskableQuestionCatalogHttpResponse From(FinancialCopilot.Application.AI.Orchestration.AskableQuestionCatalogView view) =>
        new(
            view.QuestionCount,
            view.TopicCount,
            view.NewQuestionCount,
            FinancialCopilot.Application.AI.Orchestration.AskableQuestionRules.SlotToken,
            view.Topics.Select(topic => new AskableTopicHttpResponse(
                topic.Topic.Id,
                topic.Topic.Title,
                topic.IsNew,
                topic.Topic.ExperimentalNote,
                topic.Questions.Select(item => new AskableQuestionHttpResponse(
                    item.Question.Id,
                    item.Question.Display,
                    item.Question.Question,
                    item.Question.Slot.ToString().ToLowerInvariant(),
                    item.Question.Example,
                    item.Question.Detail,
                    item.Question.IsFixedExample,
                    item.IsNew)).ToArray())).ToArray());
}

/// <param name="ExperimentalNote">Set while the topic's answers are partial (shown as «آزمایشی»); null otherwise.</param>
public sealed record AskableTopicHttpResponse(
    string Id,
    string Title,
    bool IsNew,
    string? ExperimentalNote,
    IReadOnlyList<AskableQuestionHttpResponse> Questions);

/// <param name="Slot"><c>none</c>, <c>symbol</c>, <c>fund</c> or <c>contract</c>.</param>
public sealed record AskableQuestionHttpResponse(
    string Id,
    string Display,
    string Question,
    string Slot,
    string? Example,
    string? Detail,
    bool IsFixedExample,
    bool IsNew);
