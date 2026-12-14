using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

public sealed class FinancialIngestionDbContext(DbContextOptions<FinancialIngestionDbContext> options) : DbContext(options)
{
    public DbSet<NormalizedCompanyRow> Companies => Set<NormalizedCompanyRow>();

    public DbSet<NoavaranEligibleCompanyRow> NoavaranEligibleCompanies =>
        Set<NoavaranEligibleCompanyRow>();

    public DbSet<NormalizedIndustryRow> Industries => Set<NormalizedIndustryRow>();

    public DbSet<NormalizedIndustryGroupRow> IndustryGroups => Set<NormalizedIndustryGroupRow>();

    public DbSet<NormalizedMarketRow> Markets => Set<NormalizedMarketRow>();

    public DbSet<NormalizedFinancialStatementRow> FinancialStatements => Set<NormalizedFinancialStatementRow>();

    public DbSet<NormalizedFinancialStatementLineItemRow> FinancialStatementLineItems =>
        Set<NormalizedFinancialStatementLineItemRow>();

    public DbSet<FinancialStatementSourceItemCatalogRow> FinancialStatementSourceItems =>
        Set<FinancialStatementSourceItemCatalogRow>();

    public DbSet<FinancialStatementSourceItemMetricMappingRow> FinancialStatementSourceItemMetricMappings =>
        Set<FinancialStatementSourceItemMetricMappingRow>();

    public DbSet<NormalizedMonthlyReportRow> MonthlyReports => Set<NormalizedMonthlyReportRow>();

    public DbSet<NormalizedMonthlyReportLineItemRow> MonthlyReportLineItems =>
        Set<NormalizedMonthlyReportLineItemRow>();

    public DbSet<DataSyncRunRow> SyncRuns => Set<DataSyncRunRow>();

    public DbSet<MetricRecalculationRequestRow> MetricRecalculationRequests =>
        Set<MetricRecalculationRequestRow>();

    public DbSet<CodalDbSyncStateRow> CodalDbSyncStates => Set<CodalDbSyncStateRow>();

    public DbSet<NadpcoApiSyncStateRow> NadpcoApiSyncStates => Set<NadpcoApiSyncStateRow>();

    public DbSet<NadpcoScheduledSyncRunRow> NadpcoScheduledSyncRuns => Set<NadpcoScheduledSyncRunRow>();

    public DbSet<ArchiveImportRunRow> ArchiveImportRuns => Set<ArchiveImportRunRow>();

    public DbSet<ArchiveFreezeStateRow> ArchiveFreezeStates => Set<ArchiveFreezeStateRow>();

    public DbSet<MonthlyActivityBackfillStateRow> MonthlyActivityBackfillStates =>
        Set<MonthlyActivityBackfillStateRow>();

    public DbSet<MonthlyActivityBackfillBatchRow> MonthlyActivityBackfillBatches =>
        Set<MonthlyActivityBackfillBatchRow>();

    public DbSet<MonthlyActivityBackfillOutboxRow> MonthlyActivityBackfillOutbox =>
        Set<MonthlyActivityBackfillOutboxRow>();

    public DbSet<NadpcoFundamentalIndexObservationRow> NadpcoFundamentalIndexObservations =>
        Set<NadpcoFundamentalIndexObservationRow>();

    public DbSet<FundamentalIndexCatchUpRunRow> FundamentalIndexCatchUpRuns =>
        Set<FundamentalIndexCatchUpRunRow>();

    public DbSet<TradingInstrumentRow> TradingInstruments => Set<TradingInstrumentRow>();
    public DbSet<IntradayTradeSnapshotRow> IntradayTradeSnapshots => Set<IntradayTradeSnapshotRow>();
    public DbSet<DailyInstrumentTradeRow> DailyInstrumentTrades => Set<DailyInstrumentTradeRow>();
    public DbSet<IntradayIndexSnapshotRow> IntradayIndexSnapshots => Set<IntradayIndexSnapshotRow>();
    public DbSet<DailyIndexSnapshotRow> DailyIndexSnapshots => Set<DailyIndexSnapshotRow>();
    public DbSet<LatestMarketQuoteRow> LatestMarketQuotes => Set<LatestMarketQuoteRow>();
    public DbSet<StockMarketSyncStateRow> StockMarketSyncStates => Set<StockMarketSyncStateRow>();
    public DbSet<OptionContractRow> OptionContracts => Set<OptionContractRow>();
    public DbSet<OptionOrderBookLevelRow> OptionOrderBookLevels => Set<OptionOrderBookLevelRow>();
    public DbSet<PriceAdjustmentEventRow> PriceAdjustmentEvents => Set<PriceAdjustmentEventRow>();
    public DbSet<InstrumentTradingStateRow> InstrumentTradingStates => Set<InstrumentTradingStateRow>();
    public DbSet<HistoricalBackfillRunRow> HistoricalBackfillRuns => Set<HistoricalBackfillRunRow>();
    public DbSet<HistoricalBackfillDiscrepancyRow> HistoricalBackfillDiscrepancies => Set<HistoricalBackfillDiscrepancyRow>();
    public DbSet<HistoricalOrphanDailyBarRow> HistoricalOrphanDailyBars => Set<HistoricalOrphanDailyBarRow>();
    public DbSet<MarketCalendarDayRow> MarketCalendarDays => Set<MarketCalendarDayRow>();
    public DbSet<AdjustedBarGenerationRow> AdjustedBarGenerations => Set<AdjustedBarGenerationRow>();
    public DbSet<InsCodeLinkRow> InsCodeLinks => Set<InsCodeLinkRow>();
    public DbSet<InsCodeLinkDecisionRow> InsCodeLinkDecisions => Set<InsCodeLinkDecisionRow>();
    public DbSet<TechnicalBandPeriodRow> TechnicalBandPeriods => Set<TechnicalBandPeriodRow>();
    public DbSet<TechnicalDailySnapshotRow> TechnicalDailySnapshots => Set<TechnicalDailySnapshotRow>();
    public DbSet<TechnicalSignalRow> TechnicalSignals => Set<TechnicalSignalRow>();
    public DbSet<TechnicalSnapshotRunRow> TechnicalSnapshotRuns => Set<TechnicalSnapshotRunRow>();
    public DbSet<AdjustedDailyBarRow> AdjustedDailyBars => Set<AdjustedDailyBarRow>();
    public DbSet<OptionContractTermChangeRow> OptionContractTermChanges => Set<OptionContractTermChangeRow>();
    public DbSet<RiskFreeRateRow> RiskFreeRates => Set<RiskFreeRateRow>();
    public DbSet<OptionDailyAnalyticsRow> OptionDailyAnalytics => Set<OptionDailyAnalyticsRow>();
    public DbSet<MarketQuoteMismatchRow> MarketQuoteMismatches => Set<MarketQuoteMismatchRow>();
    public DbSet<MarketWatchShadowComparisonRow> MarketWatchShadowComparisons => Set<MarketWatchShadowComparisonRow>();

    // Feature 181 — major shareholders from TSETMC.
    public DbSet<MajorShareholderSnapshotRow> MajorShareholderSnapshots => Set<MajorShareholderSnapshotRow>();
    public DbSet<MajorShareholderHoldingRow> MajorShareholderHoldings => Set<MajorShareholderHoldingRow>();
    public DbSet<MajorShareholderSyncRunRow> MajorShareholderSyncRuns => Set<MajorShareholderSyncRunRow>();
    public DbSet<WatchlistSymbolRow> WatchlistSymbols => Set<WatchlistSymbolRow>();

    public DbSet<MarketPulseSnapshotRow> MarketPulseSnapshots => Set<MarketPulseSnapshotRow>();

    public DbSet<MarketReportRow> MarketReports => Set<MarketReportRow>();

    public DbSet<FollowedSymbolRow> FollowedSymbols => Set<FollowedSymbolRow>();

    public DbSet<CodalAlertSubscriptionRow> CodalAlertSubscriptions => Set<CodalAlertSubscriptionRow>();

    // Feature 175: monthly production and sales alerts.
    public DbSet<MonthlyActivityEvaluationRow> MonthlyActivityEvaluations => Set<MonthlyActivityEvaluationRow>();
    public DbSet<MonthlyReportPublicationRow> MonthlyReportPublications => Set<MonthlyReportPublicationRow>();
    public DbSet<MonthlyReportCatchUpStateRow> MonthlyReportCatchUpStates => Set<MonthlyReportCatchUpStateRow>();

    public DbSet<MonthlyActivitySignalRow> MonthlyActivitySignals => Set<MonthlyActivitySignalRow>();

    public DbSet<MonthlyActivityAlertSubscriptionRow> MonthlyActivityAlertSubscriptions => Set<MonthlyActivityAlertSubscriptionRow>();

    public DbSet<MonthlyActivityAlertDeliveryRow> MonthlyActivityAlertDeliveries => Set<MonthlyActivityAlertDeliveryRow>();

    public DbSet<NotificationIntentRow> NotificationIntents => Set<NotificationIntentRow>();

    public DbSet<NotificationPreferenceRow> NotificationPreferences => Set<NotificationPreferenceRow>();

    public DbSet<NotificationCategoryPreferenceRow> NotificationCategoryPreferences => Set<NotificationCategoryPreferenceRow>();

    public DbSet<NotificationSymbolPreferenceRow> NotificationSymbolPreferences => Set<NotificationSymbolPreferenceRow>();

    public DbSet<NotificationPreferenceAuditRow> NotificationPreferenceAudits => Set<NotificationPreferenceAuditRow>();

    public DbSet<NotificationBatchRow> NotificationBatches => Set<NotificationBatchRow>();

    public DbSet<NotificationDeliveryAttemptRow> NotificationDeliveryAttempts => Set<NotificationDeliveryAttemptRow>();

    public DbSet<NotificationOutcomeHandoffRow> NotificationOutcomeHandoffs => Set<NotificationOutcomeHandoffRow>();

    public DbSet<NotificationOperationAuditRow> NotificationOperationAudits => Set<NotificationOperationAuditRow>();

    public DbSet<AlertRuleRow> AlertRules => Set<AlertRuleRow>();

    public DbSet<AlertRuleEvaluationStateRow> AlertRuleEvaluationStates => Set<AlertRuleEvaluationStateRow>();

    public DbSet<AlertRuleTriggerRow> AlertRuleTriggers => Set<AlertRuleTriggerRow>();

    public DbSet<CodalAlertSummaryRow> CodalAlertSummaries => Set<CodalAlertSummaryRow>();

    public DbSet<UserAlertRecordRow> UserAlertRecords => Set<UserAlertRecordRow>();

    public DbSet<UserAlertDeliveryTimelineRow> UserAlertDeliveryTimeline => Set<UserAlertDeliveryTimelineRow>();

    public DbSet<UserAlertReactionSnapshotRow> UserAlertReactionSnapshots => Set<UserAlertReactionSnapshotRow>();

    public DbSet<MissingAnswerFeedbackRow> MissingAnswerFeedbacks => Set<MissingAnswerFeedbackRow>();

    public DbSet<CompanyProductRevenueMixRow> CompanyProductRevenueMix => Set<CompanyProductRevenueMixRow>();

    public DbSet<CompanyMonthlyActivityTrendSnapshotRow> CompanyMonthlyActivityTrendSnapshots =>
        Set<CompanyMonthlyActivityTrendSnapshotRow>();

    public DbSet<CompanyPsGaugeSnapshotRow> CompanyPsGaugeSnapshots => Set<CompanyPsGaugeSnapshotRow>();

    public DbSet<CompanyPsHistoryPointRow> CompanyPsHistoryPoints => Set<CompanyPsHistoryPointRow>();

    public DbSet<CompanyPsSeriesSyncStateRow> CompanyPsSeriesSyncStates => Set<CompanyPsSeriesSyncStateRow>();

    public DbSet<CompanyPsVisualizationLeaseRow> CompanyPsVisualizationLeases => Set<CompanyPsVisualizationLeaseRow>();

    public DbSet<IndustryRelativeValuationSourceFactRow> IndustryRelativeValuationSourceFacts =>
        Set<IndustryRelativeValuationSourceFactRow>();

    public DbSet<IndustryRelativeValuationSourceLeaseRow> IndustryRelativeValuationSourceLeases =>
        Set<IndustryRelativeValuationSourceLeaseRow>();

    public DbSet<IndustryRelativeValuationCalculationRow> IndustryRelativeValuationCalculations =>
        Set<IndustryRelativeValuationCalculationRow>();
    public DbSet<IndustryRelativeValuationMetricRow> IndustryRelativeValuationMetrics =>
        Set<IndustryRelativeValuationMetricRow>();
    public DbSet<CompanyIndustryRelativeValuationRow> CompanyIndustryRelativeValuations =>
        Set<CompanyIndustryRelativeValuationRow>();
    public DbSet<IndustryWatchStateRow> IndustryWatchStates => Set<IndustryWatchStateRow>();
    public DbSet<IndustryWatchTransitionRow> IndustryWatchTransitions => Set<IndustryWatchTransitionRow>();
    public DbSet<IndustryWatchEvaluationRow> IndustryWatchEvaluations => Set<IndustryWatchEvaluationRow>();
    public DbSet<IndustryRelativeValuationOutboxRow> IndustryRelativeValuationOutbox =>
        Set<IndustryRelativeValuationOutboxRow>();

    public DbSet<MonthlySalesQualityRankingSnapshotRow> MonthlySalesQualityRankingSnapshots =>
        Set<MonthlySalesQualityRankingSnapshotRow>();

    public DbSet<InsightEventRow> InsightEvents => Set<InsightEventRow>();

    public DbSet<UserInsightStateRow> UserInsightStates => Set<UserInsightStateRow>();

    public DbSet<RadarProfileRow> RadarProfiles => Set<RadarProfileRow>();

    public DbSet<RadarSymbolOverrideRow> RadarSymbolOverrides => Set<RadarSymbolOverrideRow>();

    public DbSet<RadarEventMatchRow> RadarEventMatches => Set<RadarEventMatchRow>();

    public DbSet<RadarPreferenceAuditRow> RadarPreferenceAudits => Set<RadarPreferenceAuditRow>();

    public DbSet<SavedFilterRow> SavedFilters => Set<SavedFilterRow>();

    public DbSet<DerivedMetricRow> DerivedMetrics => Set<DerivedMetricRow>();

    public DbSet<FeatureDefinitionRow> FeatureDefinitions => Set<FeatureDefinitionRow>();

    public DbSet<FeatureSnapshotRow> FeatureSnapshots => Set<FeatureSnapshotRow>();

    public DbSet<FeatureComputationJobRow> FeatureComputationJobs => Set<FeatureComputationJobRow>();

    public DbSet<ComprehensiveAnalysisRow> ComprehensiveAnalyses => Set<ComprehensiveAnalysisRow>();

    public DbSet<ComprehensiveAnalysisTagRow> ComprehensiveAnalysisTags => Set<ComprehensiveAnalysisTagRow>();

    public DbSet<ComprehensiveAnalysisCategoryRow> ComprehensiveAnalysisCategories => Set<ComprehensiveAnalysisCategoryRow>();

    public DbSet<ComprehensiveAnalysisSyncLogRow> ComprehensiveAnalysisSyncLogs => Set<ComprehensiveAnalysisSyncLogRow>();

    public DbSet<Feature126EventStreamRow> Feature126EventStreams => Set<Feature126EventStreamRow>();
    public DbSet<Feature126EventRow> Feature126Events => Set<Feature126EventRow>();

    public DbSet<CyclicalWavesMetricSnapshotRow> CyclicalWavesMetricSnapshots =>
        Set<CyclicalWavesMetricSnapshotRow>();

    public DbSet<CyclicalWavesAcquisitionCheckRow> CyclicalWavesAcquisitionChecks =>
        Set<CyclicalWavesAcquisitionCheckRow>();

    // Feature 148: CyclicalWaves v2 provider data (schema "cyclicalwaves").
    public DbSet<CyclicalWavesV2TickerRow> CyclicalWavesV2Tickers => Set<CyclicalWavesV2TickerRow>();

    public DbSet<CyclicalWavesV2MetricDefinitionRow> CyclicalWavesV2MetricDefinitions =>
        Set<CyclicalWavesV2MetricDefinitionRow>();

    public DbSet<CyclicalWavesV2FinancialValueRow> CyclicalWavesV2FinancialValues =>
        Set<CyclicalWavesV2FinancialValueRow>();

    public DbSet<CyclicalWavesV2ScreenerMetadataRow> CyclicalWavesV2ScreenerMetadata =>
        Set<CyclicalWavesV2ScreenerMetadataRow>();

    public DbSet<CyclicalWavesV2IncomeStatementLineDefinitionRow> CyclicalWavesV2IncomeStatementLineDefinitions =>
        Set<CyclicalWavesV2IncomeStatementLineDefinitionRow>();

    public DbSet<CyclicalWavesV2IncomeStatementRow> CyclicalWavesV2IncomeStatements =>
        Set<CyclicalWavesV2IncomeStatementRow>();

    public DbSet<CyclicalWavesV2IncomeStatementValueRow> CyclicalWavesV2IncomeStatementValues =>
        Set<CyclicalWavesV2IncomeStatementValueRow>();

    public DbSet<CyclicalWavesV2AnalysisRow> CyclicalWavesV2Analyses => Set<CyclicalWavesV2AnalysisRow>();

    public DbSet<CyclicalWavesV2AnalysisCategoryRow> CyclicalWavesV2AnalysisCategories =>
        Set<CyclicalWavesV2AnalysisCategoryRow>();

    public DbSet<CyclicalWavesV2AnalysisTagRow> CyclicalWavesV2AnalysisTags => Set<CyclicalWavesV2AnalysisTagRow>();

    public DbSet<CyclicalWavesV2SyncRunRow> CyclicalWavesV2SyncRuns => Set<CyclicalWavesV2SyncRunRow>();
    public DbSet<CyclicalWavesV2GaugeAvailabilityRow> CyclicalWavesV2GaugeAvailability => Set<CyclicalWavesV2GaugeAvailabilityRow>();
    public DbSet<CyclicalWavesV2GaugeDetailRow> CyclicalWavesV2GaugeDetails => Set<CyclicalWavesV2GaugeDetailRow>();
    public DbSet<CyclicalWavesV2EquilibriumRangeRow> CyclicalWavesV2EquilibriumRanges => Set<CyclicalWavesV2EquilibriumRangeRow>();

    // Feature 140/205: IME physical trades and producer mapping.
    public DbSet<ImeImportRequestRow> ImeImportRequests => Set<ImeImportRequestRow>();
    public DbSet<ImeTradeRow> ImeTrades => Set<ImeTradeRow>();
    public DbSet<ImeProducerRow> ImeProducers => Set<ImeProducerRow>();
    public DbSet<ImeProducerNameRow> ImeProducerNames => Set<ImeProducerNameRow>();
    public DbSet<ImeProducerCompanyMappingRow> ImeProducerCompanyMappings => Set<ImeProducerCompanyMappingRow>();
    public DbSet<ImeProducerReviewRow> ImeProducerReviews => Set<ImeProducerReviewRow>();
    public DbSet<ImeBackfillRunRow> ImeBackfillRuns => Set<ImeBackfillRunRow>();
    public DbSet<ImeBackfillMonthRow> ImeBackfillMonths => Set<ImeBackfillMonthRow>();
    public DbSet<ImeCompanyMonthlySalesRow> ImeCompanyMonthlySales => Set<ImeCompanyMonthlySalesRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(FinancialIngestionDbContext).Assembly,
            type => type.Namespace == typeof(FinancialIngestionDbContext).Namespace);

        // SQLite is used by unit tests for query behavior; it has no native BigInteger/numeric
        // mapping. Keep the PostgreSQL production mapping native and store exact coefficient chunks
        // as invariant text only in the SQLite test model.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var integerConverter = new ValueConverter<BigInteger, string>(
                value => value.ToString(CultureInfo.InvariantCulture),
                value => BigInteger.Parse(value, CultureInfo.InvariantCulture));
            var nullableIntegerConverter = new ValueConverter<BigInteger?, string?>(
                value => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : null,
                value => value == null ? null : BigInteger.Parse(value, CultureInfo.InvariantCulture));

            foreach (var entity in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entity.GetProperties())
                {
                    if (property.ClrType == typeof(BigInteger))
                    {
                        property.SetValueConverter(integerConverter);
                        property.SetColumnType("TEXT");
                    }
                    else if (property.ClrType == typeof(BigInteger?))
                    {
                        property.SetValueConverter(nullableIntegerConverter);
                        property.SetColumnType("TEXT");
                    }
                }
            }
        }

        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<CyclicalWavesMetricSnapshotRow>()
                .ToTable(
                    "CyclicalWavesMetricSnapshots",
                    table => table.HasCheckConstraint(
                        "CK_CyclicalWavesMetricSnapshots_ResponseHash",
                        "\"ResponseHash\" ~ '^[0-9a-f]{64}$'"));
        }
    }
}
