using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Scanner;

namespace FinancialCopilot.Infrastructure.AI.OrchestrationV2.Functions;

internal sealed class MessagePersistenceFunction(
    IConversationRepository repository,
    TimeProvider timeProvider,
    ISymbolLookupProseBuilder symbolLookupProseBuilder,
    ICapabilityGuidanceService guidanceService,
    // Change «first-answer-speed»: the stage timings stored with the answer for the admin log.
    FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTimer? stageTimer = null)
{
    internal async Task<PersistedConversationExchange> PersistAsync(
        Guid conversationId,
        AiQueryRequest request,
        DetectedIntent intent,
        bool clarificationRequired,
        string? clarificationMessage,
        string? textAnswer,
        ScannerQueryPlan? scannerPlan,
        ScannerTableResult? scannerTable,
        SymbolLookupTableResult? symbolLookupTable,
        ExplainableAnswer? explainableAnswer,
        ConfidenceScoreResult? confidenceScore,
        UsageAccountingResult? usage,
        AuthorizedMemoryContext memoryContext,
        string? agentResponseText,
        bool createConversation,
        CancellationToken cancellationToken,
        DialogueOutcome outcome = DialogueOutcome.Answered,
        string outcomeReasonCode = DialogueOutcomeReasonCodes.None,
        string replyLanguage = "en",
        bool languageGuardApplied = false,
        ComprehensiveAnalysisQueryResponse? comprehensiveAnalysisResult = null,
        FinancialStatementAnalysisResponse? financialStatementAnalysisResult = null,
        FinancialStatementTableResult? financialStatementTableResult = null,
        ProductRevenueMixResponse? productRevenueMixResult = null,
        MonthlyActivityTrendResponse? monthlyActivityTrendResult = null,
        MonthlySalesQualityRankingResponse? monthlySalesQualityRankingResult = null,
        DisclosureListingResult? disclosureListingResult = null,
        PsVisualizationResult? psVisualizationResult = null,
        MonthlyProductComparisonResponse? monthlyProductComparisonResult = null,
        FinancialStatementValueSearchResult? financialStatementValueSearchResult = null,
        MonthlyProductTrendResult? monthlyProductTrendResult = null,
        SymbolSnapshotResult? symbolSnapshotResult = null,
        IReadOnlyCollection<SuggestedAction>? deterministicSuggestedActions = null,
        bool deterministicSuggestionsApplied = false,
        FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionMarker? reportDiscussion = null,
        // Feature 163: the hidden report a fallback answer was written from, and the non-answer it replaced.
        FinancialStatementTableResult? groundingReport = null,
        FinancialCopilot.Application.AI.SymbolGroundedFallback.FallbackOrigin? fallbackOf = null,
        // Change «sol-deep-analysis-web-search»: a pending 163 offer, what an analysis ran, and its cited sources.
        FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisOffer? groundedAnalysisOffer = null,
        FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisRun? groundedAnalysisRun = null,
        IReadOnlyList<FinancialCopilot.Application.AI.GroundedAnalysis.ExternalSource>? externalSources = null,
        bool? groundedAnalysisAvailable = null,
        FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult? valuationGaugeCards = null,
        FinancialCopilot.Application.FinancialData.Options.OptionComparison? optionComparison = null,
        FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalytics? optionAnalytics = null,
        FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult? productionSalesTrendResult = null,
        FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard? fundPortfolioCard = null,
        FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard? fundHoldersCard = null,
        FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersCard? majorShareholdersCard = null,
        FinancialCopilot.Application.FinancialData.Shareholders.Answers.ShareholderHoldingsCard? shareholderHoldingsCard = null,
        FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard? greenValueBuyersCard = null,
        FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard? fundCategoryListCard = null,
        FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard? greenValuationRankingCard = null,
        FinancialCopilot.Application.AI.Orchestration.SymbolComparisonCard? symbolComparisonCard = null,
        FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard? imeSalesPreviewCard = null,
        FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceCard? imeProductPriceCard = null,
        FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewCard? technicalOverviewCard = null,
        FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenCard? technicalScreenCard = null,
        FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalRadarCard? technicalRadarCard = null)
    {
        if (usage is not null && stageTimer is not null)
            usage = usage with { StageTimings = stageTimer.Snapshot() };
        var planJson = scannerPlan is not null ? JsonSerializer.Serialize(scannerPlan) : null;
        var assistantContent = agentResponseText is { Length: > 0 }
            ? agentResponseText
            : BuildAssistantContent(
                intent, scannerPlan, scannerTable, symbolLookupTable,
                explainableAnswer, textAnswer, clarificationRequired, clarificationMessage,
                comprehensiveAnalysisResult, financialStatementAnalysisResult, financialStatementTableResult, productRevenueMixResult, monthlyActivityTrendResult,
                monthlySalesQualityRankingResult, monthlyProductComparisonResult);

        var disclosures = memoryContext.Disclosures.Count > 0 ? memoryContext.Disclosures : null;
        var malformedProductComposition =
            ProductSemanticIntentRules.LooksLikeProductRevenueComposition(request.Message) &&
            !ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(request.Message, isV2: true) &&
            outcome == DialogueOutcome.Unsupported;
        var guidanceSubject = CapabilityGuidanceSubject.From(request.SemanticFrame, intent, request.Message);
        IReadOnlyCollection<SuggestedAction> suggestions = deterministicSuggestionsApplied
            ? deterministicSuggestedActions?.ToArray() ?? Array.Empty<SuggestedAction>()
            : malformedProductComposition
                ? Array.Empty<SuggestedAction>()
                : guidanceService.Suggest(new CapabilityGuidanceRequest(
                request.OriginalUserMessage ?? request.Message,
                replyLanguage,
                outcome,
                outcomeReasonCode,
                request.SemanticFrame?.Interpretation,
                CorrelationId: request.CorrelationId,
                Channel: request.ExternalUserId?.StartsWith("telegram:", StringComparison.Ordinal) == true ? "telegram" : "web-ai",
                Symbol: guidanceSubject.Symbol,
                AttemptedCapability: guidanceSubject.AttemptedCapability,
                EntityCandidates: request.SemanticFrame?.EntityCandidates?.ToArray(),
                TypedEntityMention: request.SemanticFrame?.TypedEntityMention));

        var persisted = await repository.PersistExchangeAsync(
            new ConversationExchange(
                conversationId,
                request.TenantId,
                request.ActorId,
                timeProvider.GetUtcNow(),
                BuildConversationTitle(request.OriginalUserMessage ?? request.Message),
                request.OriginalUserMessage ?? request.Message,
                assistantContent,
                planJson,
                new AssistantMessagePayload(
                    Version: 2,
                    intent,
                    clarificationRequired,
                    clarificationMessage,
                    textAnswer,
                    scannerPlan,
                    scannerTable,
                    symbolLookupTable,
                    explainableAnswer,
                    confidenceScore,
                    usage,
                    disclosures,
                    ComprehensiveAnalysisResult: comprehensiveAnalysisResult,
                    FinancialStatementAnalysisResult: financialStatementAnalysisResult,
                    FinancialStatementTableResult: financialStatementTableResult,
                    ProductRevenueMixResult: productRevenueMixResult,
                    MonthlyActivityTrendResult: monthlyActivityTrendResult,
                    MonthlySalesQualityRankingResult: monthlySalesQualityRankingResult,
                    DisclosureListingResult: disclosureListingResult,
                    PsVisualizationResult: psVisualizationResult,
                    MonthlyProductComparisonResult: monthlyProductComparisonResult,
                    FinancialStatementValueSearchResult: financialStatementValueSearchResult,
                    MonthlyProductTrendResult: monthlyProductTrendResult,
                    SymbolSnapshotResult: symbolSnapshotResult,
                    Outcome: outcome,
                    OutcomeReasonCode: outcomeReasonCode,
                    ReplyLanguage: replyLanguage,
                    LanguageGuardApplied: languageGuardApplied,
                    SuggestedActions: suggestions,
                    SemanticCapabilityCode: intent == DetectedIntent.MonthlyProductComparison
                        ? "monthly_product_comparison"
                        : request.SemanticFrame?.CapabilityCode ?? request.SemanticShadowFrame?.CapabilityCode,
                    SemanticRegistryVersion: intent == DetectedIntent.MonthlyProductComparison
                        ? 1
                        : request.SemanticFrame?.RegistryVersion ?? request.SemanticShadowFrame?.RegistryVersion,
                    ReportDiscussion: reportDiscussion,
                    GroundingReport: groundingReport,
                    FallbackOf: fallbackOf,
                    GroundedAnalysisOffer: groundedAnalysisOffer,
                    GroundedAnalysisRun: groundedAnalysisRun,
                    ExternalSources: externalSources,
                    GroundedAnalysisAvailable: groundedAnalysisAvailable,
                    ValuationGaugeCards: valuationGaugeCards,
                    OptionComparison: optionComparison,
                    OptionAnalytics: optionAnalytics,
                    ProductionSalesTrendResult: productionSalesTrendResult,
                    EntityCorrection: request.SemanticFrame?.EntityCorrection,
                    QuestionRewrite: request.QuestionRewrite is { } rewrite && QuestionRewrite.IsShownFor(outcome) ? rewrite : null,
                    FundPortfolioCard: fundPortfolioCard,
                    FundHoldersCard: fundHoldersCard,
                    MajorShareholdersCard: majorShareholdersCard,
                    ShareholderHoldingsCard: shareholderHoldingsCard,
                    GreenValueBuyersCard: greenValueBuyersCard,
                    FundCategoryListCard: fundCategoryListCard,
                    GreenValuationRankingCard: greenValuationRankingCard,
                    SymbolComparisonCard: symbolComparisonCard,
                    ImeSalesPreviewCard: imeSalesPreviewCard,
                    ImeProductPriceCard: imeProductPriceCard,
                    TechnicalOverviewCard: technicalOverviewCard,
                    TechnicalScreenCard: technicalScreenCard,
                    TechnicalRadarCard: technicalRadarCard)),
            createConversation,
            cancellationToken);
        return persisted with { SuggestedActions = suggestions };
    }

    private static string BuildConversationTitle(string message)
    {
        const int maxLength = 80;
        var normalized = string.Join(' ', message.Split(
            [' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength];
    }

    private string BuildAssistantContent(
        DetectedIntent intent,
        ScannerQueryPlan? plan,
        ScannerTableResult? table,
        SymbolLookupTableResult? lookupTable,
        ExplainableAnswer? explainableAnswer,
        string? textAnswer,
        bool clarificationRequired,
        string? clarificationMessage,
        ComprehensiveAnalysisQueryResponse? comprehensiveAnalysisResult = null,
        FinancialStatementAnalysisResponse? financialStatementAnalysisResult = null,
        FinancialStatementTableResult? financialStatementTableResult = null,
        ProductRevenueMixResponse? productRevenueMixResult = null,
        MonthlyActivityTrendResponse? monthlyActivityTrendResult = null,
        MonthlySalesQualityRankingResponse? monthlySalesQualityRankingResult = null,
        MonthlyProductComparisonResponse? monthlyProductComparisonResult = null)
    {
        if (clarificationRequired && clarificationMessage is not null)
            return clarificationMessage;

        if (monthlyActivityTrendResult is not null)
            return BuildMonthlyActivityTrendContent(monthlyActivityTrendResult);

        if (monthlySalesQualityRankingResult is not null)
            return BuildMonthlySalesQualityRankingContent(monthlySalesQualityRankingResult);

        if (monthlyProductComparisonResult is not null)
            return BuildMonthlyProductComparisonContent(monthlyProductComparisonResult);

        if (financialStatementAnalysisResult?.RenderedAnswer is { Length: > 0 } rendered)
            return rendered;

        if (financialStatementTableResult?.RenderedAnswer is { Length: > 0 } renderedTable)
            return renderedTable;

        if (lookupTable is not null)
            return symbolLookupProseBuilder.Build(lookupTable);

        if (explainableAnswer?.ExplanationText is not null)
            return explainableAnswer.ExplanationText;

        if (productRevenueMixResult is not null)
            return BuildProductRevenueMixContent(productRevenueMixResult);

        if (table is not null)
            return plan?.Language?.StartsWith("fa", StringComparison.OrdinalIgnoreCase) == true
                ? $"اسکنر برای {plan!.Conditions.Count} شرط، {table.Rows.Count} نماد منطبق پیدا کرد."
                : $"Scanner found {table.Rows.Count} matching symbol(s) for {plan!.Conditions.Count} condition(s).";

        if (plan is not null)
            return plan.Language?.StartsWith("fa", StringComparison.OrdinalIgnoreCase) == true
                ? $"برنامه اسکن با {plan.Conditions.Count} شرط ایجاد شد."
                : $"Scanner plan created with {plan.Conditions.Count} condition(s).";

        if (comprehensiveAnalysisResult is not null)
            return comprehensiveAnalysisResult.HasResults
                ? $"{comprehensiveAnalysisResult.Items.Count} تحلیل جامع یافت شد."
                : "تحلیل جامعی برای معیارهای درخواستی یافت نشد.";

        return textAnswer ?? "I can help you screen stocks. Please describe your criteria.";
    }

    private static string BuildMonthlyProductComparisonContent(MonthlyProductComparisonResponse result)
    {
        if (result.BlockingReason is not null)
            return result.ClarificationMessage ?? "Monthly product comparison is unavailable.";

        var totals = result.Totals;
        var lines = new List<string> { $"Monthly product comparison for {result.CompanyText} ({result.CurrentPeriod} vs {result.ComparisonPeriod})" };
        lines.Add($"Sales: {totals?.Current.ToString("0.##") ?? "n/a"} vs {totals?.Comparison.ToString("0.##") ?? "n/a"} ({totals?.ChangePercent?.ToString("0.##") ?? "n/a"}%)");
        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildMonthlyActivityTrendContent(MonthlyActivityTrendResponse result)
    {
        var sb = new System.Text.StringBuilder();
        var companyLabel = result.CompanyName is not null
            ? $"{result.CompanyName} ({result.CompanySymbol})"
            : result.CompanySymbol;

        sb.AppendLine($"### روند فروش ماهانه - {companyLabel}");
        sb.AppendLine($"آخرین دوره گزارش: {result.LatestReportYear}/{result.LatestReportMonth:D2} | واحد: {result.UnitLabelFa}");
        sb.AppendLine();

        if (result.LatestMonthlySalesAmount.HasValue)
            sb.AppendLine($"**خلاصه آخرین ماه:** فروش {FormatTrendAmount(result.LatestMonthlySalesAmount.Value)} {result.UnitLabelFa}");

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

        sb.AppendLine();
        sb.AppendLine($"*منبع: {ProviderSources.GetDisplayName(result.SourceProviderName)} | محاسبه: {ShamsiMonthCalculator.FormatJalaliDate(result.CalculatedAtUtc)}*");

        return sb.ToString().TrimEnd();
    }

    private static string FormatTrendAmount(decimal value) =>
        value.ToString("#,##0.###");

    private static string BuildMonthlySalesQualityRankingContent(MonthlySalesQualityRankingResponse result)
    {
        var sb = new System.Text.StringBuilder();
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
            sb.AppendLine($"| {item.Rank} | {item.Symbol} | {item.CompanyName ?? "—"} | {item.IndustryTitle ?? "—"} | {item.QualityScore:F1} | {item.QualityLabel} | {mainDriver} | {item.ConfidenceScore:F0} | ");
        }
        return sb.ToString().TrimEnd();
    }

    private static string BuildProductRevenueMixContent(ProductRevenueMixResponse result)
    {
        var sb = new System.Text.StringBuilder();
        var companyLabel = result.CompanyName is not null
            ? $"{result.CompanyName} ({result.CompanySymbol})"
            : result.CompanySymbol;
        sb.AppendLine($"### ترکیب درآمد محصولات — {companyLabel}");
        sb.AppendLine($"دوره: {result.ReportYear}/{result.ReportMonth:D2}");
        sb.AppendLine();
        sb.AppendLine("| ردیف | محصول | فروش (تومان) | سهم (٪) | غالب |");
        sb.AppendLine("|------|-------|------------|---------|------|");
        foreach (var p in result.Products)
        {
            var dominant = p.IsDominantProduct ? "✓" : "";
            sb.AppendLine($"| {p.Rank} | {p.ProductName} | {ToToman(p.SalesAmount):N0} | {p.RevenueSharePercentage:F1}٪ | {dominant} |");
        }
        return sb.ToString().TrimEnd();
    }

    // Persisted product sales are in million rials; display them as tomans.
    private static decimal ToToman(decimal millionRial) => millionRial * 100_000m;
}
