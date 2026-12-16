namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Which financial data provider answers Chat questions (Feature 148).</summary>
public enum FinancialDataChatProvider
{
    NoavaranAmin,
    CyclicalWaves
}

public sealed class FinancialDataOptions
{
    public const string SectionName = "FinancialData";

    // C1/C1-M exclusion of legacy and mixed CyclicalWaves-derived DerivedMetrics is permanent and has no setting.
    public FinancialDataChatProvider ChatProvider { get; set; } = FinancialDataChatProvider.NoavaranAmin;

    /// <summary>
    /// Feature 159: capability route code → provider name, for routes in <see cref="ChatCapabilitySourceMap.OverridableRoutes"/>
    /// only. Empty values mean "not overridden". Validated by <see cref="ChatCapabilitySourceMap"/>.
    /// </summary>
    public Dictionary<string, string?> CapabilitySources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public enum ChatCapabilityAvailabilityStatus
{
    Available,
    Retired,
    UnavailableForProvider
}

public sealed record ChatCapabilityAvailabilityOutcome(
    ChatCapabilityAvailabilityStatus Status,
    string? ReasonCode,
    string? PersianMessage,
    string? EnglishMessage)
{
    public bool IsAvailable => Status == ChatCapabilityAvailabilityStatus.Available;

    public static ChatCapabilityAvailabilityOutcome Available { get; } =
        new(ChatCapabilityAvailabilityStatus.Available, null, null, null);
}

public interface IChatCapabilityAvailability
{
    /// <summary>The base provider mode (<c>FinancialData:ChatProvider</c>).</summary>
    FinancialDataChatProvider Provider { get; }

    /// <summary>The provider that answers <paramref name="executionRoute"/>: its override, otherwise <see cref="Provider"/>.</summary>
    FinancialDataChatProvider SourceFor(string executionRoute);

    /// <param name="executionRoute">A <see cref="CapabilityExecutionRoutes"/> code.</param>
    ChatCapabilityAvailabilityOutcome Evaluate(string executionRoute);

    ChatCapabilityAvailabilityOutcome EvaluateForV2(string executionRoute, string capabilityCode) => Evaluate(executionRoute);

    /// <summary>
    /// Feature 199 change "index gauges": «تحلیل تکنیکال شاخص کل» answers with the index card. Needs the overview on too
    /// (<c>TechnicalAnalysis:IndexOverviewEnabled</c>, off by default).
    /// </summary>
    bool TechnicalIndexOverviewEnabled => false;
}

/// <summary>
/// The single owner of which Chat capabilities each provider mode may answer (design §10.1).
/// There is no fallback between providers: an unavailable capability gets an explicit answer.
/// </summary>
public sealed class ChatCapabilityAvailability(FinancialDataChatProvider provider, ChatCapabilitySourceMap sources,
    bool cyclicalWavesV2RelativeValuationEnabled = false, bool valuationGaugeCardsEnabled = false,
    bool optionAnswersEnabled = false, bool optionContractAnalysisEnabled = false, bool optionVolatilityEnabled = false,
    bool optionScenarioEnabled = false, bool optionScreenEnabled = false, bool productionSalesTrendEnabled = false,
    bool fundPortfolioEnabled = false, bool fundHoldersEnabled = false, bool majorShareholdersEnabled = false,
    bool greenValueFundBuyersEnabled = false, bool greenValueMajorHolderBuyersEnabled = false,
    bool fundCategoryListEnabled = false, bool optionUnderlyingsEnabled = false,
    bool optionHedgeEnabled = false, bool greenValuationRankingEnabled = false, bool optionSelectionEnabled = false,
    bool imeSalesPreviewEnabled = false, bool technicalOverviewEnabled = false, bool technicalScreenEnabled = false, bool technicalRadarEnabled = false,
    bool imeProductPriceEnabled = false, bool technicalIndexOverviewEnabled = false)
    : IChatCapabilityAvailability
{
    public bool TechnicalIndexOverviewEnabled => technicalOverviewEnabled && technicalIndexOverviewEnabled;

    public ChatCapabilityAvailability(FinancialDataChatProvider provider)
        : this(provider, ChatCapabilitySourceMap.Empty)
    {
    }

    public const string RetiredReasonCode = "capability_retired";
    public const string UnavailableForProviderReasonCode = "capability_unavailable_for_provider";
    public const string ComprehensiveAnalysisUnavailableReasonCode = "comprehensive_analysis_unavailable";
    public const string PeerComparisonCapabilityCode = "symbol_vs_industry_relative_valuation";
    public const string ValuationGaugesUnavailableReasonCode = "valuation_gauges_unavailable";
    public const string ValuationGaugesUnavailableMessageFa = "گیج‌های ارزش‌گذاری در منبع دادهٔ فعال در دسترس نیست.";
    public const string ValuationGaugesUnavailableMessageEn = "Valuation gauges are not available from the active data source.";
    public const string OptionComparisonUnavailableReasonCode = "option_comparison_unavailable";
    public const string OptionComparisonUnavailableMessageFa = "پاسخ‌های اختیار معامله در حال حاضر فعال نیست.";
    public const string OptionComparisonUnavailableMessageEn = "Option answers are not enabled.";
    public const string OptionAnalyticsUnavailableReasonCode = "option_analytics_unavailable";
    public const string OptionAnalyticsUnavailableMessageFa = "تحلیل قرارداد و نوسان اختیار معامله در حال حاضر فعال نیست.";
    public const string OptionAnalyticsUnavailableMessageEn = "Option analytics are not enabled.";

    public const string ProductionSalesTrendUnavailableReasonCode = "production_sales_trend_unavailable";
    public const string ProductionSalesTrendUnavailableMessageFa = "نمودار مقدار تولید و فروش ماهانه در حال حاضر فعال نیست.";
    public const string ProductionSalesTrendUnavailableMessageEn = "The monthly production and sales quantity chart is not enabled.";

    public const string FundPortfolioUnavailableReasonCode = "fund_portfolio_unavailable";
    public const string FundPortfolioUnavailableMessageFa = "پرتفوی ماهانهٔ صندوق‌ها در حال حاضر فعال نیست.";
    public const string FundPortfolioUnavailableMessageEn = "Monthly fund portfolios are not enabled.";

    public const string GreenValueBuyersUnavailableReasonCode = "green_value_buyers_unavailable";
    public const string GreenValueBuyersUnavailableMessageFa = "پاسخ خریداران سهام سه‌سبز در حال حاضر فعال نیست.";
    public const string GreenValueBuyersUnavailableMessageEn = "Answers about buyers of all-green shares are not enabled.";
    public const string ImeSalesPreviewUnavailableReasonCode = "ime_sales_preview_unavailable";
    public const string ImeSalesPreviewUnavailableMessageFa = "پیش‌نمایش فروش از بورس کالا در حال حاضر فعال نیست.";
    public const string ImeSalesPreviewUnavailableMessageEn = "The commodity exchange sales preview is not enabled.";
    public const string ImeProductPriceUnavailableReasonCode = "ime_product_price_unavailable";
    public const string ImeProductPriceUnavailableMessageFa = "روند قیمت محصولات در بورس کالا در حال حاضر فعال نیست.";
    public const string ImeProductPriceUnavailableMessageEn = "Commodity exchange product prices are not enabled.";
    public const string TechnicalOverviewUnavailableReasonCode = "technical_overview_unavailable";
    public const string TechnicalOverviewUnavailableMessageFa = "خلاصهٔ تکنیکال نمادها در حال حاضر فعال نیست.";
    public const string TechnicalOverviewUnavailableMessageEn = "The technical overview is not enabled.";
    public const string TechnicalScreenUnavailableReasonCode = "technical_screen_unavailable";
    public const string TechnicalScreenUnavailableMessageFa = "فیلتر تکنیکال بازار در حال حاضر فعال نیست.";
    public const string TechnicalScreenUnavailableMessageEn = "The technical screen is not enabled.";
    public const string TechnicalRadarUnavailableReasonCode = "technical_radar_unavailable";
    public const string TechnicalRadarUnavailableMessageFa = "رادار تکنیکال بازار در حال حاضر فعال نیست.";
    public const string TechnicalRadarUnavailableMessageEn = "The technical market radar is not enabled.";

    public const string GreenValuationRankingUnavailableReasonCode = "green_valuation_ranking_unavailable";
    public const string GreenValuationRankingUnavailableMessageFa = "فهرست سهام سه‌سبز در حال حاضر فعال نیست.";
    public const string GreenValuationRankingUnavailableMessageEn = "The list of all-green shares is not enabled.";
    public const string FundCategoryListUnavailableReasonCode = "fund_category_list_unavailable";
    public const string FundCategoryListUnavailableMessageFa = "فهرست صندوق‌ها بر اساس دسته در حال حاضر فعال نیست.";
    public const string FundCategoryListUnavailableMessageEn = "Fund lists by category are not enabled.";
    public const string FundHoldersUnavailableReasonCode = "fund_holders_unavailable";
    public const string FundHoldersUnavailableMessageFa = "پاسخ صندوق‌های دارندهٔ یک سهم در حال حاضر فعال نیست.";
    public const string FundHoldersUnavailableMessageEn = "Answers about the funds holding a share are not enabled.";

    public const string MajorShareholdersUnavailableReasonCode = "major_shareholders_unavailable";
    public const string MajorShareholdersUnavailableMessageFa = "پاسخ سهامداران عمده در حال حاضر فعال نیست.";
    public const string MajorShareholdersUnavailableMessageEn = "Answers about major shareholders are not enabled.";

    public const string RetiredMessageFa = "این قابلیت به‌دلیل توقف منبع دادهٔ قبلی غیرفعال شده است.";
    public const string UnavailableForProviderMessageFa = "این پرسش با دادهٔ منبع فعال (CyclicalWaves) قابل پاسخ نیست.";
    public const string ComprehensiveAnalysisUnavailableMessageFa = "تحلیل جامع در منبع دادهٔ فعال در دسترس نیست.";

    public const string RetiredMessageEn = "This capability was disabled because its former data source was retired.";
    public const string UnavailableForProviderMessageEn = "This question cannot be answered from the active data source (CyclicalWaves).";
    public const string ComprehensiveAnalysisUnavailableMessageEn = "Comprehensive analysis is not available from the active data source.";

    /// <summary>Legacy-only capabilities retired in both modes (Features 115 and 125).</summary>
    public static readonly IReadOnlySet<string> RetiredRoutes = new HashSet<string>(StringComparer.Ordinal)
    {
        CapabilityExecutionRoutes.PsGaugeVisualization,
        CapabilityExecutionRoutes.IndustryRelativeValuation
    };

    /// <summary>Routes answered from the CyclicalWaves v2 tables in CyclicalWaves mode.</summary>
    public static readonly IReadOnlySet<string> CyclicalWavesSupportedRoutes = new HashSet<string>(StringComparer.Ordinal)
    {
        CapabilityExecutionRoutes.SymbolLookup,
        CapabilityExecutionRoutes.FinancialStatementTable,
        CapabilityExecutionRoutes.ComprehensiveAnalysis,
        CapabilityExecutionRoutes.Scanner,
        CapabilityExecutionRoutes.SymbolSnapshot,
        // Feature 212: the comparison reads what the symbol-only card reads.
        CapabilityExecutionRoutes.SymbolComparison,
        CapabilityExecutionRoutes.AssistantHelp
    };

    private static readonly ChatCapabilityAvailabilityOutcome Retired = new(
        ChatCapabilityAvailabilityStatus.Retired,
        RetiredReasonCode,
        RetiredMessageFa,
        RetiredMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome UnavailableForCyclicalWaves = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        UnavailableForProviderReasonCode,
        UnavailableForProviderMessageFa,
        UnavailableForProviderMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome ValuationGaugesUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        ValuationGaugesUnavailableReasonCode,
        ValuationGaugesUnavailableMessageFa,
        ValuationGaugesUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome OptionComparisonUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        OptionComparisonUnavailableReasonCode,
        OptionComparisonUnavailableMessageFa,
        OptionComparisonUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome OptionAnalyticsUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        OptionAnalyticsUnavailableReasonCode,
        OptionAnalyticsUnavailableMessageFa,
        OptionAnalyticsUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome ProductionSalesTrendUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        ProductionSalesTrendUnavailableReasonCode,
        ProductionSalesTrendUnavailableMessageFa,
        ProductionSalesTrendUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome FundPortfolioUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        FundPortfolioUnavailableReasonCode,
        FundPortfolioUnavailableMessageFa,
        FundPortfolioUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome FundHoldersUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        FundHoldersUnavailableReasonCode,
        FundHoldersUnavailableMessageFa,
        FundHoldersUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome FundCategoryListUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        FundCategoryListUnavailableReasonCode,
        FundCategoryListUnavailableMessageFa,
        FundCategoryListUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome ImeProductPriceUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        ImeProductPriceUnavailableReasonCode,
        ImeProductPriceUnavailableMessageFa,
        ImeProductPriceUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome ImeSalesPreviewUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        ImeSalesPreviewUnavailableReasonCode,
        ImeSalesPreviewUnavailableMessageFa,
        ImeSalesPreviewUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome TechnicalRadarUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        TechnicalRadarUnavailableReasonCode,
        TechnicalRadarUnavailableMessageFa,
        TechnicalRadarUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome TechnicalScreenUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        TechnicalScreenUnavailableReasonCode,
        TechnicalScreenUnavailableMessageFa,
        TechnicalScreenUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome TechnicalOverviewUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        TechnicalOverviewUnavailableReasonCode,
        TechnicalOverviewUnavailableMessageFa,
        TechnicalOverviewUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome GreenValuationRankingUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        GreenValuationRankingUnavailableReasonCode,
        GreenValuationRankingUnavailableMessageFa,
        GreenValuationRankingUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome GreenValueBuyersUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        GreenValueBuyersUnavailableReasonCode,
        GreenValueBuyersUnavailableMessageFa,
        GreenValueBuyersUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome MajorShareholdersUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        MajorShareholdersUnavailableReasonCode,
        MajorShareholdersUnavailableMessageFa,
        MajorShareholdersUnavailableMessageEn);

    private static readonly ChatCapabilityAvailabilityOutcome ComprehensiveAnalysisUnavailable = new(
        ChatCapabilityAvailabilityStatus.UnavailableForProvider,
        ComprehensiveAnalysisUnavailableReasonCode,
        ComprehensiveAnalysisUnavailableMessageFa,
        ComprehensiveAnalysisUnavailableMessageEn);

    public FinancialDataChatProvider Provider { get; } = provider;

    public FinancialDataChatProvider SourceFor(string executionRoute) =>
        sources.TryGetSource(executionRoute, out var source) ? source : Provider;

    public ChatCapabilityAvailabilityOutcome Evaluate(string executionRoute)
    {
        if (RetiredRoutes.Contains(executionRoute))
        {
            return Retired;
        }

        // Standalone valuation gauge cards: behind ValuationGaugeCards:Enabled, and only where the effective source
        // is CyclicalWaves (base CyclicalWaves mode, or NoavaranAmin with the route mapped to CyclicalWaves).
        if (executionRoute == CapabilityExecutionRoutes.ValuationGauges)
        {
            return valuationGaugeCardsEnabled && SourceFor(executionRoute) == FinancialDataChatProvider.CyclicalWaves
                ? ChatCapabilityAvailabilityOutcome.Available
                : ValuationGaugesUnavailable;
        }

        // Feature 168: option answers read stored TSETMC option data, whatever the chat provider; behind OptionAnswers:Enabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionComparison)
            return optionAnswersEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionComparisonUnavailable;

        // Feature 170: option analytics read the same stored data; each behind its own OptionAnalytics switch.
        if (executionRoute == CapabilityExecutionRoutes.OptionContractAnalysis)
            return optionContractAnalysisEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        if (executionRoute == CapabilityExecutionRoutes.OptionVolatility)
            return optionVolatilityEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        // Feature 171: option scenarios, behind OptionAnalytics:ScenarioEnabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionScenario)
            return optionScenarioEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        // Feature 172: option screens, behind OptionAnalytics:ScreenEnabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionScreen)
            return optionScreenEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        // Feature 188 part A: the underlyings list, behind OptionAnswers:UnderlyingsListEnabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionUnderlyings)
            return optionUnderlyingsEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        // Feature 188 part B: the hedge optimizer, behind OptionAnalytics:HedgeEnabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionHedge)
            return optionHedgeEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;
        // Feature 196 S2: contract selection, behind OptionAnswers:SelectionEnabled.
        if (executionRoute == CapabilityExecutionRoutes.OptionSelection)
            return optionSelectionEnabled ? ChatCapabilityAvailabilityOutcome.Available : OptionAnalyticsUnavailable;

        // Change 077 «production-sales-quantity-chart»: behind ProductionSalesTrend:Enabled, from Noavaran reports only.
        if (executionRoute == CapabilityExecutionRoutes.ProductionSalesTrend)
            return productionSalesTrendEnabled && SourceFor(executionRoute) == FinancialDataChatProvider.NoavaranAmin
                ? ChatCapabilityAvailabilityOutcome.Available
                : ProductionSalesTrendUnavailable;

        // Feature 179: the fund card reads the stored monthly disclosures, whatever the chat provider; behind
        // FundPortfolioAnswers:Enabled.
        if (executionRoute == CapabilityExecutionRoutes.FundPortfolio)
            return fundPortfolioEnabled ? ChatCapabilityAvailabilityOutcome.Available : FundPortfolioUnavailable;

        // Feature 180: the fund holders answer reads the same disclosures; behind FundHoldersAnswers:Enabled.
        if (executionRoute == CapabilityExecutionRoutes.FundHolders)
            return fundHoldersEnabled ? ChatCapabilityAvailabilityOutcome.Available : FundHoldersUnavailable;

        // Feature 182: the major shareholders answer reads the stored TSETMC lists, whatever the chat provider; behind
        // MajorShareholdersAnswers:Enabled.
        // Change 182 «holder-holdings» (OQ-361): the reverse question reads the same lists, behind the same switch.
        if (executionRoute is CapabilityExecutionRoutes.MajorShareholders or CapabilityExecutionRoutes.ShareholderHoldings)
            return majorShareholdersEnabled ? ChatCapabilityAvailabilityOutcome.Available : MajorShareholdersUnavailable;

        // Feature 184: buyers of all-green shares read the stored gauges, prices and fund reports, whatever the chat
        // provider; behind GreenValueBuyers:FundsEnabled.
        if (executionRoute == CapabilityExecutionRoutes.GreenValueFundBuyers)
            return greenValueFundBuyersEnabled ? ChatCapabilityAvailabilityOutcome.Available : GreenValueBuyersUnavailable;
        // Slice 2: the same for major shareholders; behind GreenValueBuyers:MajorHoldersEnabled.
        if (executionRoute == CapabilityExecutionRoutes.GreenValueMajorHolderBuyers)
            return greenValueMajorHolderBuyersEnabled ? ChatCapabilityAvailabilityOutcome.Available : GreenValueBuyersUnavailable;

        // Feature 190: the ranking reads the stored gauges and prices only; behind GreenValuationRanking:Enabled.
        // Feature 205 Slice C: reads the stored IME aggregate only; behind ImeSalesPreview:Enabled. Off, the matcher
        // never routes here, so the question keeps its current route (AC-10).
        // Feature 208 Slice B: reads stored IME trades only; behind ImeProductPrice:Enabled (AC-6).
        if (executionRoute == CapabilityExecutionRoutes.ImeProductPrice)
            return imeProductPriceEnabled ? ChatCapabilityAvailabilityOutcome.Available : ImeProductPriceUnavailable;

        if (executionRoute == CapabilityExecutionRoutes.ImeSalesPreview)
            return imeSalesPreviewEnabled ? ChatCapabilityAvailabilityOutcome.Available : ImeSalesPreviewUnavailable;

        // Feature 199 phase 1 D4: reads stored snapshots only; behind TechnicalAnalysis:OverviewEnabled (OQ-479). Off, the
        // gate never routes here, so «تحلیل تکنیکال X» keeps today's route.
        if (executionRoute == CapabilityExecutionRoutes.TechnicalOverview)
            return technicalOverviewEnabled ? ChatCapabilityAvailabilityOutcome.Available : TechnicalOverviewUnavailable;

        // Feature 199 phase 1 G2: technical screen lists from stored snapshots; behind TechnicalAnalysis:ScreenerEnabled.
        if (executionRoute == CapabilityExecutionRoutes.TechnicalScreen)
            return technicalScreenEnabled ? ChatCapabilityAvailabilityOutcome.Available : TechnicalScreenUnavailable;

        // Feature 199 phase 1 H: radar counts; behind TechnicalAnalysis:RadarEnabled.
        if (executionRoute == CapabilityExecutionRoutes.TechnicalRadar)
            return technicalRadarEnabled ? ChatCapabilityAvailabilityOutcome.Available : TechnicalRadarUnavailable;

        if (executionRoute == CapabilityExecutionRoutes.GreenValuationRanking)
            return greenValuationRankingEnabled ? ChatCapabilityAvailabilityOutcome.Available : GreenValuationRankingUnavailable;

        // Feature 212: the comparison reads what the symbol-only card reads, so it is available exactly when the card is.
        if (executionRoute == CapabilityExecutionRoutes.SymbolComparison)
            return Evaluate(CapabilityExecutionRoutes.SymbolSnapshot);

        // Feature 187: the category list reads the stored classifications and quotes, whatever the chat provider; behind
        // FundCategories:ChatEnabled.
        if (executionRoute == CapabilityExecutionRoutes.FundCategoryList)
            return fundCategoryListEnabled ? ChatCapabilityAvailabilityOutcome.Available : FundCategoryListUnavailable;

        // Feature 159: an overridden capability is judged by its own source's matrix.
        return SourceFor(executionRoute) switch
        {
            // C2: while comprehensive analysis is sourced from NoavaranAmin, neither the legacy nor the v2 analysis tables are read.
            FinancialDataChatProvider.NoavaranAmin when executionRoute == CapabilityExecutionRoutes.ComprehensiveAnalysis =>
                ComprehensiveAnalysisUnavailable,
            FinancialDataChatProvider.NoavaranAmin => ChatCapabilityAvailabilityOutcome.Available,
            FinancialDataChatProvider.CyclicalWaves when CyclicalWavesSupportedRoutes.Contains(executionRoute) =>
                ChatCapabilityAvailabilityOutcome.Available,
            _ => UnavailableForCyclicalWaves
        };
    }

    public ChatCapabilityAvailabilityOutcome EvaluateForV2(string executionRoute, string capabilityCode) =>
        cyclicalWavesV2RelativeValuationEnabled && Provider == FinancialDataChatProvider.NoavaranAmin &&
        executionRoute == CapabilityExecutionRoutes.IndustryRelativeValuation && capabilityCode == PeerComparisonCapabilityCode
            ? ChatCapabilityAvailabilityOutcome.Available
            : Evaluate(executionRoute);

    /// <summary>Maps an availability reason code to its fixed message, or <c>null</c> for other codes.</summary>
    public static string? MessageForReasonCode(string? reasonCode, bool persian) => reasonCode switch
    {
        RetiredReasonCode => persian ? RetiredMessageFa : RetiredMessageEn,
        ValuationGaugesUnavailableReasonCode => persian ? ValuationGaugesUnavailableMessageFa : ValuationGaugesUnavailableMessageEn,
        OptionComparisonUnavailableReasonCode => persian ? OptionComparisonUnavailableMessageFa : OptionComparisonUnavailableMessageEn,
        OptionAnalyticsUnavailableReasonCode => persian ? OptionAnalyticsUnavailableMessageFa : OptionAnalyticsUnavailableMessageEn,
        ProductionSalesTrendUnavailableReasonCode => persian ? ProductionSalesTrendUnavailableMessageFa : ProductionSalesTrendUnavailableMessageEn,
        FundPortfolioUnavailableReasonCode => persian ? FundPortfolioUnavailableMessageFa : FundPortfolioUnavailableMessageEn,
        FundHoldersUnavailableReasonCode => persian ? FundHoldersUnavailableMessageFa : FundHoldersUnavailableMessageEn,
        FundCategoryListUnavailableReasonCode => persian ? FundCategoryListUnavailableMessageFa : FundCategoryListUnavailableMessageEn,
        ImeSalesPreviewUnavailableReasonCode => persian ? ImeSalesPreviewUnavailableMessageFa : ImeSalesPreviewUnavailableMessageEn,
        ImeProductPriceUnavailableReasonCode => persian ? ImeProductPriceUnavailableMessageFa : ImeProductPriceUnavailableMessageEn,
        TechnicalOverviewUnavailableReasonCode => persian ? TechnicalOverviewUnavailableMessageFa : TechnicalOverviewUnavailableMessageEn,
        TechnicalScreenUnavailableReasonCode => persian ? TechnicalScreenUnavailableMessageFa : TechnicalScreenUnavailableMessageEn,
        TechnicalRadarUnavailableReasonCode => persian ? TechnicalRadarUnavailableMessageFa : TechnicalRadarUnavailableMessageEn,
        GreenValuationRankingUnavailableReasonCode => persian ? GreenValuationRankingUnavailableMessageFa : GreenValuationRankingUnavailableMessageEn,
        GreenValueBuyersUnavailableReasonCode => persian ? GreenValueBuyersUnavailableMessageFa : GreenValueBuyersUnavailableMessageEn,
        MajorShareholdersUnavailableReasonCode => persian ? MajorShareholdersUnavailableMessageFa : MajorShareholdersUnavailableMessageEn,
        UnavailableForProviderReasonCode => persian ? UnavailableForProviderMessageFa : UnavailableForProviderMessageEn,
        ComprehensiveAnalysisUnavailableReasonCode => persian
            ? ComprehensiveAnalysisUnavailableMessageFa
            : ComprehensiveAnalysisUnavailableMessageEn,
        UnavailableTopicCatalog.TechnicalAnalysisReasonCode => persian ? TechnicalAnalysisUnavailableMessageFa : TechnicalAnalysisUnavailableMessageEn,
        UnavailableTopicCatalog.ValuationReasonCode => persian ? ValuationUnavailableMessageFa : ValuationUnavailableMessageEn,
        UnavailableTopicCatalog.InvestmentAdviceReasonCode => persian ? InvestmentAdviceUnavailableMessageFa : InvestmentAdviceUnavailableMessageEn,
        _ => null
    };

    // Feature 150 change «unavailable-capability-refusals-and-answer-correctness»: copy approved by the owner (OQ-066, OQ-067).
    public const string TechnicalAnalysisUnavailableMessageFa =
        "تحلیل تکنیکال هنوز در دستیار فعال نشده است. می‌توانم روند فروش ماهانه یا گزارش فصلی همین نماد را نشان بدهم.";
    public const string ValuationUnavailableMessageFa =
        "قیمت تعادلی و ارزش ذاتی هنوز در دستیار محاسبه نمی‌شوند. می‌توانم آخرین قیمت، روند فروش ماهانه یا گزارش فصلی همین نماد را نشان بدهم.";
    public const string InvestmentAdviceUnavailableMessageFa =
        "توصیهٔ خرید یا فروش ارائه نمی‌کنم. می‌توانم آخرین قیمت، روند فروش ماهانه یا گزارش فصلی همین نماد را نشان بدهم تا خودتان تصمیم بگیرید.";
    public const string TechnicalAnalysisUnavailableMessageEn =
        "Technical analysis is not available in the assistant yet. I can show this symbol's monthly sales trend or quarterly report.";
    public const string ValuationUnavailableMessageEn =
        "Equilibrium price and intrinsic value are not calculated by the assistant yet. I can show this symbol's latest price, monthly sales trend, or quarterly report.";
    public const string InvestmentAdviceUnavailableMessageEn =
        "I do not give buy or sell advice. I can show this symbol's latest price, monthly sales trend, or quarterly report so you can decide.";
}
