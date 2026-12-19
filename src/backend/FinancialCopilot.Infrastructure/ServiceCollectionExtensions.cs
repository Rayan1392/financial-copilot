using FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using System.Net.Http.Headers;
using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Application.AI.Evaluation;
using FinancialCopilot.Application.AI.GroundedAnalysis;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.CodalAlerts;
using FinancialCopilot.Application.FinancialData.ConditionalTrackers;
using FinancialCopilot.Application.FinancialData.FollowedSymbols;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.FinancialData.Radar;
using FinancialCopilot.Application.FinancialData.ProfessionalScanners;
using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Application.FinancialData.MarketReports;
using FinancialCopilot.Application.FinancialData.Metrics;
using FinancialCopilot.Application.FinancialData;
using FinancialCopilot.Application.FinancialData.Features;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Semantics.Navigation;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Financial.Insights.Microstructure;
using FinancialCopilot.Domain.Financial.RelativeValuation;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using FinancialCopilot.Infrastructure.Billing;
using FinancialCopilot.Application.AI.Observability;
using FinancialCopilot.Infrastructure.AI.ModelProviders;
using FinancialCopilot.Infrastructure.AI.Observability;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using FinancialCopilot.Infrastructure.Memory;
using FinancialCopilot.Infrastructure.Memory.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWaves;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CodalDb;
using FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Semantics;
using FinancialCopilot.Infrastructure.Financial.Providers;
using FinancialCopilot.Infrastructure.Financial.Providers.CodalDb;
using FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Providers.StockMarketDb;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.CyclicalWaves;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Semantics.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Insights;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Messaging;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.StockMarketDb;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.CodalAlerts;
using FinancialCopilot.Infrastructure.Financial.ConditionalTrackers;
using FinancialCopilot.Infrastructure.Financial.FollowedSymbols;
using FinancialCopilot.Infrastructure.Financial.MarketViews;
using FinancialCopilot.Infrastructure.Financial.MarketReports;
using FinancialCopilot.Infrastructure.Financial.Radar;
using FinancialCopilot.Infrastructure.Financial.ProfessionalScanners;
using FinancialCopilot.Infrastructure.Financial.Features;
using FinancialCopilot.Infrastructure.Financial.Features.Messaging;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using FinancialCopilot.Infrastructure.Financial.Metadata;
using FinancialCopilot.Application.FinancialData.Metadata;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.InAppMessages;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Notifications;
using FinancialCopilot.Infrastructure.AI.Consistency;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Config;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Functions;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Workflow;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace FinancialCopilot.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFinancialCopilotInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("FinancialCopilot") ??
            throw new InvalidOperationException("Connection string 'FinancialCopilot' is required.");

        // Feature 201: foreign AI hosts may leave through the ai-egress SSH tunnel (AiEgress:ProxyUrl; empty = direct).
        FinancialCopilot.Infrastructure.AI.Egress.AiEgressServiceCollectionExtensions.AddAiEgress(services);

        services.AddDbContext<BillingDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<AuthDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<SemanticCatalogDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<FinancialProviderDbContext>(options => options.UseNpgsql(connectionString));
        services.AddSingleton<IFundPortfolioValueNormalizer, FundPortfolioValueNormalizer>();
        services.AddScoped<IFundPortfolioWorkbookParser, XlsxFundPortfolioWorkbookParser>();
        services.AddOptions<FundPortfolioRawStorageOptions>()
            .BindConfiguration(FundPortfolioRawStorageOptions.SectionName)
            .Validate(options => options.MaximumFileBytes > 0 && !string.IsNullOrWhiteSpace(options.RootPath),
                "Fund portfolio raw storage options must define a positive file limit and root path.")
            .ValidateOnStart();
        services.AddScoped<IFundPortfolioRawWorkbookStore, FileSystemFundPortfolioRawWorkbookStore>();
        // Feature 179: monthly disclosure import (preview → confirm), workbook kept in the database.
        services.AddSingleton<IFundMonthlyDisclosureReader, MonthlyDisclosureWorkbookReader>();
        services.AddScoped<IFundSecurityCatalog, EfCoreFundSecurityCatalog>();
        services.AddScoped<IFundPortfolioImportStore, EfCoreFundPortfolioImportStore>();
        services.AddSingleton<IFundPortfolioChangeNotifier, MemoryCacheFundPortfolioChangeNotifier>();
        services.AddScoped<IPreviewFundPortfolioImportUseCase, PreviewFundPortfolioImportUseCase>();
        services.AddScoped<IGetFundImportFundContextUseCase, GetFundImportFundContextUseCase>();
        services.AddScoped<IConfirmFundPortfolioImportUseCase, ConfirmFundPortfolioImportUseCase>();
        services.AddScoped<IFundAdminUseCases, FundAdminUseCases>();
        services.AddScoped<IFundSymbolBackfillStore, EfCoreFundSymbolBackfillStore>();
        services.AddScoped<IFundMappingAdminStore, EfCoreFundMappingAdminStore>();
        services.AddScoped<IFundMappingAdmin, FundMappingAdmin>();
        services.AddScoped<IBackfillFundSecuritySymbolsUseCase, BackfillFundSecuritySymbolsUseCase>();
        services.AddScoped<IApplyFundSymbolChoicesUseCase, ApplyFundSymbolChoicesUseCase>();
        // Change unlisted-funds (OQ-373 a): Codal symbols moved out of FundSymbol for funds with no market instrument.
        services.AddScoped<IUnlistedFundCleanupStore, EfCoreUnlistedFundCleanupStore>();
        services.AddScoped<IRunUnlistedFundCleanupUseCase, RunUnlistedFundCleanupUseCase>();
        // Change portfolio-accuracy (BUG-107): reprocess of stored monthly reports (same store class).
        services.AddScoped<IFundReportReprocessStore>(provider => (EfCoreFundPortfolioImportStore)provider.GetRequiredService<IFundPortfolioImportStore>());
        services.AddScoped<IReprocessStoredFundReportsUseCase, ReprocessStoredFundReportsUseCase>();
        services.AddScoped<IFundReportRebuildStore>(provider => (EfCoreFundPortfolioImportStore)provider.GetRequiredService<IFundPortfolioImportStore>());
        services.AddScoped<IRebuildStoredFundReportsUseCase, RebuildStoredFundReportsUseCase>();
        AddCodalFundPortfolioFetch(services);
        // Feature 179 slice 2: the fund card, computed on read; the same store class serves both roles.
        services.AddScoped<IFundPortfolioCardStore>(provider => (EfCoreFundPortfolioImportStore)provider.GetRequiredService<IFundPortfolioImportStore>());
        services.AddScoped<IFundAliasCatalog, EfCoreFundAliasCatalog>();
        services.AddScoped<IGetFundPortfolioCardUseCase, GetFundPortfolioCardUseCase>();
        // Feature 180: the funds that hold one share, from the same disclosures and the market catalog.
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.EfCoreFundShareInstruments>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IFundShareInstruments>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.EfCoreFundShareInstruments>());
        // Feature 184: funds that bought today's all-green shares; the screen through one shared ten-minute copy.
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGreenValuationSourceReader,
            FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.EfCoreGreenValuationSourceReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IValuationGaugeBulkQuoteReader,
            FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.ValuationGaugeBulkQuoteReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValuationScreen>();
        services.AddSingleton<FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.GreenValuationScreenCache>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGreenValuationScreen,
            FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.CachedGreenValuationScreen>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGreenValueFundBuyersQuery,
            FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.EfCoreGreenValueFundBuyersQuery>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGetGreenValueFundBuyersCardUseCase,
            FinancialCopilot.Application.FinancialData.GreenValueBuyers.GetGreenValueFundBuyersCardUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGreenValueMajorHolderBuyersQuery,
            FinancialCopilot.Infrastructure.Financial.GreenValueBuyers.EfCoreGreenValueMajorHolderBuyersQuery>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.GreenValueBuyers.IGetGreenValueMajorHolderBuyersCardUseCase,
            FinancialCopilot.Application.FinancialData.GreenValueBuyers.GetGreenValueMajorHolderBuyersCardUseCase>();
        // Feature 187: fund categories (stored classification, admin tab, daily run, category list in chat).
        services.AddOptions<FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoriesOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoriesOptions.SectionName)
            .Validate(options => options.ListCacheSeconds is >= 0 and <= 86400, "FundCategories:ListCacheSeconds must be 0-86400.")
            .ValidateOnStart();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundClassificationStore,
            FinancialCopilot.Infrastructure.Financial.Providers.Persistence.EfCoreFundClassificationStore>();
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundUniverseReader>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundCategoryCatalogReader>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundCategoryCatalogCache>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundCategoryAdminUseCases,
            FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryAdminUseCases>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IGetFundCategoryListCardUseCase,
            FinancialCopilot.Application.FinancialData.FundCatalog.GetFundCategoryListCardUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IFundHoldersQuery, FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.EfCoreFundHoldersQuery>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IGetFundHoldersCardUseCase, FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.GetFundHoldersCardUseCase>();
        services.AddScoped<IInvestmentFundRepository, EfCoreInvestmentFundRepository>();
        services.AddScoped<IFundPortfolioReportRepository, EfCoreFundPortfolioReportRepository>();
        services.AddSingleton<IFundPortfolioIngestionTelemetrySink, LoggingFundPortfolioIngestionTelemetry>();
        services.AddSingleton<IFundPortfolioOperationalTelemetry, FundPortfolioOperationalTelemetry>();
        services.AddScoped<ICreateOrResolveInvestmentFundUseCase, CreateOrResolveInvestmentFundUseCase>();
        services.AddScoped<IIngestFundPortfolioWorkbookUseCase, IngestFundPortfolioWorkbookUseCase>();
        services.AddScoped<IGetFundPortfolioReportStatusUseCase, GetFundPortfolioReportStatusUseCase>();
        services.AddScoped<IGetFundPortfolioReportIssuesUseCase, GetFundPortfolioReportIssuesUseCase>();
        services.AddScoped<IFundPortfolioReportQueryRepository, EfCoreFundPortfolioReportQueryRepository>();
        services.AddScoped<IQueryFundPortfolioReportsUseCase, QueryFundPortfolioReportsUseCase>();
        services.AddScoped<IFundPortfolioRawWorkbookReader, FileSystemFundPortfolioRawWorkbookReader>();
        services.AddScoped<IFundPortfolioReportReprocessRepository, EfCoreFundPortfolioReportReprocessRepository>();
        services.AddScoped<IReprocessFundPortfolioReportUseCase, ReprocessFundPortfolioReportUseCase>();
        services.AddScoped<IFundPortfolioEquitySectionNormalizer, FundEquitySectionNormalizer>();
        services.AddScoped<IFundPortfolioSectionNormalizer>(provider => provider.GetRequiredService<IFundPortfolioEquitySectionNormalizer>());
        services.AddSingleton<IFundEquityNormalizationTelemetry, FundEquityNormalizationTelemetry>();
        services.AddSingleton<IFundEquityCorporateActionAdjustmentProvider, NoKnownFundEquityCorporateActionAdjustmentProvider>();
        services.AddScoped<IFundEquityPositionRepository, EfCoreFundEquityPositionRepository>();
        services.AddScoped<IFundPortfolioAnalyticsRepository, EfCoreFundPortfolioAnalyticsRepository>();
        services.AddScoped<IFundComparablePeriodReportReader, EfCoreFundComparablePeriodReportReader>();
        services.AddScoped<IFundComparablePeriodSelector, FundComparablePeriodSelector>();
        services.AddSingleton<IFundHoldingsActivityAnalyticsCalculator, FundHoldingsActivityAnalyticsCalculator>();
        services.AddScoped<IFundHoldingsActivityFactReader, EfCoreFundHoldingsActivityFactReader>();
        services.AddOptions<FundPortfolioMaterialityOptions>()
            .BindConfiguration(FundPortfolioMaterialityOptions.SectionName)
            .Validate(options => options.AbsoluteAmount >= 0m &&
                options.AssetWeightChangePercentagePoints >= 0m &&
                options.Percentile is >= 0m and <= 1m &&
                !string.IsNullOrWhiteSpace(options.Version),
                "Fund portfolio materiality thresholds must be non-negative, percentile must be between 0 and 1, and version is required.")
            .ValidateOnStart();
        services.AddScoped<FundHoldingsActivityAnalyticsService>();
        services.AddSingleton<IFundSectorStrategyAnalyticsCalculator, FundSectorStrategyAnalyticsCalculator>();
        services.AddScoped<IFundSectorStrategyFactReader, EfCoreFundSectorStrategyFactReader>();
        services.AddOptions<FundSectorStrategyOptions>()
            .BindConfiguration(FundSectorStrategyOptions.SectionName)
            .Validate(options => options.MinimumMeaningfulChangePercentagePoints >= 0m && !string.IsNullOrWhiteSpace(options.Version),
                "Fund strategy posture threshold and version are required.")
            .ValidateOnStart();
        services.AddScoped<FundSectorStrategyAnalyticsService>();
        services.AddSingleton<IFundTurnoverLiquidityAnalyticsCalculator, FundTurnoverLiquidityAnalyticsCalculator>();
        services.AddScoped<IFundTurnoverLiquidityFactReader, EfCoreFundTurnoverLiquidityFactReader>();
        services.AddOptions<FundTurnoverLiquidityOptions>()
            .BindConfiguration(FundTurnoverLiquidityOptions.SectionName)
            .Validate(options => options.ParticipationRate is > 0m and <= 1m &&
                options.VolumeLookbackDays > 0 && !string.IsNullOrWhiteSpace(options.Version),
                "Fund turnover/liquidity settings must have a valid participation rate, lookback, and version.")
            .ValidateOnStart();
        services.AddScoped<FundTurnoverLiquidityAnalyticsService>();
        services.AddSingleton<IFundDerivativeIncomeValuationAnalyticsCalculator, FundDerivativeIncomeValuationAnalyticsCalculator>();
        services.AddScoped<IFundDerivativeIncomeValuationFactReader, EfCoreFundDerivativeIncomeValuationFactReader>();
        services.AddOptions<FundDerivativeIncomeValuationOptions>()
            .BindConfiguration(FundDerivativeIncomeValuationOptions.SectionName)
            .Validate(options => !string.IsNullOrWhiteSpace(options.Version),
                "Fund derivative/income/valuation calculation version is required.")
            .ValidateOnStart();
        services.AddScoped<FundDerivativeIncomeValuationAnalyticsService>();
        services.AddSingleton<IFundPortfolioSignalGenerator, FundPortfolioSignalGenerator>();
        services.AddOptions<FundPortfolioSignalGenerationOptions>()
            .BindConfiguration(FundPortfolioSignalGenerationOptions.SectionName)
            .Validate(options => options.MinimumActivityAmount >= 0m &&
                options.MinimumWeightChangePercentagePoints >= 0m &&
                options.MinimumSectorChangePercentagePoints >= 0m &&
                options.MinimumConcentrationIncreasePercentagePoints >= 0m &&
                options.MinimumHedgeCoverageChangePercentagePoints >= 0m &&
                options.MinimumUnrealizedIncomeConcentrationPercentage >= 0m &&
                options.MinimumValuationAdjustmentExposurePercentage >= 0m &&
                !string.IsNullOrWhiteSpace(options.Version),
                "Fund portfolio signal thresholds must be non-negative and versioned.")
            .ValidateOnStart();
        services.AddScoped<FundPortfolioSignalGenerationService>();
        services.AddScoped<IFundPortfolioIntelligenceReadUseCase, GetFundPortfolioIntelligenceUseCase>();
        services.AddScoped<IFundPortfolioIntelligenceDetailRepository, EfCoreFundPortfolioIntelligenceDetailRepository>();
        services.AddScoped<IFundPortfolioAnalyticsCalculator, DeterministicFundPortfolioAnalyticsCalculator>();
        services.AddScoped<IFundPortfolioAnalyticsCalculationRegistry, FundPortfolioAnalyticsCalculationRegistry>();
        services.AddScoped<IFundPortfolioAnalyticsRecalculationCoordinator, FundPortfolioAnalyticsRecalculationCoordinator>();
        services.AddScoped<IGetFundEquityPositionsUseCase, GetFundEquityPositionsUseCase>();
        services.AddScoped<IGetFundEquityActivityUseCase, GetFundEquityActivityUseCase>();
        services.AddScoped<IGetCompanyFundHoldingsUseCase, GetCompanyFundHoldingsUseCase>();
        services.AddOptions<FundNonEquityNormalizationOptions>()
            .BindConfiguration(FundNonEquityNormalizationOptions.SectionName)
            .Validate(options => options.QuantityTolerance >= 0 && options.AbsoluteValueTolerance >= 0 && options.PercentagePointTolerance >= 0,
                "Fund non-equity normalization tolerances must be non-negative.")
            .ValidateOnStart();
        services.AddScoped<IFundPortfolioNonEquitySectionNormalizer, FundNonEquitySectionNormalizer>();
        services.AddScoped<IFundPortfolioSectionNormalizer>(provider => provider.GetRequiredService<IFundPortfolioNonEquitySectionNormalizer>());
        services.AddSingleton<IFundNonEquityNormalizationTelemetry, FundNonEquityNormalizationTelemetry>();
        services.AddScoped<IFundIncomeQualitySectionNormalizer, FundIncomeQualitySectionNormalizer>();
        services.AddScoped<IFundIncomeQualityRepository, EfCoreFundIncomeQualityRepository>();
        services.AddScoped<IGetFundIncomeQualityOverviewUseCase, GetFundIncomeQualityOverviewUseCase>();
        services.AddScoped<IFundNonEquityAssetRepository, EfCoreFundNonEquityAssetRepository>();
        services.AddOptions<FundPortfolioLocalSourceOptions>()
            .BindConfiguration("FundPortfolio:LocalSource")
            .Validate(options => options.MaximumItemsPerPage is > 0 and <= 500, "Fund portfolio source page size must be between 1 and 500.")
            .ValidateOnStart();
        services.AddSingleton<IFundPortfolioReportSource, ConfiguredLocalFundPortfolioReportSource>();
        services.AddSingleton<ManualUploadFundPortfolioReportSource>(_ => new ManualUploadFundPortfolioReportSource([]));
        services.AddSingleton<IFundPortfolioReportSource>(provider => provider.GetRequiredService<ManualUploadFundPortfolioReportSource>());
        services.AddScoped<IFundPortfolioReportSourceRegistry, FundPortfolioReportSourceRegistry>();
        services.AddScoped<IFundPortfolioImportRunRepository, EfCoreFundPortfolioImportRunRepository>();
        services.AddScoped<IStartFundPortfolioImportRunUseCase, StartFundPortfolioImportRunUseCase>();
        services.AddScoped<IImportFundPortfolioItemUseCase, ImportFundPortfolioItemUseCase>();
        services.AddScoped<IFinalizeFundPortfolioImportRunUseCase, FinalizeFundPortfolioImportRunUseCase>();
        services.AddScoped<IFundPortfolioMappingReviewRepository, EfCoreFundPortfolioMappingReviewRepository>();
        services.AddScoped<IResolveFundPortfolioMappingReviewUseCase, ResolveFundPortfolioMappingReviewUseCase>();
        services.AddScoped<IFundPortfolioAuditSink, EfCoreFundPortfolioAuditSink>();
        services.AddScoped<EfCoreFundPortfolioSourceWatermarkStore>();
        services.AddScoped<IFundPortfolioRetentionStore, EfCoreFundPortfolioRetentionStore>();
        services.AddOptions<FundPortfolioRetentionOptions>().BindConfiguration(FundPortfolioRetentionOptions.SectionName).Validate(options => options.RunMetadataDays > 0 && options.FailedItemDays > 0 && options.MappingDecisionDays > 0 && options.RawFileDays > 0 && options.CadenceHours > 0, "Fund portfolio retention periods must be positive.").ValidateOnStart();
        services.AddHostedService<FundPortfolioRetentionWorker>();
        services.AddOptions<FundPortfolioScheduledDiscoveryOptions>()
            .BindConfiguration(FundPortfolioScheduledDiscoveryOptions.SectionName)
            .Validate(options => options.CadenceSeconds > 0 && options.LookbackDays > 0 && options.BatchSize is > 0 and <= 500 && options.Concurrency is > 0 and <= 32 && options.LeaseDurationSeconds is >= 30 and <= 3600,
                "Fund portfolio scheduled discovery options must be positive and bounded.")
            .ValidateOnStart();
        services.AddHostedService<FundPortfolioScheduledDiscoveryWorker>();
        services.AddOptions<FundPortfolioImportProcessingOptions>()
            .BindConfiguration(FundPortfolioImportProcessingOptions.SectionName)
            .Validate(options => options.Concurrency is > 0 and <= 32 && options.PollSeconds > 0 && options.MaximumAttempts is > 0 and <= 10,
                "Fund portfolio import processing options must be positive and bounded.")
            .ValidateOnStart();
        services.AddHostedService<FundPortfolioImportProcessingWorker>();
        services.AddDbContext<FinancialIngestionDbContext>(options => options.UseNpgsql(connectionString));
        // Feature 204: Data Tools (market tools, MCP clients and audit). The MCP host registers its own databases.
        services.AddDbContext<FinancialCopilot.Infrastructure.DataTools.Persistence.DataToolsDbContext>(options => options.UseNpgsql(connectionString));
        // 2026-12-16 live test: in the API the market reads share the chat request's DbContext, and a cold full-market
        // expression read after a deploy needed more than the MCP's 5 s per-command limit (the first screen failed).
        // The chat keeps a 20 s limit per market command; the MCP host keeps 5 s.
        services.TryAddSingleton(new FinancialCopilot.Infrastructure.DataTools.DataToolsReadSettings(
            new TsetmcWebServiceOptions().ProviderName, CommandTimeoutSeconds: 20));
        FinancialCopilot.Infrastructure.DataTools.DataToolsServiceCollectionExtensions.AddSapioDataTools(services);
        services.AddScoped<IFinancialStatementValueSearchService, FinancialStatementValueSearchService>();
        services.AddSingleton<IFinancialStatementValueSearchProvider, ConfiguredFinancialStatementValueSearchProvider>();
        services.AddDbContext<ConversationDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<MemoryDbContext>(options => options.UseNpgsql(connectionString));
        // Feature 174: the option practice; every switch is off by default.
        services.AddDbContext<FinancialCopilot.Infrastructure.OptionPractice.Persistence.OptionPracticeDbContext>(options => options.UseNpgsql(connectionString));
        services.AddOptions<FinancialCopilot.Application.OptionPractice.OptionPracticeOptions>()
            .BindConfiguration(FinancialCopilot.Application.OptionPractice.OptionPracticeOptions.SectionName)
            .Validate(
                options => options.IsValid(),
                "OptionPractice:StartingBalance must be a whole rial amount from 1,000,000 to 100,000,000,000; the chain settings must be " +
                "ChainCacheSeconds 1–300, ChainCacheEntries 1–1000, ChainWaitSeconds 1–60 and ChainFiguresSeconds below ChainWaitSeconds.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<FinancialCopilot.Application.OptionPractice.OptionPracticeOptions>>().Value);
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IPracticeAccountRepository, FinancialCopilot.Infrastructure.OptionPractice.EfCorePracticeAccountRepository>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IPracticeMarketReader, FinancialCopilot.Infrastructure.OptionPractice.EfCorePracticeMarketReader>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IOptionPracticeUseCases, FinancialCopilot.Application.OptionPractice.OptionPracticeUseCases>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IRunPracticeEndOfDayUseCase, FinancialCopilot.Application.OptionPractice.RunPracticeEndOfDayUseCase>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IRunPracticeSessionCheckUseCase, FinancialCopilot.Application.OptionPractice.RunPracticeSessionCheckUseCase>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IGetPracticeAdminSummaryUseCase, FinancialCopilot.Application.OptionPractice.GetPracticeAdminSummaryUseCase>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IPracticeRunLog, FinancialCopilot.Infrastructure.OptionPractice.EfCorePracticeRunLog>();
        // Change 174 broker-style-terminal: one shared chain per underlying and expiry, computed in a scope of its own.
        services.AddScoped<FinancialCopilot.Application.OptionPractice.PracticeChainBuilder>();
        services.AddScoped<FinancialCopilot.Application.OptionPractice.IGetPracticeUnderlyingsUseCase, FinancialCopilot.Application.OptionPractice.GetPracticeUnderlyingsUseCase>();
        services.AddSingleton<FinancialCopilot.Application.OptionPractice.IPracticeChainComputer, FinancialCopilot.Infrastructure.OptionPractice.ScopedPracticeChainComputer>();
        services.AddSingleton<FinancialCopilot.Application.OptionPractice.CachedPracticeChainUseCase>();
        services.AddSingleton<FinancialCopilot.Application.OptionPractice.IGetPracticeChainUseCase>(
            provider => provider.GetRequiredService<FinancialCopilot.Application.OptionPractice.CachedPracticeChainUseCase>());

        services
            .AddIdentityCore<FinancialCopilotUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<FinancialCopilotRole>()
            .AddEntityFrameworkStores<AuthDbContext>();
        services
            .AddOptions<OwnedIdentityOptions>()
            .Bind(configuration.GetSection(OwnedIdentityOptions.SectionName))
            .Validate(options =>
                Guid.TryParse(options.DefaultTenantId, out _) &&
                options.AccessTokenMinutes is > 0 and <= 60 &&
                options.RefreshTokenDays > 0,
                "Owned Identity tenant and token lifetime settings must be valid; access tokens must be 1-60 minutes.")
            .ValidateOnStart();
        services.AddScoped<OwnedIdentityService>();
        services.AddScoped<IOwnedIdentityService>(provider => provider.GetRequiredService<OwnedIdentityService>());
        services.AddScoped<INativeAndroidIdentityService>(provider => provider.GetRequiredService<OwnedIdentityService>());
        services
            .AddOptions<AuthEmailOptions>()
            .Bind(configuration.GetSection(AuthEmailOptions.SectionName))
            .Validate<IHostEnvironment>((options, environment) =>
                options.VerificationTokenHours is >= 1 and <= 48 &&
                options.PasswordResetTokenMinutes is >= 5 and <= 60 &&
                options.EmailCooldownSeconds is >= 30 and <= 3600 &&
                options.EmailMaximumRequestsPerHour is >= 1 and <= 20 &&
                (!options.Enabled ||
                    Uri.TryCreate(options.FrontendBaseUrl, UriKind.Absolute, out var frontendUri) &&
                    (frontendUri.Scheme == Uri.UriSchemeHttps ||
                        environment.IsDevelopment() && frontendUri.IsLoopback && frontendUri.Scheme == Uri.UriSchemeHttp) &&
                    string.IsNullOrEmpty(frontendUri.UserInfo) && string.IsNullOrEmpty(frontendUri.Query) &&
                    string.IsNullOrEmpty(frontendUri.Fragment) && frontendUri.AbsolutePath == "/" &&
                    options.TokenHashSecret.Length >= 32),
                "Authentication email token settings and trusted frontend URL are invalid.")
            .ValidateOnStart();
        services
            .AddOptions<SmtpEmailOptions>()
            .Bind(configuration.GetSection(SmtpEmailOptions.SectionName))
            .Validate(options =>
                options.IsValid(configuration.GetValue<bool>($"{AuthEmailOptions.SectionName}:Enabled")),
                "Authentication SMTP settings are invalid.")
            .ValidateOnStart();
        services.AddTransient<IEmailSender, SmtpEmailSender>();
        services
            .AddOptions<TelegramLinkOptions>()
            .Bind(configuration.GetSection(TelegramLinkOptions.SectionName))
            .Validate(options =>
                !string.IsNullOrWhiteSpace(options.BotUsername) &&
                Uri.TryCreate(options.WebConfirmationBaseUrl, UriKind.Absolute, out var confirmationUri) &&
                confirmationUri.Scheme is "https" or "http" &&
                options.TokenLifetimeMinutes is >= 1 and <= 60,
                "Telegram account-linking options must contain a bot username, confirmation URL, and a 1-60 minute token lifetime.")
            .ValidateOnStart();
        services.AddScoped<ITelegramLinkService, TelegramLinkService>();
        services.AddScoped<ITelegramIdentityLinkReader>(provider => provider.GetRequiredService<ITelegramLinkService>());
        services
            .AddOptions<TelegramMiniAppOptions>()
            .Bind(configuration.GetSection(TelegramMiniAppOptions.SectionName))
            .Validate(options => options.IsValid(),
                "Telegram Mini App options need a bot id, a 64-hex-character Ed25519 public key, a 1-1440 minute initData age and a 0-600 second clock skew when enabled.")
            .ValidateOnStart();
        services.AddSingleton<ITelegramInitDataValidator, TelegramInitDataValidator>();
        services.AddScoped<ITelegramMiniAppSessionIssuer, TelegramMiniAppSessionIssuer>();
        services.AddScoped<ITelegramMiniAppLinker>(provider => (TelegramLinkService)provider.GetRequiredService<ITelegramLinkService>());
        services.AddSingleton(provider => new TelegramMiniAppPolicy(
            provider.GetRequiredService<IOptions<TelegramMiniAppOptions>>().Value.Enabled));
        services.AddScoped<TelegramMiniAppSignInUseCase>();
        services.AddScoped<TelegramMiniAppLinkUseCase>();
        services
            .AddOptions<TelegramMembershipOptions>()
            .Bind(configuration.GetSection(TelegramMembershipOptions.SectionName))
            .Validate(options =>
                options.DailyFreeCredits > 0 &&
                options.WelcomeGiftCredits >= 0 &&
                options.MonthlyGiftCredits >= 0 &&
                options.VerificationCacheMinutes > 0 &&
                options.ProviderFailureCacheMinutes > 0 &&
                !string.IsNullOrWhiteSpace(options.PolicyVersion) &&
                !string.IsNullOrWhiteSpace(options.GiftPolicyVersion),
                "Telegram membership options must define a positive allowance, non-negative channel gifts, cache lifetime, and policy versions.")
            .ValidateOnStart();
        services.AddOptions<TelegramGatewayOptions>()
            .BindConfiguration(TelegramGatewayOptions.SectionName)
            .Validate(options =>
                !options.Enabled ||
                Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps &&
                !string.IsNullOrWhiteSpace(options.ServiceId) &&
                !string.IsNullOrWhiteSpace(options.ServiceSecret) &&
                options.RequestTimeoutSeconds is > 0 and <= 120,
                "Telegram Gateway settings must define an HTTPS URL, service identity, secret, and bounded timeout when enabled.")
            .ValidateOnStart();
        services.AddHttpClient<ITelegramGatewayClient, TelegramGatewayClient>();
        // Change answer-on-resume: the same signed gateway client sends support replies the API starts.
        services.AddHttpClient<ITelegramSupportSender, TelegramGatewayClient>();
        services.AddScoped<ITelegramChannelMembershipProvider, TelegramBotMembershipProvider>();
        services.AddScoped<TelegramMembershipService>();
        services.AddScoped<ITelegramMembershipService>(provider => provider.GetRequiredService<TelegramMembershipService>());
        services.AddScoped<IDailyFreeAllowanceService>(provider => provider.GetRequiredService<TelegramMembershipService>());
        services.AddScoped<ITelegramChannelGiftService>(provider => provider.GetRequiredService<TelegramMembershipService>());
        services.AddScoped<TelegramMembershipRevalidationProcessor>();
        services.AddSingleton<ITelegramMonthlyTrendChartRenderer, TelegramMonthlyTrendChartRenderer>();
        // Feature 191: statement answers as the web download picture; the quarterly chart follows the web's switch.
        services.AddOptions<TelegramStatementImageOptions>()
            .BindConfiguration(TelegramStatementImageOptions.SectionName)
            .Configure(options => options.QuarterlyShowChart = configuration.GetValue("QuarterlyFinancialTable:ShowChart", true))
            .Validate(options => !string.IsNullOrWhiteSpace(options.BundleDirectory),
                "TelegramStatementImages:BundleDirectory must name the statement picture bundle folder.")
            .ValidateOnStart();
        services.AddSingleton<TelegramFinancialStatementImageRenderer>();
        services.AddSingleton<ITelegramFinancialStatementImageRenderer>(provider => provider.GetRequiredService<TelegramFinancialStatementImageRenderer>());
        // Changes «valuation-gauge-images» and «answer-card-images»: the same renderer draws answer cards' share pictures.
        services.AddSingleton<ITelegramAnswerPictureRenderer>(provider => provider.GetRequiredService<TelegramFinancialStatementImageRenderer>());
        services.AddSingleton<ITelegramAssistantResponseRenderer, TelegramAssistantResponseRenderer>();
        services.AddSingleton<ITelegramDisclosurePaginationStateStore, TelegramDisclosurePaginationStateStore>();
        services.AddScoped<ITelegramAiAssistantAdapter, TelegramAiAssistantAdapter>();
        AddBaleMessenger(services, configuration);
        services.AddOptions<TelegramChannelFinancialStatementOptions>()
            .BindConfiguration(TelegramChannelFinancialStatementOptions.SectionName)
            .Validate(options => options.InitialDelayMinutes is > 0 and <= 1440,
                "ChannelFinancialStatements:InitialDelayMinutes must be between 1 and 1440.")
            .ValidateOnStart();
        services.AddSingleton<ITelegramFinancialStatementRecognizer, TelegramFinancialStatementRecognizer>();
        services.AddScoped<TelegramChannelFinancialStatementHandler>();
        services.AddScoped<ITelegramChannelFinancialStatementHandler>(provider =>
            provider.GetRequiredService<TelegramChannelFinancialStatementHandler>());
        services.AddOptions<TelegramChannelMonthlyReportOptions>()
            .BindConfiguration(TelegramChannelMonthlyReportOptions.SectionName)
            .Validate(options => options.MaximumTextLength is > 0 and <= 4096 && options.ProcessingTimeoutSeconds is > 0 and <= 120 &&
                (string.IsNullOrWhiteSpace(options.AuthorizedApiClientId) || Guid.TryParse(options.AuthorizedApiClientId, out _)) &&
                (string.IsNullOrWhiteSpace(options.AuthorizedTenantId) || Guid.TryParse(options.AuthorizedTenantId, out _)) &&
                options.AllowedChannelIds.All(id => long.TryParse(id, out var channelId) && channelId != 0),
                "Channel monthly report limits must be bounded.")
            .ValidateOnStart();
        services.AddSingleton<ITelegramMonthlyReportRecognizer, TelegramMonthlyReportRecognizer>();
        services.AddScoped<ITelegramChannelMonthlyReportHandler, TelegramChannelMonthlyReportHandler>();
        services.AddScoped<OwnedIdentityBillingProvisioner>();
        services.AddScoped<IAdminManagementService, EfCoreAdminManagementService>();
        services.AddScoped<IAdminUserQueries, EfCoreAdminUserQueries>();
        services.AddScoped<IInAppMessageStore, EfCoreInAppMessageStore>();
        services.AddScoped<FinancialCopilot.Application.InAppMessages.ISystemMessagePublisher, EfCoreSystemMessageStore>();
        services.AddScoped<InAppMessageUseCases>();
        services.AddScoped<IAdminChatHistoryQueries, EfCoreAdminChatHistoryQueries>();
        services.AddScoped<AdminUserLookup>();
        services.AddScoped<IAdminConversationLogQueries, EfCoreAdminConversationLogQueries>();
        services.AddScoped<IAdminHelpAssistantReviewQueries, EfCoreAdminHelpAssistantReviewQueries>();
        services.AddScoped<IAdminTelegramSupportQueries, EfCoreAdminTelegramSupportQueries>();
        services.AddScoped(provider => new ManageSupportConversation(
            provider.GetRequiredService<FinancialCopilot.Domain.HelpAssistant.ISupportConversationRepository>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport.AnswerTelegramSupportMessage>(),
            provider.GetRequiredService<ITelegramSupportSender>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>(),
            provider.GetService<TimeProvider>()));
        // The API host replaces this with its configured API key clients.
        services.TryAddSingleton<IApiClientDirectory, EmptyApiClientDirectory>();

        services.AddOptions<SalesGrowthScannerOptions>()
            .BindConfiguration(SalesGrowthScannerOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<SalesGrowthScannerOptions>, SalesGrowthScannerOptionsValidator>();
        services.AddSingleton<ISalesGrowthCommonEvaluationPeriodSelector>(provider =>
            new SalesGrowthCommonEvaluationPeriodSelector(
                provider.GetRequiredService<IOptions<SalesGrowthScannerOptions>>().Value));
        services.AddSingleton<ISalesGrowthComparisonCalculator, SalesGrowthComparisonCalculator>();

        services.AddOptions<ScannerCacheOptions>()
            .Bind(configuration.GetSection(ScannerCacheOptions.SectionName));
        var scannerCacheSettings = configuration
            .GetSection(ScannerCacheOptions.SectionName)
            .Get<ScannerCacheOptions>() ?? new ScannerCacheOptions();
        var cyclicalWavesAcquisitionSettings = configuration
            .GetSection(CyclicalWavesDataAcquisitionOptions.SectionName)
            .Get<CyclicalWavesDataAcquisitionOptions>() ?? new CyclicalWavesDataAcquisitionOptions();
        services
            .AddOptions<CyclicalWavesDataAcquisitionOptions>()
            .BindConfiguration(CyclicalWavesDataAcquisitionOptions.SectionName)
            .Validate(
                options =>
                    !options.Enabled ||
                    (CyclicalWavesUtcCronSchedule.IsValid(options.Schedule) &&
                     options.RequestDelayMilliseconds is >= 0 and <= 60_000 &&
                     options.TimeoutSeconds is > 0 and <= 300 &&
                     options.RetryCount is >= 0 and <= 5),
                "Enabled CyclicalWaves acquisition settings must define a valid five-field UTC " +
                "schedule and bounded pacing, timeout, and retry values.")
            .ValidateOnStart();

        if (scannerCacheSettings.UseRedis || cyclicalWavesAcquisitionSettings.Enabled)
        {
            var redisConfiguration = configuration.GetConnectionString("Redis");
            if (string.IsNullOrWhiteSpace(redisConfiguration))
            {
                redisConfiguration = scannerCacheSettings.RedisConfiguration;
            }

            if (cyclicalWavesAcquisitionSettings.Enabled && string.IsNullOrWhiteSpace(redisConfiguration))
            {
                throw new InvalidOperationException(
                    "Redis configuration is required when CyclicalWaves data acquisition is enabled.");
            }

            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConfiguration;
                options.InstanceName = scannerCacheSettings.InstanceName;
            });
        }
        else
        {
        services.AddDistributedMemoryCache();
        }
        services.AddSingleton<IScannerCache, DistributedScannerCache>();
        services.AddMemoryCache();

        services.AddScoped<ICustomerAccountRepository, CustomerAccountRepository>();
        services.AddScoped<IWalletProjectionRepository, WalletProjectionRepository>();
        services.AddScoped<IExpiryAwareWalletReadService>(provider =>
            (IExpiryAwareWalletReadService)provider.GetRequiredService<IWalletProjectionRepository>());
        services.AddScoped<IWalletService>(provider =>
            provider.GetRequiredService<IWalletProjectionRepository>());
        services.AddScoped<IUsageReservationRepository, UsageReservationRepository>();
        services.AddScoped<IUsageLedgerRepository, UsageLedgerRepository>();
        services.AddScoped<IFinancialTransactionRepository, UsageLedgerRepository>();
        services.AddScoped<IInvoiceAccountRepository, InvoiceAccountRepository>();
        services.AddScoped<ISubscriptionPlanRepository, SubscriptionPlanRepository>();
        services.AddScoped<IPlanCapabilityService, PlanCapabilityService>();

        services.AddScoped<IBillableAccountResolver, BillableAccountResolver>();
        services.AddScoped<ICreditLinePolicyService, CreditLinePolicyService>();
        services.AddScoped<SubscriptionCreditLifecycleService>();
        services.AddScoped<ICreditReservationService, UsageReservationAuthorizationService>();
        services.AddScoped<IUsageReservationUpgradeService>(sp =>
            sp.GetRequiredService<ICreditReservationService>() as IUsageReservationUpgradeService ??
            new UnsupportedUsageReservationUpgradeService());
        services.AddScoped<IUsageChargeCalculator, OperationUsageChargeCalculator>();
        services.AddScoped<IUsageAccountingService, UsageAccountingService>();
        services.AddScoped<IFinancialAccountingService, FinancialTransactionAccountingService>();
        services.AddScoped<ICreditAdjustmentService, CreditAdjustmentService>();
        services.AddScoped<IUsageRefundService, UsageRefundService>();
        services.AddScoped<IUsageFinalizationService, UsageFinalizationService>();
        services.AddScoped<IBillingOutboxProcessor>(provider =>
            new BillingOutboxProcessor(
                provider.GetRequiredService<BillingDbContext>(),
                provider.GetRequiredService<IBillingOutboxDispatcher>(),
                provider.GetRequiredService<TimeProvider>()));
        services.AddScoped<IBillingMaintenanceService, BillingMaintenanceService>();
        services.AddScoped<IWalletProjectionBuilder, WalletProjectionBuilder>();
        services.AddScoped<IEntitlementService>(provider =>
            new WalletEntitlementService(
                provider.GetRequiredService<IWalletService>(),
                provider.GetRequiredService<IPricingPolicyProvider>(),
                provider.GetRequiredService<ICreditLinePolicyService>(),
                "v1",
                provider.GetRequiredService<IPlanCapabilityService>()));
        services.AddScoped<IPartnerAccountService, PartnerAccountService>();
        services.AddScoped<IBillingAdministrationService, BillingAdministrationService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IApiUsageReportService, ApiUsageReportService>();
        services.AddScoped<ISubscriptionService, SubscriptionService>();
        services.AddScoped<IBillingPurchaseUseCases, BillingPurchaseUseCases>();
        services.AddScoped<TahlilAppTopUpService>();
        services.AddHostedService<SubscriptionCreditAllocationWorker>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(DefaultPricingPolicy.Create());
        services.AddSingleton<IPricingPolicyProvider, ConfiguredPricingPolicyProvider>();
        services
            .AddOptions<UsageBasedCreditBillingOptions>()
            .Bind(configuration.GetSection(UsageBasedCreditBillingOptions.SectionName))
            .Validate(
                options => options.IsValid(),
                "Billing:UsageBasedCredits in Shadow or Enforced mode requires a policy version of at most 64 characters, " +
                "at least one operation code, positive CostPerCredit and PricingMultiplier, " +
                "1 <= MinimumCredits <= MissingUsageFallbackCredits <= MaximumCreditsPerQuestion, " +
                "and non-negative per-million token prices with provider and model keys.")
            .ValidateOnStart();
        services.AddSingleton<UsageBasedCreditCalculator>();
        // Feature 185: fund fair-use limit, Off unless Billing:FundFairUse:Mode says otherwise.
        services
            .AddOptions<FundFairUseOptions>()
            .Bind(configuration.GetSection(FundFairUseOptions.SectionName))
            .Validate(options => options.IsValid(),
                "Billing:FundFairUse:Multiplier must be between 1 and 10 when Mode is Shadow or Enforced.")
            .ValidateOnStart();
        services.AddScoped<IFundFairUseStandingReader, EfFundFairUseStandingReader>();
        AddGroundedAnalysis(services, configuration);

        services
            .AddOptions<AiProviderOptions>()
            .Bind(configuration.GetSection(AiProviderOptions.SectionName))
            .Validate(
                options => string.IsNullOrWhiteSpace(options.DefaultProvider) ||
                    string.Equals(options.DefaultProvider, "OpenAI", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(options.DefaultProvider, "DeepSeek", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(options.DefaultProvider, "Abravran", StringComparison.OrdinalIgnoreCase),
                "AiProvider:DefaultProvider must be OpenAI, DeepSeek, or Abravran when configured.")
            .Validate(
                options => options.Abravran.MaxTokens > 0 &&
                    options.Abravran.Temperature is >= 0 and <= 2,
                "AiProvider:Abravran MaxTokens must be positive and Temperature must be between 0 and 2.")
            .ValidateOnStart();
        // Feature 195: route of the OpenAI models (AI_MODEL_ROUTE_PROVIDER); "OpenAI" keeps today's behaviour.
        services
            .AddOptions<AiModelRoutesOptions>()
            .Bind(configuration.GetSection(AiModelRoutesOptions.SectionName))
            .Validate(
                options => KnownRouteProvider(configuration, options.RoutedProvider) &&
                    KnownRouteProvider(configuration, options.ResolvedFallbackProvider),
                "AiModelRoutes:Provider and AiModelRoutes:FallbackProvider must name OpenAI or a provider registered in " +
                "AiModelProviders:Providers with Adapter OpenAIResponses or OpenAIChatCompletions.")
            .ValidateOnStart();
        services.AddSingleton<IAiModelProviderRoutingPolicy, ConfiguredAiProviderRoutingPolicy>();
        services.AddHostedService<AiModelRouteStartupLogger>();
        services.AddSingleton<IAiExecutionUsageAccumulator, InMemoryAiExecutionUsageAccumulator>();

        services
            .AddOptions<AiModelProviderOptions>()
            .Bind(configuration.GetSection(AiModelProviderOptions.SectionName))
            .Validate(
                options => options.Providers.All(provider =>
                    !provider.Enabled ||
                    (!string.IsNullOrWhiteSpace(provider.ProviderKey) &&
                        !string.IsNullOrWhiteSpace(provider.ModelKey))),
                "Enabled AI model providers must specify provider and model keys.")
            .ValidateOnStart();
        services.AddSingleton<IAiExecutionTelemetrySink, LoggingAiExecutionTelemetrySink>();
        services.AddSingleton<IAiWorkflowTelemetrySink, LoggingAiWorkflowTelemetrySink>();
        services.AddSingleton<IAiStructuredOutputValidator, JsonStructuredOutputValidator>();
        services.AddSingleton<IAiModelClient>(provider =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var registration = settings.Providers.FirstOrDefault(item =>
                string.Equals(item.Adapter, "Fake", StringComparison.OrdinalIgnoreCase)) ??
                new AiModelProviderRegistration
                {
                    ProviderKey = "DeterministicFake",
                    ModelKey = "fake-model",
                    HostingMode = AiProviderHostingMode.Fake,
                    Capabilities = AiModelCapability.ChatCompletion |
                        AiModelCapability.StructuredOutput |
                        AiModelCapability.ToolCalling |
                        AiModelCapability.Streaming |
                        AiModelCapability.Embeddings |
                        AiModelCapability.UsageReporting |
                        AiModelCapability.HealthCheck,
                    Enabled = false,
                    Priority = 1000
                };

            return new DeterministicFakeAiModelClient(
                ToDescriptor(registration),
                provider.GetRequiredService<TimeProvider>());
        });
        services.AddHttpClient("OllamaAiModelClient", (provider, client) =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var registration = settings.Providers.FirstOrDefault(item =>
                string.Equals(item.Adapter, "Ollama", StringComparison.OrdinalIgnoreCase));

            if (registration?.Endpoint is not null)
            {
                client.BaseAddress = new Uri(registration.Endpoint, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(registration.TimeoutSeconds);
            }
        });
        services.AddSingleton<IAiModelClient>(provider =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var registration = settings.Providers.FirstOrDefault(item =>
                string.Equals(item.Adapter, "Ollama", StringComparison.OrdinalIgnoreCase)) ??
                new AiModelProviderRegistration
                {
                    ProviderKey = "Ollama",
                    ModelKey = "unconfigured",
                    HostingMode = AiProviderHostingMode.Local,
                    Enabled = false
                };

            return new OllamaAiModelClient(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient("OllamaAiModelClient"),
                ToDescriptor(registration),
                provider.GetRequiredService<TimeProvider>());
        });
        services.AddHttpClient("OpenAiHostedAiModelTransport", (provider, client) =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var providerSettings = provider.GetRequiredService<IOptions<AiProviderOptions>>().Value;
            var registration = GetRegistration(settings, "OpenAI") ??
                CreateOpenAiRegistration(providerSettings);

            if (registration?.Endpoint is not null)
            {
                client.BaseAddress = new Uri(registration.Endpoint, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(registration.TimeoutSeconds);
            }

            var apiKey = !string.IsNullOrWhiteSpace(registration?.CredentialSecretReference)
                ? Environment.GetEnvironmentVariable(registration.CredentialSecretReference)
                : null;

            // Support the development-only key on the provider registration, then
            // fall back to the legacy AiProvider section.
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = registration?.ApiKey;
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = providerSettings.OpenAI.ApiKey;
            }

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", apiKey);
            }
        });
        services.AddSingleton<IAiModelClient>(provider =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var providerSettings = provider.GetRequiredService<IOptions<AiProviderOptions>>().Value;
            var registration = GetRegistration(settings, "OpenAI") ??
                CreateOpenAiRegistration(providerSettings) ??
                new AiModelProviderRegistration
                {
                    ProviderKey = "OpenAI",
                    ModelKey = "unconfigured",
                    HostingMode = AiProviderHostingMode.Hosted,
                    Enabled = false
                };

            return new ConfiguredHostedAiModelClient(
                ToDescriptor(registration),
                new OpenAiHostedAiModelTransport(
                    provider.GetRequiredService<IHttpClientFactory>().CreateClient("OpenAiHostedAiModelTransport")),
                provider.GetRequiredService<TimeProvider>());
        });
        // Feature 195: every other gateway (e.g. ArvanCloud) gets its own endpoint, Authorization scheme, key and model
        // names; Adapter OpenAIResponses reuses the OpenAI transport, Adapter OpenAIChatCompletions (change
        // «claude-chat-fallback») the Chat Completions one. Disabled when its key is missing (AC-8).
        services.AddHttpClient(ResponsesGatewayHttpClientName);
        foreach (var gateway in ResponsesGatewayRegistrations(configuration))
        {
            var providerKey = gateway.ProviderKey;
            services.AddSingleton<IAiModelClient>(provider =>
            {
                var registration = ResponsesGatewayRegistrations(provider.GetRequiredService<IConfiguration>())
                    .First(item => string.Equals(item.ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase));
                var apiKey = ResolveRegistrationKey(registration);
                var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ResponsesGatewayHttpClientName);
                if (registration.Endpoint is not null)
                    client.BaseAddress = new Uri(EnsureTrailingSlash(registration.Endpoint), UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(registration.TimeoutSeconds);
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                        string.IsNullOrWhiteSpace(registration.AuthScheme) ? "Bearer" : registration.AuthScheme.Trim(),
                        apiKey);
                }

                var chatCompletions = string.Equals(
                    registration.Adapter, ChatCompletionsGatewayAdapter, StringComparison.OrdinalIgnoreCase);
                var descriptor = ToDescriptor(registration) with
                {
                    Enabled = registration.Enabled && !string.IsNullOrWhiteSpace(apiKey),
                    // Chat Completions keeps no responses: a tool loop must replay its history, whatever is configured.
                    StatefulContinuation = registration.StatefulContinuation && !chatCompletions
                };
                IHostedAiModelTransport transport = chatCompletions
                    ? new ChatCompletionsHostedAiModelTransport(
                        client,
                        new ChatCompletionsTransportSettings(registration.ProviderKey),
                        provider.GetRequiredService<ILoggerFactory>().CreateLogger<ChatCompletionsHostedAiModelTransport>())
                    : new OpenAiHostedAiModelTransport(client, registration.ProviderKey);
                return new ConfiguredHostedAiModelClient(
                    descriptor,
                    transport,
                    provider.GetRequiredService<TimeProvider>(),
                    registration.ModelNames);
            });
        }

        services.AddHttpClient("DeepSeekHostedAiModelTransport", (provider, client) =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var providerSettings = provider.GetRequiredService<IOptions<AiProviderOptions>>().Value;
            var registration = GetRegistration(settings, "DeepSeek") ??
                CreateDeepSeekRegistration(providerSettings);

            if (registration?.Endpoint is not null)
            {
                client.BaseAddress = new Uri(registration.Endpoint, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(registration.TimeoutSeconds);
            }

            var apiKey = registration?.CredentialSecretReference is not null
                ? Environment.GetEnvironmentVariable(registration.CredentialSecretReference)
                : null;
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = providerSettings.DeepSeek.ApiKey;
            }

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }
        });
        services.AddSingleton<IAiModelClient>(provider =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var providerSettings = provider.GetRequiredService<IOptions<AiProviderOptions>>().Value;
            var registration = GetRegistration(settings, "DeepSeek") ??
                CreateDeepSeekRegistration(providerSettings) ??
                new AiModelProviderRegistration
                {
                    ProviderKey = "DeepSeek",
                    ModelKey = "unconfigured",
                    HostingMode = AiProviderHostingMode.Hosted,
                    Enabled = false
                };

            return new ConfiguredHostedAiModelClient(
                ToDescriptor(registration),
                new DeepSeekHostedAiModelTransport(
                    provider.GetRequiredService<IHttpClientFactory>().CreateClient("DeepSeekHostedAiModelTransport"),
                    provider.GetRequiredService<IOptions<AiProviderOptions>>()),
                provider.GetRequiredService<TimeProvider>());
        });
        services.AddHttpClient("AbravranHostedAiModelTransport", (provider, client) =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var registration = GetRegistration(settings, "Abravran");

            if (registration?.Endpoint is not null)
            {
                client.BaseAddress = new Uri(registration.Endpoint, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(registration.TimeoutSeconds);
            }

            var apiKey = registration?.CredentialSecretReference is not null
                ? Environment.GetEnvironmentVariable(registration.CredentialSecretReference)
                : null;
            apiKey ??= registration?.ApiKey;
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"apikey {apiKey}");
            }
        });
        services.AddSingleton<IAiModelClient>(provider =>
        {
            var settings = provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<AiModelProviderOptions>>().Value;
            var registration = GetRegistration(settings, "Abravran") ??
                new AiModelProviderRegistration
                {
                    ProviderKey = "Abravran",
                    ModelKey = "unconfigured",
                    HostingMode = AiProviderHostingMode.Hosted,
                    Enabled = false
                };

            return new ConfiguredHostedAiModelClient(
                ToDescriptor(registration),
                new AbravranHostedAiModelTransport(
                    provider.GetRequiredService<IHttpClientFactory>().CreateClient("AbravranHostedAiModelTransport"),
                    provider.GetRequiredService<IOptions<AiProviderOptions>>()),
                provider.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<CapabilityBasedAiModelProviderResolver>();
        services.AddSingleton<IAiModelProviderResolver>(provider =>
            provider.GetRequiredService<CapabilityBasedAiModelProviderResolver>());
        services.AddSingleton<IAiProviderCapabilityRegistry>(provider =>
            provider.GetRequiredService<CapabilityBasedAiModelProviderResolver>());
        services.AddSingleton<IAiModelProviderDiagnostics>(provider =>
            provider.GetRequiredService<CapabilityBasedAiModelProviderResolver>());
        // Feature 196 (OQ-461): the options handover entry joins the catalog only in Canary/Primary.
        services.AddSingleton<IConversationalCapabilityRegistry>(provider =>
            new ConversationalCapabilityRegistry(FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionsDomainHandover.WithHandover(
                InitialConversationalCapabilityCatalog.Create(),
                provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions>().Mode)));
        services.AddSingleton<QueryInterpretationValidator>();
        services.AddSingleton<IQueryInterpretationTelemetrySink, ActivityQueryInterpretationTelemetrySink>();
        services.AddSingleton<ICapabilityInterpreter, DeterministicCapabilityInterpreter>();
        services.AddSingleton<ICapabilityGuidanceService, CapabilityGuidanceService>();
        services.Configure<SemanticRoutingOptions>(configuration.GetSection(SemanticRoutingOptions.SectionName));
        services.AddSingleton<SemanticRoutingOptions>(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<SemanticRoutingOptions>>().Value);
        services.AddSingleton<SemanticRoutingEventTelemetrySink>();
        services.AddSingleton<ISemanticRoutingTelemetrySink>(provider =>
            provider.GetRequiredService<SemanticRoutingEventTelemetrySink>());
        services.AddSingleton<ISemanticRoutingComparisonQuery>(provider =>
            provider.GetRequiredService<SemanticRoutingEventTelemetrySink>());
        services.AddSingleton<ISemanticRoutingCanaryTelemetrySink, BoundedSemanticRoutingCanaryTelemetrySink>();
        services.AddSingleton<ISemanticRoutingLatencySink, BoundedSemanticRoutingLatencySink>();
        services.AddSingleton<ISemanticRoutingDiagnosticSink, LoggingSemanticRoutingDiagnosticSink>();
        services.AddSingleton<ISemanticRoutingOperationalTelemetryQuery, SemanticRoutingOperationalTelemetryQuery>();
        services.AddScoped<ISemanticRoutingRolloutCoordinator, SemanticRoutingRolloutCoordinator>();
        services.AddScoped<CompanyOnlyQuestionPolicy>();
        services.AddScoped<IIndustryComparableSymbolsReader, FinancialCopilot.Infrastructure.Financial.Ingestion.EfCoreIndustryComparableSymbolsReader>();
        services.AddScoped<IGetSymbolAnswerScopeUseCase, GetSymbolAnswerScopeUseCase>();
        services.AddScoped<ISemanticCapabilityDispatcher, SemanticCapabilityDispatcher>();
        services.AddSingleton<ISemanticCapabilityFailureObserver, LoggingSemanticCapabilityFailureObserver>();
        services.AddScoped<ISemanticExecutionCoordinator, SemanticExecutionCoordinator>();
        services.AddSingleton<ISemanticCapabilityExecutionObserver, NullSemanticCapabilityExecutionObserver>();
        services.AddScoped<ISemanticOutcomeFeedbackCollector, SemanticOutcomeFeedbackCollector>();
        services.AddSingleton<ISemanticDialogueEventSink, BoundedSemanticDialogueEventSink>();
        services.AddSingleton<ISemanticDialogueMetricsQuery, SemanticDialogueMetricsQuery>();
        services.AddSingleton<ISemanticDialogueOutcomeTelemetry, SemanticDialogueOutcomeTelemetry>();
        services.AddScoped<ISemanticOfflineRegressionRunner, SemanticOfflineRegressionRunner>();
        services.AddSingleton<ISemanticPhraseCandidatePolicy, SemanticPhraseCandidatePolicy>();
        services.Configure<SymbolSnapshotOptions>(configuration.GetSection(SymbolSnapshotOptions.SectionName));
        services.AddSingleton<SymbolSnapshotOptions>(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<SymbolSnapshotOptions>>().Value);
        services.AddSingleton<ISymbolSnapshotSectionObserver, FinancialCopilot.Infrastructure.AI.OrchestrationV2.LoggingSymbolSnapshotSectionObserver>();
        services.AddScoped<ISymbolSnapshotFollowUpSuggestionService, SymbolSnapshotFollowUpSuggestionService>();
        services.AddScoped<IEligibleSymbolResolver, FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters.NoavaranEligibleSymbolResolver>();
        services.AddScoped<ISymbolSnapshotUseCase, SymbolSnapshotUseCase>();
        // Change «market-value»: last price × the TSETMC market-watch share count of the main instrument.
        services.AddScoped<ISymbolShareCountReader, FinancialCopilot.Infrastructure.Financial.Ingestion.IssuedShareCountSymbolReader>();
        services.AddScoped<IConversationalCapabilityExecutor, SymbolSnapshotCapabilityExecutor>();
        // Feature 212: each column is read in its own scope, so the two or three columns run in parallel.
        services.AddScoped<SymbolComparisonColumnReader>();
        services.AddScoped<ISymbolComparisonColumnReader, FinancialCopilot.Infrastructure.AI.OrchestrationV2.ScopedSymbolComparisonColumnReader>();
        services.AddScoped<IConversationalCapabilityExecutor, SymbolComparisonCapabilityExecutor>();
        // Feature 183: the one list of askable questions; web, phone, Telegram and the help reply read it.
        services.AddSingleton<IAskableQuestionCatalog>(provider => new AskableQuestionCatalog(
            provider.GetRequiredService<IConversationalCapabilityRegistry>(),
            provider.GetService<IChatCapabilityAvailability>(),
            provider.GetService<Feature154RoutingScope>(),
            provider.GetService<Feature161CashFlowRoutingScope>(),
            provider.GetService<FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions>(),
            provider.GetService<TimeProvider>()));
        // Feature 186: the Sapio guide (page and chat guide answer) over the same catalog; the answer switch is off by default.
        services.AddSingleton<FinancialCopilot.Application.AI.ProductGuide.IProductGuideDocument>(provider =>
            new FinancialCopilot.Application.AI.ProductGuide.ProductGuideDocument(
                provider.GetRequiredService<IAskableQuestionCatalog>(),
                provider.GetService<FinancialCopilot.Application.OptionPractice.OptionPracticeOptions>(),
                provider.GetService<TelegramMiniAppPolicy>(),
                provider.GetService<MessengerAvailability>(),
                provider.GetKeyedService<TelegramMiniAppPolicy>(MessengerPlatform.Bale),
                provider.GetService<ChatScreenerOptions>()));
        services.AddOptions<FinancialCopilot.Application.AI.ProductGuide.ProductGuideOptions>()
            .BindConfiguration(FinancialCopilot.Application.AI.ProductGuide.ProductGuideOptions.SectionName)
            .Validate(options => { options.Validate(); return true; })
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<IOptions<FinancialCopilot.Application.AI.ProductGuide.ProductGuideOptions>>().Value);
        AddHelpAssistant(services);
        services.AddSingleton<IAssistantHelpReplyComposer, AssistantHelpReplyComposer>();
        services.AddScoped<IConversationalCapabilityExecutor, AssistantHelpCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, UnavailableTopicCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, MonthlyActivityTrendCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, MonthlyProductComparisonCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, SymbolMetricLookupCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, ProductRevenueMixCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, ProductSalesValueCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, ProductSalesTrendCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, FinancialStatementTableCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, FinancialStatementAnalysisCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, FinancialStatementValueSearchCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, DisclosureListingCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, MonthlySalesQualityCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, PsGaugeCapabilityExecutor>();
        // Feature 159 change «max-plan-full-analysis-text»: without billing nobody gets the whole analysis text.
        services.AddScoped<IComprehensiveAnalysisFullTextEntitlement>(provider =>
            provider.GetService<ICustomerAccountRepository>() is { } customerAccounts &&
            provider.GetService<IPlanCapabilityService>() is { } planCapabilities
                ? new ComprehensiveAnalysisFullTextEntitlement(
                    customerAccounts, planCapabilities,
                    provider.GetRequiredService<ILogger<ComprehensiveAnalysisFullTextEntitlement>>())
                : new NoComprehensiveAnalysisFullTextEntitlement());
        services.AddScoped<IConversationalCapabilityExecutor, ComprehensiveAnalysisCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, StockScreeningCapabilityExecutor>();
        services.AddScoped<IConversationalCapabilityExecutor, PersonalizedInsightExplanationCapabilityExecutor>();
        services.AddOptions<IndustryRelativeValuationOptions>()
            .BindConfiguration(IndustryRelativeValuationOptions.SectionName)
            .Validate(options => options.IsValid(out _), "IndustryRelativeValuation options are invalid.")
            .ValidateOnStart();
        services.AddScoped<IIndustryRelativeValuationReadRepository, IndustryRelativeValuationReadRepository>();
        services.AddOptions<IndustryRelativeValuationReadOptions>()
            .BindConfiguration(IndustryRelativeValuationReadOptions.SectionName)
            .Validate(options =>
                options.DefaultResultLimit is >= 1 and <= 100 &&
                options.MaximumResultLimit is >= 1 and <= 1000 &&
                options.DefaultResultLimit <= options.MaximumResultLimit,
                "Industry relative valuation read limits are invalid.")
            .ValidateOnStart();
        services.AddScoped<IndustryRelativeValuationReadOptions>(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<IndustryRelativeValuationReadOptions>>().Value);
        services.AddScoped<IIndustryRelativeValuationSemanticResolver, IndustryRelativeValuationSemanticAdapter>();
        services.AddScoped<IConversationalCapabilityExecutor>(provider => new IndustryRelativeValuationCapabilityExecutor(provider.GetRequiredService<IIndustryRelativeValuationReadRepository>(), "symbol_vs_industry_relative_valuation"));
        services.AddScoped<IConversationalCapabilityExecutor>(provider => new IndustryRelativeValuationCapabilityExecutor(provider.GetRequiredService<IIndustryRelativeValuationReadRepository>(), "industry_relative_valuation_ranking"));
        services.AddScoped<IConversationalCapabilityExecutor>(provider => new IndustryRelativeValuationCapabilityExecutor(provider.GetRequiredService<IIndustryRelativeValuationReadRepository>(), "industry_relative_valuation_summary"));
        services.AddScoped<IConversationalCapabilityExecutor>(provider => new IndustryRelativeValuationCapabilityExecutor(provider.GetRequiredService<IIndustryRelativeValuationReadRepository>(), "symbol_pair_within_industry"));
        // Feature 178 slice 2: prompt v3, the model's corrected symbols and the one question rewrite. Defaults live in code.
        services.AddOptions<QuestionUnderstandingOptions>()
            .BindConfiguration(QuestionUnderstandingOptions.SectionName)
            .Validate(options => options.IsValid(out _), "QuestionUnderstanding settings are invalid: RewriteTimeoutMilliseconds 500-15000, RewriteMinimumConfidence 0-1, RewriteMaxOutputTokens 100-4000.")
            .ValidateOnStart();
        services.AddSingleton<QuestionUnderstandingOptions>(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<QuestionUnderstandingOptions>>().Value);
        services.AddSingleton<IQuestionRewriteProvider, LlmQuestionRewriteProvider>();
        // Feature 196: Semantic Intent Layer with the options pack only. Mode Off by default (exactly today's behavior).
        services.AddOptions<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions>()
            .BindConfiguration(FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions.SectionName)
            .Validate(options => options.IsValid(out _), "SemanticIntent settings are invalid: see SemanticIntentOptions.IsValid for the allowed ranges.")
            .ValidateOnStart();
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions>(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions>>().Value);
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.IIntentDomainPack, FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionsIntentPack>();
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.IIntentDomainPackRegistry>(provider =>
            new FinancialCopilot.Application.AI.SemanticIntent.IntentDomainPackRegistry(
                provider.GetServices<FinancialCopilot.Application.AI.SemanticIntent.IIntentDomainPack>()));
        services.AddSingleton(provider => new FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentCircuit(
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentOptions>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentShadowQueue>();
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.IIntentExtractor, FinancialCopilot.Infrastructure.AI.SemanticIntent.LlmIntentExtractor>();
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.ISemanticIntentTelemetrySink, FinancialCopilot.Infrastructure.AI.SemanticIntent.LoggingSemanticIntentTelemetrySink>();
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.SemanticIntentCoordinator>();
        services.AddHostedService<FinancialCopilot.Infrastructure.AI.SemanticIntent.SemanticIntentShadowWorker>();
        // Feature 196 task 10.1: the turn log behind the admin tab «درک پرسش اختیار».
        services.AddSingleton<FinancialCopilot.Infrastructure.AI.SemanticIntent.SemanticIntentTurnQueue>();
        services.AddScoped<FinancialCopilot.Application.AI.SemanticIntent.ISemanticIntentTurnStore, FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreSemanticIntentTurnStore>();
        services.AddScoped<FinancialCopilot.Application.AI.SemanticIntent.ISemanticIntentTurnQueries, FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreSemanticIntentTurnQueries>();
        services.AddHostedService<FinancialCopilot.Infrastructure.AI.SemanticIntent.SemanticIntentTurnWriter>();
        services.AddSingleton<IQueryInterpretationProposalProvider, LlmQueryInterpretationProposalProvider>();
        services.AddSingleton<HybridCapabilityInterpreter>();
        services.AddSingleton<CapabilityRegistryProjection>();
        // Feature 178: entity-resolution settings and the in-memory symbol catalog. Defaults live in code.
        services.AddOptions<CanonicalEntityResolutionOptions>()
            .BindConfiguration(CanonicalEntityResolutionOptions.SectionName)
            .Validate(options => options.IsValid(out _), "CanonicalEntityResolution settings are invalid: MaxCandidates 1-10, FuzzyCandidateThreshold 0.5-1, MaxTypoCandidates 1-5, CatalogRefreshMinutes 0-1440, CatalogMaxStaleMinutes between the refresh interval and 10080.")
            .ValidateOnStart();
        // TryAdd: CyclicalWaves chat mode registers its own loader (its tickers, never the Companies table).
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters.ISymbolCatalogLoader, FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters.EfCoreSymbolCatalogLoader>(services);
        services.AddSingleton<ISymbolCatalog, FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters.CachedSymbolCatalog>();
        services.AddScoped<CanonicalEntityResolutionOptions>(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CanonicalEntityResolutionOptions>>().Value);
        services.Configure<ConversationTaskStateOptions>(configuration.GetSection(ConversationTaskStateOptions.SectionName));
        services.AddSingleton<IConversationTaskStateTelemetrySink, LoggingConversationTaskStateTelemetrySink>();
        services.AddScoped<ICanonicalQueryEntityResolver, CanonicalQueryEntityResolver>();
        services.AddScoped<ICanonicalQueryProductResolver, CompanyScopedProductResolver>();
        services.AddScoped<ICanonicalQueryIndustryResolver>(provider =>
            (ICanonicalQueryIndustryResolver)provider.GetRequiredService<ICanonicalQueryEntityResolver>());
        services.AddScoped<ICapabilitySlotValidator, CapabilitySlotValidator>();
        services.AddSingleton<ISemanticQueryFrameEnricher, SemanticQueryFrameEnricher>();
        services.AddScoped<ICanonicalCompanyRouteAdapter, CanonicalCompanyRouteAdapter>();
        services.AddSingleton<IAiModelExecutionService, AiModelExecutionService>();

        // Feature 141 uses the packaged, integrity-checked catalog for both navigation and SQL compilation.
        // Some hosts (such as the background Worker) share this infrastructure registration but do
        // not activate Feature 141. Only require its packaged catalog paths when it is enabled.
        if (configuration.GetValue<bool>("Feature141:Enabled"))
        {
            services.AddSingleton(_ =>
            {
                var defaults = new SchemaNavigatorBudgets();
                int ReadInt(string key, int fallback) => int.TryParse(configuration[$"Feature141:SchemaNavigator:Budgets:{key}"], out var value) ? value : fallback;
                TimeSpan? ReadDuration(string key, TimeSpan? fallback) =>
                    TimeSpan.TryParse(configuration[$"Feature141:SchemaNavigator:Budgets:{key}"], out var value) ? value : fallback;
                decimal? ReadCost() => decimal.TryParse(configuration["Feature141:SchemaNavigator:Budgets:MaximumProviderCost"], out var value) ? value : null;
                return defaults with
                {
                    MaximumModelCalls = ReadInt(nameof(defaults.MaximumModelCalls), defaults.MaximumModelCalls),
                    MaximumNavigationCalls = ReadInt(nameof(defaults.MaximumNavigationCalls), defaults.MaximumNavigationCalls),
                    MaximumExpansionDepth = ReadInt(nameof(defaults.MaximumExpansionDepth), defaults.MaximumExpansionDepth),
                    MaximumCatalogContextTokens = ReadInt(nameof(defaults.MaximumCatalogContextTokens), defaults.MaximumCatalogContextTokens),
                    MaximumInputTokens = ReadInt(nameof(defaults.MaximumInputTokens), defaults.MaximumInputTokens),
                    MaximumHierarchyContextCharacters = ReadInt(nameof(defaults.MaximumHierarchyContextCharacters), defaults.MaximumHierarchyContextCharacters),
                    MaximumInputCharacters = ReadInt(nameof(defaults.MaximumInputCharacters), defaults.MaximumInputCharacters),
                    InitialOutputTokens = ReadInt(nameof(defaults.InitialOutputTokens), defaults.InitialOutputTokens),
                    MaximumOutputTokens = ReadInt(nameof(defaults.MaximumOutputTokens), defaults.MaximumOutputTokens),
                    MaximumTotalOutputTokens = ReadInt(nameof(defaults.MaximumTotalOutputTokens), defaults.MaximumTotalOutputTokens),
                    MaximumRetryAttempts = ReadInt(nameof(defaults.MaximumRetryAttempts), defaults.MaximumRetryAttempts),
                    PerCallTimeout = ReadDuration(nameof(defaults.PerCallTimeout), defaults.PerCallTimeout),
                    TotalTimeout = ReadDuration(nameof(defaults.TotalTimeout), defaults.TotalTimeout),
                    MaximumProviderCost = ReadCost(),
                    MaximumFanOut = ReadInt(nameof(defaults.MaximumFanOut), defaults.MaximumFanOut)
                };
            });
            string ResolveFeature141Path(string key)
            {
                var configured = configuration[key];
                if (string.IsNullOrWhiteSpace(configured))
                    throw new InvalidOperationException($"{key} must be configured before activating Feature 141.");
                if (Path.IsPathFullyQualified(configured)) return configured;
                var packaged = Path.GetFullPath(configured, AppContext.BaseDirectory);
                if (File.Exists(packaged) || Directory.Exists(packaged)) return packaged;
                return Path.GetFullPath(configured);
            }

            var feature141HierarchyPath = ResolveFeature141Path("Feature141:SchemaNavigator:HierarchyPath");
            var feature141CatalogPath = ResolveFeature141Path("Feature141:SchemaNavigator:CatalogPath");
            services.AddSingleton(_ => new JsonCatalogNavigationHierarchyProvider(
                feature141HierarchyPath, feature141CatalogPath));
            services.AddSingleton(_ => new StructuredQueryCatalogSnapshotBuilder().Build(
                feature141CatalogPath, feature141HierarchyPath));
            services.AddSingleton<ICatalogNavigationHierarchyProvider>(provider => provider.GetRequiredService<JsonCatalogNavigationHierarchyProvider>());
            services.AddSingleton<ICatalogNavigationOutlineProvider>(provider => provider.GetRequiredService<JsonCatalogNavigationHierarchyProvider>());
            services.AddSingleton<ISchemaContextExpander>(provider => provider.GetRequiredService<JsonCatalogNavigationHierarchyProvider>());
            services.AddSingleton<ISchemaContextCompletenessValidator, SchemaContextCompletenessValidator>();
            services.AddSingleton<LlmVectorlessSchemaNavigator>();
            services.AddSingleton<IVectorlessSchemaNavigator>(provider => provider.GetRequiredService<LlmVectorlessSchemaNavigator>());
            services.AddSingleton<IQuestionSchemaRequirementsExtractor>(provider => provider.GetRequiredService<LlmVectorlessSchemaNavigator>());
            services.AddSingleton<IStructuredQueryPlanBuilder, StructuredQueryPlanBuilder>();
            services.AddSingleton<IStructuredQueryPlanValidator>(_ => new StructuredQueryPlanValidator(executionEnabled: true));
            services.AddSingleton<IStructuredQueryCompiler, StructuredQueryCompiler>();
            services.AddSingleton<IPersianStructuredQueryResponseGenerator, PersianStructuredQueryResponseGenerator>();
            services.AddSingleton<IReviewedCompanyPopulationResolver>(_ => new ReviewedCompanyPopulationResolver(
                configuration.GetSection("Feature141:ReviewedCompanyPopulations").Get<List<ReviewedCompanyPopulation>>() ?? []));
            services.AddSingleton<IReviewedProductEquivalenceResolver>(_ => new ReviewedProductEquivalenceResolver(
                configuration.GetSection("Feature141:ReviewedProductEquivalenceGroups").Get<List<ReviewedProductEquivalenceGroup>>() ?? []));
            services.AddSingleton<IReviewedProductConceptResolver>(_ => new ReviewedProductConceptResolver(
                configuration.GetSection("Feature141:ProductCatalog:Concepts").Get<List<ReviewedProductConcept>>() ?? []));
            services.AddSingleton<IAuthorizedCompanyDiscoveryScopeResolver>(_ => new AuthorizedCompanyDiscoveryScopeResolver(
                configuration.GetSection("Feature141:CompanyDiscoveryScopes").Get<List<AuthorizedCompanyDiscoveryScope>>() ?? []));
            services.AddScoped<IStructuredQueryCompanyBinder, StructuredQueryCompanyBinder>();
            services.AddScoped<IStructuredQueryProductBinder, StructuredQueryProductBinder>();
            services.AddOptions<StructuredQueryExecutionOptions>()
                .BindConfiguration(StructuredQueryExecutionOptions.SectionName)
                .PostConfigure(options =>
                {
                    options.Enabled = configuration.GetValue<bool>("Feature141:Enabled");
                    options.ConnectionString = configuration.GetConnectionString("Feature141ReadOnly") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(options.ConnectionString)) return;
                    NpgsqlConnectionStringBuilder builder;
                    try
                    {
                        builder = new NpgsqlConnectionStringBuilder(options.ConnectionString);
                    }
                    catch (ArgumentException)
                    {
                        // Never allow parser exceptions to echo a connection string into startup logs.
                        throw new InvalidOperationException(
                            "Feature141:QueryExecution requires a valid ConnectionStrings:Feature141ReadOnly value.");
                    }
                    if (string.IsNullOrWhiteSpace(options.DesignatedDatabase))
                        options.DesignatedDatabase = builder.Database ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(options.ReadOnlyRole))
                        options.ReadOnlyRole = builder.Username ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(options.AuthorizationProvenance))
                        options.AuthorizationProvenance = "feature141:catalog-backed-runtime-v1";
                })
                .ValidateOnStart();
            services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<StructuredQueryExecutionOptions>,
                StructuredQueryExecutionOptionsValidator>();
            services.AddSingleton<CatalogStructuredQueryAuthorizer>();
            services.AddSingleton<IStructuredQueryAuthorizer>(provider =>
                provider.GetRequiredService<CatalogStructuredQueryAuthorizer>());
            services.AddSingleton<IDevelopmentStructuredQueryAuthorizer, DevelopmentStructuredQueryAuthorizer>();
            services.AddScoped<IReadOnlyStructuredQueryExecutor, NpgsqlReadOnlyStructuredQueryExecutor>();
            services.AddScoped<IOfflineStructuredQueryPlanningService, OfflineStructuredQueryPlanningService>();
            services.AddScoped<Feature141ChatQueryService>();
            services.AddScoped<IConversationalCapabilityExecutor, RegisteredFinancialSourceCapabilityExecutor>();
        }

        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();
        services.AddScoped<IConversationTaskStateRepository, ConversationTaskStateRepository>();
        services.AddScoped<IConversationTaskStateService>(provider => new ConversationTaskStateService(
            provider.GetRequiredService<IConversationTaskStateRepository>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ConversationTaskStateOptions>>().Value,
            provider.GetRequiredService<IConversationTaskStateTelemetrySink>()));
        services.AddScoped<IConversationDialogueGate, ConversationDialogueGate>();
        services.AddScoped<EfCoreMemoryRecordRepository>();
        services.AddScoped<IMemoryConsentService, EfCoreMemoryConsentService>();
        services.AddScoped<IMemoryAuditService, EfCoreMemoryAuditService>();
        services.AddScoped<IMemoryControlService, EfCoreMemoryControlService>();
        services.AddScoped<IMemoryContextProvider, EfCoreMemoryContextProvider>();
        services.AddSingleton<IMemoryProtectionPolicy, ConsentAwareMemoryProtectionPolicy>();
        services.AddScoped<IAiIntentDetector, LlmAiIntentDetector>();
        services.AddScoped<IComprehensiveAnalysisQueryParser, LlmComprehensiveAnalysisQueryParser>();
        services.AddScoped<ISymbolLookupParser, LlmSymbolLookupParser>();
        services
            .AddOptions<MonthlyActivityLookupOptions>()
            .BindConfiguration(MonthlyActivityLookupOptions.SectionName);
        services.AddScoped<EfCoreSymbolMetricLookupService>();
        services.AddScoped<ILegacySymbolMetricLookupService>(provider =>
            provider.GetRequiredService<EfCoreSymbolMetricLookupService>());
        services.AddScoped<SnapshotMonthlyActivitySymbolMetricLookupService>();
        services.AddScoped<ISnapshotMonthlyActivitySymbolMetricLookupService>(provider =>
            provider.GetRequiredService<SnapshotMonthlyActivitySymbolMetricLookupService>());
        services.AddScoped<ISymbolMetricLookupService, SwitchableMonthlyActivitySymbolMetricLookupService>();
        // Feature 204 phase 4: Market Filter Expressions in the chat screener (switch off by default).
        services.AddOptions<ChatScreenerOptions>()
            .BindConfiguration(ChatScreenerOptions.SectionName)
            .Validate(options => options.IsValid, "ChatScreener: RepairAttempts must be 0–2 and LiveEvalLimit 1–200.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ChatScreenerOptions>>().Value);
        services.AddScoped<IScannerQueryParser, LlmScannerQueryParser>();
        // Feature 204 phase 4 task 11: admin live eval of the parser with expressions on (no market data, no billing).
        services.AddScoped(provider => new FinancialCopilot.Application.Scanner.Evaluation.ChatScreenerEvaluation(
            provider.GetRequiredService<IAiModelExecutionService>(),
            provider.GetRequiredService<IMetricAliasResolver>(),
            provider.GetRequiredService<IScannerQueryPlanValidator>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ChatScreenerOptions>(),
            provider.GetService<FinancialCopilot.Application.DataTools.DataToolsOptions>() ?? new FinancialCopilot.Application.DataTools.DataToolsOptions()));
        services.AddSingleton<FinancialCopilot.Application.Scanner.Evaluation.IChatScreenerEvalRunner,
            FinancialCopilot.Infrastructure.Financial.Scanner.ChatScreenerEvalRunner>();
        // Feature 217 phase 0: offline eval of the semantic front door (endpoint off by default). Production chat never
        // resolves these; the reader has its own circuit, so its failures never touch the chat circuit (review R11).
        services.AddOptions<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions>()
            .BindConfiguration(FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions.SectionName)
            .Validate(options => options.IsValid(out _), "SemanticFrontDoor settings are invalid: see SemanticFrontDoorOptions.IsValid for the allowed ranges.")
            .ValidateOnStart();
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions>>().Value);
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorPromptSource>(provider =>
        {
            var registry = provider.GetRequiredService<IConversationalCapabilityRegistry>();
            var dataTools = provider.GetService<FinancialCopilot.Application.DataTools.DataToolsOptions>() ?? new FinancialCopilot.Application.DataTools.DataToolsOptions();
            // Report Discussion is offered while its own switch is on (the unbound default is off).
            var reportDiscussion = provider
                .GetRequiredService<IOptions<FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionOptions>>().Value;
            var conversationRoutes = reportDiscussion.Enabled
                ? new HashSet<string>(StringComparer.Ordinal) { FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionExecutionRoute.Code }
                : new HashSet<string>(StringComparer.Ordinal);
            return new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorPromptSource(() =>
                FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorPrompt.Build(
                    FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorIntentCatalog.Default.Offered(registry, conversationRoutes),
                    FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorMetricCatalog.Default,
                    new FinancialCopilot.Application.DataTools.DescribeFilterLanguageTool(dataTools).Execute()));
        });
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorEntityLookup>(provider =>
            new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SymbolCatalogEntityLookup(provider.GetRequiredService<ISymbolCatalog>()));
        services.AddSingleton(provider => new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorValidator(
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorEntityLookup>(),
            FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorMetricCatalog.Default));
        services.AddSingleton(provider => new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorReader(
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.IIntentExtractor>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorValidator>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorPromptSource>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddSingleton(_ => new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.FrontDoorScorer(
            FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorIntentCatalog.Default));
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.IFrontDoorEvalPacer>(provider =>
            new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.TimeProviderPacer(provider.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddSingleton(provider => new FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.FrontDoorEvaluation(
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.FrontDoorReader>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.FrontDoorScorer>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorPromptSource>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.IFrontDoorEvalPacer>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddSingleton<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation.IFrontDoorEvalRunner,
            FinancialCopilot.Infrastructure.AI.SemanticIntent.FrontDoor.FrontDoorEvalRunner>();
        services.AddScoped<IScannerQueryPlanValidator, ScannerQueryPlanValidator>();
        services.AddScoped<IScannerResultColumnPolicy, ScannerResultColumnPolicy>();
        services.AddScoped<IScannerResultRanker, ScannerResultRanker>();
        services.AddScoped<IMarketQuoteResolver, ProviderMarketQuoteResolver>();
        services.AddScoped<IScannerExecutionService, EfCoreScannerExecutionService>();
        services.AddSingleton<ISalesGrowthScannerTelemetrySink, LoggingSalesGrowthScannerTelemetrySink>();
        services.AddScoped<IConfidenceScoreCalculator, ConfidenceScoreCalculator>();
        services.AddScoped<IConfidenceScoringService, ConfidenceScoringService>();
        services.AddSingleton<IConfidenceScoringAuditSink, LoggingConfidenceScoringAuditSink>();
        services.AddScoped<IScannerExplanationGenerator, LlmScannerExplanationGenerator>();
        services.AddScoped<IExplainableAnswerBuilder, ExplainableAnswerBuilder>();
        services.AddScoped<IBillingFacadeHook, AiFacadeBillingHook>();

        // Deterministic prose + numeric consistency protection. Shared by V1 and V2 so the LLM can
        // never report a metric value that disagrees with the deterministic structured table.
        services.AddSingleton<MetricDisplayNameResolver>();
        services.AddSingleton<ISymbolLookupProseBuilder, SymbolLookupProseBuilder>();
        services.AddSingleton<IAnswerConsistencyWarningSink, LoggingAnswerConsistencyWarningSink>();
        services.AddSingleton<IAnswerConsistencyValidator, AnswerConsistencyValidator>();

        services.Configure<AiOrchestrationOptions>(
            configuration.GetSection(AiOrchestrationOptions.SectionName));
        // Feature 154 routing is V2-only; the shared semantic components behave as before in V1 mode (POLICY-V1-FREEZE).
        services.AddSingleton(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOrchestrationOptions>>().Value.Mode == AiOrchestrationMode.MicrosoftAgentFrameworkV2
                ? FinancialCopilot.Application.AI.Orchestration.Feature154RoutingScope.V2
                : FinancialCopilot.Application.AI.Orchestration.Feature154RoutingScope.V1Frozen);
        services.AddSingleton(provider => new FinancialCopilot.Application.AI.Orchestration.Feature161CashFlowRoutingScope(
            configuration.GetValue<bool>($"{CashFlowReportOptions.SectionName}:Enabled"),
            provider.GetRequiredService<FinancialCopilot.Application.AI.Orchestration.Feature154RoutingScope>()));

        var orchestrationMode = configuration
            .GetSection(AiOrchestrationOptions.SectionName)
            .GetValue<AiOrchestrationMode>("Mode", AiOrchestrationMode.V1);

        if (orchestrationMode == AiOrchestrationMode.MicrosoftAgentFrameworkV2)
        {
            services.AddScoped<ScannerToolAdapter>();
            services.AddScoped<SymbolLookupToolAdapter>();
            services.AddScoped<ComprehensiveAnalysisToolAdapter>();
            services.AddScoped<ExplainableAnswerAdapter>();
            services.AddScoped<MemoryContextAdapter>();
            // Feature 081 change «period-analysis-feature-flag»: on unless FinancialStatementPeriodAnalysis:Enabled is false.
            services.AddOptions<FinancialCopilot.Application.AI.Orchestration.FinancialStatementPeriodAnalysisOptions>()
                .BindConfiguration(FinancialCopilot.Application.AI.Orchestration.FinancialStatementPeriodAnalysisOptions.SectionName);
            services.AddSingleton(provider => provider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Application.AI.Orchestration.FinancialStatementPeriodAnalysisOptions>>().Value);
            services.AddScoped<BillingFunctions>();
            services.AddScoped<MessagePersistenceFunction>();
            services.AddScoped<FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTimer>();
            services.AddScoped<MissingAnswerFeedbackFunction>();
            services.AddSingleton<FinancialCopilotAgentFactory>(sp =>
                new FinancialCopilotAgentFactory(sp.GetService<ILoggerFactory>()));
            services.AddScoped<FinancialCopilotAgentWorkflowRunner>();
            // Feature 162 Report Discussion: V2 only, off unless ReportDiscussion:Enabled is true.
            services.AddOptions<FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionOptions>()
                .BindConfiguration(FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionOptions.SectionName)
                .Validate(options => { options.Validate(); return true; })
                .ValidateOnStart();
            services.AddSingleton(provider => provider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionOptions>>().Value);
            services.AddScoped<FinancialCopilot.Application.AI.ReportDiscussion.IReportDiscussionMessageReader, ReportDiscussionMessageReader>();
            services.AddScoped<FinancialCopilot.Application.AI.ReportDiscussion.IReportDiscussionModel, FinancialCopilot.Application.AI.ReportDiscussion.LlmReportDiscussionModel>();
            // Change «sol-deep-analysis-web-search»: the routing and analysis calls, used only with GroundedAnalysis:Enabled.
            services.AddScoped<FinancialCopilot.Application.AI.ReportDiscussion.IReportDiscussionAnalysisModel, FinancialCopilot.Application.AI.ReportDiscussion.LlmReportDiscussionAnalysisModel>();
            services.AddScoped<IGroundedAnalysisBalanceReader, FinancialCopilot.Infrastructure.Billing.GroundedAnalysisBalanceReader>();
            services.AddScoped<GroundedAnalysisHintFactory>();
            // Change «local-company-data-context»: the company data pack of 162 and 163 analyses, read through the
            // existing chat query use cases on the request scope.
            services.AddScoped(provider => new CompanyAnalysisDataPackLoader(
                provider.GetRequiredService<IFinancialStatementTableQueryUseCase>(),
                provider.GetRequiredService<IMonthlyActivityTrendQueryUseCase>(),
                provider.GetRequiredService<GroundedAnalysisOptions>(),
                configuration.GetValue<bool>($"{CashFlowReportOptions.SectionName}:Enabled"),
                provider.GetService<FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalOverviewCardReader>()));
            services.AddScoped<FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionHandler>();
            // Feature 163 Symbol-Grounded Fallback: V2 only, off unless SymbolGroundedFallback:Enabled is true.
            services.AddOptions<FinancialCopilot.Application.AI.SymbolGroundedFallback.SymbolGroundedFallbackOptions>()
                .BindConfiguration(FinancialCopilot.Application.AI.SymbolGroundedFallback.SymbolGroundedFallbackOptions.SectionName)
                .Validate(options => { options.Validate(); return true; })
                .ValidateOnStart();
            services.AddSingleton(provider => provider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Application.AI.SymbolGroundedFallback.SymbolGroundedFallbackOptions>>().Value);
            services.AddSingleton(new FinancialCopilot.Application.AI.SymbolGroundedFallback.SymbolGroundedFallbackOffers(
                configuration.GetValue<bool>($"{CashFlowReportOptions.SectionName}:Enabled")));
            services.AddScoped<FinancialCopilot.Application.AI.SymbolGroundedFallback.ISymbolGroundedFallbackModel, FinancialCopilot.Application.AI.SymbolGroundedFallback.LlmSymbolGroundedFallbackModel>();
            services.AddScoped<FinancialCopilot.Application.AI.SymbolGroundedFallback.SymbolGroundedFallbackHandler>();
            // Feature 186: the guide answer on the generic non-answer; a model call only while ProductGuide:Enabled is true.
            services.AddSingleton<FinancialCopilot.Application.AI.ProductGuide.IProductGuideUsageCounter,
                FinancialCopilot.Application.AI.ProductGuide.InMemoryProductGuideUsageCounter>();
            // Feature 194 slice 4: the help engine once its primary provider has a key, else the chat's model path.
            services.AddScoped<FinancialCopilot.Application.AI.ProductGuide.LlmProductGuideAnswerModel>();
            services.AddScoped<FinancialCopilot.Application.AI.ProductGuide.HelpEngineProductGuideAnswerModel>();
            services.AddScoped<FinancialCopilot.Application.AI.ProductGuide.IProductGuideAnswerModel>(provider =>
                new FinancialCopilot.Application.AI.ProductGuide.ProductGuideAnswerModelSelector(
                    provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>(),
                    provider.GetRequiredService<FinancialCopilot.Application.AI.ProductGuide.HelpEngineProductGuideAnswerModel>,
                    provider.GetRequiredService<FinancialCopilot.Application.AI.ProductGuide.LlmProductGuideAnswerModel>));
            services.AddScoped<FinancialCopilot.Application.AI.ProductGuide.ProductGuideFallbackHandler>();
            services.AddScoped<FinancialCopilotWorkflowDefinition>();
            services.AddScoped<IAiQueryOrchestrationService,
                MicrosoftAgentFrameworkAiQueryOrchestrationService>();
        }
        else
        {
            services.AddScoped<IAiQueryOrchestrationService, AiQueryOrchestrationService>();
        }

        // Evaluation framework â€” internal quality infrastructure, no public API surface.
        services.AddSingleton<IEvaluationDatasetRepository, SeedEvaluationDatasetRepository>();
        services.AddSingleton<IEvaluationRunRepository, InMemoryEvaluationRunRepository>();
        services.AddSingleton<IPromptVersionRegistry, NoOpPromptVersionRegistry>();
        services.AddSingleton<IInterpretationScorer, InterpretationScorer>();
        services.AddSingleton<IClarificationScorer, ClarificationScorer>();
        services.AddSingleton<IEvidenceCompletenessScorer, EvidenceCompletenessScorer>();
        services.AddSingleton<IConfidenceProtectionScorer, ConfidenceProtectionScorer>();
        services.AddSingleton<IRegressionReporter, RegressionReporter>();
        services.AddScoped<IAiEvaluationRunner, AiEvaluationRunner>();

        // EBIT = NET_PROFIT + FINANCE_COSTS + INCOME_TAX (additive composite).
        services.AddSingleton<IFinancialMetricCalculator>(_ => new AdditiveCompositeMetricCalculator(
            new MetricCode("EBIT"),
            [new MetricCode("NET_PROFIT"), new MetricCode("FINANCE_COSTS"), new MetricCode("INCOME_TAX")]));

        // Growth calculators â€” existing NET_PROFIT and MONTHLY_SALES.
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(
            new MetricCode("NET_PROFIT_GROWTH_YOY"),
            new MetricCode("NET_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(
            new MetricCode("NET_PROFIT_GROWTH_QOQ"),
            new MetricCode("NET_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(
            new MetricCode("MONTHLY_SALES_GROWTH_YOY"),
            new MetricCode("MONTHLY_SALES")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(
            new MetricCode("MONTHLY_SALES_GROWTH_MOM"),
            new MetricCode("MONTHLY_SALES")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new TrailingTwelveMonthSumMetricCalculator(
            new MetricCode("TTM_SALES"),
            new MetricCode("MONTHLY_SALES"),
            requiredObservationCount: 12));
        // Spec 057: identity persistence of monthly-activity aggregates â€” a single-component
        // additive composite selects the source observation matching each monthly period, so one
        // DerivedMetrics row exists per company-month and the symbol lookup can answer
        // Â«Ø¢Ø®Ø±ÛŒÙ† ÙØ±ÙˆØ´ / Ù…Ù‚Ø¯Ø§Ø± ÙØ±ÙˆØ´ / Ù†Ø±Ø® ÙØ±ÙˆØ´ / Ù…Ù‚Ø¯Ø§Ø± ØªÙˆÙ„ÛŒØ¯Â» from the latest month.
        foreach (var monthlyCode in new[]
        {
            "MONTHLY_SALES", "MONTHLY_SALES_YTD", "MONTHLY_SALES_YTD_PREVIOUS_MONTH",
            "MONTHLY_SALES_QUANTITY", "MONTHLY_PRODUCTION_QUANTITY", "MONTHLY_SALES_RATE"
        })
        {
            var captured = new MetricCode(monthlyCode);
            services.AddSingleton<IFinancialMetricCalculator>(_ =>
                new AdditiveCompositeMetricCalculator(captured, [captured]));
        }
        services.AddSingleton<IFinancialMetricCalculator>(_ => new TrailingTwelveMonthSumMetricCalculator(
            new MetricCode("TTM_EARNINGS"),
            new MetricCode("NET_PROFIT"),
            requiredObservationCount: 4));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new EarningsPerShareMetricCalculator(
            new MetricCode("TTM_EPS"),
            new MetricCode("TTM_EARNINGS"),
            new MetricCode("SHARES_OUTSTANDING")));
        foreach (var cyclicalWavesBaseCode in new[]
        {
            "REVENUE", "NET_PROFIT", "GROSS_PROFIT", "OPERATING_PROFIT"
        })
        {
            var captured = new MetricCode(cyclicalWavesBaseCode);
            services.AddSingleton<IFinancialMetricCalculator>(_ =>
                new SourceLineItemPassthroughMetricCalculator(captured, captured));
        }
        // PE_TTM / PS_TTM: use vendor-supplied CyclicalWaves ratio snapshot until LATEST_PRICE and
        // SHARES_OUTSTANDING become available from market data, at which point replace with
        // ValuationRatioMetricCalculator(PE_TTM, LATEST_PRICE, TTM_EPS).
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("PE_TTM"),
            new MetricCode("PE_RATIO")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("PS_TTM"),
            new MetricCode("PS_RATIO")));

        // CyclicalWaves pre-computed average metrics â€” passthrough from line items â†’ DerivedMetrics.
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("AVG_4Q_REVENUE"),
            new MetricCode("AVG_4Q_REVENUE")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("AVG_12M_MONTHLY_SALES"),
            new MetricCode("AVG_12M_MONTHLY_SALES")));

        // CyclicalWaves margin snapshots â€” passthrough from FinancialStatementLineItems â†’ DerivedMetrics.
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("NET_PROFIT_MARGIN"),
            new MetricCode("NET_PROFIT_MARGIN")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("GROSS_PROFIT_MARGIN"),
            new MetricCode("GROSS_PROFIT_MARGIN")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new SourceLineItemPassthroughMetricCalculator(
            new MetricCode("OPERATING_PROFIT_MARGIN"),
            new MetricCode("OPERATING_PROFIT_MARGIN")));

        // CodalDB-derived YoY growth calculators (use cumulative ThreeMonths input, shifted âˆ’12 months).
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("REVENUE_GROWTH_YOY"),          new MetricCode("REVENUE")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("GROSS_PROFIT_GROWTH_YOY"),     new MetricCode("GROSS_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("OPERATING_PROFIT_GROWTH_YOY"), new MetricCode("OPERATING_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EPS_GROWTH_YOY"),              new MetricCode("EPS")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EBIT_GROWTH_YOY"),             new MetricCode("EBIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EQUITY_GROWTH_YOY"),           new MetricCode("TOTAL_EQUITY")));

        // CodalDB-derived QoQ growth calculators (input must be discrete ThreeMonths via CodalDiscreteQuarterDeriver).
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("REVENUE_GROWTH_QOQ"),          new MetricCode("REVENUE")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("GROSS_PROFIT_GROWTH_QOQ"),     new MetricCode("GROSS_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("OPERATING_PROFIT_GROWTH_QOQ"), new MetricCode("OPERATING_PROFIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EPS_GROWTH_QOQ"),              new MetricCode("EPS")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EBIT_GROWTH_QOQ"),             new MetricCode("EBIT")));
        services.AddSingleton<IFinancialMetricCalculator>(_ => new PercentageGrowthMetricCalculator(new MetricCode("EQUITY_GROWTH_QOQ"),           new MetricCode("TOTAL_EQUITY")));

        services.AddSingleton<FinancialMetricRegistry>(provider =>
            new FinancialMetricRegistry(
                PhaseOneFinancialSemanticCatalog.Definitions,
                provider.GetServices<IFinancialMetricCalculator>()));
        services.AddSingleton<IFinancialMetricRegistry>(provider =>
            provider.GetRequiredService<FinancialMetricRegistry>());
        services.AddSingleton<IMetricDependencyResolver>(provider =>
            provider.GetRequiredService<FinancialMetricRegistry>());
        services.AddSingleton<MetricAliasResolver>();
        services.AddSingleton<IMetricAliasExpressionNormalizer, DefaultMetricAliasExpressionNormalizer>();
        services.AddScoped<IDynamicMetricAliasRepository, EfCoreDynamicMetricAliasRepository>();
        services.AddScoped<IMetricAliasCandidateRepository, EfCoreMetricAliasCandidateRepository>();
        services.AddSingleton<CompositeMetricAliasResolver>(provider =>
            new CompositeMetricAliasResolver(
                provider.GetRequiredService<IServiceScopeFactory>(),
                provider.GetRequiredService<MetricAliasResolver>(),
                provider.GetRequiredService<IMetricAliasExpressionNormalizer>(),
                provider.GetRequiredService<ILogger<CompositeMetricAliasResolver>>()));
        services.AddSingleton<IMetricAliasResolver>(provider =>
            provider.GetRequiredService<CompositeMetricAliasResolver>());
        services.AddSingleton<IMetricAliasCacheInvalidator>(provider =>
            provider.GetRequiredService<CompositeMetricAliasResolver>());
        services.AddSingleton<EfCoreMetricPeriodAliasResolver>();
        services.AddSingleton<IMetricPeriodAliasResolver>(provider =>
            provider.GetRequiredService<EfCoreMetricPeriodAliasResolver>());
        services.AddSingleton<EfCoreMetricDefinitionCapabilityReader>();
        services.AddSingleton<IMetricDefinitionCapabilityReader>(provider =>
            provider.GetRequiredService<EfCoreMetricDefinitionCapabilityReader>());
        services.AddSingleton<IDirectMetricRoutingRegistry, DirectMetricRoutingRegistry>();

        services
            .AddOptions<MetricAliasLearningOptions>()
            .BindConfiguration(MetricAliasLearningOptions.SectionName);
        services.AddSingleton<MetricAliasLearningPolicy>(provider =>
            new MetricAliasLearningPolicy(
                provider.GetRequiredService<IOptions<MetricAliasLearningOptions>>().Value));
        services.AddSingleton<NoOpMetricAliasLearningSignalCollector>();
        services.AddSingleton<AsyncFireAndForgetMetricAliasLearningSignalCollector>();
        services.AddSingleton<IMetricAliasLearningSignalCollector>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<MetricAliasLearningOptions>>().Value;
            return settings.Enabled
                ? provider.GetRequiredService<AsyncFireAndForgetMetricAliasLearningSignalCollector>()
                : provider.GetRequiredService<NoOpMetricAliasLearningSignalCollector>();
        });
        services.AddSingleton<IMetricCalculationPolicyProvider>(_ =>
            new MetricCalculationPolicyProvider(PhaseOneFinancialSemanticCatalog.Policies));

        services
            .AddOptions<FinancialProviderOptions>()
            .BindConfiguration(FinancialProviderOptions.SectionName);
        services.AddTransient<FinancialProviderResilienceHandler>();
        services
            .AddHttpClient<ConfiguredFinancialDataProviderClient>((provider, client) =>
            {
                var settings = provider.GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<FinancialProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);

                if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                {
                    client.DefaultRequestHeaders.Add("X-Api-Key", settings.ApiKey);
                }
            })
            .AddHttpMessageHandler<FinancialProviderResilienceHandler>();
        services.AddScoped<IProviderRawPayloadStore, ProviderRawPayloadStore>();

        // CyclicalWaves data provider
        services
            .AddOptions<CyclicalWavesProviderOptions>()
            .BindConfiguration(CyclicalWavesProviderOptions.SectionName)
            .Validate(
                options =>
                    options.TokenExpirationSafetyMarginSeconds is > 0 and <= 3_600 &&
                    (!cyclicalWavesAcquisitionSettings.Enabled ||
                     (Uri.TryCreate(options.BaseAddress, UriKind.Absolute, out var baseAddress) &&
                      baseAddress.Scheme == Uri.UriSchemeHttps &&
                      !string.IsNullOrWhiteSpace(options.UserName) &&
                      !string.IsNullOrWhiteSpace(options.Password))),
                "CyclicalWaves settings must define a bounded token safety margin and, when data " +
                "acquisition is enabled, an HTTPS base address plus secret-backed credentials.")
            .ValidateOnStart();
        services.AddSingleton<CyclicalWavesTokenCache>();
        services.AddTransient<CyclicalWavesAuthHandler>();
        services
            .AddHttpClient<CyclicalWavesDataProviderClient>((provider, client) =>
            {
                var settings = provider.GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<CyclicalWavesProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<CyclicalWavesAuthHandler>()
            .AddHttpMessageHandler<FinancialProviderResilienceHandler>();
        services.AddTransient<CyclicalWavesDataAcquisitionResilienceHandler>();
        services
            .AddHttpClient<CyclicalWavesDataAcquisitionClient>((provider, client) =>
            {
                var settings = provider.GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<CyclicalWavesProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<CyclicalWavesAuthHandler>()
            .AddHttpMessageHandler<CyclicalWavesDataAcquisitionResilienceHandler>();
        services.AddScoped<ICyclicalWavesDataAcquisitionClient>(provider =>
            provider.GetRequiredService<CyclicalWavesDataAcquisitionClient>());
        services.AddSingleton<ICanonicalJsonHasher, CanonicalJsonHasher>();
        services.AddScoped<ICyclicalWavesAcquisitionCompanySource, CyclicalWavesAcquisitionCompanySource>();
        services.AddScoped<ICyclicalWavesDataAcquisitionRepository, CyclicalWavesDataAcquisitionRepository>();
        services.AddScoped<ICyclicalWavesDataAcquisitionService, CyclicalWavesDataAcquisitionService>();
        services.AddScoped<MockFinancialDataProvider>();
        services.AddScoped<ISymbolDataProvider>(provider =>
            provider.GetRequiredService<CyclicalWavesDataProviderClient>());
        services.AddScoped<IFinancialStatementProvider>(provider =>
            provider.GetRequiredService<CyclicalWavesDataProviderClient>());
        services.AddScoped<IMonthlyProductionSalesProvider>(provider =>
            provider.GetRequiredService<CyclicalWavesDataProviderClient>());
        services.AddScoped<IFinancialDataProviderHealthService>(provider =>
            provider.GetRequiredService<CyclicalWavesDataProviderClient>());
        services.AddScoped<ICyclicalWavesPsProviderClient>(provider =>
            provider.GetRequiredService<CyclicalWavesDataProviderClient>());
        services.AddScoped<ICyclicalWavesPsAcceptedOperation, CyclicalWavesPsOperation>();
        services
            .AddOptions<CyclicalWavesPsSyncOptions>()
            .BindConfiguration(CyclicalWavesPsSyncOptions.SectionName)
            .Validate(options =>
                options.SnapshotCadenceMinutes > 0 && options.HistoryCadenceHours > 0 &&
                options.MaxConcurrency is > 0 and <= 16 && options.MaxCompaniesPerRun is > 0 &&
                options.MaxRunDurationMinutes > 0 && options.MaxResponseBytes is > 0 &&
                options.MaxHistoryPointsPerCompany > 0 && options.LeaseDurationMinutes > 0 &&
                options.LeaseRenewalMinutes is > 0 && options.LeaseRenewalMinutes < options.LeaseDurationMinutes &&
                options.MaximumAbsoluteRatio > 0m,
                "CyclicalWaves P/S synchronization options are invalid.")
            .ValidateOnStart();

        // CyclicalWaves blog â€” ComprehensiveAnalysis sync (spec 065).
        // Reuses CyclicalWavesAuthHandler + CyclicalWavesTokenCache from above.
        services
            .AddOptions<ComprehensiveAnalysisBlogOptions>()
            .BindConfiguration(ComprehensiveAnalysisBlogOptions.SectionName);
        services
            .AddHttpClient<ComprehensiveAnalysisBlogClient>((provider, client) =>
            {
                var settings = provider.GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<CyclicalWavesProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);
            })
            .AddHttpMessageHandler<CyclicalWavesAuthHandler>()
            .AddHttpMessageHandler<FinancialProviderResilienceHandler>();
        services.AddSingleton<IHtmlTextStripper, HtmlAgilityPackTextStripper>();
        services.AddScoped<ComprehensiveAnalysisRepository>();
        services.AddScoped<IComprehensiveAnalysisQueryRepository>(provider =>
            provider.GetRequiredService<ComprehensiveAnalysisRepository>());
        services.AddScoped<IComprehensiveAnalysisSyncRunReader>(provider =>
            provider.GetRequiredService<ComprehensiveAnalysisRepository>());
        services.AddScoped<IComprehensiveAnalysisFullSyncService, ComprehensiveAnalysisFullSyncService>();
        services.AddScoped<IComprehensiveAnalysisDailySyncService, ComprehensiveAnalysisDailySyncService>();
        services.AddScoped<IComprehensiveAnalysisPlainTextBackfillService, ComprehensiveAnalysisPlainTextBackfillService>();
        services.AddScoped<IComprehensiveAnalysisSearchRepository, EfCoreComprehensiveAnalysisSearchRepository>();
        services.AddScoped<IComprehensiveAnalysisQueryUseCase, ComprehensiveAnalysisQueryUseCase>();
        services.AddScoped<IQueryComprehensiveAnalysisUseCase, QueryComprehensiveAnalysisUseCase>();

        // NADPCO HTTP API provider foundation. Registered by name for coexisting ingestion routes;
        // it does not replace the default CyclicalWaves provider and is not a market-data source.
        services
            .AddOptions<NadpcoApiProviderOptions>()
            .BindConfiguration(NadpcoApiProviderOptions.SectionName);
        // Spec 053 â€” per-run Shamsi start boundary override for current-API backfill (scoped; the
        // provider client and the backfill coordinator share the same scope instance).
        services.AddScoped<NoavaranCurrentApiBoundaryOverride>();
        services.AddScoped<INoavaranCurrentApiBoundaryOverride>(provider =>
            provider.GetRequiredService<NoavaranCurrentApiBoundaryOverride>());
        services.AddSingleton<NadpcoApiTokenCache>();
        services.AddTransient<NadpcoApiAuthHandler>();
        services.AddTransient<NadpcoApiResilienceHandler>();
        services
            .AddHttpClient<INadpcoApiTokenProvider, NadpcoApiTokenProvider>((provider, client) =>
            {
                var settings = provider.GetRequiredService<IOptions<NadpcoApiProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);
            })
            .AddHttpMessageHandler<NadpcoApiResilienceHandler>();
        services
            .AddHttpClient<NadpcoApiDataProviderClient>((provider, client) =>
            {
                var settings = provider.GetRequiredService<IOptions<NadpcoApiProviderOptions>>().Value;
                client.BaseAddress = new Uri(settings.BaseAddress, UriKind.Absolute);
            })
            .AddHttpMessageHandler<NadpcoApiAuthHandler>()
            .AddHttpMessageHandler<NadpcoApiResilienceHandler>();
        services.AddScoped<INadpcoMonthlyProductSalesDirectProvider>(provider =>
            provider.GetRequiredService<NadpcoApiDataProviderClient>());

        // CodalDb data provider (read-only SQL Server; coexists with CyclicalWaves). It is NOT
        // registered as the default ISymbolDataProvider/etc. nor as IMarketDataProvider; it is
        // selected for ingestion by name through IFinancialDataProviderRouter.
        services
            .AddOptions<CodalDbProviderOptions>()
            .BindConfiguration(CodalDbProviderOptions.SectionName);
        services.AddSingleton<CodalDbConnectionFactory>();
        services.AddSingleton<CodalDbSqlResilience>();
        services.AddScoped<ICodalDbQueryExecutor, SqlCodalDbQueryExecutor>();
        services.AddScoped<CodalDbDataProviderClient>();
        services.AddScoped<IFinancialRatioProvider>(sp => sp.GetRequiredService<CodalDbDataProviderClient>());
        services.AddScoped<IFinancialDataProviderRouter>(provider =>
        {
            var cyclicalWaves = provider.GetRequiredService<CyclicalWavesDataProviderClient>();
            var codalDb = provider.GetRequiredService<CodalDbDataProviderClient>();
            var nadpcoApi = provider.GetRequiredService<NadpcoApiDataProviderClient>();
            var cyclicalWavesName = provider
                .GetRequiredService<IOptions<CyclicalWavesProviderOptions>>().Value.ProviderName;
            var codalDbName = provider
                .GetRequiredService<IOptions<CodalDbProviderOptions>>().Value.ProviderName;
            var nadpcoApiName = provider
                .GetRequiredService<IOptions<NadpcoApiProviderOptions>>().Value.ProviderName;

            // Legacy aliases (spec 051): keep pre-rename names ("CodalDb"/"NadpcoApi") resolvable so
            // in-flight DataSyncRequest messages enqueued before the rename still route correctly.
            var symbolProviders = new Dictionary<string, ISymbolDataProvider>
            {
                [cyclicalWavesName] = cyclicalWaves,
                [codalDbName] = codalDb,
                [nadpcoApiName] = nadpcoApi
            };
            var statementProviders = new Dictionary<string, IFinancialStatementProvider>
            {
                [cyclicalWavesName] = cyclicalWaves,
                [codalDbName] = codalDb,
                [nadpcoApiName] = nadpcoApi
            };
            var monthlyProviders = new Dictionary<string, IMonthlyProductionSalesProvider>
            {
                [cyclicalWavesName] = cyclicalWaves,
                [codalDbName] = codalDb,
                [nadpcoApiName] = nadpcoApi
            };
            var ratioProviders = new Dictionary<string, IFinancialRatioProvider>
            {
                [codalDbName] = codalDb,
                [nadpcoApiName] = nadpcoApi
            };

            // CodalDb -> NoavaranArchiveSql, NadpcoApi -> NoavaranCurrentApi (provider already
            // registered under the current name; add the legacy key pointing at the same instance).
            static void AddLegacyAliases<T>(Dictionary<string, T> registry)
            {
                foreach (var (legacyName, currentName) in ProviderSources.LegacyNameAliases)
                {
                    if (!registry.ContainsKey(legacyName) && registry.TryGetValue(currentName, out var provider))
                    {
                        registry[legacyName] = provider;
                    }
                }
            }

            AddLegacyAliases(symbolProviders);
            AddLegacyAliases(statementProviders);
            AddLegacyAliases(monthlyProviders);
            AddLegacyAliases(ratioProviders);

            return new FinancialDataProviderRouter(
                symbolProviders, statementProviders, monthlyProviders, ratioProviders);
        });

        // Spec 051 â€” logical-vendor/physical-source model support: dataset source-priority policy
        // (pure config) and cross-source identity-conflict logging.
        services
            .AddOptions<SourcePriorityOptions>()
            .BindConfiguration(SourcePriorityOptions.SectionName);
        services.AddScoped<ISourcePriorityResolver, SourcePriorityResolver>();
        services.AddSingleton<IIdentityConflictLog, LoggingIdentityConflictLog>();
        services.AddScoped<ISourceFreshnessReader, SourceFreshnessReader>();

        services.AddScoped<IFinancialPayloadNormalizer, SymbolPayloadNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, FinancialStatementPayloadNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, MonthlyReportPayloadNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, CyclicalWavesFinancialStatementNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, CyclicalWavesMonthlyReportNormalizer>();
        services.AddSingleton<CanonicalSymbolLinkageResolver>();
        services.AddScoped<IFinancialPayloadNormalizer, CodalDbSymbolNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, CodalDbFinancialStatementNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, CodalDbMonthlyReportNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, CodalDbRatioNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, NadpcoApiCompanyNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, NadpcoApiFinancialStatementNormalizer>();
        services.AddScoped<IFinancialPayloadNormalizer, NadpcoApiFundamentalIndexNormalizer>();
        services.AddScoped<IManualNoavaranFinancialStatementBackfillService, ManualNoavaranFinancialStatementBackfillService>();
        services.AddScoped<IFinancialPayloadNormalizer, NadpcoApiMonthlyActivityNormalizer>();
        services.AddScoped<IFinancialStatementAnalysisRepository, EfCoreFinancialStatementAnalysisRepository>();
        services.AddScoped<IFinancialStatementSelectionService, FinancialStatementSelectionService>();
        services.AddScoped<IFinancialStatementAnalysisRenderer, FinancialStatementAnalysisRenderer>();
        services.AddScoped<IFinancialStatementAnalysisUseCase, FinancialStatementAnalysisUseCase>();
        services.AddScoped<IFinancialStatementTableRepository, EfCoreFinancialStatementTableRepository>();
        services.AddScoped<IQuarterlyFinancialReportsRepository>(provider =>
            (IQuarterlyFinancialReportsRepository)provider.GetRequiredService<IFinancialStatementTableRepository>());
        services.AddScoped<IQuarterlyFinancialReportsQueryUseCase, QuarterlyFinancialReportsQueryUseCase>();
        services.AddQuarterlyMarketShareBasis(configuration);
        services.AddScoped<IFinancialStatementTableRenderer, FinancialStatementTableRenderer>();
        services.AddScoped<IFinancialStatementTableQueryUseCase, FinancialStatementTableQueryUseCase>();
        // Feature 154 balance-sheet report (read-only, bounded; reuses Feature 144 resolution and classification).
        services.AddScoped<IBalanceSheetStatementReader, EfCoreBalanceSheetStatementReader>();
        services.AddScoped<IBalanceSheetReportQueryUseCase, BalanceSheetReportQueryUseCase>();
        services.AddScoped<ICashFlowStatementReader, EfCoreCashFlowStatementReader>();
        services.Configure<CashFlowReportOptions>(configuration.GetSection(CashFlowReportOptions.SectionName));
        services.AddScoped<ICashFlowReportQueryUseCase, CashFlowReportQueryUseCase>();
        // Spec 075 â€” product revenue mix: calculator + repository wired after monthly-activity ingestion.
        services.AddScoped<ICompanyProductRevenueMixRepository, EfCoreProductRevenueMixRepository>();
        services.AddScoped<ICompanyProductRevenueMixCalculator, CompanyProductRevenueMixCalculator>();
        services.AddScoped<IProductRevenueMixQueryUseCase, ProductRevenueMixQueryUseCase>();
        services.AddScoped<IProductRevenueMixBackfillService, ProductRevenueMixBackfillService>();
        // Spec 076 â€” company-month trend snapshot: calculated during ingestion and queryable for AI/chart.
        services.AddOptions<TrendSnapshotBackfillOptions>()
            .BindConfiguration(TrendSnapshotBackfillOptions.SectionName);
        services.AddScoped<ICompanyMonthlyActivityTrendSnapshotRepository, EfCoreCompanyMonthlyActivityTrendSnapshotRepository>();
        services.AddScoped<ICompanyMonthlyActivityTrendSnapshotCalculator, CompanyMonthlyActivityTrendSnapshotCalculator>();
        services.AddScoped<ICompanyMonthlyActivityTrendSnapshotBackfillService, CompanyMonthlyActivityTrendSnapshotBackfillService>();
        services.AddScoped<ICanonicalMonthlyCompanyResolver, CanonicalMonthlyCompanyResolver>();
        services.AddScoped<IMonthlyReportCoverageReader, NoavaranMonthlyReportCoverageReader>();
        services.AddScoped<IMonthlyActivityTrendQueryUseCase, MonthlyActivityTrendQueryUseCase>();
        services.AddScoped<IMonthlyProductComparisonReadRepository, EfCoreMonthlyProductComparisonRepository>();
        services.AddScoped<IMonthlyProductCatalogReadRepository>(sp =>
            (IMonthlyProductCatalogReadRepository)sp.GetRequiredService<IMonthlyProductComparisonReadRepository>());
        services.AddScoped<IMonthlyProductComparisonUseCase, MonthlyProductComparisonUseCase>();
        services.AddScoped<IMonthlyProductTrendQueryUseCase, MonthlyProductTrendQueryUseCase>();
        services.AddScoped<IMonthlySalesProductFollowUpSuggestionService, MonthlySalesProductFollowUpSuggestionService>();
        services.AddSingleton<IMonthlyProductTrendFollowUpSuggestionService, MonthlyProductTrendFollowUpSuggestionService>();
        services.AddSingleton<IProductRevenueMixFollowUpSuggestionService, ProductRevenueMixFollowUpSuggestionService>();
        services.AddSingleton<IMonthlySalesQualityRankingFollowUpSuggestionService, MonthlySalesQualityRankingFollowUpSuggestionService>();
        services.AddSingleton<IQuarterlyFinancialReportFollowUpSuggestionService, QuarterlyFinancialReportFollowUpSuggestionService>();
        services.AddSingleton<IFinancialStatementAnalysisFollowUpSuggestionService, FinancialStatementAnalysisFollowUpSuggestionService>();
        // Feature 121 change «follow-up-suggestion-pipeline»: one Chain of Responsibility for every answer's follow-ups.
        // The first eight providers are the former if/else chain (same order); the last two are new (Answered only).
        services.AddSingleton<RelatedFollowUpActionFactory>();
        services.AddScoped<IFollowUpSuggestionProvider, SymbolSnapshotFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, SymbolComparisonFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, AssistantHelpFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, ProductRevenueMixFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, MonthlySalesProductFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, MonthlyProductTrendFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, MonthlySalesQualityRankingFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, QuarterlyFinancialReportFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, FinancialStatementAnalysisFollowUpProvider>();
        services.AddScoped<ProductionSalesTrendFollowUpAction>();
        services.AddScoped<IFollowUpSuggestionProvider, ProductionSalesTrendFollowUpProvider>();
        // Feature 189 (OQ-397): each green-value card offers the other green-value question.
        services.AddScoped<IFollowUpSuggestionProvider, GreenValueBuyersFollowUpProvider>();
        // BUG-151: the option «which share?» reply offers the list of shares with options.
        services.AddScoped<IFollowUpSuggestionProvider, OptionAskSymbolFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, BalanceSheetReportFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, IndustryComparisonFollowUpProvider>();
        services.AddScoped<IFollowUpSuggestionProvider, SingleSymbolFollowUpProvider>();
        // Feature 162 change «report-interpretation-suggestion»: the interpretation suggestion exists only while Report
        // Discussion is on. IOptions resolves to the unbound default (Enabled = false) outside V2 mode.
        // Feature 208 «ime-price-follow-ups»: registered with the V2 capabilities; absent outside V2 mode.
        services.AddScoped<IFollowUpSuggestionPipeline>(provider => new FollowUpSuggestionPipeline(
            provider.GetServices<IFollowUpSuggestionProvider>(),
            new ReportInterpretationFollowUp(provider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Application.AI.ReportDiscussion.ReportDiscussionOptions>>()
                .Value.Enabled),
            provider.GetService<ImeProductPriceFollowUps>()));
        // Spec 112 — provider-neutral feed over persisted monthly reports and financial statements.
        services.AddScoped<ICompanyDisclosureFeedRepository, CompanyDisclosureFeedRepository>();
        services.AddSingleton<CompanyDisclosureFeedCache>();
        services.AddScoped<IDisclosureListingUseCase, DisclosureListingUseCase>();
        // Spec 080 — deterministic monthly production/sales quality ranking snapshots.
        services.AddSingleton<IMonthlySalesQualityScoreCalculator, MonthlySalesQualityScoreCalculator>();
        services.AddScoped<IMonthlySalesQualityRankingRepository, MonthlySalesQualityRankingRepository>();
        services.AddScoped<IRecalculateMonthlySalesQualityRankingUseCase, RecalculateMonthlySalesQualityRankingUseCase>();
        services.AddOptions<MonthlySalesQualityRankingOptions>()
            .BindConfiguration(MonthlySalesQualityRankingOptions.SectionName)
            .Validate(options => options.DefaultLimit is >= 1 && options.DefaultLimit <= options.MaximumLimit && options.MaximumLimit <= 50,
                "Monthly sales quality ranking limits must be between 1 and 50.")
            .ValidateOnStart();
        services.AddScoped<IMonthlySalesQualityRankingQueryUseCase, MonthlySalesQualityRankingQueryUseCase>();
        // Spec 084 — proactive market event intelligence.
        services.AddSingleton<IInsightScoringService, DeterministicInsightScoringService>();
        services.AddSingleton<IInsightDeduplicationPolicy, InsightDeduplicationPolicy>();
        services.AddScoped<IInsightEventRepository, InsightEventRepository>();
        services.AddScoped<IFollowedSymbolInsightFeedRepository, InsightEventRepository>();
        services.AddScoped<IUserInsightStateRepository, UserInsightStateRepository>();
        services.AddScoped<IInsightDetector, MonthlyReportPublishedDetector>();
        services.AddScoped<IInsightDetector, MonthlySalesAnomalyDetector>();
        services.AddScoped<IInsightDetector, MonthlyQualityRankingChangeDetector>();
        services.AddScoped<IInsightDetector, PriceMovementDetector>();
        services.AddScoped<IInsightDetector, ComprehensiveAnalysisPublishedDetector>();
        services.AddScoped<IInsightDetector, FinancialStatementPublishedDetector>();
        services.AddScoped<IInsightDetector, SubscribedCodalAnnouncementDetector>();
        services.AddScoped<IInsightDetector, DataFreshnessDetector>();
        // Spec 092 — governed, deterministic market-microstructure detector policies.
        services.AddOptions<MarketMicrostructureOptions>()
            .BindConfiguration(MarketMicrostructureOptions.SectionName)
            .Validate(options =>
                    options.BatchSize is > 0 and <= 2_000 &&
                    options.BaselineLookback is > 1 and <= 120 &&
                    options.MinimumBaselineObservations is > 1 and <= 120 &&
                    options.MaximumSourceAgeMinutes > 0 &&
                    options.BuyerSellerPowerRatio > 1m &&
                    options.AnomalyRatio > 1m,
                "Market-microstructure detector settings must be positive and bounded.")
            .ValidateOnStart();
        services.AddSingleton<IMicrostructureSignalDetector, LargeTradeSignalDetector>();
        services.AddSingleton<IMicrostructureSignalDetector, BuyerSellerPowerSignalDetector>();
        services.AddSingleton<IMicrostructureSignalDetector, RealMoneyFlowSignalDetector>();
        services.AddSingleton<IMicrostructureSignalDetector, OrderQueueSignalDetector>();
        services.AddSingleton<IMicrostructureSignalDetector, VolumeAnomalySignalDetector>();
        services.AddSingleton<IMicrostructureSignalDetector, TradingValueAnomalySignalDetector>();
        services.AddScoped<MarketMicrostructureInsightDetector>();
        services.AddScoped<IInsightDetector>(provider => provider.GetRequiredService<MarketMicrostructureInsightDetector>());
        services.AddScoped<IGenerateMarketMicrostructureInsightsUseCase, GenerateMarketMicrostructureInsightsUseCase>();
        services.AddScoped<IGenerateMarketInsightsUseCase, GenerateMarketInsightsUseCase>();
        services.AddScoped<IGetMarketInsightFeedUseCase, GetMarketInsightFeedUseCase>();
        services.AddScoped<IGetMyFollowedSymbolInsightsUseCase, GetMyFollowedSymbolInsightsUseCase>();
        services.AddScoped<IMarkUserInsightSeenUseCase, MarkUserInsightSeenUseCase>();
        services.AddScoped<IDismissUserInsightUseCase, DismissUserInsightUseCase>();
        services.AddScoped<IExplainInsightUseCase, ExplainInsightUseCase>();
        // Spec 050 â€” all-index coverage: provider fetch (empty companyIndexIds) + non-scannable
        // staging normalizer (does not touch DerivedMetrics or the curated 041 path).
        services.AddScoped<IFundamentalIndexCoverageProvider>(sp =>
            sp.GetRequiredService<NadpcoApiDataProviderClient>());
        services.AddScoped<IFinancialPayloadNormalizer, NadpcoApiFundamentalIndexCoverageNormalizer>();
        services.AddScoped<CompanyResolverService>();
        services.AddScoped<ICompanyResolverService>(sp => sp.GetRequiredService<CompanyResolverService>());
        services.AddScoped<ICompanyResolutionOutcomeService>(sp => sp.GetRequiredService<CompanyResolverService>());
        services.AddScoped<ICyclicalWavesCompanyMappingService, CyclicalWavesCompanyMappingService>();
        services.AddScoped<IBackfillCyclicalWavesCompanyIdService, BackfillCyclicalWavesCompanyIdService>();
        services.AddScoped<IDerivedMetricRecalculationPublisher, StoredDerivedMetricRecalculationPublisher>();
        // LineItemMetricInputSource â€” one per source metric backed by NormalizedFinancialStatementLineItems.
        // NET_PROFIT subsumes the legacy NetProfitMetricInputSource; MonthlyProductionSales uses its own table.
        foreach (var code in new[] { "NET_PROFIT", "REVENUE", "GROSS_PROFIT", "OPERATING_PROFIT",
                                     "EPS", "TOTAL_EQUITY", "FINANCE_COSTS", "INCOME_TAX",
                                     "OPERATING_CASH_FLOW",
                                     // Vendor ratio snapshots â€” triggers PE_TTM / PS_TTM passthrough.
                                     "PE_RATIO", "PS_RATIO",
                                     // CyclicalWaves margin snapshots â€” triggers passthrough calculators below.
                                     "NET_PROFIT_MARGIN", "GROSS_PROFIT_MARGIN", "OPERATING_PROFIT_MARGIN",
                                     // CyclicalWaves pre-computed 4-quarter average revenue snapshot (Q0 only).
                                     "AVG_4Q_REVENUE" })
        {
            var captured = new MetricCode(code);
            services.AddScoped<INormalizedMetricInputSource>(sp =>
                new LineItemMetricInputSource(
                    sp.GetRequiredService<FinancialIngestionDbContext>(),
                    captured,
                    sp.GetRequiredService<ILogger<LineItemMetricInputSource>>()));
        }
        services.AddScoped<INormalizedMetricInputSource, MonthlyAvgSaleMetricInputSource>();
        services.AddScoped<INormalizedMetricInputSource, MonthlySalesMetricInputSource>();
        services.AddScoped<INormalizedMetricInputSource, MonthlySalesYtdMetricInputSource>();
        services.AddScoped<INormalizedMetricInputSource, MonthlySalesYtdPreviousMonthMetricInputSource>();
        // Spec 057: monthly-activity aggregates (sales quantity, production quantity,
        // quantity-weighted sales rate) backed by MonthlyReportLineItems.
        services.AddScoped<INormalizedMetricInputSource, MonthlySalesQuantityMetricInputSource>();
        services.AddScoped<INormalizedMetricInputSource, MonthlyProductionQuantityMetricInputSource>();
        services.AddScoped<INormalizedMetricInputSource, MonthlySalesRateMetricInputSource>();
        services.AddSingleton<IMonthlyActivityOutputTypeResolver, DefaultMonthlyActivityOutputTypeResolver>();
        services.AddSingleton<INoavaranMonthlyReportTypeResolver, NoavaranMonthlyReportTypeResolver>();
        services.AddScoped<INormalizedMetricInputReader, NormalizedMetricInputReader>();
        services.AddScoped<IDerivedMetricResultStore, PersistedDerivedMetricResultStore>();
        services.AddScoped<IDerivedMetricCalculationService, DerivedMetricCalculationService>();
        services.AddScoped<IDerivedMetricRecalculationCommand, DerivedMetricRecalculationCommand>();
        services.AddScoped<IFeatureDefinitionRegistry, PersistedFeatureDefinitionRegistry>();
        services.AddScoped<IFeatureSnapshotRepository, PersistedFeatureSnapshotRepository>();
        services.AddScoped<IFeatureQueryService>(provider =>
            provider.GetRequiredService<IFeatureSnapshotRepository>() as IFeatureQueryService ??
            throw new InvalidOperationException("Feature snapshot repository does not provide query services."));
        services.AddScoped<IFeatureComputationJobRepository, PersistedFeatureComputationJobRepository>();
        services.AddScoped<IFeatureInputReader, NoOpFeatureInputReader>();
        services.AddScoped<IDerivedFeatureCalculationService, DerivedFeatureCalculationService>();
        services.AddSingleton<IDerivedFeatureCalculator, FundPortfolioAnalyticsFeatureCalculator>();
        services.AddScoped<IFeatureRecalculationScheduler, FeatureRecalculationScheduler>();
        services.AddScoped<IFeatureComputationProcessor, FeatureComputationProcessor>();
        services.AddScoped<ICyclicalWavesFullSyncService, CyclicalWavesFullSyncService>();
        services.AddScoped<NoavaranEligibleCompanyPsScopeReader>();
        services.AddScoped<IPsEligibleCompanyScopeReader>(provider =>
            provider.GetRequiredService<NoavaranEligibleCompanyPsScopeReader>());
        services.AddScoped<CyclicalWavesPsVisualizationSyncService>();
        services.AddScoped<ICyclicalWavesPsVisualizationSyncService>(provider =>
            provider.GetRequiredService<CyclicalWavesPsVisualizationSyncService>());
        services.AddScoped<IFeature114AcceptedPsVisualizationPersistence>(provider =>
            provider.GetRequiredService<CyclicalWavesPsVisualizationSyncService>());
        services
            .AddOptions<IndustryRelativeValuationSourceOptions>()
            .BindConfiguration(IndustryRelativeValuationSourceOptions.SectionName);
        services.AddScoped<ICyclicalWavesMetricSnapshotReader, CyclicalWavesMetricSnapshotReader>();
        services.AddScoped<IIndustryRelativeValuationOrchestrationService,
            IndustryRelativeValuationOrchestrationService>();
        services.AddScoped<IndustryRelativeValuationCalculationInputBuilder>();
        services.AddScoped<IndustryRelativeValuationCalculationSnapshotWriter>();
        services.AddOptions<IndustryWatchOptions>()
            .BindConfiguration("IndustryRelativeValuation")
            .Validate(options => options.EntryConsecutiveSnapshots is >= 1 and <= 30 &&
                                 options.ExitConsecutiveSnapshots is >= 1 and <= 30,
                "Industry watch thresholds must be between 1 and 30.")
            .ValidateOnStart();
        services.AddScoped(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<IndustryWatchOptions>>().Value);
        services.AddScoped<IndustryWatchEvaluationService>();
        services.AddScoped<ICompanyPsVisualizationReader>(provider =>
            provider.GetRequiredService<CyclicalWavesPsVisualizationSyncService>());
        services.AddOptions<CyclicalWavesPsVisualizationOptions>()
            .BindConfiguration(CyclicalWavesPsVisualizationOptions.SectionName)
            .Validate(options => options.MaxSyncAgeHours > 0 && options.MaxObservationLagTradingDays >= 0 &&
                                 options.MaxHistoryPoints is > 0 and <= 10_000 &&
                                 options.DisplayPercentageDecimals is >= 0 and <= 6,
                "CyclicalWaves P/S visualization options are invalid.")
            .ValidateOnStart();
        services.AddScoped<IPsVisualizationExperienceUseCase, PsVisualizationExperienceUseCase>();
        services.AddScoped<IMetricRecalculationProcessor, MetricRecalculationProcessor>();
        services.AddScoped<IAssistedQueryMetadataService, EfCoreAssistedQueryMetadataService>();
        services.AddScoped<ICodalDbSyncStateStore, EfCoreCodalDbSyncStateStore>();
        services.AddScoped<ICodalDbScheduledSyncService, CodalDbScheduledSyncService>();
        services.AddScoped<INadpcoApiSyncStateStore, EfCoreNadpcoApiSyncStateStore>();
        services.AddScoped<INadpcoCompanyCatalogCleanSlateService, NadpcoCompanyCatalogCleanSlateService>();
        services.AddScoped<NadpcoApiScheduledSyncService>();
        services.AddScoped<INadpcoApiScheduledSyncService>(provider =>
            provider.GetRequiredService<NadpcoApiScheduledSyncService>());
        services.AddScoped<INadpcoApiSyncStateReader>(provider =>
            provider.GetRequiredService<NadpcoApiScheduledSyncService>());
        // Spec 057 â€” manual reverse-chronological monthly-activity backfill (DataAdmin-only) and
        // the backfill-complete marker that gates the steady-state previous-month refresh.
        services.AddScoped<MonthlyActivityBackfillCoordinator>();
        services.AddScoped<IMonthlyActivityBackfillCoordinator>(provider =>
            provider.GetRequiredService<MonthlyActivityBackfillCoordinator>());
        services.AddScoped<IMonthlyActivityBackfillOutboxRelay, MonthlyActivityBackfillOutboxRelay>();
        services.AddOptions<MonthlyActivityBackfillOutboxOptions>()
            .BindConfiguration(MonthlyActivityBackfillOutboxOptions.SectionName)
            .Validate(options =>
                options.PollSeconds > 0 &&
                options.BatchSize is > 0 and <= 5000 &&
                options.LeaseSeconds is >= 10 and <= 3600 &&
                options.MaximumAttempts is > 0 and <= 100,
                "Monthly-activity outbox options must be positive and bounded.")
            .ValidateOnStart();
        services.AddScoped<IMonthlyActivityBackfillStateReader>(provider =>
            provider.GetRequiredService<MonthlyActivityBackfillCoordinator>());
        services.AddScoped<ISingleCompanyMonthlyIngestionService, SingleCompanyMonthlyIngestionService>();
        services
            .AddOptions<NadpcoScheduledSyncOptions>()
            .BindConfiguration(NadpcoScheduledSyncOptions.SectionName);
        services.AddScoped<EfCoreNadpcoScheduledSyncRunRepository>();
        services.AddScoped<INadpcoScheduledSyncRunReader>(provider =>
            provider.GetRequiredService<EfCoreNadpcoScheduledSyncRunRepository>());
        services.AddScoped<INadpcoScheduledSyncCoordinator, NadpcoScheduledSyncCoordinator>();
        services.AddSingleton<INadpcoScheduledSyncAlertSink, LoggingNadpcoScheduledSyncAlertSink>();

        // Spec 052 â€” one-time Noavaran archive import (DataAdmin-triggered; no recurring worker).
        services.AddScoped<EfCoreArchiveImportRunRepository>();
        services.AddScoped<IArchiveImportRunReader>(provider =>
            provider.GetRequiredService<EfCoreArchiveImportRunRepository>());
        services.AddScoped<IArchiveFreezeStateStore, EfCoreArchiveFreezeStateStore>();
        services.AddScoped<IArchiveCoverageReader, EfCoreArchiveCoverageReader>();
        services.AddScoped<IArchiveImportCoordinator, ArchiveImportCoordinator>();

        // Spec 053 â€” Noavaran current-API ingestion: archive-vs-current gap report + DataAdmin
        // backfill (one-off Shamsi boundary override) + separate current-API health. Reuses the
        // existing current-API scheduled-sync orchestration (single ingestion path).
        services.AddScoped<ICurrentApiGapReader, EfCoreCurrentApiGapReader>();
        services.AddScoped<ICurrentApiBackfillCoordinator, CurrentApiBackfillCoordinator>();
        services.AddScoped<INoavaranEligibleCompanyReferenceReader, NoavaranEligibleCompanyViewReader>();
        services.AddScoped<IEligibleFundamentalIndexBulkSyncService, EligibleFundamentalIndexBulkSyncService>();

        // Spec 050 â€” all-index fundamental-index catch-up coverage (DataAdmin-only; no recurring worker).
        services.AddScoped<EfCoreFundamentalIndexCatchUpRunRepository>();
        services.AddScoped<IFundamentalIndexCatchUpRunReader>(provider =>
            provider.GetRequiredService<EfCoreFundamentalIndexCatchUpRunRepository>());
        services.AddScoped<IFundamentalIndexCatchUpCoordinator, FundamentalIndexCatchUpCoordinator>();
        services
            .AddOptions<StockMarketDbProviderOptions>()
            .BindConfiguration(StockMarketDbProviderOptions.SectionName);
        services.AddSingleton<StockMarketDbConnectionFactory>();
        services.AddSingleton<StockMarketDbSqlResilience>();
        services.AddScoped<IStockMarketDbQueryExecutor, SqlStockMarketDbQueryExecutor>();
        services.AddScoped<StockMarketDbSyncService>();
        services.AddScoped<IStockMarketDbSyncService>(provider =>
            provider.GetRequiredService<StockMarketDbSyncService>());
        services.AddScoped<IStockMarketDbSyncStateReader>(provider =>
            provider.GetRequiredService<StockMarketDbSyncService>());
        services.AddScoped<IStockMarketHistoryRetentionService, StockMarketHistoryRetentionService>();
        // Spec 054 Phase 2 â€” direct TSETMC web-service feed. When TsetmcWebService:Enabled=false
        // (or credentials absent), NullTsetmcDirectFeedSyncService is wired and all sync operations
        // are no-ops. Set Enabled=true + UserName/Password to activate the real adapter.
        services
            .AddOptions<TsetmcWebServiceOptions>()
            .BindConfiguration(TsetmcWebServiceOptions.SectionName)
            .Validate(
                options => options.HasValidAdjPriceFlows,
                "TsetmcWebService:AdjPriceFlows must hold distinct AdjPrice flows (1 TSE, 2 IFB, 3 futures, 4 IFB base market).")
            .Validate(
                options => options.HasValidInstrumentStateFlows,
                "TsetmcWebService:InstrumentStateFlows must hold distinct flows from 0 to 7.")
            .ValidateOnStart();
        services.AddHttpClient<ITsetmcWebServiceClient, TsetmcWebServiceClient>((provider, client) =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            client.BaseAddress = new Uri(opts.ServiceUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
        });
        services.AddScoped<TsetmcDirectFeedSyncService>();
        services.AddScoped<ITsetmcDirectFeedSyncService>(provider =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            return opts.Enabled && !string.IsNullOrWhiteSpace(opts.UserName)
                ? provider.GetRequiredService<TsetmcDirectFeedSyncService>()
                : new NullTsetmcDirectFeedSyncService();
        });
        services.AddScoped<ITsetmcSyncStateReader>(provider =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            return opts.Enabled && !string.IsNullOrWhiteSpace(opts.UserName)
                ? provider.GetRequiredService<TsetmcDirectFeedSyncService>()
                : new NullTsetmcDirectFeedSyncService();
        });
        services.AddScoped<ITsetmcValidationService, TsetmcValidationService>();

        // Feature 177 — public TSETMC market watch beside the web service: shadow comparison and share count.
        // No credentials; everything is off by default. The session state is the in-memory cursor of the process.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch.TsetmcMarketWatchOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch.TsetmcMarketWatchOptions.SectionName)
            .Validate(options => options.HasValidIntervals,
                "TsetmcMarketWatch intervals must be at least 10 seconds, FullReadIntervalSeconds and ReinitAfterSeconds not below PollIntervalSeconds, and limits positive.")
            .Validate(options => options.HasValidBaseUrl,
                "TsetmcMarketWatch:BaseUrl must be an absolute https URL that ends with '/'.")
            .Validate(options => options.HasConsistentSwitches,
                "TsetmcMarketWatch:ShadowEnabled and TotalSharesEnabled need TsetmcMarketWatch:Enabled.")
            .ValidateOnStart();
        services
            .AddHttpClient<FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch.ITsetmcMarketWatchClient,
                FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch.TsetmcMarketWatchClient>((provider, client) =>
            {
                var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                    FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch.TsetmcMarketWatchOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
                // Each call sets its own, shorter limit; this is the outer bound.
                client.Timeout = TimeSpan.FromSeconds(Math.Max(opts.FullReadTimeoutSeconds, opts.DeltaReadTimeoutSeconds) + 5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; market-data-client)");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddSingleton<FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch.MarketWatchSessionState>();
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch.InstrumentShareCountWriter>();
        services.AddScoped<IMarketWatchSession, FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch.MarketWatchSession>();
        services.AddScoped<IMarketWatchShadowComparer, FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch.MarketWatchShadowComparer>();

        AddMajorShareholders(services);
        AddImeTrades(services);

        // Feature 167 — listed option contracts: terms, open interest, order book, chain and ranking.
        services.AddHttpClient<ITsetmcOptionWebServiceClient, TsetmcWebServiceClient>((provider, client) =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            client.BaseAddress = new Uri(opts.ServiceUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
        });
        services.AddScoped<TsetmcOptionFeedSyncService>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IOptionMarketSyncService>(provider =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            return opts.Enabled && !string.IsNullOrWhiteSpace(opts.UserName)
                ? provider.GetRequiredService<TsetmcOptionFeedSyncService>()
                : new NullOptionMarketSyncService();
        });
        // Feature 169 — TSETMC price-adjustment history (AdjPrice) and its read-only diagnostics.
        services.AddHttpClient<ITsetmcAdjPriceWebServiceClient, TsetmcWebServiceClient>((provider, client) =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            client.BaseAddress = new Uri(opts.ServiceUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
        });
        services.AddScoped<TsetmcAdjPriceSyncService>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IPriceAdjustmentSyncService>(provider =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            return opts.Enabled && !string.IsNullOrWhiteSpace(opts.UserName)
                ? provider.GetRequiredService<TsetmcAdjPriceSyncService>()
                : new NullPriceAdjustmentSyncService();
        });
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IPriceAdjustmentDiagnostics,
            FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCorePriceAdjustmentDiagnostics>();
        // Feature 169 stage 2 — event evaluation and the shared adjusted-price service.
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IPriceAdjustmentEvaluator,
            FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCorePriceAdjustmentEvaluator>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IRawDailyPriceReader,
            FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCoreRawDailyPriceReader>();
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCorePriceAdjustmentEventStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IPriceAdjustmentEventStore>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCorePriceAdjustmentEventStore>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IPriceAdjustmentEventQueries>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCorePriceAdjustmentEventStore>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IAdjustedPriceService,
            FinancialCopilot.Application.FinancialData.MarketPrices.AdjustedPriceService>();
        // Feature 169 — daily price band and trading status of option contracts and underlyings.
        services.AddHttpClient<ITsetmcInstrumentStateWebServiceClient, TsetmcWebServiceClient>((provider, client) =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            client.BaseAddress = new Uri(opts.ServiceUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
        });
        services.AddScoped<TsetmcInstrumentStateSyncService>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IInstrumentTradingStateSyncService>(provider =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            return opts.Enabled && !string.IsNullOrWhiteSpace(opts.UserName)
                ? provider.GetRequiredService<TsetmcInstrumentStateSyncService>()
                : new NullInstrumentTradingStateSyncService();
        });
        // Feature 199 phase 0 (step A) — read-only probe of TSETMC history depth and response columns.
        services.AddHttpClient<ITsetmcResponseSchemaClient, TsetmcWebServiceClient>((provider, client) =>
        {
            var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>().Value;
            client.BaseAddress = new Uri(opts.ServiceUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
        });
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.HistoryProbe.ITechnicalHistorySource,
            FinancialCopilot.Infrastructure.Financial.Technical.TsetmcTechnicalHistorySource>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.HistoryProbe.TechnicalHistoryProbe(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.HistoryProbe.ITechnicalHistorySource>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.HistoryProbe.ITechnicalHistoryProbeRunner,
            FinancialCopilot.Infrastructure.Financial.Technical.TechnicalHistoryProbeRunner>();
        // Feature 199 phase 0 — read-only probe of TSETMC's per-day order book and price limits (public CDN, before B8).
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBookProbeOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBookProbeOptions.SectionName)
            .Validate(options => options.IsValid, "TechnicalBookProbe settings are out of range.")
            .ValidateOnStart();
        services
            .AddHttpClient<FinancialCopilot.Application.FinancialData.Technical.BookProbe.IBookHistorySource,
                FinancialCopilot.Infrastructure.Financial.Technical.TsetmcBookHistoryCdnClient>((provider, client) =>
            {
                var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                    FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBookProbeOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
                // Each call sets its own limit; this is the outer bound.
                client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds + 5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; market-data-client)");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.BookProbe.BookHistoryProbe(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.BookProbe.IBookHistorySource>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.BookProbe.IBookHistoryProbeRunner,
            FinancialCopilot.Infrastructure.Financial.Technical.BookHistoryProbeRunner>();
        // Feature 199 phase 0 (B13) — historical band percents by sampling TSETMC's limits per market (owner 2026-12-14).
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Bands.IBandSamplingSource,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreBandSamplingSource>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Bands.IBandPeriodStore,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreBandPeriodStore>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Bands.BandSampler(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Bands.IBandSamplingSource>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.BookProbe.IBookHistorySource>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.Bands.IBandSamplingRunner,
            FinancialCopilot.Infrastructure.Financial.Technical.BandSamplingRunner>();
        // Feature 199 phase 0 (B2) — historical daily backfill: the API queues runs, the Worker processes them.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBackfillOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBackfillOptions.SectionName)
            .Validate(options => options.IsValid, "TechnicalBackfill settings are out of range.")
            .Validate(options =>
            {
                try
                {
                    FinancialCopilot.Application.FinancialData.Technical.Backfill.HistoricalBackfillPolicy
                        .ParseQuietWindows(options.QuietWindowsTehran);
                    return true;
                }
                catch (FormatException)
                {
                    return false;
                }
            }, "TechnicalBackfill:QuietWindowsTehran entries must be HH:mm-HH:mm.");
        services.AddScoped(provider => new FinancialCopilot.Infrastructure.Financial.Technical.TsetmcHistoricalBackfillService(
            provider.GetRequiredService<FinancialIngestionDbContext>(),
            provider.GetRequiredService<ITsetmcWebServiceClient>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TsetmcWebServiceOptions>>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBackfillOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<FinancialCopilot.Infrastructure.Financial.Technical.TsetmcHistoricalBackfillService>>()));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Backfill.IHistoricalBackfillRuns>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Technical.TsetmcHistoricalBackfillService>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Backfill.IHistoricalBackfillProcessor>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Technical.TsetmcHistoricalBackfillService>());
        // Feature 199 phase 0 (B5) — stored adjusted OHLCV bars by generation; the Worker refreshes them nightly when enabled.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBarsOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBarsOptions.SectionName)
            .Validate(options => options.IsValid, "TechnicalBars settings are not valid (RunAtTehran HH:mm, BandPeriods 'yyyy-MM-dd..yyyy-MM-dd=percent', not overlapping).")
            .ValidateOnStart();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Universe.IInstrumentKindCensusSource,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreInstrumentKindCensusSource>();
        // Feature 199 phase 0 (B11) — universe classification (owner 2026-12-14) and eligibility thresholds.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalUniverseOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalUniverseOptions.SectionName)
            .Validate(options => options.ToSettings().Validate() is null, "TechnicalUniverse eligibility settings are out of range.")
            .ValidateOnStart();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Universe.ITechnicalUniverseSource,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalUniverseSource>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Universe.TechnicalUniverseService(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Universe.ITechnicalUniverseSource>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.FundCatalog.IFundClassificationStore>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Technical.TechnicalUniverseOptions>>().Value.ToSettings()));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Bars.IAdjustedBarInputs,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreAdjustedBarInputs>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Bars.IAdjustedBarStore,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreAdjustedBarStore>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Bars.AdjustedBarRefresher(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Bars.IAdjustedBarInputs>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Bars.IAdjustedBarStore>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Technical.TechnicalBarsOptions>>().Value.ToSettings()));
        // Feature 199 phase 0 (B10) — proposed InsCode continuation links, confirmed or rejected by an administrator.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalInsCodeLinksOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalInsCodeLinksOptions.SectionName)
            .Validate(options => options.ToSettings().Validate() is null, "TechnicalInsCodeLinks settings are out of range.")
            .ValidateOnStart();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Identity.IInstrumentHistorySpans,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreInstrumentHistorySpans>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Identity.IInsCodeLinkStore,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreInsCodeLinkStore>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Identity.InsCodeContinuityService(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Identity.IInstrumentHistorySpans>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Identity.IInsCodeLinkStore>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Technical.TechnicalInsCodeLinksOptions>>().Value.ToSettings(),
            provider.GetRequiredService<TimeProvider>()));
        // Feature 199 phase 0 (C1) — coverage report of the stored adjusted bars, built in the background on request.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Coverage.ITechnicalCoverageSource,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalCoverageSource>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Coverage.TechnicalCoverageReporter>();
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.Coverage.ITechnicalCoverageRunner,
            FinancialCopilot.Infrastructure.Financial.Technical.TechnicalCoverageRunner>();
        // Feature 199 phase 1 (B1, C1, C2) — engine input, versioned snapshots and crossings; nightly run off by default.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalSnapshotsOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalSnapshotsOptions.SectionName)
            .Validate(options => options.IsValid, "TechnicalSnapshots settings are out of range.")
            .ValidateOnStart();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalInputReader(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Bars.IAdjustedBarStore>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Identity.IInsCodeLinkStore>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Technical.TechnicalSnapshotsOptions>>().Value.ToInputSettings()));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Engine.ITechnicalSnapshotStore,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalSnapshotStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Engine.ITechnicalStructureStore,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalStructureStore>();
        if (configuration.GetValue<bool>("TechnicalAnalysis:StructureEnabled"))
            services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalStructurePublisher>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalSnapshotService(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalInputReader>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Engine.ITechnicalSnapshotStore>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Technical.TechnicalSnapshotsOptions>>().Value.ToSettings(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalStructurePublisher>()));
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.Engine.ITechnicalSnapshotRunner,
            FinancialCopilot.Infrastructure.Financial.Technical.TechnicalSnapshotRunner>();
        // Feature 199 phase 1 (D1) — the overview card reads stored snapshots, crossings and the newest bars only.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalInstrumentLookup,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalInstrumentLookup>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewQuery>();
        // Feature 215 phase C1 — chart bars from the same joined adjusted series; TechnicalChart:Audience Off by default.
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalChartOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Technical.TechnicalChartOptions.SectionName)
            .Validate(options => options.IsValid, "TechnicalChart settings are out of range.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
            FinancialCopilot.Infrastructure.Financial.Technical.TechnicalChartOptions>>().Value.ToSettings());
        services.AddSingleton<FinancialCopilot.Application.FinancialData.Technical.Chart.IChartSeriesCache>(provider =>
            new FinancialCopilot.Infrastructure.Financial.Technical.MemoryChartSeriesCache(provider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<FinancialCopilot.Infrastructure.Financial.Technical.TechnicalChartOptions>>().Value));
        var structureAudience = configuration.GetValue<bool>("TechnicalAnalysis:StructureEnabled")
            ? configuration.GetValue("TechnicalAnalysis:StructureAudience", FinancialCopilot.Application.FinancialData.Technical.Chart.ChartAudience.Admins)
            : FinancialCopilot.Application.FinancialData.Technical.Chart.ChartAudience.Off;
        services.AddSingleton(new FinancialCopilot.Application.FinancialData.Technical.Chart.StructureAccess(structureAudience));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Chart.IChartStructureReader,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreChartStructureReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Chart.ChartStructureBilling>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Chart.ChartStructureQuery>();
        services.AddScoped<FinancialCopilot.Infrastructure.Conversations.LayoutAnchors>();
        services.AddScoped<FinancialCopilot.Infrastructure.Conversations.ChartLayoutService>();
        services.AddScoped(provider => new FinancialCopilot.Application.FinancialData.Technical.Chart.ChartBarsQuery(
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalInstrumentLookup>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Engine.TechnicalInputReader>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Chart.IChartSeriesCache>(),
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Chart.ChartSettings>(),
            provider.GetService<FinancialCopilot.Application.Scanner.IMarketQuoteResolver>()));
        // Change «symbol-card-enrich»: the symbol-only card reads the daily gauges through the same query.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalDailyGaugesReader>(provider =>
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewQuery>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalOverviewCardReader>(provider =>
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalOverviewQuery>());
        // Feature 199 phase 1 (F, G, H) — technical screen, ready filters and radar read stored snapshots and crossings.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Screen.ITechnicalScreenReader,
            FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalScreenReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalScreenQuery>();
        // Change "index gauges": the index card and the radar's total-index line; off by default.
        services.AddSingleton(new FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalIndexOverviewSettings(
            configuration.GetValue<bool>("TechnicalAnalysis:OverviewEnabled") &&
            configuration.GetValue<bool>("TechnicalAnalysis:IndexOverviewEnabled")));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalMarketRadarQuery>();
        // Feature 199 slice F4 — TA_* metrics of the general scanner, read from the same stored snapshots.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Technical.Screen.TechnicalMetricSource>();
        services.AddScoped<FinancialCopilot.Application.Scanner.ScannerSignalEvaluator>();
        // Feature 169 — governed risk-free rate history.
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.Options.EfCoreRiskFreeRateStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IRiskFreeRateProvider>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Options.EfCoreRiskFreeRateStore>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IRiskFreeRateStore>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Options.EfCoreRiskFreeRateStore>());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.SetRiskFreeRateUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IInstrumentStubSymbolBackfill,
            TsetmcInstrumentStubSymbolBackfill>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.IOptionChainReader,
            FinancialCopilot.Infrastructure.Financial.Options.EfCoreOptionChainReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Options.CallExerciseRankingUseCase>();
        services.AddScoped<IMarketQuoteMismatchReader, MarketQuoteMismatchReader>();
        services
            .AddOptions<MarketQuoteSourcePriorityOptions>()
            .BindConfiguration(MarketQuoteSourcePriorityOptions.SectionName);
        services.AddSingleton<IMarketQuoteSourcePriority, ConfiguredMarketQuoteSourcePriority>();
        services
            .AddOptions<MarketViewOptions>()
            .BindConfiguration(MarketViewOptions.SectionName)
            .Validate(options =>
                    options.StaleAfterMinutes > 0 &&
                    options.PulseCadenceMinutes > 0 &&
                    options.PulseIndustryDriverCount > 0 &&
                    options.PulseHistoryPageSize > 0 &&
                    options.PulseSegments.Length > 0,
                "Market view and market-pulse settings must be positive and include at least one segment.")
            .ValidateOnStart();
        services.AddSingleton<IMarketViewCache, MemoryMarketViewCache>();
        services.AddScoped<IWatchlistService, WatchlistService>();
        services.AddScoped<IMarketSummaryService, MarketSummaryService>();
        services.AddScoped<MarketPulseService>();
        services.AddScoped<IMarketPulseService>(provider => provider.GetRequiredService<MarketPulseService>());
        services.AddScoped<IMarketPulseSnapshotGenerator>(provider => provider.GetRequiredService<MarketPulseService>());
        services
            .AddOptions<MarketReportOptions>()
            .BindConfiguration(MarketReportOptions.SectionName)
            .Validate(options =>
                    options.ScheduleCadenceMinutes > 0 &&
                    options.MaximumPublicInsights > 0 &&
                    options.MaximumPersonalInsights > 0 &&
                    options.PersonalDailyGenerationLimit > 0 &&
                    options.LeaseMinutes > 0 &&
                    options.MaximumAttempts > 0 &&
                    options.Segments.Length > 0,
                "Market report limits, lease, attempts, and segments must be configured with positive values.")
            .ValidateOnStart();
        services.AddScoped<MarketReportEvidenceAssembler>();
        services.AddScoped<MarketReportNarrativePolicy>();
        services.AddScoped<MarketReportService>();
        services.AddScoped<IMarketReportService>(provider => provider.GetRequiredService<MarketReportService>());
        services.AddScoped<IMarketReportScheduler>(provider => provider.GetRequiredService<MarketReportService>());
        services.AddScoped<IFollowedSymbolRepository, EfCoreFollowedSymbolRepository>();
        services.AddScoped<IFollowedCompanyResolver, EfCoreFollowedCompanyResolver>();
        services.AddScoped<IGetMyFollowedSymbolsUseCase, GetMyFollowedSymbolsUseCase>();
        services.AddScoped<IFollowSymbolUseCase, FollowSymbolUseCase>();
        services.AddScoped<IUnfollowSymbolUseCase, UnfollowSymbolUseCase>();
        services.AddScoped<IReplaceMyFollowedSymbolsUseCase, ReplaceMyFollowedSymbolsUseCase>();
        services.AddScoped<ICodalAlertSubscriptionRepository, EfCoreCodalAlertSubscriptionRepository>();
        services.AddScoped<IGetMyCodalAlertSubscriptionsUseCase, GetMyCodalAlertSubscriptionsUseCase>();
        services.AddScoped<ICreateCodalAlertSubscriptionUseCase, CreateCodalAlertSubscriptionUseCase>();
        services.AddScoped<IUpdateCodalAlertSubscriptionUseCase, UpdateCodalAlertSubscriptionUseCase>();
        services.AddScoped<IDeleteCodalAlertSubscriptionUseCase, DeleteCodalAlertSubscriptionUseCase>();
        services.AddScoped<IGenerateCodalAlertSummaryUseCase, GenerateCodalAlertSummaryUseCase>();
        services.AddScoped<INotificationIntentPublisher, EfCoreNotificationIntentPublisher>();
        services.AddOptions<NotificationDispatcherOptions>()
            .BindConfiguration(NotificationDispatcherOptions.SectionName)
            .Validate(options => options.IntervalSeconds > 0 && options.BatchSize is > 0 and <= 1000 &&
                                 options.LeaseSeconds is >= 30 and <= 600 &&
                                 options.MaximumAttempts is > 0 and <= 20 &&
                                 options.InitialBackoffSeconds > 0 &&
                                 options.MaximumBackoffSeconds >= options.InitialBackoffSeconds &&
                                 options.DigestMaximumItems is > 0 and <= 100 &&
                                 options.MessagePartLength is >= 500 and <= 4000 &&
                                 options.TransportErrorRetentionDays is > 0 and <= 365 &&
                                 options.DeliveryAuditRetentionDays >= options.TransportErrorRetentionDays,
                "Notification dispatcher settings must be positive and bounded.")
            .ValidateOnStart();
        services.AddOptions<AlertHistoryOptions>()
            .BindConfiguration(AlertHistoryOptions.SectionName)
            .Validate(options => options.IntervalSeconds is > 0 and <= 3600 &&
                                 options.HandoffBatchSize is > 0 and <= 1000 &&
                                 options.EvidenceRetentionDays is >= 30 and <= 3650 &&
                                 options.FeedbackRetentionDays is >= 30 and <= 3650 &&
                                 options.MaximumPageSize is > 0 and <= 500 &&
                                 options.MaximumQueryRangeDays is > 0 and <= 3650,
                "Alert history settings must be positive and bounded.")
            .ValidateOnStart();
        services.AddScoped<INotificationEntitlementPolicy, NotificationEntitlementPolicy>();
        services.AddScoped<INotificationRecipientResolver, NotificationRecipientResolver>();
        services.AddScoped<INotificationUseCases, NotificationUseCases>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        // Feature 175: monthly production and sales alerts; both switches are off by default.
        services.AddOptions<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.MonthlyActivityAlertOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.MonthlyActivityAlertOptions.SectionName)
            .Validate(options => options.IsValid(), "MonthlyActivityAlerts: a threshold, bound or AppUrl is out of range.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.MonthlyActivityAlertOptions>>().Value);
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityReportReader, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreMonthlyActivityReportReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityEvaluationStore, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreMonthlyActivityEvaluationStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityAlertSubscriptionRepository, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreMonthlyActivityAlertSubscriptionRepository>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityAlertAudienceReader, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreMonthlyActivityAlertAudienceReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityAlertDeliveryStore, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreMonthlyActivityAlertDeliveryStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IAlertCreditGateway, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.BillingAlertCreditGateway>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IAlertMuteReader, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.EfCoreAlertMuteReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IAlertInboxPublisher, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.InboxAlertPublisher>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityAlertRunner, FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.MonthlyActivityAlertRunner>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.IMonthlyActivityAlertSettingsUseCases, FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts.MonthlyActivityAlertSettingsUseCases>();
        services.AddSingleton<INotificationTextRenderer, FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts.MonthlyActivityAlertTextRenderer>();
        services.AddSingleton<INotificationTextRenderer, FinancialCopilot.Infrastructure.Financial.CodalAlerts.CodalAnnouncementTextRenderer>();
        services.AddScoped<INotificationOperations, NotificationOperations>();
        services.AddScoped<AlertHistoryUseCases>();
        services.AddScoped<IAlertHistoryUseCases>(provider => provider.GetRequiredService<AlertHistoryUseCases>());
        services.AddScoped<IAlertOutcomeHandoffProcessor>(provider => provider.GetRequiredService<AlertHistoryUseCases>());
        services.AddScoped<ITelegramNotificationTransport, TelegramNotificationTransport>();
        services.AddScoped<IAlertRuleRepository, EfCoreAlertRuleRepository>();
        services.AddScoped<IGovernedAlertRuleParser, GovernedAlertRuleParser>();
        services.AddScoped<IConditionalTrackerEntitlementPolicy, ConditionalTrackerEntitlementPolicy>();
        services.AddScoped<IConditionalTrackerUseCases, ConditionalTrackerUseCases>();
        services.AddScoped<IConditionalTrackerEvaluationProcessor, ConditionalTrackerEvaluationProcessor>();
        services.AddOptions<RadarOptions>()
            .BindConfiguration(RadarOptions.SectionName);
        services.AddScoped<IRadarRepository, RadarRepository>();
        services.AddScoped<IRadarEntitlementPolicy, RadarEntitlementPolicy>();
        services.AddScoped<IRadarNotificationPolicyGate, AllowRadarNotificationPolicyGate>();
        services.AddScoped<IRadarUseCases, RadarUseCases>();
        services.AddScoped<IRadarEvaluationProcessor, RadarEvaluationProcessor>();
        // Feature 199 phase 1 G1: technical ready filters are listed only while TechnicalAnalysis:ScreenerEnabled is on.
        services.AddSingleton<IProfessionalFilterCatalog>(provider => new GovernedProfessionalFilterCatalog(
            provider.GetRequiredService<IConfiguration>().GetValue<bool>("TechnicalAnalysis:ScreenerEnabled"),
            provider.GetRequiredService<ChatScreenerOptions>().ExpressionsEnabled));
        services.AddScoped<ISavedFilterRepository, SavedFilterRepository>();
        services.AddScoped<IProfessionalScannerEntitlementPolicy, ProfessionalScannerEntitlementPolicy>();
        services.AddScoped<IProfessionalScannerUseCases, ProfessionalScannerUseCases>();
        services.AddScoped<PersistedMarketDataProvider>();
        services.AddScoped<IMarketDataProvider>(provider =>
            provider.GetRequiredService<PersistedMarketDataProvider>());

        // Missing-answer feedback (spec 028). Phase 1 default: real repository, no-op collector
        // (so production has zero collection overhead until MissingAnswerFeedback:Enabled=true).
        services
            .AddOptions<MissingAnswerFeedbackOptions>()
            .BindConfiguration(MissingAnswerFeedbackOptions.SectionName);
        services.AddScoped<IMissingAnswerFeedbackRepository, EfCoreMissingAnswerFeedbackRepository>();
        services.AddSingleton<NoOpMissingAnswerFeedbackCollector>();
        services.AddSingleton<AsyncFireAndForgetMissingAnswerFeedbackCollector>();
        services.AddSingleton<IMissingAnswerFeedbackCollector>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<MissingAnswerFeedbackOptions>>().Value;
            return settings.Enabled
                ? provider.GetRequiredService<AsyncFireAndForgetMissingAnswerFeedbackCollector>()
                : provider.GetRequiredService<NoOpMissingAnswerFeedbackCollector>();
        });
        services.AddScoped<FinancialDataSyncProcessor>();
        services.AddScoped<IFinancialDataSyncProcessor>(provider =>
            provider.GetRequiredService<FinancialDataSyncProcessor>());
        services.AddScoped<IDataSyncRunReader>(provider =>
            provider.GetRequiredService<FinancialDataSyncProcessor>());
        services.AddOptions<RabbitMqDataSyncOptions>()
            .BindConfiguration(RabbitMqDataSyncOptions.SectionName)
            .Validate(
                options => options.ConsumerCount is > 0 and <= 32,
                "DataSyncMessaging:ConsumerCount must be between 1 and 32.")
            .ValidateOnStart();
        services.AddSingleton<RabbitMqDataSyncRequestBus>();
        services.AddSingleton<IDataSyncRequestPublisher>(provider =>
            provider.GetRequiredService<RabbitMqDataSyncRequestBus>());
        services.AddSingleton<IDataSyncRequestConsumer>(provider =>
            provider.GetRequiredService<RabbitMqDataSyncRequestBus>());
        services.AddOptions<RabbitMqFeatureOptions>()
            .BindConfiguration(RabbitMqFeatureOptions.SectionName);
        services.AddSingleton<RabbitMqFeatureBus>();
        services.AddSingleton<IFeatureRecalculationPublisher>(provider =>
            provider.GetRequiredService<RabbitMqFeatureBus>());
        services.AddSingleton<IFeatureRecalculationConsumer>(provider =>
            provider.GetRequiredService<RabbitMqFeatureBus>());

        // Spec 058 â€” live data sync monitor: scoped reader aggregates all provider run states;
        // singleton polling monitor fan-outs SSE events to connected admin clients.
        services.AddScoped<IDataSyncActivityReader, EfCoreDataSyncActivityReader>();
        services
            .AddOptions<DataSyncMonitorOptions>()
            .BindConfiguration(DataSyncMonitorOptions.SectionName);
        services.AddSingleton<PollingDataSyncActivityMonitor>();
        services.AddSingleton<IDataSyncActivityMonitor>(provider =>
            provider.GetRequiredService<PollingDataSyncActivityMonitor>());
        services.AddHostedService(provider =>
            provider.GetRequiredService<PollingDataSyncActivityMonitor>());

        // Feature 148 must stay last: CyclicalWaves-mode Chat registrations replace the defaults above.
        services.AddCyclicalWavesV2AndProviderSelection(configuration);

        return services;
    }

    /// <summary>
    /// Change «sol-deep-analysis-web-search»: prices (PO-6) and technical budgets (PO-8) are two separately validated
    /// sections with separate owners. Both are registered in every mode because billing settles and replays the
    /// fixed tiers. The price section is validated whenever it is present or the feature is on.
    /// </summary>
    /// <summary>
    /// Feature 181 — major shareholders from the public TSETMC CDN API: manual runs (API), queued and scheduled runs
    /// (worker). Off by default; without <c>TsetmcShareholders:Enabled</c> no request is made.
    /// </summary>
    /// <summary>Change 179 «codal-fetch»: the Codal adapter, run store and use cases (off unless CodalFundPortfolio:Enabled).</summary>
    /// <summary>
    /// Feature 194 «دستیار راهنمای ساپیو»: its own settings, model adapter, allowances and log. Independent of the chat
    /// pipeline (no orchestration, provider registry, capabilities or billing); off unless HelpAssistant:Enabled is true.
    /// </summary>
    private static void AddHelpAssistant(IServiceCollection services)
    {
        services.AddOptions<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>()
            .BindConfiguration(FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions.SectionName)
            .Validate(options => { options.Validate(); return true; })
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<IOptions<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>>().Value);
        services.AddSingleton<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantAllowance>(provider =>
            new FinancialCopilot.Application.AI.HelpAssistant.InMemoryHelpAssistantAllowance(provider.GetService<TimeProvider>()));
        services.AddSingleton(provider =>
            new FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantBreaker(provider.GetService<TimeProvider>()));
        services.AddSingleton<FinancialCopilot.Application.AI.HelpAssistant.IHelpCorpusPart>(_ =>
            FinancialCopilot.Application.AI.HelpAssistant.FrontendGuidesHelpCorpusPart.Load());
        services.AddSingleton<FinancialCopilot.Application.AI.HelpAssistant.IHelpCorpus>(provider =>
            new FinancialCopilot.Application.AI.HelpAssistant.ProductGuideHelpCorpus(
                provider.GetRequiredService<FinancialCopilot.Application.AI.ProductGuide.IProductGuideDocument>(),
                provider.GetServices<FinancialCopilot.Application.AI.HelpAssistant.IHelpCorpusPart>()));
        foreach (var client in new[]
                 {
                     FinancialCopilot.Infrastructure.AI.HelpAssistant.OpenAiCompatibleHelpAssistantModel.PrimaryClient,
                     FinancialCopilot.Infrastructure.AI.HelpAssistant.OpenAiCompatibleHelpAssistantModel.FallbackClient
                 })
        {
            // The adapter enforces TimeoutSeconds itself; this is only the backstop.
            services.AddHttpClient(client, (provider, http) => http.Timeout = TimeSpan.FromSeconds(provider
                .GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>().TimeoutSeconds + 5));
        }

        services.AddSingleton<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantModel,
            FinancialCopilot.Infrastructure.AI.HelpAssistant.OpenAiCompatibleHelpAssistantModel>();
        services.AddScoped<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantInteractionLog,
            FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreHelpAssistantInteractionLog>();
        services.AddScoped(provider => new FinancialCopilot.Application.AI.HelpAssistant.AskHelpAssistant(
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpCorpus>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantModel>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantAllowance>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantBreaker>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantInteractionLog>(),
            provider.GetService<TimeProvider>()));

        // Feature 197: the Telegram support channel's adapter in front of the same helper; off unless its own switch is on.
        services.AddSingleton<FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport.TelegramSupportBurstGuard>();
        services.AddScoped<FinancialCopilot.Domain.HelpAssistant.ISupportConversationRepository,
            FinancialCopilot.Infrastructure.Conversations.Persistence.EfCoreSupportConversationRepository>();
        services.AddScoped(provider => new FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport.AnswerTelegramSupportMessage(
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.AskHelpAssistant>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpCorpus>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.IHelpAssistantInteractionLog>(),
            provider.GetRequiredService<FinancialCopilot.Domain.HelpAssistant.ISupportConversationRepository>(),
            provider.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport.TelegramSupportBurstGuard>(),
            provider.GetService<TimeProvider>()));
    }

    private static void AddCodalFundPortfolioFetch(IServiceCollection services)
    {
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundPortfolioOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundPortfolioOptions.SectionName)
            .Validate(options => options.HasValidUrls, "CodalFundPortfolio:SearchBaseUrl and SiteBaseUrl must be absolute https URLs that end with '/'.")
            .Validate(options => options.HasValidLimits,
                "CodalFundPortfolio limits: RequestTimeoutSeconds 1-60, DelayBetweenRequestsMilliseconds 250-60000, MaxRetries 0-3, " +
                "RetryDelayMilliseconds 0-30000, MaxSearchPages 1-50, MaxResponseBytes >= 65536, MaxMonthsBack 1-24, " +
                "MaxAttachmentsPerRun 1-2000, RunBudgetMinutes 1-120.")
            .Validate(options => options.Schedule.ToSettings().HasValidWindow,
                "CodalFundPortfolio:Schedule: 1 <= FirstDay <= LastDay <= 29 (Jalali days), HourTehran 0-23.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundPortfolioOptions>>().Value.ToSettings());
        // Feature 216: one Codal HTTP channel and one pace for every Codal job in this process (fund portfolio fetch,
        // BUG-133 catch-up, dividend letters); the port adapters below are thin and share it.
        services.AddSingleton<FinancialCopilot.Infrastructure.Financial.Codal.CodalRequestGate>();
        services
            .AddHttpClient<FinancialCopilot.Infrastructure.Financial.Codal.CodalGateway>((provider, client) =>
            {
                var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                    FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundPortfolioOptions>>().Value;
                // Each request sets its own, shorter limit; this is the outer bound.
                client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds + 5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; market-data-client)");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                UseCookies = false,
                AllowAutoRedirect = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddTransient<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundDisclosureClient>();
        services.AddTransient<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.ICodalFundDisclosureSource>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundDisclosureClient>());
        // BUG-133: Codal-driven catch-up of monthly production/sales reports; off by default. Same client, same pace.
        services.AddTransient<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.IMonthlyActivityLetterSource>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.CodalFundDisclosureClient>());
        services.AddTransient<FinancialCopilot.Application.FinancialData.Dividends.ICodalDividendLetterSource,
            FinancialCopilot.Infrastructure.Financial.Dividends.CodalDividendLetterClient>();
        services.AddOptions<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.MonthlyReportCatchUpOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.MonthlyReportCatchUpOptions.SectionName)
            .Validate(options => options.IsValid(),
                "MonthlyReportCatchUp: IntervalSeconds 60-86400, LookbackDays 1-60, InitialLookbackDays LookbackDays-90, " +
                "MaxPagesPerPass 1-500, MaxFetchesPerPass 1-200, GraceMinutes 0-1440, GiveUpAfterHours 1-720.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
            FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.MonthlyReportCatchUpOptions>>().Value);
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.IMonthlyReportPublicationRepository,
            FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp.EfCoreMonthlyReportPublicationRepository>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.IStoredMonthlyReportProbe,
            FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp.EfCoreStoredMonthlyReportProbe>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.IMonthlyReportCompanyResolver,
            FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp.MonthlyReportCompanyResolver>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.IMonthlyReportFetcher,
            FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp.SingleCompanyMonthlyReportFetcher>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp.MonthlyReportCatchUpRunner>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.ICodalFetchStore,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.EfCoreCodalFetchStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalFetchAdminUseCases>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.ICodalFundUnitCatalog, EfCoreFundSecurityCatalog>();
        services.AddSingleton<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.IFundWorkbookTextReader,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.WorkbookTextReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalFetchRunner>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalFetchAssignUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalFetchCycle>();
    }

    /// <summary>Feature 140/205 Slice A: IME physical trades, producer registry and manual mapping, backfill.</summary>
    private static void AddImeTrades(IServiceCollection services)
    {
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Ime.ImeTradesOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Ime.ImeTradesOptions.SectionName)
            .Validate(options => options.IsValid,
                "ImeTrades: BaseUrl must be an absolute https URL ending with '/', TradesPath relative, RequestTimeoutSeconds 5-120, " +
                "MaxRetries 0-5, times HH:mm, quiet windows HH:mm-HH:mm, BackfillEarliestYearMonth a Shamsi yyyyMM not before 138706.")
            .ValidateOnStart();
        services
            .AddHttpClient<FinancialCopilot.Application.FinancialData.Ime.IImeTradeSource,
                FinancialCopilot.Infrastructure.Financial.Ime.ImeTradeHttpSource>((provider, client) =>
            {
                var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                    FinancialCopilot.Infrastructure.Financial.Ime.ImeTradesOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
                // Each attempt sets its own, shorter limit; this is the outer bound.
                client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds + 10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; market-data-client)");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeTradeStore, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeTradeStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeProducerRepository, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeProducerRepository>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeCompanyDirectory, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeCompanyDirectory>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeBackfillStore, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeBackfillStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeAdminQueries, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeAdminQueries>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.ImportImeTradesUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.ImeProducerAdministration>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeMonthlySalesProjector, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeMonthlySalesProjector>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeSalesPreviewReader, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeSalesPreviewReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewQuery>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeProductPriceReader, FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeProductPriceReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.GetImeProductPriceTrendUseCase>();
        // Feature 214: the company products card (switch ImeCompanyProducts:Enabled, off: the 208 list stays).
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.GetImeCompanyProductsUseCase>();
        services.AddSingleton(provider => new FinancialCopilot.Application.FinancialData.Ime.ImeCompanyProductsSettings(
            provider.GetRequiredService<IConfiguration>().GetValue<bool>(
                FinancialCopilot.Application.FinancialData.Ime.ImeCompanyProductsSettings.SectionName + ":Enabled")));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IGetImeProductPriceCardUseCase,
            FinancialCopilot.Application.FinancialData.Ime.GetImeProductPriceCardUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.IGetImeSalesPreviewCardUseCase,
            FinancialCopilot.Application.FinancialData.Ime.GetImeSalesPreviewCardUseCase>();
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions.SectionName)
            .Validate(options => options.IsValid, "ImeSalesPreview: CalibrationMonths 1-24, MinCalibrationMonths 1..CalibrationMonths, MaxShareSpread >= 1, MinElapsedTradingDays >= 1, CalibrationLookbackMonths >= CalibrationMonths.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions>>()
            .Value.ToThresholds());
        services.AddSingleton(provider => provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Infrastructure.Financial.Ime.ImeTradesOptions>>()
            .Value.ToBackfillSettings());
        services.AddScoped<FinancialCopilot.Application.FinancialData.Ime.ImeBackfillService>();
    }

    private static void AddMajorShareholders(IServiceCollection services)
    {
        services
            .AddOptions<FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders.TsetmcShareholdersOptions>()
            .BindConfiguration(FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders.TsetmcShareholdersOptions.SectionName)
            .Validate(options => options.HasValidBaseUrl, "TsetmcShareholders:BaseUrl must be an absolute https URL that ends with '/'.")
            .Validate(options => options.HasValidLimits,
                "TsetmcShareholders limits: RequestTimeoutSeconds 1-60, DelayBetweenRequestsMilliseconds >= 100, MaxRetries 0-3, " +
                "RetryDelayMilliseconds 0-30000, MaxConsecutiveFailures >= 5, MaxResponseBytes >= 16384, BackfillMaxDays 1-400, " +
                "ScheduleRetryMinutes 0 or 5-180, PublicationSettleMinutes 0-240, positive ProbeInstrumentCodes.")
            .Validate(options => options.HasValidSchedule,
                "TsetmcShareholders:ScheduleTehran and VerifyTehran entries must be 'Day HH:mm' with an English day name (for example 'Wednesday 22:00').")
            .ValidateOnStart();
        services.AddSingleton(provider => provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders.TsetmcShareholdersOptions>>()
            .Value.ToSettings());
        services
            .AddHttpClient<FinancialCopilot.Application.FinancialData.Shareholders.IMajorShareholdersSource,
                FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders.TsetmcShareholderCdnClient>((provider, client) =>
            {
                var opts = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                    FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders.TsetmcShareholdersOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
                // Each call sets its own, shorter limit; this is the outer bound.
                client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds + 5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; market-data-client)");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.IShareholderInstrumentCatalog,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholderInstrumentCatalog>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.IShareholdingSnapshotStore,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholdingSnapshotStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.IShareholderSyncRunStore,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholderSyncRunStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.MajorShareholdersSyncUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.ShareholderWorkerCycle>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.ShareholdersQueries>();

        // Change 181 «history-backfill»: the lists of earlier days through the same client and stores.
        services.AddTransient<FinancialCopilot.Application.FinancialData.Shareholders.IShareholderDatedListSource>(provider =>
            provider.GetRequiredService<FinancialCopilot.Application.FinancialData.Shareholders.IMajorShareholdersSource>()
                as FinancialCopilot.Application.FinancialData.Shareholders.IShareholderDatedListSource
            ?? throw new InvalidOperationException("The registered major shareholders source has no dated service."));
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.IShareholdingHistoryStore,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholdingSnapshotStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.IShareholderBackfillRunStore,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholderBackfillRunStore>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.MajorShareholdersBackfillUseCase>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.ShareholderBackfillCycle>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.ShareholderBackfillQueries>();

        // Feature 182: the chat answer reads the stored lists; no request to TSETMC, so it does not need the switch above.
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IMajorShareholdersReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreMajorShareholdersReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IGetMajorShareholdersCardUseCase,
            FinancialCopilot.Application.FinancialData.Shareholders.Answers.GetMajorShareholdersCardUseCase>();
        // Change 182 «holder-holdings»: the reverse answer reads the newest lists through one shared ten-minute copy.
        services.AddSingleton<FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.ShareholderHoldingsCache>();
        services.AddScoped<FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholderHoldingsReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IShareholderHoldingsReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.CachedShareholderHoldingsReader>();
        services.AddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IGetShareholderHoldingsCardUseCase,
            FinancialCopilot.Application.FinancialData.Shareholders.Answers.GetShareholderHoldingsCardUseCase>();
    }

    private static void AddGroundedAnalysis(IServiceCollection services, IConfiguration configuration)
    {
        var featureEnabled = configuration.GetValue<bool>($"{GroundedAnalysisOptions.SectionName}:Enabled");
        var pricingConfigured = configuration.GetSection(GroundedAnalysisPricingOptions.SectionName).Exists();
        services.AddOptions<GroundedAnalysisPricingOptions>()
            .BindConfiguration(GroundedAnalysisPricingOptions.SectionName)
            .Validate(options =>
            {
                if (featureEnabled || pricingConfigured) options.Validate();
                return true;
            })
            .ValidateOnStart();
        services.AddSingleton(provider => new GroundedAnalysisPricing(
            provider.GetRequiredService<IOptions<GroundedAnalysisPricingOptions>>().Value));
        services.AddOptions<GroundedAnalysisOptions>()
            .BindConfiguration(GroundedAnalysisOptions.SectionName)
            .Validate(options => { options.Validate(); return true; })
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<GroundedAnalysisOptions>>().Value);
        services.AddSingleton<GroundedAnalysisProfiles>();
        // Monitoring only (FR-13): no billing type depends on it.
        services.AddSingleton<FinancialCopilot.Infrastructure.AI.GroundedAnalysis.GroundedAnalysisTelemetry>();
    }

    private static AiModelProviderDescriptor ToDescriptor(AiModelProviderRegistration registration) =>
        new(
            registration.ProviderKey,
            registration.ModelKey,
            registration.HostingMode,
            registration.Capabilities,
            registration.Enabled,
            registration.Priority,
            registration.AllowedTenantIds.Count == 0
                ? null
                : registration.AllowedTenantIds.ToHashSet(),
            registration.DataResidency,
            registration.AllowSensitivePrompts,
            registration.StatefulContinuation);

    internal const string ResponsesGatewayAdapter = "OpenAIResponses";
    /// <summary>Change «claude-chat-fallback»: a gateway asked through <c>/chat/completions</c> (ArvanCloud's Claude models).</summary>
    internal const string ChatCompletionsGatewayAdapter = "OpenAIChatCompletions";
    internal const string ResponsesGatewayHttpClientName = "ResponsesGatewayHostedAiModelTransport";

    /// <summary>
    /// Feature 195: the configured gateways (Adapter OpenAIResponses, or OpenAIChatCompletions since change
    /// «claude-chat-fallback»).
    /// </summary>
    internal static IReadOnlyList<AiModelProviderRegistration> ResponsesGatewayRegistrations(IConfiguration configuration) =>
        (configuration.GetSection(AiModelProviderOptions.SectionName).Get<AiModelProviderOptions>()?.Providers ?? [])
            .Where(item => (string.Equals(item.Adapter, ResponsesGatewayAdapter, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.Adapter, ChatCompletionsGatewayAdapter, StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(item.ProviderKey))
            .ToArray();

    internal static string? ResolveRegistrationKey(AiModelProviderRegistration registration)
    {
        var apiKey = !string.IsNullOrWhiteSpace(registration.CredentialSecretReference)
            ? Environment.GetEnvironmentVariable(registration.CredentialSecretReference.Trim())
            : null;
        return string.IsNullOrWhiteSpace(apiKey) ? registration.ApiKey : apiKey.Trim();
    }

    private static bool KnownRouteProvider(IConfiguration configuration, string providerKey) =>
        string.Equals(providerKey, AiModelRoutesOptions.OpenAiProviderKey, StringComparison.OrdinalIgnoreCase) ||
        ResponsesGatewayRegistrations(configuration)
            .Any(item => string.Equals(item.ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase)) ||
        // The default alternate may be absent from configuration: then the route simply has no fallback candidate.
        string.Equals(providerKey, AiModelRoutesOptions.DefaultAlternateProviderKey, StringComparison.OrdinalIgnoreCase);

    private static string EnsureTrailingSlash(string value) => value.EndsWith('/') ? value : value + "/";

    private static AiModelProviderRegistration? GetRegistration(
        AiModelProviderOptions options,
        string adapter) =>
        options.Providers.FirstOrDefault(item =>
            string.Equals(item.Adapter, adapter, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.ProviderKey, adapter, StringComparison.OrdinalIgnoreCase));

    private static AiModelProviderRegistration? CreateOpenAiRegistration(AiProviderOptions options) =>
        HasProviderConfiguration(options, "OpenAI")
            ? new AiModelProviderRegistration
            {
                ProviderKey = "OpenAI",
                ModelKey = options.OpenAI.Model,
                HostingMode = AiProviderHostingMode.Hosted,
                Adapter = "OpenAI",
                Endpoint = "https://api.openai.com/v1/",
                Enabled = true,
                Priority = 10,
                Capabilities = AiModelCapability.ChatCompletion |
                    AiModelCapability.StructuredOutput |
                    AiModelCapability.ToolCalling |
                    AiModelCapability.Streaming |
                    AiModelCapability.UsageReporting |
                    AiModelCapability.HealthCheck |
                    AiModelCapability.WebSearch,
                TimeoutSeconds = 120
            }
            : null;

    private static AiModelProviderRegistration? CreateDeepSeekRegistration(AiProviderOptions options) =>
        HasProviderConfiguration(options, "DeepSeek")
            ? new AiModelProviderRegistration
            {
                ProviderKey = "DeepSeek",
                ModelKey = options.DeepSeek.Model,
                HostingMode = AiProviderHostingMode.Hosted,
                Adapter = "DeepSeek",
                Endpoint = options.DeepSeek.BaseUrl,
                Enabled = true,
                Priority = 10,
                Capabilities = AiModelCapability.ChatCompletion |
                    AiModelCapability.StructuredOutput |
                    AiModelCapability.ToolCalling |
                    AiModelCapability.Streaming |
                    AiModelCapability.UsageReporting |
                    AiModelCapability.HealthCheck,
                TimeoutSeconds = 120
            }
            : null;

    private static bool HasProviderConfiguration(AiProviderOptions options, string providerKey) =>
        string.Equals(options.DefaultProvider, providerKey, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Feature 202: the Bale bot reuses the Telegram services, one instance per messenger. Bale's instances are keyed
    /// by <see cref="MessengerPlatform.Bale"/>; Telegram's stay the ordinary registrations.
    /// </summary>
    private static void AddBaleMessenger(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BaleOptions>()
            .Bind(configuration.GetSection(BaleOptions.SectionName))
            .Validate(options => options.IsValid(),
                "Bale options need a bot username, a 1-60 minute link lifetime and, when its gateway is on, an HTTPS (or compose-host HTTP) URL, service identity, secret and bounded timeout.")
            .ValidateOnStart();
        services.AddSingleton(provider => new MessengerAvailability(
            provider.GetRequiredService<IOptions<BaleOptions>>().Value.Enabled));
        services.AddScoped(typeof(IMessengerServices<>), typeof(MessengerServices<>));
        services.AddScoped<IMessengerConnections, MessengerConnections>();

        const MessengerPlatform bale = MessengerPlatform.Bale;
        services.AddHttpClient(BaleGatewayHttpClientName);
        services.AddKeyedTransient<ITelegramGatewayClient>(bale, (provider, _) => new TelegramGatewayClient(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(BaleGatewayHttpClientName),
            Options.Create(provider.GetRequiredService<IOptions<BaleOptions>>().Value.Gateway),
            provider.GetRequiredService<ILogger<TelegramGatewayClient>>()));
        services.AddKeyedScoped<ITelegramChannelMembershipProvider>(bale, (provider, key) =>
            ActivatorUtilities.CreateInstance<TelegramBotMembershipProvider>(
                provider, provider.GetRequiredKeyedService<ITelegramGatewayClient>(key)));

        services.AddKeyedScoped<TelegramLinkService>(bale, (provider, _) =>
            ActivatorUtilities.CreateInstance<TelegramLinkService>(provider, bale));
        services.AddKeyedScoped<ITelegramLinkService>(bale, (provider, key) => provider.GetRequiredKeyedService<TelegramLinkService>(key));
        services.AddKeyedScoped<ITelegramIdentityLinkReader>(bale, (provider, key) => provider.GetRequiredKeyedService<TelegramLinkService>(key));

        services.AddKeyedScoped<TelegramMembershipService>(bale, (provider, key) =>
        {
            var telegram = provider.GetRequiredService<IOptions<TelegramMembershipOptions>>().Value;
            var baleChannel = provider.GetRequiredService<IOptions<BaleOptions>>().Value.Membership.RequiredChannelId;
            var membershipOptions = Options.Create(new TelegramMembershipOptions
            {
                RequiredChannelId = baleChannel,
                VerificationCacheMinutes = telegram.VerificationCacheMinutes,
                ProviderFailureCacheMinutes = telegram.ProviderFailureCacheMinutes,
                DailyFreeCredits = telegram.DailyFreeCredits,
                PolicyVersion = telegram.PolicyVersion,
                WelcomeGiftCredits = telegram.WelcomeGiftCredits,
                MonthlyGiftCredits = telegram.MonthlyGiftCredits,
                GiftPolicyVersion = telegram.GiftPolicyVersion
            });
            return ActivatorUtilities.CreateInstance<TelegramMembershipService>(
                provider,
                provider.GetRequiredKeyedService<ITelegramIdentityLinkReader>(key),
                provider.GetRequiredKeyedService<ITelegramChannelMembershipProvider>(key),
                membershipOptions,
                bale);
        });
        services.AddKeyedScoped<ITelegramMembershipService>(bale, (provider, key) => provider.GetRequiredKeyedService<TelegramMembershipService>(key));

        services.AddKeyedScoped<ITelegramAiAssistantAdapter>(bale, (provider, key) =>
            ActivatorUtilities.CreateInstance<TelegramAiAssistantAdapter>(
                provider,
                provider.GetRequiredKeyedService<ITelegramIdentityLinkReader>(key),
                provider.GetRequiredKeyedService<ITelegramMembershipService>(key),
                bale));

        // Bale Mini App: the Feature 200 use cases with Bale's HMAC validator, Bale links and amr bale-mini-app.
        services.AddOptions<BaleMiniAppOptions>()
            .Bind(configuration.GetSection(BaleMiniAppOptions.SectionName))
            .Validate(options => options.IsValid(),
                "Bale Mini App options need the Bale bot token, a 1-1440 minute initData age and a 0-600 second clock skew when enabled.")
            .ValidateOnStart();
        services.AddKeyedSingleton<ITelegramInitDataValidator>(bale, (provider, _) =>
            ActivatorUtilities.CreateInstance<BaleInitDataValidator>(provider));
        services.AddKeyedSingleton(bale, (provider, _) => new TelegramMiniAppPolicy(
            provider.GetRequiredService<IOptions<BaleOptions>>().Value.Enabled &&
            provider.GetRequiredService<IOptions<BaleMiniAppOptions>>().Value.Enabled));
        services.AddKeyedScoped<ITelegramMiniAppSessionIssuer>(bale, (provider, _) =>
            new TelegramMiniAppSessionIssuer(
                provider.GetRequiredService<IOwnedIdentityService>(),
                OwnedIdentityService.BaleMiniAppAuthenticationMethod));
        services.AddKeyedScoped(bale, (provider, key) => new TelegramMiniAppSignInUseCase(
            provider.GetRequiredKeyedService<ITelegramInitDataValidator>(key),
            provider.GetRequiredKeyedService<ITelegramIdentityLinkReader>(key),
            provider.GetRequiredKeyedService<ITelegramMiniAppSessionIssuer>(key),
            provider.GetRequiredKeyedService<TelegramMiniAppPolicy>(key)));
        services.AddKeyedScoped(bale, (provider, key) => new TelegramMiniAppLinkUseCase(
            provider.GetRequiredKeyedService<ITelegramInitDataValidator>(key),
            provider.GetRequiredKeyedService<TelegramLinkService>(key),
            provider.GetRequiredKeyedService<TelegramMiniAppPolicy>(key)));
    }

    private const string BaleGatewayHttpClientName = "BaleGateway";
}
