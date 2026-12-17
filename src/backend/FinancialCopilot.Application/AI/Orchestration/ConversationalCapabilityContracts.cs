namespace FinancialCopilot.Application.AI.Orchestration;

public enum QueryValueProvenance
{
    UserExplicit,
    ConversationInferred,
    PolicyDefaulted,
    ModelProposed
}

public enum PresentationKind
{
    Table,
    Chart,
    Gauge,
    Summary,
    List
}

public sealed record LocalizedAlias(string Language, string Value);

public sealed record LocalizedExample(string Language, string Text);

public sealed record SlotDefinition(
    string Name,
    string ValueType,
    bool Required,
    IReadOnlyCollection<string> AllowedValues,
    string? DefaultValue = null);

public sealed record SuggestionPolicy(
    bool IncludeInGuidance,
    int MaxSuggestions = 3);

public sealed record CapabilityDefinition(
    string Code,
    int Version,
    bool Enabled,
    IReadOnlyList<LocalizedAlias> Aliases,
    IReadOnlyList<LocalizedExample> Examples,
    IReadOnlyList<SlotDefinition> RequiredSlots,
    IReadOnlyList<SlotDefinition> OptionalSlots,
    string ExecutionRoute,
    string OutputType,
    IReadOnlyList<string> DataRequirements,
    string PrecedenceGroup,
    SuggestionPolicy SuggestionPolicy,
    IReadOnlyCollection<string>? SupportedIntents = null,
    IReadOnlyCollection<string>? SupportedMetricHints = null,
    IReadOnlyCollection<string>? SupportedPeriods = null,
    IReadOnlyCollection<string>? AllowedEntityCombinations = null,
    string? EntityScope = null,
    string? ExecutionTarget = null,
    string? PolicyCode = null,
    string? RolloutKey = null,
    bool GateRoutedOnly = false,
    IReadOnlyList<string>? PromptOperations = null,
    IReadOnlyList<string>? RewriteHints = null)
{
    /// <summary>
    /// Feature 189: a gate-routed answer the question rewrite may target. The rewrite model sees its Persian example
    /// and these meaning words; only the answer's own fixed rules accept the rewritten question.
    /// </summary>
    public bool IsRewriteTarget => GateRoutedOnly && RewriteHints is { Count: > 0 };
}

public static class CapabilityExecutionRoutes
{
    public const string Scanner = "scanner";
    public const string SymbolLookup = "symbol_lookup";
    public const string ComprehensiveAnalysis = "comprehensive_analysis";
    public const string MonthlyActivityTrend = "monthly_activity_trend";
    public const string ProductRevenueMix = "product_revenue_mix";
    public const string ProductSalesValue = "product_sales_value";
    public const string ProductSalesTrend = "product_sales_trend";
    public const string FinancialStatementTable = "financial_statement_table";
    public const string FinancialStatementPeriodAnalysis = "financial_statement_period_analysis";
    public const string DisclosureListing = "disclosure_listing";
    public const string MonthlySalesQualityRanking = "monthly_sales_quality_ranking";
    public const string PsGaugeVisualization = "ps_gauge_visualization";
    public const string PersonalizedInsightExplanation = "personalized_insight_explanation";
    public const string IndustryRelativeValuation = "industry_relative_valuation_read";
    public const string FinancialStatementValueSearch = "financial_statement_value_search";
    public const string RegisteredFinancialSource = "registered_financial_source";
    public const string MonthlyProductComparison = "monthly_product_comparison";
    public const string SymbolSnapshot = "symbol_snapshot";
    // Feature 212: two or three bare tickers side by side.
    public const string SymbolComparison = "symbol_comparison";
    public const string AssistantHelp = "assistant_help";
    public const string UnavailableTopic = "unavailable_topic";
    public const string ValuationGauges = "valuation_gauges";
    public const string OptionComparison = "option_comparison";
    // Feature 170: option contract analytics and underlying volatility (V2, gate routed).
    public const string OptionContractAnalysis = "option_contract_analysis";
    public const string OptionVolatility = "option_volatility";
    // Feature 171: the P&L grid of one option position (V2, gate routed).
    public const string OptionScenario = "option_scenario";
    // Feature 172: contracts filtered and ordered from the daily snapshot (V2, gate routed).
    public const string OptionScreen = "option_screen";
    // Feature 188 part A: the underlyings that have listed options (V2, gate routed, free).
    public const string OptionUnderlyings = "option_underlyings";

    // Feature 188 part B: the protective put hedge optimizer (V2, gate routed, one credit under the B.4.7 rule).
    public const string OptionHedge = "option_hedge";
    // Feature 196 S2: contract selection and sizing over one underlying's chain (V2, gate routed, three credits).
    public const string OptionSelection = "option_selection";
    // Change 077 «production-sales-quantity-chart»: monthly production and sales quantities (V2, gate routed).
    public const string ProductionSalesTrend = "production_sales_trend";
    // Feature 179: the monthly portfolio card of one fund (V2, gate routed).
    public const string FundPortfolio = "fund_portfolio";
    // Feature 180: which funds hold, entered, left, bought or sold one share (V2, chosen by the model).
    public const string FundHolders = "fund_holders";
    // Feature 182: the major shareholders (1% or more) of one share and what changed (V2, fixed rules first, then the model).
    public const string MajorShareholders = "major_shareholders";
    // Change 182 «holder-holdings»: which shares a holder, named in full or in part, is a major shareholder of (V2, gate routed).
    public const string ShareholderHoldings = "shareholder_holdings";
    // Feature 184: funds that bought today's all-green shares in the latest report month (V2, gate routed).
    public const string GreenValueFundBuyers = "green_value_fund_buyers";
    // Feature 184 slice 2: major shareholders that entered or raised their holding of today's all-green shares (V2, gate routed).
    public const string GreenValueMajorHolderBuyers = "green_value_major_holder_buyers";
    // Feature 187: the funds of one category («فهرست صندوق‌های درآمد ثابت») (V2, gate routed).
    public const string FundCategoryList = "fund_category_list";
    // Feature 190: today's all-green shares ordered by how far each gauge is below its middle (V2, gate routed).
    public const string GreenValuationRanking = "green_valuation_ranking";
    // Feature 205 Slice C: one company's month on the commodity exchange and its Codal sales estimate (V2, gate routed).
    public const string ImeSalesPreview = "ime_sales_preview";
    // Feature 208 Slice B: a company's product price trend (or product list) on the commodity exchange (V2, gate routed).
    public const string ImeProductPrice = "ime_product_price";
    // Feature 199 phase 1 D4: the technical overview card of one symbol from stored snapshots (V2, gate routed).
    public const string TechnicalOverview = "technical_overview";
    // Feature 199 phase 1 G2: a technical screen of the eligible universe from stored snapshots (V2, gate routed).
    public const string TechnicalScreen = "technical_screen";
    // Feature 199 phase 1 H: «رادار تکنیکال بازار», today's counts per signal family (V2, gate routed).
    public const string TechnicalRadar = "technical_radar";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Scanner, SymbolLookup, ComprehensiveAnalysis, MonthlyActivityTrend, ProductRevenueMix,
        ProductSalesValue, ProductSalesTrend,
        FinancialStatementTable, FinancialStatementPeriodAnalysis, DisclosureListing,
        MonthlySalesQualityRanking, PsGaugeVisualization, PersonalizedInsightExplanation, IndustryRelativeValuation, FinancialStatementValueSearch,
        RegisteredFinancialSource, MonthlyProductComparison, SymbolSnapshot, AssistantHelp, UnavailableTopic, ValuationGauges,
        OptionComparison, OptionContractAnalysis, OptionVolatility, OptionScenario, OptionScreen, OptionUnderlyings, OptionHedge, OptionSelection, ProductionSalesTrend,
        FundPortfolio, FundHolders, MajorShareholders, ShareholderHoldings, GreenValueFundBuyers,
        GreenValueMajorHolderBuyers, FundCategoryList, GreenValuationRanking, ImeSalesPreview, ImeProductPrice, TechnicalOverview, TechnicalScreen, TechnicalRadar,
        SymbolComparison
    };
}

public interface IConversationalCapabilityRegistry
{
    int Version { get; }

    IReadOnlyCollection<CapabilityDefinition> GetAll();

    IReadOnlyCollection<CapabilityDefinition> GetEnabled();

    CapabilityDefinition? Find(string code);
}

/// <summary>Feature 189: the gate-routed answers a not-understood question may be rewritten into.</summary>
public static class CapabilityRewriteTargets
{
    public static IReadOnlyList<CapabilityDefinition> GetRewriteTargets(this IConversationalCapabilityRegistry registry) =>
        registry.GetAll()
            .Where(definition => definition.Enabled && definition.IsRewriteTarget)
            .OrderBy(definition => definition.Code, StringComparer.Ordinal)
            .ToArray();
}

public sealed class ConversationalCapabilityRegistry : IConversationalCapabilityRegistry
{
    private readonly IReadOnlyDictionary<string, CapabilityDefinition> definitions;

    public ConversationalCapabilityRegistry(
        IReadOnlyCollection<CapabilityDefinition> definitions,
        int version = 1)
    {
        if (version < 1)
            throw new ArgumentOutOfRangeException(nameof(version));

        Validate(definitions);
        Version = version;
        this.definitions = definitions.ToDictionary(item => item.Code, StringComparer.Ordinal);
    }

    public int Version { get; }

    public IReadOnlyCollection<CapabilityDefinition> GetAll() => definitions.Values.ToArray();

    // A gate-routed capability is never offered to interpreters or guidance; only its gate can select it.
    public IReadOnlyCollection<CapabilityDefinition> GetEnabled() =>
        definitions.Values.Where(item => item.Enabled && !item.GateRoutedOnly).ToArray();

    public CapabilityDefinition? Find(string code) =>
        definitions.TryGetValue(code, out var definition) ? definition : null;

    public static void Validate(IReadOnlyCollection<CapabilityDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var duplicateCodes = definitions
            .GroupBy(item => item.Code, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();
        if (duplicateCodes.Length > 0)
            throw new InvalidOperationException($"Duplicate capability codes: {string.Join(", ", duplicateCodes)}.");

        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Code) || definition.Code.Any(char.IsWhiteSpace))
                throw new InvalidOperationException("Capability codes must be non-empty and whitespace-free.");
            if (definition.Version < 1)
                throw new InvalidOperationException($"Capability '{definition.Code}' has an invalid version.");
            if (!CapabilityExecutionRoutes.All.Contains(definition.ExecutionRoute))
                throw new InvalidOperationException($"Capability '{definition.Code}' references unknown route '{definition.ExecutionRoute}'.");
            if (string.IsNullOrWhiteSpace(definition.OutputType) || string.IsNullOrWhiteSpace(definition.PrecedenceGroup))
                throw new InvalidOperationException($"Capability '{definition.Code}' is missing output or precedence metadata.");
            if (definition.DataRequirements.Count == 0 || definition.DataRequirements.Count > 12 ||
                definition.DataRequirements.Any(item => string.IsNullOrWhiteSpace(item) || item.Length > 80))
                throw new InvalidOperationException($"Capability '{definition.Code}' has invalid data-requirement metadata.");
            if (definition.Aliases.Count == 0 || definition.Examples.Count == 0)
                throw new InvalidOperationException($"Capability '{definition.Code}' must define aliases and examples.");

            foreach (var localized in definition.Aliases)
            {
                if (localized.Language is not ("fa" or "en") || string.IsNullOrWhiteSpace(localized.Value))
                    throw new InvalidOperationException($"Capability '{definition.Code}' contains incomplete localization metadata.");
                var aliasKey = $"{localized.Language}:{localized.Value.Trim()}";
                if (!aliases.Add(aliasKey))
                    throw new InvalidOperationException($"Duplicate localized capability alias/example '{aliasKey}'.");
            }

            foreach (var example in definition.Examples)
            {
                if (example.Language is not ("fa" or "en") || string.IsNullOrWhiteSpace(example.Text))
                    throw new InvalidOperationException($"Capability '{definition.Code}' contains incomplete localization metadata.");
            }

            var slotNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in definition.RequiredSlots.Concat(definition.OptionalSlots))
            {
                if (string.IsNullOrWhiteSpace(slot.Name) || !slotNames.Add(slot.Name))
                    throw new InvalidOperationException($"Capability '{definition.Code}' has duplicate or empty slot names.");
                if (!QuerySlotSchema.TryGetType(slot.Name, out _))
                    throw new InvalidOperationException($"Capability '{definition.Code}' declares unknown slot '{slot.Name}'.");
                if (slot.Required != definition.RequiredSlots.Contains(slot))
                    throw new InvalidOperationException($"Capability '{definition.Code}' has inconsistent required-slot metadata.");
            }
        }
    }
}

public static class InitialConversationalCapabilityCatalog
{
    public static IReadOnlyCollection<CapabilityDefinition> Create() =>
    [
        Definition("stock_screening", CapabilityExecutionRoutes.Scanner, "table", "screening",
            [Alias("en", "screen stocks"), Alias("fa", "فیلتر سهام")],
            [Example("en", "stocks with P/E below 5"), Example("fa", "سهام با P/E زیر ۵")],
            [Slot("conditions", "condition-list", true)], []),
        Definition("symbol_metric_lookup", CapabilityExecutionRoutes.SymbolLookup, "table", "symbol-query",
            [Alias("en", "symbol metrics"), Alias("fa", "شاخص‌های نماد")],
            [Example("en", "show فولاد P/E"), Example("fa", "P/E فولاد چقدر است؟")],
            [Slot("symbol", "symbol", true), Slot("metric", "metric", true)],
            [Slot("symbols", "symbol-list", false), Slot("metrics", "metric-list", false), Slot("period", "period", false)]),
        Definition("comprehensive_analysis", CapabilityExecutionRoutes.ComprehensiveAnalysis, "summary", "analysis",
            [Alias("en", "stock analysis"), Alias("fa", "تحلیل سهم")],
            [Example("en", "analyze فولاد"), Example("fa", "فولاد را بررسی کن")],
            [Slot("symbol", "symbol", true)],
            [Slot("topic", "topic", false), Slot("period", "period", false), Slot("limit", "integer", false)]),
        Definition("monthly_activity_trend", CapabilityExecutionRoutes.MonthlyActivityTrend, "chart", "trend",
            // BUG-120: «(گزارش) فعالیت ماهانه», the Codal name of the monthly report, and its common form «(گزارش) عملکرد ماهانه».
            [Alias("en", "monthly sales trend"), Alias("fa", "روند فروش ماهانه"), Alias("fa", "عملکرد ماهانه"), Alias("fa", "فعالیت ماهانه")],
            [Example("en", "chart monthly sales for فولاد"), Example("fa", "چارت روند فروش فولاد")],
            [Slot("symbol", "symbol", true)], [Slot("period", "period", false), Slot("presentation", "presentation", false)]),
        Definition("monthly_product_comparison", CapabilityExecutionRoutes.MonthlyProductComparison, "comparison", "product-comparison",
            [Alias("en", "monthly product sales comparison"), Alias("fa", "مقایسه فروش محصولات")],
            [Example("en", "compare product sales for فولاد across two months"), Example("fa", "فروش محصولات فولاد را بین دو ماه مقایسه کن")],
            [Slot("symbol", "symbol", true)],
            [Slot("product", "product", false), Slot("period", "period", false), Slot("comparison", "period", false)]),
        Definition("product_revenue_mix", CapabilityExecutionRoutes.ProductRevenueMix, "table", "product",
            [Alias("en", "product revenue mix"), Alias("fa", "ترکیب فروش محصولات")],
            [Example("en", "product mix for فولاد"), Example("fa", "ترکیب فروش محصولات فولاد")],
            [Slot("symbol", "symbol", true)], []),
        Definition("product_sales_value", CapabilityExecutionRoutes.ProductSalesValue, "table", "product-specific-sales",
            [Alias("en", "product sales value"), Alias("fa", "product sales value lookup")],
            [Example("en", "how much did hot products sell for فولاد?"), Example("fa", "فولاد محصولات گرمش چقدر فروخته؟")],
            [Slot("symbol", "symbol", true), Slot("product", "product", true)],
            [Slot("metric", "metric", false), Slot("period", "period", false)]),
        Definition("product_sales_trend", CapabilityExecutionRoutes.ProductSalesTrend, "chart", "product-specific-sales",
            [Alias("en", "product sales trend"), Alias("fa", "product sales trend chart")],
            [Example("en", "show the sales trend for hot products at فولاد"), Example("fa", "روند فروش محصولات گرم فولاد")],
            [Slot("symbol", "symbol", true), Slot("product", "product", true)],
            [Slot("metric", "metric", false), Slot("period", "period", false), Slot("presentation", "presentation", false)]),
        Definition("financial_statement_table", CapabilityExecutionRoutes.FinancialStatementTable, "table", "statement",
            [Alias("en", "financial statement table"), Alias("fa", "جدول صورت مالی")],
            [Example("en", "show فولاد income statement"), Example("fa", "جدول صورت سود و زیان فولاد")],
            [Slot("symbol", "symbol", true)],
            [Slot("period", "period", false), Slot("statementType", "statement-type", false),
                Slot("auditStatus", "boolean", false), Slot("restatementStatus", "boolean", false),
                Slot("consolidationScope", "statement-scope", false)]),
        Definition("financial_statement_period_analysis", CapabilityExecutionRoutes.FinancialStatementPeriodAnalysis, "summary", "statement",
            [Alias("en", "financial statement analysis"), Alias("fa", "تحلیل صورت مالی")],
            [Example("en", "analyze فولاد financial statements"), Example("fa", "تحلیل صورت مالی فولاد")],
            [Slot("symbol", "symbol", true)],
            [Slot("period", "period", false), Slot("statementType", "statement-type", false),
                Slot("auditStatus", "boolean", false), Slot("consolidationScope", "statement-scope", false),
                Slot("metricSet", "metric-list", false)]),
        Definition("financial_statement_value_search", CapabilityExecutionRoutes.FinancialStatementValueSearch, "table", "exact-value-identification",
            [Alias("en", "find company by statement value"), Alias("fa", "پیدا کردن نماد با مقدار صورت مالی")],
            [Example("en", "which company has revenue 3300508?"), Example("fa", "نمادی را پیدا کن با درآمد 3300508")],
            [Slot("numericClues", "numeric-clue-list", true)],
            [Slot("metric", "metric", false), Slot("sourceTitle", "source-title", false), Slot("governedAlias", "governed-alias", false), Slot("statementType", "statement-type", false)], false),
        Definition("registered_financial_source", CapabilityExecutionRoutes.RegisteredFinancialSource, "table", "registered-financial-source",
            [Alias("en", "catalog governed financial source query"), Alias("fa", "پرس‌وجوی قلم مالی در فهرست منابع")],
            [Example("en", "retrieve a registered financial source item for فولاد"), Example("fa", "قلم ثبت‌شده صورت مالی فولاد را پیدا کن")],
            [Slot("symbol", "symbol", true)],
            [Slot("metric", "metric", false), Slot("period", "period", false), Slot("presentation", "presentation", false)]),
        Definition("disclosure_listing", CapabilityExecutionRoutes.DisclosureListing, "list", "disclosure",
            [Alias("en", "company disclosures"), Alias("fa", "اطلاعیه‌های شرکت")],
            [Example("en", "latest disclosures for فولاد"), Example("fa", "آخرین اطلاعیه‌های فولاد")],
            [], [Slot("symbol", "symbol", false), Slot("period", "period", false),
                Slot("disclosureTypes", "disclosure-type-list", false),
                Slot("publishedFrom", "date", false), Slot("publishedTo", "date", false),
                Slot("consolidationScope", "disclosure-scope", false)]),
        Definition("monthly_sales_quality_ranking", CapabilityExecutionRoutes.MonthlySalesQualityRanking, "table", "ranking",
            [Alias("en", "monthly sales ranking"), Alias("fa", "رتبه‌بندی کیفیت فروش ماهانه")],
            [Example("en", "rank monthly sales quality"), Example("fa", "رتبه‌بندی کیفیت فروش ماهانه")],
            [], [Slot("industry", "industry", false), Slot("period", "period", false),
                Slot("sort", "ranking-direction", false), Slot("limit", "integer", false)]),
        // BUG-170: retired in every mode and provider (Feature 148), so it is disabled here and no interpreter, rewrite or
        // guidance offers it; «گیج» alone picked it. Find still returns it; an old frame naming it gets capability_retired.
        // The relative-valuation route stays enabled: its peer comparison is available under CyclicalWaves v2.
        Definition("ps_gauge_visualization", CapabilityExecutionRoutes.PsGaugeVisualization, "gauge", "valuation",
            [Alias("en", "P/S gauge"), Alias("fa", "گیج P/S")],
            [Example("en", "show the P/S gauge for فولاد"), Example("fa", "گیج P/S فولاد")],
            [Slot("symbol", "symbol", true)], [Slot("presentation", "presentation", false)], false) with { Enabled = false },
        Definition("personalized_insight_explanation", CapabilityExecutionRoutes.PersonalizedInsightExplanation, "summary", "insight",
            [Alias("en", "explain this alert"), Alias("fa", "این هشدار را توضیح بده")],
            [Example("en", "explain this alert"), Example("fa", "این هشدار را توضیح بده")],
            [Slot("insight", "insight", true)], [], false),
        Definition("symbol_vs_industry_relative_valuation", CapabilityExecutionRoutes.IndustryRelativeValuation, "comparison", "relative-valuation",
            [Alias("en", "compare symbol with its industry"), Alias("fa", "مقایسه نماد با صنعت"), Alias("fa", "ارزش‌گذاری نسبی نماد")],
            [Example("en", "compare فولاد with its industry"), Example("fa", "نماد شگل را با صنعت خودش مقایسه کن")],
            [Slot("symbol", "symbol", true)], [Slot("industryGroup", "industry-group", false), Slot("limit", "integer", false), Slot("presentation", "presentation", false)], false),
        Definition("industry_relative_valuation_ranking", CapabilityExecutionRoutes.IndustryRelativeValuation, "ranking", "relative-valuation",
            [Alias("en", "industry relative valuation ranking"), Alias("fa", "رتبه بندی ارزش گذاری نسبی صنعت")],
            [Example("en", "rank companies in an industry"), Example("fa", "نمادهای صنعت شوینده را رتبه بندی کن")],
            [Slot("industryGroup", "industry-group", true)], [Slot("limit", "integer", false), Slot("presentation", "presentation", false)], false),
        Definition("industry_relative_valuation_summary", CapabilityExecutionRoutes.IndustryRelativeValuation, "summary", "relative-valuation",
            [Alias("en", "industry relative valuation summary"), Alias("fa", "خلاصه ارزش گذاری نسبی صنعت")],
            [Example("en", "summarize the industry's relative valuation"), Example("fa", "وضعیت ارزش گذاری صنعت شوینده")],
            [], [Slot("industryGroup", "industry-group", false), Slot("symbol", "symbol", false)], false),
        Definition("symbol_pair_within_industry", CapabilityExecutionRoutes.IndustryRelativeValuation, "comparison", "relative-valuation",
            [Alias("en", "compare two symbols within their industry"), Alias("fa", "مقایسه دو نماد در یک صنعت")],
            [Example("en", "compare فولاد and فملی within their industry"), Example("fa", "شگل و شوینده را مقایسه کن")],
            [Slot("symbols", "symbol-list", true)], [Slot("limit", "integer", false), Slot("presentation", "presentation", false)], false),
        Definition(SymbolSnapshotCapability.Code, CapabilityExecutionRoutes.SymbolSnapshot, "summary", "symbol-snapshot",
            [Alias("en", "symbol snapshot"), Alias("fa", "خلاصه نماد")],
            [Example("en", "فولاد"), Example("fa", "فولاد")],
            [Slot("symbol", "symbol", true)], [], false) with { GateRoutedOnly = true, RewriteHints = ["وضعیت یک نماد", "خلاصهٔ سهم"] },
        // Feature 212: a message that is only two or three tickers (gate routed; the tickers travel in metricSet).
        Definition(SymbolComparisonCapability.Code, CapabilityExecutionRoutes.SymbolComparison, "comparison", "symbol-comparison",
            [Alias("en", "symbol comparison card"), Alias("fa", "مقایسهٔ چند نماد")],
            [Example("en", "فولاد و فملی"), Example("fa", "نماد بجهرم و بپیوند")],
            [], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true },
        Definition(AssistantHelpCapability.Code, CapabilityExecutionRoutes.AssistantHelp, "summary", "assistant-help",
            [Alias("en", "assistant help"), Alias("fa", "راهنمای دستیار")],
            [Example("en", "hello"), Example("fa", "سلام")],
            [], [], false) with { GateRoutedOnly = true },
        // Feature 159 change «standalone-valuation-gauge-cards»: explicit gauge requests only (gate routed, V2).
        Definition(ValuationGaugeCapability.Code, CapabilityExecutionRoutes.ValuationGauges, "summary", "valuation-gauges",
            [Alias("en", "valuation gauges"), Alias("fa", "گیج‌های ارزش‌گذاری")],
            [Example("en", "P/E gauge شاراک"), Example("fa", "گیج‌های ارزش‌گذاری شاراک")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["ارزان است یا گران", "ارزنده است؟", "P/E و P/S و قیمت تعادلی یک سهم"] },
        // Feature 168: explicit option questions only (gate routed, V2). The view, quantity and expiry travel in metricSet.
        Definition(OptionComparisonCapability.Code, CapabilityExecutionRoutes.OptionComparison, "summary", "option-comparison",
            [Alias("en", "option comparison"), Alias("fa", "مقایسهٔ اختیار معامله")],
            [Example("en", "call options اخابر"), Example("fa", "اختیار خرید اخابر")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["آپشن خرید", "کال", "اختیار خرید یک سهم"] },
        // Feature 170: one contract's figures; the underlying is the symbol, the contract and quantity travel in metricSet.
        Definition(OptionAnalyticsCapability.ContractAnalysisCode, CapabilityExecutionRoutes.OptionContractAnalysis, "summary", "option-contract-analysis",
            [Alias("en", "option contract analysis"), Alias("fa", "تحلیل قرارداد اختیار معامله")],
            [Example("en", "delta ضمخا9021"), Example("fa", "تحلیل ضمخا9021")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["دلتا و یونانی‌های یک قرارداد"] },
        // Feature 170: historical and ATM implied volatility of an underlying with listed options.
        Definition(OptionAnalyticsCapability.VolatilityCode, CapabilityExecutionRoutes.OptionVolatility, "summary", "option-volatility",
            [Alias("en", "option volatility"), Alias("fa", "نوسان ضمنی و تاریخی")],
            [Example("en", "volatility اخابر"), Example("fa", "نوسان ضمنی و تاریخی اخابر")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["نوسان‌پذیری", "IV"] },
        // Feature 171: the P&L grid of one position; the contract, position and axes travel in metricSet.
        Definition(OptionAnalyticsCapability.ScenarioCode, CapabilityExecutionRoutes.OptionScenario, "summary", "option-scenario",
            [Alias("en", "option scenario"), Alias("fa", "سناریوی سود و زیان اختیار معامله")],
            [Example("en", "payoff ضمخا9021"), Example("fa", "سود و زیان ضمخا9021 در سررسید")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["سود و زیان در سررسید", "اگر قیمت به X برسد"] },
        // Feature 172: a screen of listed contracts; the underlying is optional (the whole market without one), the
        // filters and order travel in metricSet.
        Definition(OptionAnalyticsCapability.ScreenCode, CapabilityExecutionRoutes.OptionScreen, "summary", "option-screen",
            [Alias("en", "option screen"), Alias("fa", "غربال اختیار معامله")],
            [Example("en", "call options with spread below 5%"), Example("fa", "اختیار خریدهای اخابر با اسپرد کمتر از ۵٪")],
            [], [Slot("symbol", "symbol", false), Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["فیلتر یا غربال آپشن‌ها"] },
        // Feature 188 part A: the underlyings with listed options; one symbol is optional, the side travels in metricSet.
        // Feature 188 part B: the protective put hedge of one holding; the holding, entry price, budget, loss limit and
        // expiry months travel in metricSet. A missing holding is one free question.
        Definition(OptionAnalyticsCapability.HedgeCode, CapabilityExecutionRoutes.OptionHedge, "summary", "option-hedge",
            [Alias("en", "protective put hedge"), Alias("fa", "پوشش ریسک سهم با اختیار فروش")],
            [Example("en", "hedge 100000 shares of شستا"), Example("fa", "پوشش ریسک ۱۰۰ هزار سهم شستا")],
            // The symbol is optional since 2026-12-08: «پوشش ریسک» alone gets the free how-to-ask question.
            [], [Slot("symbol", "symbol", false), Slot("metricSet", "metric-list", false)], false)
            with { GateRoutedOnly = true, RewriteHints = ["پوشش ریسک سهم", "هج سهم با اختیار فروش"] },
        // Feature 196 S2: contract selection and sizing; side, expiries, money limits, scenario and goal travel in metricSet.
        // Reached through the Semantic Intent Layer (options pack), never offered to the general interpretation.
        Definition(OptionAnalyticsCapability.SelectionCode, CapabilityExecutionRoutes.OptionSelection, "summary", "option-selection",
            [Alias("en", "option contract selection"), Alias("fa", "انتخاب و اندازهٔ قرارداد اختیار معامله")],
            [Example("en", "which call of اهرم for a budget"), Example("fa", "با بودجهٔ ۲۰۰ میلیون تومان کدام اختیار خرید اهرم")],
            [], [Slot("symbol", "symbol", false), Slot("metricSet", "metric-list", false)], false)
            with { GateRoutedOnly = true },
        Definition(OptionAnalyticsCapability.UnderlyingsCode, CapabilityExecutionRoutes.OptionUnderlyings, "list", "option-underlyings",
            [Alias("en", "underlyings with options"), Alias("fa", "نمادهای دارای اختیار معامله")],
            [Example("en", "which symbols have put options"), Example("fa", "نمادهای دارای اختیار فروش")],
            [], [Slot("symbol", "symbol", false), Slot("metricSet", "metric-list", false)], false)
            with { GateRoutedOnly = true, RewriteHints = ["کدام نمادها اختیار معامله دارند", "نمادهای آپشن‌دار"] },
        // Change 077 «production-sales-quantity-chart»: explicit production questions; the window travels in metricSet.
        Definition(ProductionSalesTrendCapability.Code, CapabilityExecutionRoutes.ProductionSalesTrend, "timeseries", "production-sales-trend",
            [Alias("en", "monthly production and sales quantities"), Alias("fa", "تولید و فروش ماهانه")],
            [Example("en", "production trend کگل"), Example("fa", "روند تولید و فروش کگل")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["مقدار تولید", "تولید ماهانه"] },
        // Feature 179: a fund named after «صندوق» or a portfolio word, or alone; the fund and month travel in metricSet.
        Definition(FundPortfolioCapability.Code, CapabilityExecutionRoutes.FundPortfolio, "summary", "fund-portfolio",
            [Alias("en", "monthly fund portfolio"), Alias("fa", "پرتفوی ماهانهٔ صندوق")],
            [Example("en", "portfolio of fund اهرم"), Example("fa", "پرتفوی صندوق اهرم")],
            [], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["سبد صندوق", "صندوق X چه سهم‌هایی دارد"] },
        // Feature 180: chosen by the model (not gate-only); the measure travels in operations, the window in period.
        // The fixed rules of FundHoldersIntentRules are the fallback when the model gives no proposal.
        Definition(FundHoldersCapability.Code, CapabilityExecutionRoutes.FundHolders, "list", "fund-holders",
            [Alias("en", "funds holding a share"), Alias("fa", "صندوق‌های دارنده یا خریدار و فروشندهٔ یک سهم")],
            [Example("en", "which funds sold فملی"), Example("fa", "کدام صندوق‌ها در سه ماه اخیر وارد فولاد شدند؟")],
            [Slot("symbol", "symbol", true)], [Slot("period", "period", false), Slot("metricSet", "metric-list", false)], false)
            with { PromptOperations = FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersMeasures.All },
        // Feature 182: the holders TSETMC lists with 1% or more of one share, and who bought, sold, entered or left that list.
        // Not about funds' monthly reports (that is fund_holders). The fixed rules of MajorShareholdersIntentRules take the
        // plain wordings before the model is asked; the view travels in operations, the period in period.
        Definition(MajorShareholdersCapability.Code, CapabilityExecutionRoutes.MajorShareholders, "list", "major-shareholders",
            [Alias("en", "major shareholders of a share (1% or more)"), Alias("fa", "سهامداران عمده و بالای یک درصد یک سهم و تغییر آن‌ها")],
            [Example("en", "who owns فولاد"), Example("fa", "فولاد دست کیه؟"), Example("fa", "بزرگ‌ترین مالک فملی کیست؟"),
                Example("fa", "کی داره فولاد می‌فروشه؟")],
            [Slot("symbol", "symbol", true)], [Slot("period", "period", false), Slot("metricSet", "metric-list", false)], false)
            with { PromptOperations = FinancialCopilot.Application.FinancialData.Shareholders.Answers.MajorShareholdersOperations.All },
        // Change 182 «holder-holdings» (OQ-360): the reverse question, gate routed only; the holder's name travels in metricSet.
        Definition(ShareholderHoldingsCapability.Code, CapabilityExecutionRoutes.ShareholderHoldings, "list", "shareholder-holdings",
            [Alias("en", "shares a major shareholder holds"), Alias("fa", "سهم‌هایی که یک سهامدار عمده دارد")],
            [Example("en", "which stocks does Iran Mineral hold"), Example("fa", "سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟")],
            [], [Slot("metricSet", "metric-list", false)], false) with { GateRoutedOnly = true, RewriteHints = ["X سهامدار چه شرکت‌هایی است", "سهم‌های یک سهامدار"] },
        // Feature 184: funds that bought today's all-green shares (P/E, P/S and equilibrium below their middles) in the
        // latest report month; gate routed only, no slot.
        Definition(GreenValueFundBuyersCapability.Code, CapabilityExecutionRoutes.GreenValueFundBuyers, "list", "green-value-fund-buyers",
            [Alias("en", "funds buying all-green shares"), Alias("fa", "صندوق‌های خریدار سهام سه‌سبز"), Alias("fa", "هر سه عقربه سبز")],
            [Example("en", "which funds bought shares with all three gauges green"),
                Example("fa", "کدام صندوق‌ها سهامی خریدند که هر سه عقربه‌اش سبز است؟")],
            [], [], false) with { GateRoutedOnly = true, RewriteHints = ["صندوق‌ها چه سهم ارزانی خریدند", "سهام ارزنده یا زیر ارزش در خرید صندوق‌ها"] },
        // Feature 184 slice 2: major shareholders that entered or raised their holding of today's all-green shares over a
        // window (30 days unless the question names another); gate routed only, no slot.
        Definition(GreenValueMajorHolderBuyersCapability.Code, CapabilityExecutionRoutes.GreenValueMajorHolderBuyers, "list",
            "green-value-major-holder-buyers",
            [Alias("en", "major shareholders buying all-green shares"), Alias("fa", "سهامداران عمدهٔ خریدار سهام سه‌سبز")],
            [Example("en", "which major shareholders bought shares with all three gauges green"),
                Example("fa", "کدام سهامداران عمده سهام سه‌سبز خریدند؟")],
            [], [], false) with { GateRoutedOnly = true, RewriteHints = ["بزرگان بازار", "سهامداران بزرگ", "نهنگ‌ها", "سهام ارزان یا ارزنده یا زیر ارزش که خریدند"] },
        // Feature 187: the funds of one category, sorted by market value; gate routed only, the category is read from the text.
        Definition(FundCategoryListCapability.Code, CapabilityExecutionRoutes.FundCategoryList, "list", "fund-category-list",
            [Alias("en", "funds of one category"), Alias("fa", "فهرست صندوق‌های یک دسته")],
            [Example("en", "list of fixed income funds"), Example("fa", "فهرست صندوق‌های درآمد ثابت")],
            [], [], false) with { GateRoutedOnly = true, RewriteHints = ["صندوق‌های طلا", "صندوق‌های اهرمی", "صندوق‌های درآمد ثابت", "صندوق‌های سهامی"] },
        // Feature 190: today's all-green shares ordered by how far each gauge sits below its middle; gate routed only,
        // the order, the count and the row range are read from the text (OQ-413, OQ-415, OQ-422).
        Definition(GreenValuationRankingCapability.Code, CapabilityExecutionRoutes.GreenValuationRanking, "list", "green-valuation-ranking",
            [Alias("en", "ranking of all-green shares"), Alias("fa", "فهرست و رتبه‌بندی سهام سه‌سبز")],
            [Example("en", "which shares have all three gauges green"), Example("fa", "کدام سهم‌ها سه‌سبزند؟")],
            [], [], false) with { GateRoutedOnly = true, RewriteHints = ["سهام ارزان یا زیر ارزش یا ارزنده بازار، بدون نام سهم و بدون خریدار", "کدام سهم‌ها سه‌سبزند", "رتبه‌بندی یا فهرست سه‌سبزها", "صفحهٔ بعد با «ردیف a تا b»؛ اعداد ردیف همان‌طور بمانند"] },
        // Feature 205 Slice C: «فروش بورس کالای فولاد», «پیش‌بینی گزارش ماهانه فولاد»; gate routed only, the month travels
        // in metricSet.
        Definition(ImeSalesPreviewCapability.Code, CapabilityExecutionRoutes.ImeSalesPreview, "summary", "ime-sales-preview",
            [Alias("en", "commodity exchange sales preview of one company"), Alias("fa", "فروش ماه جاری یک شرکت در بورس کالا و تخمین گزارش ماهانه")],
            [Example("en", "IME sales of فولاد this month"), Example("fa", "فروش بورس کالای فولاد"), Example("fa", "پیش‌بینی گزارش ماهانه فولاد")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false)
            with { GateRoutedOnly = true, RewriteHints = ["فروش X در بورس کالا", "پیش‌بینی گزارش ماهانهٔ X"] },
        // Feature 208 Slice B: «روند قیمت گندله کگهر در بورس کالا», «محصولات کگهر در بورس کالا»; gate routed only, the
        // product and the window travel in metricSet.
        Definition(ImeProductPriceCapability.Code, CapabilityExecutionRoutes.ImeProductPrice, "summary", "ime-product-price",
            [Alias("en", "commodity exchange price trend of one product of a company"), Alias("fa", "روند قیمت یک محصول شرکت در بورس کالا")],
            [Example("en", "IME price trend of گندله کگهر"), Example("fa", "روند قیمت گندله کگهر در بورس کالا"), Example("fa", "محصولات کگهر در بورس کالا")],
            [Slot("symbol", "symbol", true)], [Slot("metricSet", "metric-list", false)], false)
            with { GateRoutedOnly = true, RewriteHints = ["روند قیمت محصول X در بورس کالا", "محصولات X در بورس کالا"] },
        // Feature 199 phase 1 D4: «تحلیل تکنیکال فولاد», «وضعیت تکنیکال فولاد», «پیوت فولاد»; gate routed only, behind
        // TechnicalAnalysis:OverviewEnabled (OQ-479).
        Definition(TechnicalOverviewCapability.Code, CapabilityExecutionRoutes.TechnicalOverview, "summary", "technical-overview",
            [Alias("en", "technical overview of one symbol"), Alias("fa", "خلاصهٔ تکنیکال یک نماد")],
            [Example("en", "technical analysis of فولاد"), Example("fa", "وضعیت تکنیکال فولاد")],
            [Slot("symbol", "symbol", true)], [], false)
            with { GateRoutedOnly = true, RewriteHints = ["تحلیل یا وضعیت تکنیکال X", "پیوت X"] },
        // Feature 199 phase 1 G2: «سهم‌های با RSI زیر ۳۰», «تقاطع طلایی امروز», «سهم‌های بالای میانگین ۲۰۰ روزه»; gate
        // routed only, behind TechnicalAnalysis:ScreenerEnabled.
        Definition(TechnicalScreenCapability.Code, CapabilityExecutionRoutes.TechnicalScreen, "list", "technical-screen",
            [Alias("en", "technical screen of the market"), Alias("fa", "فیلتر تکنیکال بازار")],
            [Example("en", "stocks with RSI below 30"), Example("fa", "سهم‌های با RSI زیر ۳۰")],
            [], [], false)
            with { GateRoutedOnly = true, RewriteHints = ["سهم‌های با RSI زیر ۳۰", "نمادهایی که تقاطع طلایی داشته‌اند"] },
        // Feature 199 phase 1 H: «رادار تکنیکال بازار»; gate routed only, behind TechnicalAnalysis:RadarEnabled.
        Definition(TechnicalRadarCapability.Code, CapabilityExecutionRoutes.TechnicalRadar, "summary", "technical-radar",
            [Alias("en", "technical market radar"), Alias("fa", "رادار تکنیکال بازار")],
            [Example("en", "technical radar"), Example("fa", "رادار تکنیکال بازار")],
            [], [], false)
            with { GateRoutedOnly = true, RewriteHints = ["رادار تکنیکال بازار"] },
        // Feature 150 change: technical analysis, valuation, and advice questions get a fixed refusal (gate only).
        Definition(UnavailableTopicCapability.Code, CapabilityExecutionRoutes.UnavailableTopic, "summary", "unavailable-topic",
            [Alias("en", "topic not available yet"), Alias("fa", "موضوع پشتیبانی‌نشده")],
            [Example("en", "technical analysis فولاد"), Example("fa", "تکنیکال فولاد")],
            [], [Slot("symbol", "symbol", false)], false) with { GateRoutedOnly = true }
    ];

    private static CapabilityDefinition Definition(
        string code,
        string route,
        string output,
        string precedence,
        IReadOnlyList<LocalizedAlias> aliases,
        IReadOnlyList<LocalizedExample> examples,
        IReadOnlyList<SlotDefinition> required,
        IReadOnlyList<SlotDefinition> optional,
        bool includeInGuidance = true) =>
        new(code, 1, true, aliases, examples, required, optional, route, output,
            DataRequirementsFor(route), precedence, new SuggestionPolicy(includeInGuidance));

    private static IReadOnlyList<string> DataRequirementsFor(string route) => route switch
    {
        CapabilityExecutionRoutes.Scanner => ["canonical_company_identity", "normalized_financial_metrics"],
        CapabilityExecutionRoutes.SymbolLookup => ["canonical_company_identity", "normalized_financial_metrics"],
        CapabilityExecutionRoutes.ComprehensiveAnalysis => ["canonical_company_identity", "comprehensive_analysis_posts", "normalized_financial_metrics"],
        CapabilityExecutionRoutes.MonthlyActivityTrend => ["canonical_company_identity", "monthly_activity_reports"],
        CapabilityExecutionRoutes.ProductionSalesTrend => ["canonical_company_identity", "monthly_activity_reports", "monthly_product_sales"],
        CapabilityExecutionRoutes.MonthlyProductComparison => ["canonical_company_identity", "monthly_product_sales"],
        CapabilityExecutionRoutes.ProductRevenueMix => ["canonical_company_identity", "monthly_product_sales"],
        CapabilityExecutionRoutes.ProductSalesValue => ["canonical_company_identity", "monthly_product_sales"],
        CapabilityExecutionRoutes.ProductSalesTrend => ["canonical_company_identity", "monthly_product_sales"],
        CapabilityExecutionRoutes.FinancialStatementTable => ["canonical_company_identity", "financial_statements"],
        CapabilityExecutionRoutes.FinancialStatementPeriodAnalysis => ["canonical_company_identity", "financial_statements"],
        CapabilityExecutionRoutes.FinancialStatementValueSearch => ["financial_statements"],
        CapabilityExecutionRoutes.RegisteredFinancialSource => ["financial_statements", "registered_financial_source_catalog"],
        CapabilityExecutionRoutes.DisclosureListing => ["company_disclosures"],
        CapabilityExecutionRoutes.MonthlySalesQualityRanking => ["monthly_activity_reports", "normalized_financial_metrics"],
        CapabilityExecutionRoutes.PsGaugeVisualization => ["canonical_company_identity", "normalized_financial_metrics"],
        CapabilityExecutionRoutes.PersonalizedInsightExplanation => ["personalized_market_insights"],
        CapabilityExecutionRoutes.SymbolSnapshot => ["canonical_company_identity", "monthly_activity_reports", "financial_statements"],
        CapabilityExecutionRoutes.SymbolComparison => ["canonical_company_identity", "monthly_activity_reports", "financial_statements", "cyclicalwaves_v2_gauge_snapshots"],
        CapabilityExecutionRoutes.IndustryRelativeValuation => ["published_industry_relative_valuation_snapshot"],
        CapabilityExecutionRoutes.AssistantHelp => ["assistant_help_copy"],
        CapabilityExecutionRoutes.UnavailableTopic => ["unavailable_topic_copy"],
        CapabilityExecutionRoutes.ValuationGauges => ["canonical_company_identity", "cyclicalwaves_v2_gauge_snapshots"],
        CapabilityExecutionRoutes.OptionComparison => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book"],
        CapabilityExecutionRoutes.OptionContractAnalysis => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book",
            "adjusted_daily_prices", "risk_free_rates", "instrument_trading_states"],
        CapabilityExecutionRoutes.OptionVolatility => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book",
            "adjusted_daily_prices", "risk_free_rates", "instrument_trading_states"],
        CapabilityExecutionRoutes.OptionScenario => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book",
            "adjusted_daily_prices", "risk_free_rates", "instrument_trading_states"],
        CapabilityExecutionRoutes.OptionScreen => ["tsetmc_option_contracts", "tsetmc_option_order_book", "option_daily_analytics",
            "instrument_trading_states"],
        CapabilityExecutionRoutes.OptionUnderlyings => ["tsetmc_option_contracts", "tsetmc_option_order_book"],
        CapabilityExecutionRoutes.OptionSelection => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book",
            "adjusted_daily_prices", "risk_free_rates", "instrument_trading_states"],
        CapabilityExecutionRoutes.OptionHedge => ["canonical_company_identity", "tsetmc_option_contracts", "tsetmc_option_order_book",
            "adjusted_daily_prices", "risk_free_rates", "instrument_trading_states"],
        CapabilityExecutionRoutes.FundPortfolio => ["fund_monthly_portfolio_reports"],
        CapabilityExecutionRoutes.FundHolders => ["canonical_company_identity", "fund_monthly_portfolio_reports"],
        CapabilityExecutionRoutes.MajorShareholders => ["canonical_company_identity", "tsetmc_major_shareholder_snapshots"],
        CapabilityExecutionRoutes.ImeSalesPreview => ["canonical_company_identity", "ime_company_monthly_sales", "codal_monthly_sales"],
        CapabilityExecutionRoutes.ImeProductPrice => ["canonical_company_identity", "ime_trades", "codal_monthly_sales"],
        CapabilityExecutionRoutes.TechnicalOverview => ["technical_daily_snapshots", "technical_signals", "adjusted_daily_bars"],
        CapabilityExecutionRoutes.TechnicalScreen => ["technical_daily_snapshots", "technical_signals"],
        CapabilityExecutionRoutes.TechnicalRadar => ["technical_daily_snapshots", "technical_signals"],
        CapabilityExecutionRoutes.ShareholderHoldings => ["tsetmc_major_shareholder_snapshots"],
        CapabilityExecutionRoutes.GreenValueFundBuyers => ["cyclicalwaves_v2_gauge_snapshots", "canonical_trade_prices", "fund_monthly_portfolio_reports"],
        CapabilityExecutionRoutes.FundCategoryList => ["fund_classifications", "canonical_trade_prices"],
        CapabilityExecutionRoutes.GreenValuationRanking => ["cyclicalwaves_v2_gauge_snapshots", "canonical_trade_prices"],
        CapabilityExecutionRoutes.GreenValueMajorHolderBuyers => ["cyclicalwaves_v2_gauge_snapshots", "canonical_trade_prices",
            "tsetmc_major_shareholder_snapshots"],
        _ => throw new InvalidOperationException($"No governed data requirements exist for route '{route}'.")
    };

    private static LocalizedAlias Alias(string language, string value) => new(language, value);

    private static LocalizedExample Example(string language, string value) => new(language, value);

    private static SlotDefinition Slot(string name, string type, bool required) =>
        new(name, type, required, []);
}

public sealed record CapabilityCandidate(
    string CapabilityCode,
    int RegistryVersion,
    decimal Confidence,
    IReadOnlyCollection<InterpretationEvidence> Evidence);

public sealed record EntityMention(
    string Text,
    int Start,
    int Length,
    QueryValueProvenance Provenance = QueryValueProvenance.UserExplicit,
    string? EntityType = null,
    string? Scope = null);

public sealed record MetricSelection(
    string MetricCode,
    string? UserText,
    QueryValueProvenance Provenance);

public sealed record PeriodSelection(string Value, QueryValueProvenance Provenance, int? Count = null);

public sealed record ComparisonSelection(string Value, QueryValueProvenance Provenance);

public sealed record PresentationPreference(PresentationKind Kind, QueryValueProvenance Provenance);

public sealed record InterpretationEvidence(string Category, string Value, QueryValueProvenance Provenance);

public sealed record QueryInterpretation(
    string OriginalText,
    string NormalizedText,
    string ReplyLanguage,
    IReadOnlyList<CapabilityCandidate> CapabilityCandidates,
    IReadOnlyList<EntityMention> EntityMentions,
    IReadOnlyList<MetricSelection> Metrics,
    PeriodSelection? Period,
    ComparisonSelection? Comparison,
    PresentationPreference? Presentation,
    IReadOnlyList<string> MissingSlots,
    IReadOnlyList<string> UnsupportedParts,
    decimal Confidence,
    IReadOnlyList<InterpretationEvidence> Evidence,
    int RegistryVersion,
    InterpretationConfidenceBand ConfidenceBand = InterpretationConfidenceBand.Low,
    IReadOnlyList<string>? RequestedOperations = null);

public sealed class QueryInterpretationValidator(IConversationalCapabilityRegistry registry)
{
    public void Validate(QueryInterpretation interpretation)
    {
        ArgumentNullException.ThrowIfNull(interpretation);
        if (interpretation.OriginalText.Length > 4000 || interpretation.NormalizedText.Length > 4000)
            throw new InvalidOperationException("Query interpretation text exceeds the allowed limit.");
        if (interpretation.ReplyLanguage is not ("fa" or "en"))
            throw new InvalidOperationException("Query interpretation language is invalid.");
        if (interpretation.RegistryVersion != registry.Version)
            throw new InvalidOperationException("Query interpretation registry version is not current.");
        if (interpretation.CapabilityCandidates.Count > 20 || interpretation.EntityMentions.Count > 20 || interpretation.Metrics.Count > 20)
            throw new InvalidOperationException("Query interpretation collection exceeds the allowed limit.");
        if (interpretation.Confidence is < 0 or > 1)
            throw new InvalidOperationException("Query interpretation confidence must be between 0 and 1.");
        if (interpretation.ConfidenceBand != InterpretationConfidencePolicy.Band(interpretation.Confidence))
            throw new InvalidOperationException("Query interpretation confidence band is inconsistent.");

        foreach (var candidate in interpretation.CapabilityCandidates)
        {
            if (registry.Find(candidate.CapabilityCode) is not { Enabled: true } ||
                candidate.RegistryVersion != registry.Version || candidate.Confidence is < 0 or > 1)
                throw new InvalidOperationException($"Query interpretation contains an invalid capability candidate '{candidate.CapabilityCode}'.");
        }

        foreach (var metric in interpretation.Metrics)
        {
            if (string.IsNullOrWhiteSpace(metric.MetricCode))
                throw new InvalidOperationException("Query interpretation contains an empty metric code.");
        }
    }
}
