using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.CyclicalWavesV2;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWaves;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWavesV2;
using FinancialCopilot.Infrastructure.Financial.Insights;
using FinancialCopilot.Infrastructure.Financial.Providers.CyclicalWaves;
using FinancialCopilot.Infrastructure.Financial.Providers.CyclicalWavesV2;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure;

/// <summary>
/// Feature 148 composition: the CyclicalWaves v2 provider, the legacy retirement guard, and the Chat
/// provider selection. Called last by <see cref="ServiceCollectionExtensions.AddFinancialCopilotInfrastructure"/>
/// so the CyclicalWaves-mode registrations replace the NoavaranAmin defaults.
/// </summary>
public static class CyclicalWavesV2ServiceCollectionExtensions
{
    /// <summary>Typed-client names of every legacy CyclicalWaves (back1.cyclicalwaves.com) HTTP client.</summary>
    public static readonly IReadOnlyList<string> LegacyCyclicalWavesClientNames =
    [
        nameof(CyclicalWavesDataProviderClient),
        nameof(CyclicalWavesDataAcquisitionClient),
        nameof(ComprehensiveAnalysisBlogClient)
    ];

    public static IServiceCollection AddCyclicalWavesV2AndProviderSelection(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var financialData = configuration.GetSection(FinancialDataOptions.SectionName).Get<FinancialDataOptions>()
                            ?? new FinancialDataOptions();
        services.AddOptions<FinancialDataOptions>()
            .BindConfiguration(FinancialDataOptions.SectionName)
            .Validate(options => Enum.IsDefined(options.ChatProvider), "FinancialData:ChatProvider must be NoavaranAmin or CyclicalWaves.")
            .ValidateOnStart();
        // Feature 159: an invalid capability source map fails composition, so the host never starts with it.
        var capabilitySources = ChatCapabilitySourceMap.Create(financialData);
        var relativeValuationEnabled = configuration.GetValue<bool>(
            $"{IndustryRelativeValuationOptions.SectionName}:CyclicalWavesV2Enabled");
        // Feature 159 change «standalone-valuation-gauge-cards»: off by default; read-only over Feature 148 snapshots.
        services.AddOptions<ValuationGaugeCardsOptions>()
            .BindConfiguration(ValuationGaugeCardsOptions.SectionName)
            .Validate(options => options.IsValid(out _), "ValuationGaugeCards settings are invalid: MaxFetchAgeHours 1-720, ReadTimeoutMilliseconds and QuoteTimeoutMilliseconds 100-30000, PercentageDecimals 0-3; ForwardEstimate: 0 < MinGrowthFactor < MaxGrowthFactor <= 20, MaxMonthlyReportAgeDays 1-365, ReadTimeoutMilliseconds 100-30000, no empty ExcludedIndustryExternalIds.")
            .ValidateOnStart();
        var valuationGaugeCardsEnabled = configuration.GetValue<bool>($"{ValuationGaugeCardsOptions.SectionName}:Enabled");
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ValuationGaugeCardsOptions>>().Value);
        services.AddScoped<IValuationGaugeSnapshotReader, ValuationGaugeSnapshotReader>();
        services.AddScoped<IValuationGaugeQuoteReader, ValuationGaugeQuoteReader>();
        services.AddSingleton<IValuationGaugeObserver, ValuationGaugeTelemetry>();
        // Change «valuation-gauge-forward-ratio»: the estimator input reader exists only when the estimate is enabled;
        // the use case takes it as an optional dependency, so the flag-off path is today's.
        if (configuration.GetValue<bool>($"{ValuationGaugeCardsOptions.SectionName}:ForwardEstimate:Enabled"))
            services.AddScoped<IForwardRatioInputsReader, ForwardRatioInputsReader>();
        services.AddScoped<IValuationGaugeCardsUseCase, ValuationGaugeCardsUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, ValuationGaugeCapabilityExecutor>();
        // Feature 168: option comparison answers; off by default, read-only over Feature 167 data.
        services.AddOptions<FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions.SectionName)
            .Validate(options => options.IsValid(out _), "OptionAnswers settings are invalid: fee rates 0-0.05, AnnualizationFloorDays 0-365, MaxExpiries 1-12, RiskFreeAnnualRate 0-5, VolatilityWindowDays 20-500, TradingDaysPerYear 200-366, GuideUrl empty or absolute https (no query or fragment, at most 200 characters), RefreshMinimumGapSeconds 5-300.")
            .ValidateOnStart();
        var optionAnswersEnabled = configuration.GetValue<bool>(
            $"{FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions.SectionName}:Enabled");
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions>>().Value);
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IOptionMarketSnapshotReader>(provider =>
            (FinancialCopilot.Infrastructure.Financial.Options.EfCoreOptionChainReader)provider
                .GetRequiredService<FinancialCopilot.Application.FinancialData.Options.IOptionChainReader>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IOptionComparisonUseCase,
            FinancialCopilot.Application.FinancialData.Options.OptionComparisonUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionComparisonCapabilityExecutor>();
        // Change 168 «option-answer-refresh»: a saved option answer computed again from stored data; never charged.
        services.AddScoped<FinancialCopilot.Application.AI.OptionAnswerRefresh.IOptionAnswerRefreshUseCase,
            FinancialCopilot.Application.AI.OptionAnswerRefresh.OptionAnswerRefreshUseCase>();
        // Feature 170: option contract analytics and underlying volatility; two switches, off by default.
        services.AddOptions<FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<IOptions<FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsOptions>>().Value);
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IInstrumentTradingStateReader,
            FinancialCopilot.Infrastructure.Financial.Options.EfCoreInstrumentTradingStateReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsCalculator>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionContractAnalyticsUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionContractAnalyticsUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionChainAnalyticsUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionChainAnalyticsUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IUnderlyingVolatilityUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.UnderlyingVolatilityUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionContractAnalysisCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionVolatilityCapabilityExecutor>();
        // Feature 171: option scenarios, behind OptionAnalytics:ScenarioEnabled.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionScenarioUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionScenarioUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionScenarioCapabilityExecutor>();
        // Feature 188 part B: the protective put hedge optimizer, behind OptionAnalytics:HedgeEnabled; limits under OptionHedge.
        services.AddOptions<FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOptions.SectionName)
            .Validate(options => options.Validate().Count == 0,
                "OptionHedge settings are invalid: RequestNodeBudget 1-10,000,000, MaxSearchNodes 1-RequestNodeBudget, RequestTimeBudgetMilliseconds 10-10,000, PositionLimitContracts positive when set, SolverServiceUrl absolute http(s) when set, SolverService time budget and margin 100-10,000, Effectiveness thresholds consistent fractions.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<IOptions<FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOptions>>().Value);
        services.AddSingleton<FinancialCopilot.Domain.Financial.Options.Hedging.IHedgeSolver,
            FinancialCopilot.Domain.Financial.Options.Hedging.BranchAndBoundHedgeSolver>();
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Options.Hedging.LocalHedgePlanner>();
        // OQ-412: with OptionHedge:SolverServiceUrl the plan runs in the separate CP-SAT solver service, else in process.
        var hedgeSolverServiceUrl = configuration[$"{FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOptions.SectionName}:SolverServiceUrl"];
        if (string.IsNullOrWhiteSpace(hedgeSolverServiceUrl))
        {
            services.AddSingleton<FinancialCopilot.Application.FinancialData.Options.Hedging.IHedgePlanner>(provider =>
                provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Options.Hedging.LocalHedgePlanner>());
        }
        else
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<FinancialCopilot.Infrastructure.Financial.Options.Hedging.HedgeSolverCircuit>();
            services.AddHttpClient<FinancialCopilot.Application.FinancialData.Options.Hedging.IHedgePlanner,
                    FinancialCopilot.Infrastructure.Financial.Options.Hedging.RemoteHedgePlanner>((provider, client) =>
                {
                    client.BaseAddress = new Uri(provider
                        .GetRequiredService<FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOptions>().SolverServiceUrl!);
                    client.Timeout = Timeout.InfiniteTimeSpan;
                    client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
                })
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Hedging.IProtectivePutHedgeUseCase,
            FinancialCopilot.Application.FinancialData.Options.Hedging.ProtectivePutHedgeUseCase>();
        // Feature 196 S2: option contract selection (switch OptionAnswers:SelectionEnabled); limits and settlement terms under OptionSelection.
        services.AddOptions<FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionOptions.SectionName)
            .Validate(options =>
            {
                try { options.Validated(); return true; }
                catch (ArgumentException) { return false; }
            }, "OptionSelection settings are invalid: see OptionSelectionOptions.Validated (thresholds, retention, settlement term versions).")
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<IOptions<FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionOptions>>().Value);
        // Feature 210: filter answers in pages of ten, read from the answer's stored rows.
        services.AddScoped<FinancialCopilot.Application.AI.Orchestration.ScreenPaging.IScreenResultSnapshotStore,
            FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreScreenResultSnapshotStore>();
        services.AddScoped<FinancialCopilot.Application.AI.Orchestration.ScreenPaging.ScreenResultPaging>();
        // Owner 2026-12-16: one credit per web answer picture.
        services.AddScoped<FinancialCopilot.Application.AI.Orchestration.AnswerPictures.AnswerPictureCharging>();
        // Change «card-v2»: a comparison card's picture costs one credit per symbol, read from the stored answer.
        services.AddScoped<FinancialCopilot.Application.AI.Orchestration.AnswerPictures.IAnswerPictureSourceReader,
            FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreAnswerPictureSourceReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Selection.IOptionSelectionSnapshotStore,
            FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreOptionSelectionSnapshotStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Selection.IOptionSelectionUseCase,
            FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Selection.IOptionSelectionRecalculationUseCase,
            FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionRecalculationUseCase>();
        // Feature 172: the daily option analytics snapshot, its backfill and the stored history behind them.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionDailyAnalyticsStore,
            FinancialCopilot.Infrastructure.Financial.Options.EfCoreOptionDailyAnalyticsStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionAnalyticsHistoryReader,
            FinancialCopilot.Infrastructure.Financial.Options.EfCoreOptionAnalyticsHistoryReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionDailyAnalyticsBackfillUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionDailyAnalyticsBackfillUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionDailyAnalyticsSnapshotUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionDailyAnalyticsSnapshotUseCase>();
        // Feature 172: option screens from the daily snapshot, behind OptionAnalytics:ScreenEnabled.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionScreenerUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionScreenerUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionScreenCapabilityExecutor>();
        // Feature 188 part A: the underlyings with listed options; free, behind OptionAnswers:UnderlyingsListEnabled.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionUnderlyingFactsReader>(provider =>
            (FinancialCopilot.Infrastructure.Financial.Options.EfCoreOptionChainReader)provider
                .GetRequiredService<FinancialCopilot.Application.FinancialData.Options.IOptionChainReader>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.Analytics.IOptionUnderlyingsUseCase,
            FinancialCopilot.Application.FinancialData.Options.Analytics.OptionUnderlyingsUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionUnderlyingsCapabilityExecutor>();
        // Feature 188 part B: the hedge optimizer in chat, behind OptionAnalytics:HedgeEnabled.
        services.AddScoped<IConversationalCapabilityExecutor, OptionHedgeCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, OptionSelectionCapabilityExecutor>();
        // Change 077 «production-sales-quantity-chart»: off by default, read-only over the stored product reports.
        services.AddOptions<FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendOptions.SectionName);
        services.AddScoped<FinancialCopilot.Application.FinancialData.ProductionSales.IProductionSalesQuantityReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.EfCoreProductionSalesQuantityReader>();
        services.AddSingleton<FinancialCopilot.Application.FinancialData.ProductionSales.IProductionSalesTrendObserver,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.ProductionSalesTrendTelemetry>();
        services.AddScoped<IProductionSalesTrendMatcher, ProductionSalesTrendMatcher>();
        services.AddScoped<IConversationalCapabilityExecutor, ProductionSalesTrendCapabilityExecutor>();
        // Feature 179: the monthly fund portfolio card; off by default, read-only over the imported disclosures.
        services.AddScoped<IFundPortfolioMatcher, FundPortfolioMatcher>();
        services.AddScoped<IConversationalCapabilityExecutor, FundPortfolioCapabilityExecutor>();
        // Feature 180: which funds hold one share; off by default, read-only over the imported disclosures.
        services.AddScoped<IFundHoldersMatcher, FundHoldersMatcher>();
        services.AddSingleton<IFundHoldersObserver, FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.FundHoldersTelemetry>();
        services.AddScoped<IConversationalCapabilityExecutor, FundHoldersCapabilityExecutor>();
        // Feature 182: the major shareholders of one share; off by default, read-only over the lists Feature 181 stores.
        services.AddScoped<IMajorShareholdersMatcher, MajorShareholdersMatcher>();
        services.AddSingleton<IMajorShareholdersObserver, FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.MajorShareholdersTelemetry>();
        services.AddScoped<IConversationalCapabilityExecutor, MajorShareholdersCapabilityExecutor>();
        // Change 182 «holder-holdings»: which shares a holder is a major shareholder of; behind the same switch.
        services.AddScoped<IShareholderHoldingsMatcher, ShareholderHoldingsMatcher>();
        services.AddSingleton<IShareholderHoldingsObserver, FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.ShareholderHoldingsTelemetry>();
        services.AddScoped<IConversationalCapabilityExecutor, ShareholderHoldingsCapabilityExecutor>();
        // Feature 184: funds that bought today's all-green shares; behind GreenValueBuyers:FundsEnabled.
        services.AddScoped<IGreenValueBuyersMatcher, GreenValueBuyersMatcher>();
        services.AddSingleton<IGreenValueBuyersObserver, FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.GreenValueBuyersTelemetry>();
        services.AddScoped<IConversationalCapabilityExecutor, GreenValueFundBuyersCapabilityExecutor>();
        // Slice 2: the same for major shareholders; behind GreenValueBuyers:MajorHoldersEnabled.
        services.AddScoped<IConversationalCapabilityExecutor, GreenValueMajorHolderBuyersCapabilityExecutor>();
        // Feature 190: today's all-green shares in order; behind GreenValuationRanking:Enabled (routed by the same matcher).
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValuationRanking.IGetGreenValuationRankingUseCase,
            FinancialCopilot.Application.FinancialData.GreenValuationRanking.GetGreenValuationRankingUseCase>();
        services.AddScoped<IConversationalCapabilityExecutor, GreenValuationRankingCapabilityExecutor>();
        // Feature 205 Slice C: one company's month on the commodity exchange; behind ImeSalesPreview:Enabled (the reader and
        // the query are registered with the IME trades in AddImeTrades).
        services.AddScoped<IImeSalesPreviewMatcher, ImeSalesPreviewMatcher>();
        services.AddScoped<IConversationalCapabilityExecutor, ImeSalesPreviewCapabilityExecutor>();
        // Feature 208 Slice B: a company's product price trend or product list; behind ImeProductPrice:Enabled.
        services.AddScoped<IImeProductPriceMatcher, ImeProductPriceMatcher>();
        services.AddScoped<IConversationalCapabilityExecutor, ImeProductPriceCapabilityExecutor>();
        // Feature 208 «ime-price-follow-ups»: IME product price suggestions after the sales answers' own (switch-gated).
        services.AddScoped<IImeFollowUpProductSource, ImeFollowUpProductSource>();
        services.AddScoped<ImeProductPriceFollowUps>();
        // Feature 199 phase 1 D4: the technical overview card; behind TechnicalAnalysis:OverviewEnabled (routed by the gate).
        services.AddScoped<IConversationalCapabilityExecutor, TechnicalOverviewCapabilityExecutor>();
        // Feature 199 phase 1 G2: technical screen lists; behind TechnicalAnalysis:ScreenerEnabled (routed by the gate).
        services.AddScoped<IConversationalCapabilityExecutor, TechnicalScreenCapabilityExecutor>();
        // Feature 199 phase 1 H: «رادار تکنیکال بازار»; behind TechnicalAnalysis:RadarEnabled (routed by the gate).
        services.AddScoped<IConversationalCapabilityExecutor, TechnicalRadarCapabilityExecutor>();
        // Feature 187: «فهرست صندوق‌های X» from the stored fund categories; behind FundCategories:ChatEnabled.
        services.AddScoped<IFundCategoryMatcher, FundCategoryMatcher>();
        services.AddSingleton<IFundCategoryListObserver, FinancialCopilot.Infrastructure.Financial.FundCatalog.FundCategoryListTelemetry>();
        services.AddScoped<IConversationalCapabilityExecutor, FundCategoryListCapabilityExecutor>();
        var optionAnalyticsSection = FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsOptions.SectionName;
        services.AddSingleton<IChatCapabilityAvailability>(new ChatCapabilityAvailability(
            financialData.ChatProvider, capabilitySources, relativeValuationEnabled, valuationGaugeCardsEnabled,
            optionAnswersEnabled,
            configuration.GetValue<bool>($"{optionAnalyticsSection}:ContractAnalysisEnabled"),
            configuration.GetValue<bool>($"{optionAnalyticsSection}:VolatilityEnabled"),
            configuration.GetValue<bool>($"{optionAnalyticsSection}:ScenarioEnabled"),
            configuration.GetValue<bool>($"{optionAnalyticsSection}:ScreenEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendOptions.SectionName}:Enabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioAnswersOptions.SectionName}:Enabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersAnswersOptions.SectionName}:Enabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersAnswersOptions.SectionName}:Enabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersOptions.SectionName}:FundsEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersOptions.SectionName}:MajorHoldersEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoriesOptions.SectionName}:ChatEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions.SectionName}:UnderlyingsListEnabled"),
            configuration.GetValue<bool>($"{optionAnalyticsSection}:HedgeEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingOptions.SectionName}:Enabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions.SectionName}:SelectionEnabled"),
            configuration.GetValue<bool>(
                $"{FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions.SectionName}:Enabled"),
            // Feature 199 phase 1 (OQ-479): «تحلیل تکنیکال X» answers with the overview card; off by default.
            configuration.GetValue<bool>("TechnicalAnalysis:OverviewEnabled"),
            // Feature 199 phase 1 G2: «سهم‌های با RSI زیر ۳۰» and other fixed technical screens; off by default.
            configuration.GetValue<bool>("TechnicalAnalysis:ScreenerEnabled"),
            // Feature 199 phase 1 H: «رادار تکنیکال بازار» (free counts); off by default.
            configuration.GetValue<bool>("TechnicalAnalysis:RadarEnabled"),
            // Feature 208 Slice B: «روند قیمت گندله کگهر در بورس کالا»; off by default (IME_PRODUCT_PRICE_ENABLED).
            configuration.GetValue<bool>("ImeProductPrice:Enabled"),
            // Feature 199 change "index gauges": «تحلیل تکنیکال شاخص کل»; needs OverviewEnabled too; off by default.
            configuration.GetValue<bool>("TechnicalAnalysis:IndexOverviewEnabled")));
        services.AddScoped<CyclicalWavesV2RelativeValuationInputReader>();
        services.AddOptions<ComprehensiveAnalysisPresentationOptions>()
            .BindConfiguration(ComprehensiveAnalysisPresentationOptions.SectionName)
            .Validate(options => options.IsValid(out _), "ComprehensiveAnalysis settings are invalid: TahlilAppAnalysesUrl must be absolute https, TeaserPercent 1-50, TeaserMaxCharacters 20-1000, TeaserMinimumSourceCharacters 0-2000, MaxAgeDays 1-365.")
            .ValidateOnStart();

        AddLegacyRetirement(services);
        AddProvider(services);
        AddIngestion(services);

        // Chat provider selection: NoavaranAmin registrations stay untouched except C2.
        if (financialData.ChatProvider == FinancialDataChatProvider.CyclicalWaves)
        {
            services.AddScoped<CyclicalWavesV2GaugeQueryService>();
            services.AddScoped<CyclicalWavesV2CanonicalEntityResolver>();
            services.Replace(ServiceDescriptor.Scoped<ICanonicalQueryEntityResolver>(provider =>
                provider.GetRequiredService<CyclicalWavesV2CanonicalEntityResolver>()));
            // Feature 178: in this mode the symbol catalog is built from the CyclicalWaves tickers.
            services.Replace(ServiceDescriptor.Singleton<
                FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters.ISymbolCatalogLoader,
                CyclicalWavesV2SymbolCatalogLoader>());
            services.Replace(ServiceDescriptor.Scoped<ISymbolMetricLookupService, CyclicalWavesV2SymbolMetricLookupService>());
            services.Replace(ServiceDescriptor.Scoped<IQuarterlyFinancialReportsQueryUseCase, CyclicalWavesV2QuarterlyIncomeStatementUseCase>());
            services.Replace(ServiceDescriptor.Scoped<IFinancialStatementTableQueryUseCase, CyclicalWavesV2FinancialStatementTableQueryUseCase>());
            services.Replace(ServiceDescriptor.Scoped<IComprehensiveAnalysisQueryUseCase, CyclicalWavesV2ComprehensiveAnalysisQuery>());
            services.Replace(ServiceDescriptor.Scoped<IScannerExecutionService, CyclicalWavesV2ScannerExecutionService>());
            services.Replace(ServiceDescriptor.Scoped<IPsVisualizationExperienceUseCase, CyclicalWavesV2PsGaugeVisualizationUseCase>());
        }
        else if (capabilitySources.TryGetSource(CapabilityExecutionRoutes.ComprehensiveAnalysis, out var analysisSource) &&
                 analysisSource == FinancialDataChatProvider.CyclicalWaves)
        {
            // Feature 159: comprehensive analysis alone reads the v2 analysis tables; every other NoavaranAmin
            // registration stays untouched.
            services.Replace(ServiceDescriptor.Scoped<IComprehensiveAnalysisQueryUseCase, CyclicalWavesV2ComprehensiveAnalysisQuery>());
        }
        else
        {
            // C2: no comprehensive-analysis table (legacy or v2) is readable from Chat in NoavaranAmin mode.
            services.Replace(ServiceDescriptor.Scoped<IComprehensiveAnalysisQueryUseCase, UnavailableComprehensiveAnalysisQueryUseCase>());
        }

        // The legacy published-analysis detector reads only retired tables; historical insight events stay.
        RemoveImplementation<IInsightDetector, ComprehensiveAnalysisPublishedDetector>(services);
        DecorateWithRecencyWindow(services);
        return services;
    }

    /// <summary>
    /// Change «analysis-recency-window»: whichever analysis use case the provider selection chose, every caller (semantic
    /// executor, agent tools, Telegram, V1) reads it through the recent-window rule.
    /// </summary>
    private static void DecorateWithRecencyWindow(IServiceCollection services)
    {
        var selected = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IComprehensiveAnalysisQueryUseCase));
        if (selected?.ImplementationType is not { } innerType)
            throw new InvalidOperationException("The comprehensive analysis use case must be registered by type before the recency window is applied.");
        // The selected implementation stays registered as itself, so composition stays inspectable.
        services.TryAdd(ServiceDescriptor.Scoped(innerType, innerType));
        services.Replace(ServiceDescriptor.Scoped<IComprehensiveAnalysisQueryUseCase>(provider =>
            new RecentComprehensiveAnalysisQueryUseCase(
                (IComprehensiveAnalysisQueryUseCase)provider.GetRequiredService(innerType),
                provider.GetRequiredService<IOptions<ComprehensiveAnalysisPresentationOptions>>().Value,
                provider.GetService<TimeProvider>() ?? TimeProvider.System)));
    }

    private static void AddLegacyRetirement(IServiceCollection services)
    {
        services.AddOptions<CyclicalWavesLegacyOptions>().BindConfiguration(CyclicalWavesLegacyOptions.SectionName);
        services.TryAddSingleton(TimeProvider.System);
        foreach (var clientName in LegacyCyclicalWavesClientNames)
        {
            // Index 0: the guard runs before the legacy auth handler, so not even the login leaves the process.
            services.AddHttpClient(clientName).ConfigureAdditionalHttpMessageHandlers((handlers, provider) =>
                handlers.Insert(0, new LegacyCyclicalWavesCallBlockingHandler(
                    clientName,
                    provider.GetRequiredService<IOptions<CyclicalWavesLegacyOptions>>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<LegacyCyclicalWavesCallBlockingHandler>>())));
        }
    }

    private static void AddProvider(IServiceCollection services)
    {
        services.AddOptions<CyclicalWavesV2Options>()
            .BindConfiguration(CyclicalWavesV2Options.SectionName)
            .Validate(options => options.IsValid(out _), "CyclicalWavesV2 options are invalid; see CyclicalWavesV2Options for the allowed ranges.")
            .ValidateOnStart();
        services.AddSingleton<CyclicalWavesV2TokenService>();
        services.AddTransient<CyclicalWavesV2AuthHandler>();
        services.AddTransient<CyclicalWavesV2ResilienceHandler>();

        services.AddHttpClient(CyclicalWavesV2TokenService.AuthHttpClientName, (provider, client) =>
            {
                client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<CyclicalWavesV2Options>>().Value.AuthBaseAddress);
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<CyclicalWavesV2ResilienceHandler>();

        services.AddHttpClient<ICyclicalWavesV2Client, CyclicalWavesV2DataClient>((provider, client) =>
            {
                client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<CyclicalWavesV2Options>>().Value.DataBaseAddress);
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.MaxResponseContentBufferSize = 16 * 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<CyclicalWavesV2AuthHandler>()
            .AddHttpMessageHandler<CyclicalWavesV2ResilienceHandler>();

        services.AddHttpClient<ICyclicalWavesV2GaugeClient, CyclicalWavesV2GaugeDataClient>((provider, client) =>
            {
                client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<CyclicalWavesV2Options>>().Value.GaugeBaseUrl);
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<CyclicalWavesV2AuthHandler>()
            .AddHttpMessageHandler<CyclicalWavesV2ResilienceHandler>();
    }

    private static void AddIngestion(IServiceCollection services)
    {
        services.AddScoped<ICyclicalWavesV2Store, EfCoreCyclicalWavesV2Store>();
        services.AddScoped<ICyclicalWavesV2AnalysisStore, EfCoreCyclicalWavesV2AnalysisStore>();
        services.AddScoped<ICyclicalWavesV2GaugeStore, EfCoreCyclicalWavesV2GaugeStore>();
        services.AddScoped<ICyclicalWavesV2SyncRunStore, EfCoreCyclicalWavesV2SyncRunStore>();
        services.AddScoped(provider =>
        {
            var options = provider.GetRequiredService<IOptions<CyclicalWavesV2Options>>().Value;
            return new CyclicalWavesV2SyncSettings(
                options.IncomeStatementLimit,
                options.AnalysisPageSize,
                options.AnalysisIncrementalOverlapDays,
                TimeSpan.FromMilliseconds(options.RequestDelayMilliseconds),
                TimeSpan.FromMinutes(options.LeaseMinutes));
        });
        services.AddScoped<ICyclicalWavesV2SyncCoordinator, CyclicalWavesV2SyncCoordinator>();
        // Change «intraday-gauge-sync-and-codal-trigger»: CodalMirror posts queue a gauge refresh of their symbol.
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<CyclicalWavesV2Options>>().Value;
            return new CodalAnnouncementGaugeRefreshSettings(
                options.IngestionEnabled && options.CodalGaugeRefreshEnabled,
                TimeSpan.FromMinutes(options.CodalGaugeRecheckMinutes));
        });
        services.AddScoped<CodalAnnouncementGaugeRefresh>();
        services.AddSingleton<ICodalAnnouncementGaugeRefreshTrigger, ScopedCodalAnnouncementGaugeRefreshTrigger>();
        services.AddScoped<CyclicalWavesV2ReadModel>();
    }

    private static void RemoveImplementation<TService, TImplementation>(IServiceCollection services)
    {
        foreach (var descriptor in services
                     .Where(descriptor => descriptor.ServiceType == typeof(TService) &&
                                          descriptor.ImplementationType == typeof(TImplementation))
                     .ToList())
        {
            services.Remove(descriptor);
        }
    }
}
