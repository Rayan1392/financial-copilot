namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Maps governed V2 financial-query capabilities to their operation-based tariffs.</summary>
public static class AiQueryBillingOperationSelector
{
    public const string DefaultOperationCode = "AiQuery.Scanner";
    public const string FinancialStatementOperationCode = "AiQuery.FinancialStatement";
    public const string MonthlySalesTrendOperationCode = "AiQuery.MonthlySalesTrend";

    /// <param name="periodAnalysisEnabled">
    /// Feature 081 change «period-analysis-feature-flag»: when 081 is off its turns end unsupported, so they reserve the
    /// default operation instead of the statement tariff.
    /// </param>
    public static string Select(string? validatedCapabilityCode, string? originalMessage, bool periodAnalysisEnabled = true)
    {
        if (!string.IsNullOrWhiteSpace(validatedCapabilityCode))
        {
            return validatedCapabilityCode switch
            {
                "financial_statement_table" => FinancialStatementOperationCode,
                "financial_statement_period_analysis" when periodAnalysisEnabled => FinancialStatementOperationCode,
                "monthly_activity_trend" or "monthly_product_trend" or ProductionSalesTrendCapability.Code => MonthlySalesTrendOperationCode,
                // Standalone valuation gauge cards: one minimum credit per usable answer (OQ-131), however many cards.
                ValuationGaugeCapability.Code => DefaultOperationCode,
                // Option comparison: one credit per answer with rows (OQ-173).
                OptionComparisonCapability.Code => DefaultOperationCode,
                // Option analytics: one credit per answer with figures (OQ-196).
                OptionAnalyticsCapability.ContractAnalysisCode or OptionAnalyticsCapability.VolatilityCode or
                    OptionAnalyticsCapability.ScenarioCode or OptionAnalyticsCapability.ScreenCode => DefaultOperationCode,
                // Feature 188 part A: the underlyings list settles as an informational reply (free, OQ-401).
                OptionAnalyticsCapability.UnderlyingsCode => DefaultOperationCode,
                // Feature 188 part B: one credit only under the B.4.7 rule; questions and empty answers are free.
                OptionAnalyticsCapability.HedgeCode => DefaultOperationCode,
                // Feature 196 §10: three credits with a compared contract; questions and empty answers are free.
                OptionAnalyticsCapability.SelectionCode => DefaultOperationCode,
                // Feature 179: one credit per fund card with rows (OQ-307).
                FundPortfolioCapability.Code => DefaultOperationCode,
                // Feature 180: one credit per fund holders card that lists a fund.
                FundHoldersCapability.Code => DefaultOperationCode,
                // Feature 182: one credit per major shareholders card that lists a holder.
                MajorShareholdersCapability.Code => DefaultOperationCode,
                // Change 182 «holder-holdings»: one credit per card that lists a share.
                ShareholderHoldingsCapability.Code => DefaultOperationCode,
                // Feature 184: one credit per card that lists a share.
                GreenValueFundBuyersCapability.Code => DefaultOperationCode,
                GreenValueMajorHolderBuyersCapability.Code => DefaultOperationCode,
                // Feature 187: one credit per category list with a fund (OQ-394).
                FundCategoryListCapability.Code => DefaultOperationCode,
                GreenValuationRankingCapability.Code => DefaultOperationCode,
                // Feature 205 Slice C (OQ-529): the price of the monthly sales answer, 2 credits; no sale is free.
                ImeSalesPreviewCapability.Code => MonthlySalesTrendOperationCode,
                // Feature 208 (OQ-543): a product price trend costs 2 credits; the product list settles free.
                ImeProductPriceCapability.Code => MonthlySalesTrendOperationCode,
                // Feature 199 phase 1 (OQ-478): one credit for the overview card.
                TechnicalOverviewCapability.Code => DefaultOperationCode,
                // Feature 199 phase 1 (OQ-478): two credits for a technical screen list.
                TechnicalScreenCapability.Code => MonthlySalesTrendOperationCode,
                // Feature 199 phase 1 (OQ-478): radar counts settle as an informational reply (free).
                TechnicalRadarCapability.Code => DefaultOperationCode,
                _ => DefaultOperationCode
            };
        }

        if (ValuationGaugeIntentRules.TryMatch(originalMessage) is not null)
            return DefaultOperationCode;

        if (FinancialStatementTableIntentRules.LooksLikeFinancialStatementTableQuery(originalMessage) ||
            FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(originalMessage) ||
            periodAnalysisEnabled && FinancialStatementAnalysisIntentRules.LooksLikeFinancialStatementAnalysisQuery(originalMessage))
        {
            return FinancialStatementOperationCode;
        }

        if (ImeSalesPreviewIntentRules.TryMatch(originalMessage) is not null || ImeProductPriceIntentRules.TryMatch(originalMessage) is not null)
            return MonthlySalesTrendOperationCode;

        if (ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(originalMessage, isV2: true))
            return DefaultOperationCode;

        if (MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(originalMessage) ||
            MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(originalMessage))
        {
            return MonthlySalesTrendOperationCode;
        }

        return DefaultOperationCode;
    }
}
