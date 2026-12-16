using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.FinancialData.Semantics.Intent;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Entities;
using FinancialCopilot.Domain.Financial.Metrics;
using System.Globalization;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public sealed record SemanticScannerPayload(ScannerQueryPlan Plan, ScannerTableResult Table);
public sealed record SemanticComprehensiveAnalysisPayload(
    ComprehensiveAnalysisQueryResponse Analysis,
    SymbolLookupTableResult Lookup);

public sealed record IndustryRelativeValuationPayload(
    IndustryRelativeValuationReadModel ReadModel,
    string PresentationText);

public sealed class IndustryRelativeValuationCapabilityExecutor(
    IIndustryRelativeValuationReadRepository repository,
    IndustryRelativeValuationReadOptions readOptions,
    string? registeredCapabilityCode = null) : IConversationalCapabilityExecutor
{
    public IndustryRelativeValuationCapabilityExecutor(
        IIndustryRelativeValuationReadRepository repository,
        string? registeredCapabilityCode = null)
        : this(repository, new IndustryRelativeValuationReadOptions(), registeredCapabilityCode)
    {
    }

    private static readonly IReadOnlySet<string> Codes = new HashSet<string>(StringComparer.Ordinal)
    {
        "symbol_vs_industry_relative_valuation", "industry_relative_valuation_ranking",
        "industry_relative_valuation_summary", "symbol_pair_within_industry"
    };

    public string CapabilityCode => registeredCapabilityCode ?? "symbol_vs_industry_relative_valuation";

    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        if (!Codes.Contains(frame.CapabilityCode)) return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported, "unsupported_feature_125_capability");
        var group = ParseId(frame.Value(QuerySlotType.IndustryGroup) ?? frame.Value(QuerySlotType.Industry));
        var ids = ParseIds(frame.Value(QuerySlotType.CompaniesOrSymbols) ?? frame.Value(QuerySlotType.CompanyOrSymbol));
        var options = readOptions;
        options.Validate();
        var requestedLimit = int.TryParse(frame.Value(QuerySlotType.ResultLimit), out var parsed)
            ? parsed
            : options.DefaultResultLimit;
        if (requestedLimit < 1 || requestedLimit > options.MaximumResultLimit)
        {
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.ResultLimitExceeded);
        }
        var limit = requestedLimit;
        try
        {
            var read = await repository.ReadAsync(new IndustryRelativeValuationReadRequest(group, ids, frame.CapabilityCode, limit), cancellationToken);
            if (read is null)
            {
                // BUG-145 FR-8: one share with no comparable row lacks P/E, P/S or the equilibrium price; say so.
                if (frame.CapabilityCode == "symbol_vs_industry_relative_valuation" &&
                    frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity is { } company)
                    return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                        DialogueOutcomeReasonCodes.IndustryComparisonNotApplicable,
                        CompanyOnlyQuestionPolicy.ShareWithoutPeerComparison(company.DisplaySymbol, context.ReplyLanguage));
                return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows);
            }
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Executed, DialogueOutcomeReasonCodes.None,
                new IndustryRelativeValuationPayload(read, IndustryRelativeValuationPresentation.Explain(read, context.ReplyLanguage)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Failed, DialogueOutcomeReasonCodes.ProviderOrToolFailure);
        }
    }

    private static Guid? ParseId(string? value) => Guid.TryParse(value, out var id) ? id : null;
    private static IReadOnlyList<Guid> ParseIds(string? value) => string.IsNullOrWhiteSpace(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseId).Where(x => x.HasValue).Select(x => x!.Value).Take(2).ToArray();
}

public sealed partial class StockScreeningCapabilityExecutor(
    IScannerQueryParser parser,
    IScannerExecutionService executionService,
    IScannerCache scannerCache,
    TimeProvider timeProvider) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "stock_screening";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var asOf = DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime);
        var cacheScope = new ScannerCacheScope(context.TenantId, context.ActorId, context.ApiClientId);
        var dataVersion = await scannerCache.GetDataVersionAsync(cancellationToken);
        var parseRequest = new ScannerParseRequest(
            frame.Interpretation.OriginalText,
            frame.Interpretation.ReplyLanguage,
            context.CorrelationId,
            context.TenantId,
            asOf);
        var parsed = await scannerCache.GetPlanAsync(cacheScope, dataVersion, parseRequest, cancellationToken)
            ?? await parser.ParseAsync(parseRequest, cancellationToken);
        if (parsed.Succeeded && parsed.Plan.ClarificationRequired && ExpressionClarificationText(parsed.Plan) is { } question)
            return new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion,
                CapabilityExecutionStatus.ClarificationRequired, DialogueOutcomeReasonCodes.RequiredInputMissing, question);
        if (!parsed.Succeeded || parsed.Plan.ClarificationRequired)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        await scannerCache.SetPlanAsync(cacheScope, dataVersion, parseRequest, parsed, cancellationToken);
        var executionRequest = new ScannerExecutionRequest(
            parsed.Plan,
            asOf,
            Page: context.Page,
            PageSize: context.PageSize,
            ActorId: context.ActorId.ToString(),
            QueryText: frame.Interpretation.OriginalText);
        var cached = await scannerCache.GetResultAsync(cacheScope, dataVersion, executionRequest, cancellationToken);
        var table = cached is null
            ? await executionService.ExecuteAsync(executionRequest, cancellationToken)
            : cached with { ExecutionFacts = cached.ExecutionFacts with { FromCache = true } };
        if (cached is null)
            await scannerCache.SetResultAsync(cacheScope, dataVersion, executionRequest, table, cancellationToken);
        // Feature 148: an unavailable criterion or a missing unit is answered with its own message, not as "no rows".
        if (table.Issue is { } issue)
            return new CapabilityExecutionResult(
                frame.CapabilityCode,
                frame.RegistryVersion,
                issue.Kind == ScannerExecutionIssueKind.ClarificationRequired
                    ? CapabilityExecutionStatus.ClarificationRequired
                    : CapabilityExecutionStatus.Unsupported,
                issue.ReasonCode,
                issue.Message);
        var payload = new SemanticScannerPayload(parsed.Plan, table);
        return table.Rows.Count == 0 ? NoData(frame, payload) : Success(frame, payload);
    }
}

public sealed partial class StockScreeningCapabilityExecutor
{
    /// <summary>
    /// Feature 204 phase 4 (AC-4): an expression that stayed invalid after the repair call is asked about in Persian,
    /// with its reason and choices. Only expression items are Persian (metric items keep their English reason and the
    /// generic reply), so with the switch off nothing changes.
    /// </summary>
    internal static string? ExpressionClarificationText(ScannerQueryPlan plan)
    {
        var items = plan.ClarificationItems.Where(item => item.Reason.Any(character => character is >= '\u0600' and <= '\u06ff')).ToList();
        if (items.Count == 0)
            return null;
        var text = new System.Text.StringBuilder("برای اجرای این فیلتر بازار یک نکته روشن نیست:");
        foreach (var item in items)
        {
            text.Append("\n• ").Append(item.Reason);
            if (item.Candidates.Count > 0)
                text.Append(' ').Append(string.Join("، ", item.Candidates));
        }

        text.Append("\nلطفاً پرسش را با این توضیح دوباره بنویسید.");
        return text.ToString();
    }
}

public sealed class MonthlyActivityTrendCapabilityExecutor(
    IMonthlyActivityTrendQueryUseCase useCase,
    IMonthlyReportCoverageReader coverageReader,
    Feature154RoutingScope? routingScope = null,
    FinancialCopilot.Application.FinancialData.Ime.IGetImeSalesPreviewCardUseCase? imePreview = null,
    IChatCapabilityAvailability? availability = null) : IConversationalCapabilityExecutor
{
    private readonly IMonthlyReportCoverageReader _coverageReader = coverageReader;
    private readonly Feature154RoutingScope _scope = routingScope ?? Feature154RoutingScope.V2;

    public string CapabilityCode => "monthly_activity_trend";

    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var presentation = frame.Value(QuerySlotType.Presentation);
        var period = frame.Interpretation.Period;
        int? lastAvailableMonths = null;
        var unsupported = (frame.Interpretation.UnsupportedParts ?? []).ToList();
        if (period is not null)
        {
            if (string.Equals(period.Value, "LastAvailableMonths", StringComparison.OrdinalIgnoreCase)
                && period.Count is >= 1 and <= 120)
                lastAvailableMonths = period.Count;
            else if (string.Equals(period.Value, "LatestAvailable", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(period.Value, "Unspecified", StringComparison.OrdinalIgnoreCase))
            {
                // The specialized executor already selects the latest persisted observation.
            }
            else
                unsupported.Add($"period:{period.Value}{(period.Count.HasValue ? $":{period.Count.Value}" : string.Empty)}");
        }

        var operations = frame.Interpretation.RequestedOperations ?? [];
        var supportedOperations = new HashSet<string>(["LatestValue", "TimeSeries", "Chart", "MonthOverMonthGrowth"], StringComparer.OrdinalIgnoreCase);
        unsupported.AddRange(operations.Where(operation => !supportedOperations.Contains(operation)));
        var result = await useCase.ExecuteAsync(new MonthlyActivityTrendQuery(
            frame.Interpretation.OriginalText,
            symbol,
            context.MonthlyActivityTrendReportYear,
            context.MonthlyActivityTrendReportMonth,
            IncludeChartPayload: !string.Equals(presentation, nameof(PresentationKind.Summary), StringComparison.OrdinalIgnoreCase),
            LastAvailableMonths: lastAvailableMonths,
            RequestedOperations: operations,
            UnsupportedParts: unsupported.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()), cancellationToken);
        if (result is not null)
            return Success(frame, await WithImePreviewAsync(result, cancellationToken));
        if (!_scope.IsActive)
            return NoData(frame);

        // Feature 158: tell the customer why no monthly data can exist, when that is known.
        var coverage = await _coverageReader.ReadAsync(symbol, cancellationToken);
        var reply = AiDialogueOutcomePolicy.ComposeMonthlyReportNoData(coverage, frame.Interpretation.ReplyLanguage, symbol);
        return new(frame.CapabilityCode, frame.RegistryVersion, reply.Status, reply.ReasonCode, reply.Text);
    }

    /// <summary>
    /// Feature 205 FR-10: one free row for the month after the latest Codal report, behind ImeSalesPreview:Enabled. A
    /// failure to read it never fails the monthly answer.
    /// </summary>
    private async Task<MonthlyActivityTrendResponse> WithImePreviewAsync(MonthlyActivityTrendResponse result, CancellationToken cancellationToken)
    {
        if (imePreview is null || availability is null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.ImeSalesPreview, ImeSalesPreviewCapability.Code).IsAvailable ||
            result.LatestReportMonth is < 1 or > 12)
            return result;
        try
        {
            var row = await imePreview.RowAfterAsync(
                result.CompanySymbol, result.LatestReportYear * 100 + result.LatestReportMonth, cancellationToken);
            return row is null ? result : result with { ImePreview = row };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The row is an extra: the monthly answer goes out without it.
            return result;
        }
    }
}

public sealed class MonthlyProductComparisonCapabilityExecutor(
    IMonthlyProductComparisonUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "monthly_product_comparison";

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var product = frame.Value(QuerySlotType.Product);
        var currentPeriodText = frame.Value(QuerySlotType.Period);
        var comparisonPeriodText = frame.Value(QuerySlotType.ComparisonBaseline);
        var currentPeriod = ParseJalaliPeriod(currentPeriodText);
        var comparisonPeriod = ParseJalaliPeriod(comparisonPeriodText);
        if ((!string.IsNullOrWhiteSpace(currentPeriodText) && currentPeriod is null) ||
            (!string.IsNullOrWhiteSpace(comparisonPeriodText) && comparisonPeriod is null))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported,
                "unsupported_period_format");
        var result = await useCase.ExecuteAsync(new MonthlyProductComparisonQuery(
            symbol,
            currentPeriod,
            comparisonPeriod,
            product,
            string.IsNullOrWhiteSpace(product) ? MonthlyProductComparisonFocus.All : MonthlyProductComparisonFocus.Sales),
            cancellationToken);
        return result.State is MonthlyProductComparisonState.Unavailable or MonthlyProductComparisonState.Error
            ? new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                result.BlockingReason?.ToString() ?? DialogueOutcomeReasonCodes.SupportedButNoRows, result)
            : Success(frame, result);
    }

    private static JalaliPeriod? ParseJalaliPeriod(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var month)
            && JalaliPeriod.TryCreate(year, month, out var period)
                ? period
                : null;
    }
}

public sealed class SymbolMetricLookupCapabilityExecutor(
    ISymbolMetricLookupService lookupService,
    TimeProvider timeProvider) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "symbol_metric_lookup";

    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var symbols = SplitValues(frame.Value(QuerySlotType.CompaniesOrSymbols));
        if (symbols.Count == 0 && frame.Value(QuerySlotType.CompanyOrSymbol) is { } symbol)
            symbols = [symbol];
        var metrics = SplitValues(frame.Value(QuerySlotType.Metrics));
        if (metrics.Count == 0 && frame.Value(QuerySlotType.Metric) is { } metric)
            metrics = [metric];
        if (symbols.Count == 0 || metrics.Count == 0) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var periodText = frame.Value(QuerySlotType.Period);
        var period = Enum.TryParse<SymbolLookupPeriodSelector>(periodText, true, out var parsed) ? parsed : (SymbolLookupPeriodSelector?)null;
        var lookupRequestedMetrics = period == SymbolLookupPeriodSelector.SameMonthLastYear &&
                                     string.Equals(metrics[0], "MONTHLY_SALES", StringComparison.OrdinalIgnoreCase)
            ? new[] { "MONTHLY_SALES_PRIOR_FISCAL_YEAR_SAME_MONTH" }.Concat(metrics.Skip(1))
            : metrics;
        var metricCodes = lookupRequestedMetrics.Concat(SemanticLookupMetricPolicy.ContextMetricCodes)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var table = await lookupService.LookupAsync(new SymbolLookupRequest(
            symbols.SelectMany(symbolName => metricCodes.Select(code => new SymbolLookupRequestPair(
                symbolName,
                new MetricCode(code),
                period is not null && period != SymbolLookupPeriodSelector.SameMonthLastYear &&
                string.Equals(code, metrics[0], StringComparison.OrdinalIgnoreCase) ? period : null))).ToArray(),
            DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime),
            context.ActorId.ToString(),
            frame.Interpretation.OriginalText), cancellationToken);
        var effectiveRequestedMetrics = lookupRequestedMetrics.ToArray();
        table = table with { RequestedMetricCodes = effectiveRequestedMetrics };
        if (SemanticLookupMetricPolicy.ProjectionMetricCodes(metrics, period) is { } projection)
            table = SemanticLookupMetricPolicy.ProjectMetrics(table, projection, effectiveRequestedMetrics);
        // Feature 150 change (BUG-007): rows filled only by context columns are not an answer to what was asked.
        return table.Rows.Count == 0 || !HasAnyRequestedValue(table, effectiveRequestedMetrics)
            ? NoData(frame, table)
            : Success(frame, table);
    }

    private static bool HasAnyRequestedValue(SymbolLookupTableResult table, IReadOnlyCollection<string> requestedMetrics)
    {
        var requestedColumnIds = table.Columns
            .Where(column => requestedMetrics.Contains(column.MetricCode ?? column.Identifier, StringComparer.OrdinalIgnoreCase))
            .Select(column => column.Identifier)
            .ToArray();
        return table.Rows.Any(row => requestedColumnIds.Any(id =>
            row.Cells.TryGetValue(id, out var cell) &&
            cell.FreshnessStatus != CellFreshnessStatus.Missing &&
            !string.IsNullOrWhiteSpace(cell.FormattedValue)));
    }
}

public sealed class ProductRevenueMixCapabilityExecutor(IProductRevenueMixQueryUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "product_revenue_mix";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var result = await useCase.ExecuteAsync(new ProductRevenueMixQuery(symbol), cancellationToken);
        return result is null ? NoData(frame) : Success(frame, result);
    }
}

public sealed record ProductSalesValuePayload(
    string CompanySymbol,
    string ProductTitle,
    JalaliPeriod Period,
    decimal SalesAmountMillionRial,
    MonthlyProductTrendResult Source);

public sealed class ProductSalesValueCapabilityExecutor(
    IMonthlyProductTrendQueryUseCase useCase,
    ISemanticCapabilityExecutionObserver? executionObserver = null) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "product_sales_value";

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        executionObserver?.BeforeExecute(CapabilityCode, frame, context);
        // This capability answers only the monetary SalesAmount. A sold or produced volume (tons) is a different
        // measure: report it as unsupported so the chat fallback can answer it, instead of returning an amount.
        if (ProductSemanticIntentRules.RequestsPhysicalQuantity(frame.Interpretation.OriginalText))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported,
                "requested_measure_is_physical_quantity");
        // It answers only the latest reported month. A question naming a month or year must not be answered with
        // the latest month's value: report it as unsupported so the chat fallback can answer the requested period.
        if (PersianReportingPeriodNormalizer.MentionsReportingPeriod(frame.Interpretation.OriginalText))
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Unsupported,
                "requested_period_is_not_latest_month");
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        var product = frame.Value(QuerySlotType.Product);
        if (string.IsNullOrWhiteSpace(symbol) || string.IsNullOrWhiteSpace(product))
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var companySlot = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol);
        var productSlot = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.Product);

        var result = await useCase.ExecuteAsync(
            new MonthlyProductTrendQuery(
                symbol,
                product,
                Focus: MonthlyProductComparisonFocus.Sales,
                CanonicalCompany: companySlot?.CanonicalEntity,
                CanonicalProduct: productSlot?.CanonicalProduct),
            cancellationToken);
        if (result.ResolutionState == MonthlyProductTrendResolutionState.NotFound)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, "product_not_found");
        if (result.ResolutionState == MonthlyProductTrendResolutionState.Ambiguous)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired, "product_ambiguous", result);

        var latest = result.Points
            .Where(point => !point.IsGap && point.SalesValueMillionRial.HasValue)
            .OrderByDescending(point => point.Period.Year)
            .ThenByDescending(point => point.Period.Month)
            .FirstOrDefault();
        if (latest is null || result.ProductTitle is null || result.CompanySymbol is null)
            return NoData(frame, result);

        return Success(frame, new ProductSalesValuePayload(
            result.CompanySymbol,
            result.ProductTitle,
            latest.Period,
            latest.SalesValueMillionRial!.Value,
            result));
    }
}

public sealed class ProductSalesTrendCapabilityExecutor(
    IMonthlyProductTrendQueryUseCase useCase,
    ISemanticCapabilityExecutionObserver? executionObserver = null) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "product_sales_trend";

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        executionObserver?.BeforeExecute(CapabilityCode, frame, context);
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        var product = frame.Value(QuerySlotType.Product);
        if (string.IsNullOrWhiteSpace(symbol) || string.IsNullOrWhiteSpace(product))
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var companySlot = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol);
        var productSlot = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.Product);
        var unsupportedTimeWindow = MonthlyProductTrendIntentRules
            .BuildQuery(frame.Interpretation.OriginalText).UnsupportedTimeWindow;

        var result = await useCase.ExecuteAsync(
            new MonthlyProductTrendQuery(
                symbol,
                product,
                Focus: MonthlyProductComparisonFocus.Sales,
                CanonicalCompany: companySlot?.CanonicalEntity,
                CanonicalProduct: productSlot?.CanonicalProduct,
                UnsupportedTimeWindow: unsupportedTimeWindow),
            cancellationToken);
        if (result.ResolutionState == MonthlyProductTrendResolutionState.NotFound)
            return result.BlockingReason == "unsupported_time_window"
                ? new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, result.BlockingReason, result)
                : new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, "product_not_found");
        if (result.ResolutionState == MonthlyProductTrendResolutionState.Ambiguous)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired, "product_ambiguous", result);
        if (result.Points.All(point => point.IsGap || !point.SalesValueMillionRial.HasValue))
            return NoData(frame, result);

        return Success(frame, result);
    }
}

public sealed class FinancialStatementTableCapabilityExecutor(
    IFinancialStatementTableQueryUseCase useCase,
    Feature154RoutingScope? feature154 = null,
    Feature161CashFlowRoutingScope? feature161 = null) : IConversationalCapabilityExecutor
{
    /// <summary>
    /// Report family of the last statement-table turn (V2 only). It travels inside the governed statementType slot
    /// value («BalanceSheet;report=…») so Feature 120 carries it; a follow-up without its own alias («همین را برای
    /// شگل», «با گزارش قبلی مقایسه کن») repeats that report. V1 never writes it.
    /// </summary>
    public const string Feature154ReportMarker = "feature154_balance_sheet_report";
    public const string Feature161ReportMarker = "feature161_cash_flow_report";
    public const string Feature144ReportMarker = "feature144_quarterly_report";

    private readonly Feature154RoutingScope _scope = feature154 ?? Feature154RoutingScope.V2;
    private bool _feature154 => _scope.IsActive;
    private readonly Feature161CashFlowRoutingScope _cashFlowScope = feature161 ?? new(false, Feature154RoutingScope.V2);
    private bool _feature161 => _cashFlowScope.IsActive;

    public string CapabilityCode => "financial_statement_table";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        if (_feature154) return await ExecuteV2Async(frame, cancellationToken);
        var quarterly = FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(frame.Interpretation.OriginalText);
        var query = new FinancialStatementTableQuery(
            frame.Interpretation.OriginalText,
            frame.Value(QuerySlotType.CompanyOrSymbol),
            ParseEnum<FinancialStatementType>(frame.Value(QuerySlotType.StatementType)) ??
                (quarterly ? FinancialStatementType.IncomeStatement : null),
            ParseInt(frame.Value(QuerySlotType.Period)),
            ParseBool(frame.Value(QuerySlotType.AuditStatus)),
            ParseBool(frame.Value(QuerySlotType.RestatementStatus)),
            ParseBool(frame.Value(QuerySlotType.ConsolidationScope)),
            UseQuarterlyReportTable: quarterly,
            QuarterCount: FinancialStatementTableIntentRules.ResolveQuarterCount(frame.Interpretation.OriginalText),
            EndingPeriod: FinancialStatementTableIntentRules.ResolveEndingPeriod(frame.Interpretation.OriginalText));
        var result = await useCase.ExecuteAsync(query, cancellationToken);
        return result is null ? NoData(frame) : Success(frame, result);
    }

    private async Task<CapabilityExecutionResult> ExecuteV2Async(ValidatedQueryFrame frame, CancellationToken cancellationToken)
    {
        var original = frame.Interpretation.OriginalText;
        // design §4.6: an explicit alias in the new message overrides the statement type carried from context.
        var explicitType = FinancialStatementTableIntentRules.ResolveV2StatementType(original);
        var statementSlot = ParseStatementTypeSlot(frame.Value(QuerySlotType.StatementType), out var carriedReport);
        // The carried report repeats only for the bare follow-ups the dialogue gate continues («همین را برای X», a
        // baseline/comparison cue); any other carried-over message behaves exactly as with a Feature 083 task (F154-R-14).
        var repeat = FinancialStatementTableIntentRules.LooksLikeRepeatForCompany(original);
        var cashFlow = _feature161 ? FinancialStatementTableIntentRules.ResolveCashFlowRequest(original)
            : new FinancialStatementTableIntentRules.CashFlowRequestCue(false, null, null);
        if (!cashFlow.Use && explicitType is null && carriedReport == Feature161ReportMarker &&
            (repeat || FinancialStatementTableIntentRules.LooksLikeCashFlowFollowUpCue(original)))
            cashFlow = FinancialStatementTableIntentRules.ResolveCashFlowFollowUp(original);
        var quarterly = FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(original) ||
                        explicitType is null && carriedReport == Feature144ReportMarker && repeat;
        var balanceSheet = FinancialStatementTableIntentRules.ResolveBalanceSheetRequest(original);
        if (!balanceSheet.Use && explicitType is null && carriedReport == Feature154ReportMarker &&
            (repeat || FinancialStatementTableIntentRules.LooksLikeBalanceSheetFollowUpCue(original)))
            balanceSheet = FinancialStatementTableIntentRules.ResolveBalanceSheetFollowUp(original);
        var statementType = cashFlow.Use ? FinancialStatementType.CashFlow : explicitType ??
                            (quarterly ? FinancialStatementType.IncomeStatement : (FinancialStatementType?)null) ??
                            statementSlot;
        var query = new FinancialStatementTableQuery(
            original,
            frame.Value(QuerySlotType.CompanyOrSymbol),
            statementType,
            ParseInt(frame.Value(QuerySlotType.Period)),
            ParseBool(frame.Value(QuerySlotType.AuditStatus)),
            ParseBool(frame.Value(QuerySlotType.RestatementStatus)),
            ParseBool(frame.Value(QuerySlotType.ConsolidationScope)),
            UseQuarterlyReportTable: quarterly,
            QuarterCount: FinancialStatementTableIntentRules.ResolveQuarterCount(original),
            EndingPeriod: FinancialStatementTableIntentRules.ResolveEndingPeriod(original),
            UseBalanceSheetReport: balanceSheet.Use && statementType == FinancialStatementType.BalanceSheet,
            BalanceSheetView: balanceSheet.View,
            BaselineKind: balanceSheet.BaselineKind,
            ComparisonDates: balanceSheet.Dates,
            UnsupportedVariantFilter: cashFlow.Use ? cashFlow.UnsupportedVariantFilter : balanceSheet.UnsupportedVariantFilter,
            CashFlowReportRequest: cashFlow.Request is null ? null : cashFlow.Request with
                { CompanyQuery = frame.Value(QuerySlotType.CompanyOrSymbol) ?? cashFlow.Request.CompanyQuery });
        var result = await useCase.ExecuteAsync(query, cancellationToken);
        if (result?.BalanceSheetReport is { } report)
            return BalanceSheetOutcome(frame, result, report);
        if (result?.CashFlowReport is { } cashFlowReport)
            return CashFlowOutcome(frame, result, cashFlowReport);
        // BUG-083: a quarterly table without a usable report is a non-answer (zero-charge); the typed result stays the payload.
        if (result?.QuarterlyResult is { Status: "Unavailable" })
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, result);
        return result is null ? NoData(frame) : Success(frame, result);
    }

    private const string ReportMarkerSeparator = ";report=";

    public static string WithReportMarker(string statementType, string? marker) =>
        marker is null ? statementType : $"{statementType}{ReportMarkerSeparator}{marker}";

    public static FinancialStatementType? ParseStatementTypeSlot(string? value, out string? marker)
    {
        marker = null;
        if (string.IsNullOrWhiteSpace(value)) return null;
        var index = value.IndexOf(ReportMarkerSeparator, StringComparison.Ordinal);
        if (index >= 0)
        {
            marker = value[(index + ReportMarkerSeparator.Length)..];
            value = value[..index];
        }

        return Enum.TryParse<FinancialStatementType>(value, true, out var parsed) ? parsed : null;
    }

    /// <summary>Feature 154 typed outcomes map to Feature 117 reason codes instead of a bare NoData (design §4.8).</summary>
    public static CapabilityExecutionResult BalanceSheetOutcome(ValidatedQueryFrame frame, FinancialStatementTableResult result,
        BalanceSheetReportResult report) => report.Outcome switch
    {
        BalanceSheetOutcomes.Available => Success(frame, result),
        BalanceSheetOutcomes.NoStandaloneBalanceSheet or BalanceSheetOutcomes.NoSnapshotAtDate =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, result),
        BalanceSheetOutcomes.ClassificationUnavailable or BalanceSheetOutcomes.ConflictingReportRevision or
            BalanceSheetOutcomes.IneligibleStorageScale or BalanceSheetOutcomes.TooManyReportVersions =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.DataStaleOrIneligible, result),
        BalanceSheetOutcomes.CompanyAmbiguous =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired, DialogueOutcomeReasonCodes.EntityAmbiguous, result),
        BalanceSheetOutcomes.CompanyUnresolved or BalanceSheetOutcomes.ProviderUnavailable =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.EntityNotFound, result),
        // A date combined with a Feature 083-only filter has no supported rows; the typed message names both (PD-20).
        BalanceSheetOutcomes.UnsupportedDateWithVariant =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, result),
        _ => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, result)
    };

    public static CapabilityExecutionResult CashFlowOutcome(ValidatedQueryFrame frame, FinancialStatementTableResult result,
        CashFlowReportResult report) => report.Outcome switch
    {
        "available" => Success(frame, result),
        "company_ambiguous" => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired, DialogueOutcomeReasonCodes.EntityAmbiguous, result),
        "company_unresolved" or "provider_unavailable" => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.EntityNotFound, result),
        "company_classification_unavailable" or "too_many_report_versions" or "unsupported_presentation" or "operating_total_missing" =>
            new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.DataStaleOrIneligible, result),
        _ => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, result)
    };
}

public sealed class FinancialStatementAnalysisCapabilityExecutor(IFinancialStatementAnalysisUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "financial_statement_period_analysis";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var statementType = ParseEnum<FinancialStatementType>(frame.Value(QuerySlotType.StatementType));
        var metricFocus = SplitValues(frame.Value(QuerySlotType.MetricSet));
        var query = new FinancialStatementAnalysisQuery(
            frame.Interpretation.OriginalText,
            frame.Value(QuerySlotType.CompanyOrSymbol),
            ParseInt(frame.Value(QuerySlotType.Period)),
            statementType,
            ParseEnum<FinancialStatementVariantPreference>(frame.Value(QuerySlotType.ConsolidationScope))
                ?? FinancialStatementVariantPreference.DefaultNonConsolidated,
            ParseBool(frame.Value(QuerySlotType.AuditStatus)),
            metricFocus,
            IncludeBalanceSheetSummary: statementType == FinancialStatementType.BalanceSheet || metricFocus.Any(code =>
                code is "TOTAL_ASSETS" or "TOTAL_LIABILITIES" or "TOTAL_EQUITY" or "CURRENT_RATIO" or "DEBT_RATIO"),
            IncludeReturnMetrics: metricFocus.Any(code => code is "ROA" or "ROE"),
            IncludeSourceDetails: true);
        var result = await useCase.ExecuteAsync(query, cancellationToken);
        return result is null ? NoData(frame) : Success(frame, result);
    }
}

public sealed class FinancialStatementValueSearchCapabilityExecutor(
    IFinancialStatementValueSearchService searchService,
    IFinancialStatementValueSearchProvider provider) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "financial_statement_value_search";

    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var raw = frame.Value(QuerySlotType.NumericClues);
        if (string.IsNullOrWhiteSpace(raw)) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var parsed = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
                ? new FinancialStatementValueClue(number) : null).ToArray();
        if (parsed.Any(clue => clue is null) || parsed.Length is 0 or > 20) return Missing(frame, "invalid_numeric_clues");
        var result = await searchService.SearchAsync(new FinancialStatementValueSearchRequest(provider.ProviderName, FinancialStatementType.IncomeStatement, parsed!), cancellationToken);
        return result.Outcome == FinancialStatementValueSearchOutcome.NoMatch ? NoData(frame, result) : Success(frame, result);
    }
}

public sealed class DisclosureListingCapabilityExecutor(IDisclosureListingUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "disclosure_listing";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var query = new DisclosureListingQuery(
            Types: SplitValues(frame.Value(QuerySlotType.DisclosureTypes))
                .Select(ParseEnum<CompanyDisclosureType>)
                .Where(value => value.HasValue)
                .Select(value => value!.Value)
                .ToArray(),
            SymbolOrCompany: frame.Value(QuerySlotType.CompanyOrSymbol),
            PublishedFrom: ParseDate(frame.Value(QuerySlotType.PublishedFrom)),
            PublishedTo: ParseDate(frame.Value(QuerySlotType.PublishedTo)),
            ConsolidationScope: ParseEnum<DisclosureConsolidationScope>(frame.Value(QuerySlotType.ConsolidationScope))
                ?? DisclosureConsolidationScope.NonConsolidated,
            Page: Math.Max(1, context.Page),
            PageSize: Math.Clamp(context.PageSize, 1, 100),
            Channel: context.Channel);
        var result = await useCase.ExecuteAsync(query, cancellationToken);
        return result.Items.Count == 0 ? NoData(frame, result) : Success(frame, result);
    }
}

public sealed class MonthlySalesQualityCapabilityExecutor(IMonthlySalesQualityRankingQueryUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "monthly_sales_quality_ranking";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var industry = frame.Value(QuerySlotType.Industry);
        var query = new MonthlySalesQualityRankingQuery(
            IndustryTitle: industry,
            Scope: string.IsNullOrWhiteSpace(industry) ? MonthlySalesQualityScope.Market : MonthlySalesQualityScope.Industry,
            Direction: ParseEnum<MonthlySalesQualityDirection>(frame.Value(QuerySlotType.Sort)) ?? MonthlySalesQualityDirection.Top,
            Limit: ParseInt(frame.Value(QuerySlotType.ResultLimit)) ?? 0,
            IncludeExplanation: true,
            IncludeDimensionScores: false,
            OnlyEligibleRows: true);
        var result = await useCase.ExecuteAsync(query, cancellationToken);
        return result.Items.Count == 0 ? NoData(frame, result) : Success(frame, result);
    }
}

public sealed class PsGaugeCapabilityExecutor(IPsVisualizationExperienceUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "ps_gauge_visualization";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var symbol = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbol is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var result = await useCase.ExecuteAsync(new PsVisualizationQuery(symbol, true), cancellationToken);
        return result is null ? NoData(frame) : Success(frame, result);
    }
}

public sealed class ComprehensiveAnalysisCapabilityExecutor(
    IComprehensiveAnalysisQueryUseCase useCase,
    ISymbolMetricLookupService lookupService,
    TimeProvider timeProvider,
    IComprehensiveAnalysisFullTextEntitlement? fullTextEntitlement = null) : IConversationalCapabilityExecutor
{
    private static readonly System.Diagnostics.Metrics.Meter CardMeter = new("FinancialCopilot.ComprehensiveAnalysis", "1.0.0");
    private static readonly System.Diagnostics.Metrics.Counter<long> CardCounter =
        CardMeter.CreateCounter<long>("comprehensive_analysis_card_total");

    public string CapabilityCode => "comprehensive_analysis";
    public async Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var symbols = frame.Value(QuerySlotType.CompanyOrSymbol) is { } symbol ? new[] { symbol } : [];
        if (symbols.Length == 0) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var topics = SplitValues(frame.Value(QuerySlotType.AnalysisTopic));
        var fromDate = ParseDateTimeOffset(frame.Value(QuerySlotType.Period));
        // Feature 159 change «latest-analysis-teaser»: the answer shows the latest analysis only.
        const int limit = 1;
        // Change «max-plan-full-analysis-text»: the plan is read after the turn's billing reservation (which refreshes
        // the TahlilApp status when due); any doubt means the preview.
        var includeFullText = await IsFullTextGrantedAsync(context, cancellationToken);

        // BUG-035 (owner, 2026-11-19): the analysis search and the context lookup run one after the other. Both read the
        // request's scoped FinancialIngestionDbContext, which EF Core does not allow to be used concurrently; run in
        // parallel, one of them failed at random and a failed search was answered «تحلیلی … پیدا نشد» with 1 credit.
        var analysisAttempt = await TryExecuteAsync(
            AnalysisPart,
            () => useCase.ExecuteAsync(
                new ComprehensiveAnalysisQueryRequest(symbols, topics, fromDate, limit, includeFullText),
                cancellationToken),
            cancellationToken);
        // BUG-020 (owner, 2026-11-11): no technical analysis for the symbol → its latest analysis, with a line saying so.
        if (analysisAttempt.Value is { HasResults: false } &&
            topics.Contains(ComprehensiveAnalysisTopics.TechnicalAnalysis, StringComparer.Ordinal))
        {
            var latestAttempt = await TryExecuteAsync(
                AnalysisPart,
                () => useCase.ExecuteAsync(
                    new ComprehensiveAnalysisQueryRequest(symbols, topics.Where(topic => topic != ComprehensiveAnalysisTopics.TechnicalAnalysis).ToArray(), fromDate, limit, includeFullText),
                    cancellationToken),
                cancellationToken);
            if (latestAttempt.Value is { HasResults: true } latest)
                analysisAttempt = new ExecutionAttempt<ComprehensiveAnalysisQueryResponse>(
                    latest with { TechnicalAnalysisNotFoundSymbols = symbols }, false);
        }

        // BUG-035 / OQ-107 (a): a failed search is "temporarily unavailable", free, whatever the context metrics would
        // say: the reply must not claim that no analysis exists, and the metrics are shown only beside an analysis.
        if (analysisAttempt.Value is not { } analysis)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.TemporarilyUnavailable,
                DialogueOutcomeReasonCodes.ProviderOrToolFailure, null, ["analysis_posts_unavailable", "analysis_posts_failed"]);

        var lookupAttempt = await TryExecuteAsync(
            LookupPart,
            () => lookupService.LookupAsync(new SymbolLookupRequest(
                symbols.SelectMany(symbolName => SemanticLookupMetricPolicy.ContextMetricCodes.Select(metricCode =>
                    new SymbolLookupRequestPair(symbolName, new MetricCode(metricCode)))).ToArray(),
                DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime),
                context.ActorId.ToString(),
                frame.Interpretation.OriginalText), cancellationToken),
            cancellationToken);

        var lookup = lookupAttempt.Value ?? EmptyLookup(symbols, context.Now);
        var payload = new SemanticComprehensiveAnalysisPayload(analysis, lookup);
        var hasAnalysis = analysis.HasResults;
        if (hasAnalysis)
            CardCounter.Add(1, new KeyValuePair<string, object?>("text", analysis.FullTextIncluded ? "full" : "preview"));
        var hasMetrics = lookup.Rows.Count > 0;
        var warnings = new List<string>();
        if (!hasAnalysis) warnings.Add("analysis_posts_unavailable");
        if (lookupAttempt.Failed) warnings.AddRange(["live_metrics_unavailable", "live_metrics_failed"]);
        else if (!hasMetrics) warnings.Add("live_metrics_unavailable");

        // Feature 159 (FR7): no analysis for the symbol is a no-data answer, free, whatever happened to the context
        // metrics; the payload still carries them and the "no analysis found" card. Change «analysis-recency-window»: only
        // recent analyses are searched, so the reason says so and the Feature 163 fallback may answer instead. A failed
        // context lookup must not turn "no recent analysis" into "temporarily unavailable" (owner report 2026-11-16,
        // «سهم چدن را بررسی کن»).
        if (!hasAnalysis)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                DialogueOutcomeReasonCodes.ComprehensiveAnalysisNotRecent, payload, warnings);
        return hasMetrics
            ? Success(frame, payload)
            : new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Partial,
                DialogueOutcomeReasonCodes.PartialEvidence, payload, warnings);
    }

    /// <summary>Fail closed: no port, an error or more than <see cref="ComprehensiveAnalysisFullText.CheckBudget"/> → preview.</summary>
    private async Task<bool> IsFullTextGrantedAsync(QueryExecutionContext context, CancellationToken cancellationToken)
    {
        if (fullTextEntitlement is null || context.ApiClientId is not null || context.UserId is null)
            return false;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(ComprehensiveAnalysisFullText.CheckBudget);
        try
        {
            var check = fullTextEntitlement.IsGrantedAsync(
                new ComprehensiveAnalysisReader(context.TenantId, context.ActorId, context.UserId, context.ApiClientId),
                budget.Token);
            // WaitAsync also bounds an implementation that ignores the token.
            return await check.WaitAsync(ComprehensiveAnalysisFullText.CheckBudget, timeProvider, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private const string AnalysisPart = "analysis";
    private const string LookupPart = "lookup";

    /// <summary>
    /// BUG-035: a failed part is counted with its part name and exception type only (no question, symbol or message),
    /// so production shows why a part failed; the Application layer keeps no logging dependency.
    /// </summary>
    private static readonly System.Diagnostics.Metrics.Counter<long> PartFailureCounter =
        CardMeter.CreateCounter<long>("comprehensive_analysis_part_failure_total");

    private static async Task<ExecutionAttempt<T>> TryExecuteAsync<T>(
        string part,
        Func<Task<T>> execute,
        CancellationToken cancellationToken) where T : class
    {
        try
        {
            return new(await execute(), false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            PartFailureCounter.Add(1,
                new KeyValuePair<string, object?>("part", part),
                new KeyValuePair<string, object?>("exception_type", exception.GetType().Name));
            return new(null, true);
        }
    }

    private static SymbolLookupTableResult EmptyLookup(IReadOnlyCollection<string> symbols, DateTimeOffset now) =>
        new(Guid.NewGuid(), [], [], new(now, TimeSpan.Zero, symbols.Count, 0, false), [], symbols);

    private sealed record ExecutionAttempt<T>(T? Value, bool Failed) where T : class;
}

public sealed class PersonalizedInsightExplanationCapabilityExecutor(
    IExplainInsightUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => "personalized_insight_explanation";

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(frame.Value(QuerySlotType.Insight), out var insightEventId))
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);
        var explanation = await useCase.ExecuteAsync(new ExplainInsightQuery(
            new CurrentActor(
                context.ActorType,
                context.ActorId,
                context.TenantId,
                context.AuthenticationMode,
                context.UserId,
                context.ApiClientId),
            insightEventId), cancellationToken);
        return Success(frame, explanation);
    }
}

internal static class SemanticExecutionResultFactory
{
    public static string? Value(this ValidatedQueryFrame frame, QuerySlotType type) => frame.Slots.FirstOrDefault(slot => slot.Type == type && slot.ValidationState == QuerySlotValidationState.Valid)?.Value;
    public static CapabilityExecutionResult Success(ValidatedQueryFrame frame, object payload) => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.Executed, DialogueOutcomeReasonCodes.None, payload);
    public static CapabilityExecutionResult NoData(ValidatedQueryFrame frame, object? payload = null) => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, payload);
    public static CapabilityExecutionResult Missing(ValidatedQueryFrame frame, string reason) => new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired, reason);
    public static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, true, out var parsed) ? parsed : null;
    public static int? ParseInt(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    public static bool? ParseBool(string? value) =>
        bool.TryParse(value, out var parsed) ? parsed : null;
    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
    public static DateTimeOffset? ParseDateTimeOffset(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
    public static IReadOnlyList<string> SplitValues(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

internal static class SemanticLookupMetricPolicy
{
    public static readonly IReadOnlyList<string> ContextMetricCodes =
        ["LATEST_PRICE", "DAILY_CHANGE_PCT", "MONTHLY_SALES", "PE_TTM", "PS_TTM", "EPS"];

    private static readonly IReadOnlySet<string> ContextSuppressedMetrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "AVG_12M_MONTHLY_SALES", "MONTHLY_SALES_YTD", "MONTHLY_SALES_YTD_PREVIOUS_MONTH",
        "MONTHLY_SALES_QUANTITY", "MONTHLY_PRODUCTION_QUANTITY", "MONTHLY_SALES_RATE",
        "MONTHLY_SALES_GROWTH_YOY", "MONTHLY_SALES_GROWTH_MOM", "MONTHLY_PRODUCTION_GROWTH_YOY",
        "MONTHLY_SALES_QUANTITY_GROWTH_YOY", "MONTHLY_SALES_TO_PRODUCTION_RATIO"
    };

    private static readonly IReadOnlyList<string> LatestMonthlySalesFamily =
    [
        "MONTHLY_SALES",
        "AVG_12M_MONTHLY_SALES",
        "MONTHLY_SALES_PRIOR_FISCAL_YEAR_SAME_MONTH",
        "MONTHLY_SALES_YTD",
        "MONTHLY_SALES_YTD_PREVIOUS_MONTH"
    ];

    public static IReadOnlyList<string>? ProjectionMetricCodes(
        IReadOnlyList<string> requestedMetrics,
        SymbolLookupPeriodSelector? period)
    {
        if (period == SymbolLookupPeriodSelector.SameMonthLastYear &&
            requestedMetrics.Count == 1 &&
            string.Equals(requestedMetrics[0], "MONTHLY_SALES", StringComparison.OrdinalIgnoreCase))
        {
            return
            [
                "MONTHLY_SALES",
                "MONTHLY_SALES_PRIOR_FISCAL_YEAR_SAME_MONTH",
                "MONTHLY_SALES_YTD",
                "MONTHLY_SALES_YTD_PREVIOUS_MONTH"
            ];
        }
        if (period is not null) return requestedMetrics;
        if (requestedMetrics.Count == 1 && string.Equals(requestedMetrics[0], "MONTHLY_SALES", StringComparison.OrdinalIgnoreCase))
            return LatestMonthlySalesFamily;
        return requestedMetrics.All(ContextSuppressedMetrics.Contains) ? requestedMetrics : null;
    }

    public static SymbolLookupTableResult ProjectMetrics(
        SymbolLookupTableResult table,
        IReadOnlyCollection<string> retainedMetricCodes,
        IReadOnlyList<string> requestedMetricCodes)
    {
        var retainedMetrics = retainedMetricCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retainedColumns = table.Columns.Where(column =>
            column.ColumnType is ScannerColumnType.Symbol or ScannerColumnType.CompanyName ||
            retainedMetrics.Contains(column.MetricCode ?? column.Identifier)).ToArray();
        var retainedIds = retainedColumns.Select(column => column.Identifier).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = table.Rows.Select(row => row with
        {
            Cells = row.Cells.Where(cell => retainedIds.Contains(cell.Key))
                .ToDictionary(cell => cell.Key, cell => cell.Value, StringComparer.OrdinalIgnoreCase)
        }).ToArray();
        return table with { Columns = retainedColumns, Rows = rows, RequestedMetricCodes = requestedMetricCodes };
    }
}
