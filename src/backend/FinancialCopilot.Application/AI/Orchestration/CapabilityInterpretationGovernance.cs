using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Application.AI.Orchestration;

public enum InterpretationConfidenceBand
{
    Low,
    Medium,
    High
}

public static class InterpretationConfidencePolicy
{
    public const decimal LowThreshold = 0.60m;
    public const decimal HighThreshold = 0.85m;

    public static InterpretationConfidenceBand Band(decimal confidence) =>
        confidence >= HighThreshold ? InterpretationConfidenceBand.High
        : confidence >= LowThreshold ? InterpretationConfidenceBand.Medium
        : InterpretationConfidenceBand.Low;

    public static bool IsAmbiguous(decimal confidence, decimal? runnerUp = null) =>
        confidence < LowThreshold || runnerUp is not null && confidence - runnerUp.Value < 0.10m;
}

public static class CapabilityRoutingPrecedence
{
    private static bool ContainsAny(string text, params string[] phrases) =>
        phrases.Any(phrase => text.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<CapabilityCandidate> Order(
        QueryInterpretation interpretation,
        IReadOnlyList<CapabilityCandidate> candidates)
    {
        var text = interpretation.NormalizedText;
        var hasThreshold = text.Contains("below", StringComparison.OrdinalIgnoreCase) ||
                           text.Contains("above", StringComparison.OrdinalIgnoreCase) ||
                           text.Contains("زیر", StringComparison.Ordinal) ||
                           text.Contains("بالای", StringComparison.Ordinal);
        hasThreshold = hasThreshold || ContainsAny(text,
            "under", "over", "less than", "greater than",
            "\u06a9\u0645\u062a\u0631 \u0627\u0632", "\u0628\u06cc\u0634\u062a\u0631 \u0627\u0632");
        var hasEntity = interpretation.EntityMentions.Count > 0;
        var hasMetric = interpretation.Metrics.Count > 0;
        var hasExactValueSearch = candidates.Any(candidate => candidate.CapabilityCode == "financial_statement_value_search");
        var hasTrend = text.Contains("trend", StringComparison.OrdinalIgnoreCase) ||
                       text.Contains("chart", StringComparison.OrdinalIgnoreCase) ||
                       text.Contains("روند", StringComparison.Ordinal) ||
                       text.Contains("چارت", StringComparison.Ordinal) ||
                       text.Contains("نمودار", StringComparison.Ordinal);
        var hasGauge = text.Contains("gauge", StringComparison.OrdinalIgnoreCase) ||
                       text.Contains("گیج", StringComparison.Ordinal);
        var hasPs = text.Contains("p/s", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("p s", StringComparison.OrdinalIgnoreCase);
        var hasAnalysis = text.Contains("analysis", StringComparison.OrdinalIgnoreCase) ||
                          text.Contains("analyze", StringComparison.OrdinalIgnoreCase) ||
                          text.Contains("تحلیل", StringComparison.Ordinal) ||
                          text.Contains("بررسی", StringComparison.Ordinal);
        var hasStatement = candidates.Any(candidate => candidate.CapabilityCode is "financial_statement_table" or "financial_statement_period_analysis");
        // Feature 154 (V2 only): the interpreter marks governed report tables with evidence; V1 never adds it.
        var isGovernedReportTable = interpretation.Evidence.Any(item =>
            item.Category == "financial_statement_table" &&
            item.Value is DeterministicCapabilityInterpreter.Feature154GovernedReportEvidence or
                DeterministicCapabilityInterpreter.Feature161GovernedReportEvidence);
        var isQuarterlyReportRequest = (FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(text) || isGovernedReportTable) &&
                                       candidates.Any(candidate => candidate.CapabilityCode == "financial_statement_table");
        var hasProduct = candidates.Any(candidate => candidate.CapabilityCode == "product_revenue_mix");
        // A governed revenue-mix phrase («کگل بیشتر از چه محصولی درآمد دارد؟») is not a metric threshold, and an
        // explicit product-sales comparison is not the revenue mix (Feature 129).
        var isProductRevenueComposition = hasProduct && interpretation.Evidence.Any(item =>
            item.Category == "product_revenue_mix" &&
            item.Value == DeterministicCapabilityInterpreter.ProductRevenueCompositionEvidence);
        var isMonthlyProductComparison = interpretation.Evidence.Any(item =>
            item.Category == "monthly_product_comparison" &&
            item.Value == DeterministicCapabilityInterpreter.MonthlyProductComparisonEvidence) &&
            candidates.Any(candidate => candidate.CapabilityCode == "monthly_product_comparison");
        hasThreshold = hasThreshold && !isProductRevenueComposition;
        var hasProductScope = interpretation.EntityMentions.Any(entity =>
            string.Equals(entity.EntityType, "product", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entity.Scope, "product", StringComparison.OrdinalIgnoreCase));
        var hasProductSalesValue = candidates.Any(candidate => candidate.CapabilityCode == "product_sales_value");
        var hasProductSalesTrend = candidates.Any(candidate => candidate.CapabilityCode == "product_sales_trend");
        var hasDisclosure = candidates.Any(candidate => candidate.CapabilityCode == "disclosure_listing");
        var hasRanking = candidates.Any(candidate => candidate.CapabilityCode == "monthly_sales_quality_ranking");
        var hasRelativeValuation = text.Contains("relative valuation", StringComparison.OrdinalIgnoreCase) ||
                                   text.Contains("ارزش گذاری نسبی", StringComparison.Ordinal) ||
                                   text.Contains("ارزش‌گذاری نسبی", StringComparison.Ordinal) ||
                                   text.Contains("مقایسه", StringComparison.Ordinal) &&
                                   (text.Contains("صنعت", StringComparison.Ordinal) || text.Contains("industry", StringComparison.OrdinalIgnoreCase));
        var relativeCandidate = candidates.FirstOrDefault(candidate => candidate.CapabilityCode is
            "symbol_vs_industry_relative_valuation" or "industry_relative_valuation_ranking" or
            "industry_relative_valuation_summary" or "symbol_pair_within_industry");

        var isSalesGrowthList = interpretation.Evidence.Any(item =>
            item.Category == "stock_screening" && item.Value == DeterministicCapabilityInterpreter.SalesGrowthListEvidence) &&
            candidates.Any(candidate => candidate.CapabilityCode == "stock_screening");
        var preferred = isSalesGrowthList ? "stock_screening"
            : hasThreshold && candidates.Any(candidate => candidate.CapabilityCode == "stock_screening") ? "stock_screening"
            : hasGauge && hasPs ? "ps_gauge_visualization"
            : isQuarterlyReportRequest ? "financial_statement_table"
            : hasStatement && hasAnalysis ? "financial_statement_period_analysis"
            : hasStatement ? "financial_statement_table"
            : isMonthlyProductComparison ? "monthly_product_comparison"
            : hasProductScope && hasProductSalesTrend ? "product_sales_trend"
            : hasProductScope && hasProductSalesValue ? "product_sales_value"
            : hasProduct ? "product_revenue_mix"
            : hasDisclosure ? "disclosure_listing"
            : hasRelativeValuation && relativeCandidate is not null ? relativeCandidate.CapabilityCode
            : hasRanking ? "monthly_sales_quality_ranking"
            : hasTrend && hasMetric && hasEntity ? "monthly_activity_trend"
            : hasAnalysis && hasEntity && !IsExplicitPointMetric(text) ? "comprehensive_analysis"
            : hasExactValueSearch ? "financial_statement_value_search"
            : hasMetric && hasEntity ? "symbol_metric_lookup"
            : null;

        if (preferred is null)
            return candidates;

        return candidates
            .OrderByDescending(candidate => candidate.CapabilityCode == preferred)
            .ThenByDescending(candidate => candidate.Confidence)
            .ThenBy(candidate => candidate.CapabilityCode, StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsExplicitPointMetric(string text) =>
        text.Contains("p/e", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("p/s", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("eps", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("چقدر", StringComparison.Ordinal) ||
        text.Contains("مقدار", StringComparison.Ordinal);
}

public sealed record QueryInterpretationProposal(
    IReadOnlyCollection<string> CapabilityCodes,
    IReadOnlyCollection<string> MissingSlots,
    string? Presentation,
    decimal Confidence,
    IReadOnlyCollection<string> Evidence,
    string? Intent = null,
    IReadOnlyCollection<SemanticEntityProposal>? Entities = null,
    IReadOnlyCollection<string>? MetricHints = null,
    string? Period = null,
    string? Comparison = null,
    int? PeriodCount = null,
    IReadOnlyCollection<string>? Operations = null,
    IReadOnlyCollection<string>? UnsupportedParts = null);

public sealed record SemanticEntityProposal(
    string Text,
    string? EntityType = null,
    string? Scope = null,
    decimal Confidence = 0m,
    // Feature 178 slice 2: the symbol the model reads a mistyped span as; used only under requirement 6.
    string? CorrectedText = null);

public interface IQueryInterpretationProposalProvider
{
    Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken);

    /// <summary>Feature 178 slice 2: the same call with the catalog facts of the message (requirement 3).</summary>
    Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        SymbolPromptFacts? facts,
        CancellationToken cancellationToken) =>
        ProposeAsync(originalText, tenantId, correlationId, cancellationToken);
}

public sealed class NoOpQueryInterpretationProposalProvider : IQueryInterpretationProposalProvider
{
    public Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken) => Task.FromResult<QueryInterpretationProposal?>(null);
}

public sealed class LlmQueryInterpretationProposalProvider(
    IAiModelExecutionService executionService,
    IConversationalCapabilityRegistry registry,
    SemanticRoutingOptions? routingOptions = null,
    QuestionUnderstandingOptions? understanding = null) : IQueryInterpretationProposalProvider
{
    public const string ContractNameV2 = "QueryInterpretationProposal_v2";
    public const string ContractNameV3 = "QueryInterpretationProposal_v3";

    private const string SchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["capabilityCodes", "missingSlots", "presentation", "confidence", "evidence", "intent", "entities", "metricHints", "period", "comparison", "periodCount", "operations", "unsupportedParts"],
          "properties": {
            "capabilityCodes": { "type": "array", "maxItems": 5, "items": { "type": "string", "maxLength": 128 } },
            "missingSlots": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 128 } },
            "presentation": { "type": ["string", "null"], "enum": ["Table", "Chart", "Gauge", "Summary", "List", null] },
            "confidence": { "type": "number", "minimum": 0, "maximum": 1 },
            "evidence": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 256 } },
            "intent": { "type": ["string", "null"], "maxLength": 128 },
            "entities": {
              "type": "array",
              "maxItems": 20,
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["text", "entityType", "scope", "confidence"],
                "properties": {
                  "text": { "type": "string", "maxLength": 200 },
                  "entityType": { "type": ["string", "null"], "maxLength": 64 },
                  "scope": { "type": ["string", "null"], "maxLength": 64 },
                  "confidence": { "type": "number", "minimum": 0, "maximum": 1 }
                }
              }
            },
            "metricHints": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 128 } },
            "period": { "type": ["string", "null"], "maxLength": 128 },
            "comparison": { "type": ["string", "null"], "maxLength": 128 },
            "periodCount": { "type": ["integer", "null"], "minimum": 1, "maximum": 120 },
            "operations": { "type": "array", "maxItems": 10, "items": { "type": "string", "maxLength": 64 } },
            "unsupportedParts": { "type": "array", "maxItems": 10, "items": { "type": "string", "maxLength": 128 } }
          }
        }
        """;

    private const string SchemaJsonV3 = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["capabilityCodes", "missingSlots", "presentation", "confidence", "evidence", "intent", "entities", "metricHints", "period", "comparison", "periodCount", "operations", "unsupportedParts"],
          "properties": {
            "capabilityCodes": { "type": "array", "maxItems": 5, "items": { "type": "string", "maxLength": 128 } },
            "missingSlots": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 128 } },
            "presentation": { "type": ["string", "null"], "enum": ["Table", "Chart", "Gauge", "Summary", "List", null] },
            "confidence": { "type": "number", "minimum": 0, "maximum": 1 },
            "evidence": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 256 } },
            "intent": { "type": ["string", "null"], "maxLength": 128 },
            "entities": {
              "type": "array",
              "maxItems": 20,
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["text", "entityType", "scope", "confidence", "correctedText"],
                "properties": {
                  "text": { "type": "string", "maxLength": 200 },
                  "entityType": { "type": ["string", "null"], "maxLength": 64 },
                  "scope": { "type": ["string", "null"], "maxLength": 64 },
                  "confidence": { "type": "number", "minimum": 0, "maximum": 1 },
                  "correctedText": { "type": ["string", "null"], "maxLength": 64 }
                }
              }
            },
            "metricHints": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 128 } },
            "period": { "type": ["string", "null"], "maxLength": 128 },
            "comparison": { "type": ["string", "null"], "maxLength": 128 },
            "periodCount": { "type": ["integer", "null"], "minimum": 1, "maximum": 120 },
            "operations": { "type": "array", "maxItems": 10, "items": { "type": "string", "maxLength": 64 } },
            "unsupportedParts": { "type": "array", "maxItems": 10, "items": { "type": "string", "maxLength": 128 } }
          }
        }
        """;

    private static readonly string[] RequiredFields =
        ["capabilityCodes", "missingSlots", "presentation", "confidence", "evidence", "intent", "entities", "metricHints", "period", "comparison", "periodCount", "operations", "unsupportedParts"];

    private static readonly AiStructuredOutputContract Contract = new(ContractNameV2, RequiredFields, SchemaJson);

    private static readonly AiStructuredOutputContract ContractV3 = new(ContractNameV3, RequiredFields, SchemaJsonV3);

    private bool PromptV3 => understanding?.PromptV3Enabled ?? false;

    public Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken) =>
        ProposeAsync(originalText, tenantId, correlationId, null, cancellationToken);

    public async Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        SymbolPromptFacts? facts,
        CancellationToken cancellationToken)
    {
        var selection = new AiModelSelectionRequest(
            tenantId,
            AiWorkloadKind.ScannerParsing,
            AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput,
            correlationId);
        var request = new AiModelRequest(
            correlationId,
            tenantId,
            AiWorkloadKind.ScannerParsing,
            [
                new AiConversationMessage(
                    AiMessageRole.System,
                    PromptV3 ? SystemPromptV3(registry) : SystemPromptV2(registry)),
                new AiConversationMessage(AiMessageRole.User, UserMessage(originalText, PromptV3 ? facts : null))
            ],
            StructuredOutput: PromptV3 ? ContractV3 : Contract,
            MaxOutputTokens: Math.Max(32, routingOptions?.SemanticInterpretationMaxOutputTokens ?? SemanticRoutingOptions.DefaultInterpretationMaxOutputTokens),
            ReasoningEffort: routingOptions is null
                ? SemanticRoutingOptions.DefaultInterpretationReasoningEffort
                : string.IsNullOrWhiteSpace(routingOptions.SemanticInterpretationReasoningEffort) ? null : routingOptions.SemanticInterpretationReasoningEffort);

        var result = await executionService.ExecuteAsync(selection, request, cancellationToken);
        return Parse(result.StructuredJson);
    }

    /// <summary>The prompt before Feature 178 slice 2 (kept for the <c>PromptV3Enabled</c> switch).</summary>
    public static string SystemPromptV2(IConversationalCapabilityRegistry registry) =>
        $"Return exactly one JSON object and no prose, markdown, explanation, or reasoning. The top-level fields must be exactly capabilityCodes, missingSlots, presentation, confidence, evidence, intent, entities, metricHints, period, comparison, periodCount, operations, and unsupportedParts. Choose one primary capability; represent additional work on the same data domain in operations. Use null for absent scalar fields and an empty array for absent collections. presentation must be one of Table, Chart, Gauge, Summary, or List. period is a canonical period kind such as LastAvailableMonths, LatestAvailable, or an explicitly requested fiscal period; periodCount is the requested number of periods. operations must preserve each requested operation such as TimeSeries, Chart, and MonthOverMonthGrowth. Put requested work unsupported by the chosen capability in unsupportedParts. entities must contain objects with text, entityType, scope, and confidence; return every company/symbol and product mention as separate entity spans. Allowed capability codes: {string.Join(", ", registry.GetEnabled().Select(item => item.Code).OrderBy(item => item, StringComparer.Ordinal))}. Capability codes must come from this governed catalog; never return routes, SQL, formulas, canonical IDs, metric definitions, tool names, or executable arguments. Entities are mentions only. Metric hints are non-authoritative aliases and must never be treated as canonical MetricCode values.";

    /// <summary>
    /// Feature 178 slice 2 (requirements 1, 4, 5): the v2 rules plus each capability's Persian name and examples,
    /// the request-word rule and <c>correctedText</c>. Built from the registry, identical on every call.
    /// </summary>
    public static string SystemPromptV3(IConversationalCapabilityRegistry registry) =>
        SystemPromptV2(registry).Replace(
            "entities must contain objects with text, entityType, scope, and confidence;",
            "entities must contain objects with text, entityType, scope, confidence, and correctedText;",
            StringComparison.Ordinal) +
        " Entity text must be copied verbatim from the message. correctedText is null unless the symbol facts call the span mistyped and list close symbols; then it may be one of those symbols, never another." +
        " Request and politeness words («رو میخوام», «میشه بگی», «ممنون میشم», «لطفا») are never entities." +
        " Choose the capability whose examples are closest to the user's meaning, even when the wording differs.\n" +
        CapabilityPromptSection.Build(registry);

    private static string UserMessage(string originalText, SymbolPromptFacts? facts) =>
        facts is null || facts.IsEmpty ? originalText : originalText + "\n\n" + facts.ToPromptSection();

    private QueryInterpretationProposal? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new AiModelProviderException(AiExecutionStatus.InvalidStructuredOutput, "empty_query_frame", "Empty query interpretation proposal.");

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var codes = ReadStrings(root, "capabilityCodes");
            if (codes.Any(code => registry.Find(code) is null))
                throw new InvalidOperationException("The model proposed an unregistered capability.");

            var confidence = root.TryGetProperty("confidence", out var confidenceProperty) &&
                             confidenceProperty.TryGetDecimal(out var parsedConfidence)
                ? parsedConfidence
                : 0m;
            if (confidence is < 0 or > 1)
                throw new InvalidOperationException("The model proposed an invalid confidence value.");

            var presentation = root.TryGetProperty("presentation", out var presentationProperty) &&
                               presentationProperty.ValueKind == JsonValueKind.String
                ? presentationProperty.GetString()
                : null;
            if (presentation is not null && !Enum.TryParse<PresentationKind>(presentation, true, out _))
                throw new InvalidOperationException("The model proposed an invalid presentation.");

            return new QueryInterpretationProposal(
                codes.Take(10).ToArray(),
                ReadStrings(root, "missingSlots").Take(20).ToArray(),
                presentation,
                confidence,
                ReadStrings(root, "evidence").Take(20).ToArray(),
                root.TryGetProperty("intent", out var intentProperty) && intentProperty.ValueKind == JsonValueKind.String
                    ? intentProperty.GetString()
                    : null,
                ReadEntities(root).Take(20).ToArray(),
                ReadStrings(root, "metricHints").Take(20).ToArray(),
                root.TryGetProperty("period", out var periodProperty) && periodProperty.ValueKind == JsonValueKind.String
                    ? periodProperty.GetString()
                    : null,
                root.TryGetProperty("comparison", out var comparisonProperty) && comparisonProperty.ValueKind == JsonValueKind.String
                    ? comparisonProperty.GetString()
                    : null,
                root.TryGetProperty("periodCount", out var countProperty) &&
                countProperty.ValueKind == JsonValueKind.Number && countProperty.TryGetInt32(out var count) ? count : null,
                ReadStrings(root, "operations").Take(10).ToArray(),
                ReadStrings(root, "unsupportedParts").Take(10).ToArray());
        }
        catch (AiModelProviderException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.InvalidStructuredOutput,
                "invalid_query_frame",
                "The query interpretation proposal failed schema validation.",
                exception);
        }
    }

    private static IReadOnlyCollection<string> ReadStrings(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.Array
            ? property.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToArray()
            : [];

    private static IReadOnlyCollection<SemanticEntityProposal> ReadEntities(JsonElement root) =>
        root.TryGetProperty("entities", out var property) && property.ValueKind == JsonValueKind.Array
            ? property.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object &&
                    item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                .Select(item => new SemanticEntityProposal(
                    item.GetProperty("text").GetString()!,
                    item.TryGetProperty("entityType", out var entityType) && entityType.ValueKind == JsonValueKind.String ? entityType.GetString() : null,
                    item.TryGetProperty("scope", out var scope) && scope.ValueKind == JsonValueKind.String ? scope.GetString() : null,
                    item.TryGetProperty("confidence", out var confidence) && confidence.TryGetDecimal(out var parsed) ? parsed : 0m,
                    item.TryGetProperty("correctedText", out var corrected) && corrected.ValueKind == JsonValueKind.String ? corrected.GetString() : null))
                .Where(item => !string.IsNullOrWhiteSpace(item.Text) && item.Confidence is >= 0 and <= 1)
                .ToArray()
            : [];
}

public sealed record HybridInterpretationResult(
    QueryInterpretation Interpretation,
    DialogueOutcomeResult? FailureOutcome,
    bool ModelProposalUsed,
    string SemanticStatus = "Completed",
    string? LegacyCapability = null,
    decimal? LegacyConfidence = null,
    string? ProviderFailureCode = null);

public sealed class HybridCapabilityInterpreter(
    ICapabilityInterpreter deterministicInterpreter,
    IConversationalCapabilityRegistry registry,
    QueryInterpretationValidator validator,
    IQueryInterpretationProposalProvider proposalProvider,
    ISemanticRoutingLatencySink? latencySink = null,
    SemanticRoutingOptions? routingOptions = null,
    Feature154RoutingScope? feature154 = null,
    Feature161CashFlowRoutingScope? feature161 = null)
{
    private readonly Feature154RoutingScope _scope = feature154 ?? Feature154RoutingScope.V2;
    private bool _feature154 => _scope.IsActive;
    private readonly Feature161CashFlowRoutingScope _cashFlowScope = feature161 ?? new(false, Feature154RoutingScope.V2);
    private bool _feature161 => _cashFlowScope.IsActive;

    /// <param name="grounding">Feature 178: the company mentions the symbol catalog found in the message.</param>
    /// <param name="facts">Feature 178 slice 2: the catalog facts given to the model (requirement 3).</param>
    public async Task<HybridInterpretationResult> InterpretAsync(
        string message,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken,
        SymbolGrounding? grounding = null,
        SymbolPromptFacts? facts = null)
    {
        var totalStart = Stopwatch.GetTimestamp();
        // Governed report tables are recognized deterministically so both V2 paths produce identical results
        // (Feature 144; Feature 154 balance-sheet reports in V2 only).
        if (_feature154
                ? FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(message) ||
                  FinancialStatementTableIntentRules.LooksLikeBalanceSheetReportQuery(message) ||
                  _feature161 && FinancialStatementTableIntentRules.LooksLikeCashFlowReportQuery(message)
                : FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(message))
        {
            var tableInterpretation = deterministicInterpreter.Interpret(message, grounding);
            latencySink?.Record(new SemanticRoutingLatencySample(
                correlationId,
                LegacyInterpretationMs: Stopwatch.GetElapsedTime(totalStart).TotalMilliseconds,
                RoutingMs: Stopwatch.GetElapsedTime(totalStart).TotalMilliseconds));
            return new HybridInterpretationResult(
                tableInterpretation, null, false, "Completed",
                tableInterpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                tableInterpretation.CapabilityCandidates.FirstOrDefault()?.Confidence);
        }
        double? deterministicMs = null;
        double? semanticModelMs = null;
        double? arbitrationMs = null;
        var timedOut = false;
        var providerError = false;
        var invalidStructuredOutput = false;
        string? providerFailureCode = null;
        var deterministicStart = Stopwatch.GetTimestamp();
        var deterministicTask = Task.Run(() => deterministicInterpreter.Interpret(message, grounding), CancellationToken.None);
        var modelStart = Stopwatch.GetTimestamp();
        var proposalTask = ProposeWithTimeoutAsync(message, tenantId, correlationId, facts, cancellationToken);
        QueryInterpretation deterministic;

        try
        {
            var proposal = await proposalTask;
            deterministic = await deterministicTask;
            deterministicMs = Stopwatch.GetElapsedTime(deterministicStart).TotalMilliseconds;
            semanticModelMs = Stopwatch.GetElapsedTime(modelStart).TotalMilliseconds;
            if (proposal is null)
                return new HybridInterpretationResult(
                    deterministic, null, false, "Unavailable",
                    deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);

            if (proposal.CapabilityCodes.Count > 1)
                return new HybridInterpretationResult(
                    deterministic, null, false, "InvalidStructuredOutput",
                    deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);

            var proposedCandidates = proposal.CapabilityCodes
                .Select(code => registry.Find(code))
                .Where(definition => definition?.Enabled == true)
                .Cast<CapabilityDefinition>()
                .Select(definition => new CapabilityCandidate(
                    definition.Code,
                    registry.Version,
                    proposal.Confidence,
                    proposal.Evidence.Select(value => new InterpretationEvidence(
                        "model-proposed",
                        value,
                        QueryValueProvenance.ModelProposed)).ToArray()))
                .ToArray();
            if (proposedCandidates.Length == 0 && proposal.CapabilityCodes.Any(code => registry.Find(code) is null))
                return new HybridInterpretationResult(
                    deterministic, null, false, "InvalidStructuredOutput",
                    deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);
            if (proposedCandidates.Length == 0)
                return new HybridInterpretationResult(
                    deterministic with { CapabilityCandidates = [] }, null, true, "Unsupported",
                    deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);

            var modelEvidence = proposal.Evidence
                .Select(value => new InterpretationEvidence("model-proposed", value, QueryValueProvenance.ModelProposed))
                .ToArray();
            var modelEntities = (proposal.Entities ?? [])
                .Select(entity => new EntityMention(
                    entity.Text,
                    message.IndexOf(entity.Text, StringComparison.Ordinal),
                    entity.Text.Length,
                    QueryValueProvenance.ModelProposed,
                    entity.EntityType,
                    entity.Scope))
                .Where(entity => entity.Start >= 0)
                .Take(20)
                .ToArray();
            // Feature 178: what the symbol catalog knows outranks how the model typed a span.
            var proposedEntities = modelEntities;
            modelEntities = SymbolGroundingArbitration.ApplyCatalogFacts(modelEntities, grounding);
            if (SymbolGroundingArbitration.ProductSpanWasACompany(proposedCandidates, proposedEntities, modelEntities, grounding, registry))
                return new HybridInterpretationResult(
                    deterministic with
                    {
                        Evidence = deterministic.Evidence
                            .Append(new InterpretationEvidence(
                                SymbolGroundingArbitration.VetoEvidenceCategory,
                                proposedCandidates[0].CapabilityCode,
                                QueryValueProvenance.PolicyDefaulted))
                            .ToArray()
                    },
                    null, false, SymbolGroundingArbitration.VetoStatus,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                    deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);
            var semantic = deterministic with
            {
                CapabilityCandidates = proposedCandidates,
                EntityMentions = modelEntities,
                MissingSlots = proposal.MissingSlots.ToArray(),
                Presentation = proposal.Presentation is null ? null :
                    new PresentationPreference(Enum.Parse<PresentationKind>(proposal.Presentation, true), QueryValueProvenance.ModelProposed),
                Period = proposal.Period is null ? null : new PeriodSelection(proposal.Period, QueryValueProvenance.ModelProposed, proposal.PeriodCount),
                Comparison = proposal.Comparison is null ? null : new ComparisonSelection(proposal.Comparison, QueryValueProvenance.ModelProposed),
                UnsupportedParts = proposal.UnsupportedParts?.ToArray() ?? [],
                RequestedOperations = proposal.Operations?.ToArray() ?? [],
                Confidence = proposal.Confidence,
                ConfidenceBand = InterpretationConfidencePolicy.Band(proposal.Confidence),
                // Feature 178 slice 2: what the model's corrected symbols may do comes first, so it is never cut off.
                Evidence = SymbolGroundingArbitration.ModelCorrectionEvidence(proposal.Entities, facts)
                    .Concat(modelEvidence).Take(40).ToArray()
            };
            var arbitrationStart = Stopwatch.GetTimestamp();
            var arbitration = SemanticArbitrator.Arbitrate(deterministic, semantic, registry);
            arbitrationMs = Stopwatch.GetElapsedTime(arbitrationStart).TotalMilliseconds;
            var merged = semantic with
            {
                CapabilityCandidates = arbitration.Candidates,
                Evidence = semantic.Evidence.Concat(arbitration.Vetoes.Select(value =>
                    new InterpretationEvidence("arbitration-veto", value, QueryValueProvenance.PolicyDefaulted))
                    .Take(40).ToArray()).ToArray(),
                Confidence = semantic.Confidence,
                ConfidenceBand = semantic.ConfidenceBand
            };
            validator.Validate(merged);
            return new HybridInterpretationResult(
                merged, null, true,
                proposal.Confidence < InterpretationConfidencePolicy.LowThreshold ? "LowConfidence" : "Completed",
                deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);
        }
        catch (AiModelProviderException exception)
        {
            deterministic = await deterministicTask;
            deterministicMs = Stopwatch.GetElapsedTime(deterministicStart).TotalMilliseconds;
            semanticModelMs = Stopwatch.GetElapsedTime(modelStart).TotalMilliseconds;
            timedOut = exception.Status == AiExecutionStatus.TimedOut;
            providerError = !timedOut;
            invalidStructuredOutput = exception.Status == AiExecutionStatus.InvalidStructuredOutput;
            providerFailureCode = exception.Code;
            return new HybridInterpretationResult(
                deterministic,
                AiDialogueOutcomePolicy.FromException(message, exception),
                false,
                SemanticStatus(exception.Status),
                deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence,
                exception.Code);
        }
        catch (OperationCanceledException exception)
        {
            deterministic = await deterministicTask;
            deterministicMs = Stopwatch.GetElapsedTime(deterministicStart).TotalMilliseconds;
            semanticModelMs = Stopwatch.GetElapsedTime(modelStart).TotalMilliseconds;
            timedOut = true;
            return new HybridInterpretationResult(
                deterministic,
                AiDialogueOutcomePolicy.FromException(message, exception),
                false,
                "Timeout",
                deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);
        }
        catch (TimeoutException exception)
        {
            deterministic = await deterministicTask;
            deterministicMs = Stopwatch.GetElapsedTime(deterministicStart).TotalMilliseconds;
            semanticModelMs = Stopwatch.GetElapsedTime(modelStart).TotalMilliseconds;
            timedOut = true;
            return new HybridInterpretationResult(
                deterministic,
                AiDialogueOutcomePolicy.FromException(message, exception),
                false,
                "Timeout",
                deterministic.CapabilityCandidates.FirstOrDefault()?.CapabilityCode,
                deterministic.CapabilityCandidates.FirstOrDefault()?.Confidence);
        }
        finally
        {
            latencySink?.Record(new SemanticRoutingLatencySample(
                correlationId,
                LegacyInterpretationMs: deterministicMs,
                SemanticModelMs: semanticModelMs,
                ArbitrationMs: arbitrationMs,
                RoutingMs: Stopwatch.GetElapsedTime(totalStart).TotalMilliseconds,
                SemanticTimedOut: timedOut,
                ProviderError: providerError,
                InvalidStructuredOutput: invalidStructuredOutput,
                ProviderFailureCode: providerFailureCode));
        }
    }

    private async Task<QueryInterpretationProposal?> ProposeWithTimeoutAsync(
        string message,
        Guid tenantId,
        string correlationId,
        SymbolPromptFacts? facts,
        CancellationToken cancellationToken)
    {
        var timeoutMs = Math.Max(1, routingOptions?.SemanticInterpretationTimeoutMilliseconds ?? 5000);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        try
        {
            return await proposalProvider.ProposeAsync(message, tenantId, correlationId, facts, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.TimedOut,
                "semantic_interpretation_timeout",
                $"Semantic interpretation exceeded the configured timeout of {timeoutMs} ms.");
        }
    }

    private static string SemanticStatus(AiExecutionStatus status) => status switch
    {
        AiExecutionStatus.InvalidStructuredOutput => "InvalidStructuredOutput",
        AiExecutionStatus.TimedOut => "Timeout",
        _ => "ProviderError"
    };
}

/// <summary>
/// Feature 178 (requirement 8): the model proposes spans, the symbol catalog knows which words are companies.
/// </summary>
public static class SymbolGroundingArbitration
{
    public const string VetoEvidenceCategory = "grounding-veto";
    public const string VetoStatus = "GroundingVeto";

    /// <summary>
    /// A model span that is exactly a catalog company becomes a company mention. A catalog company the model
    /// left out of its spans is added, and so is a word that looks like a mistyped symbol when the message names
    /// no known company: the resolver then sees every company the message can mean.
    /// </summary>
    public static EntityMention[] ApplyCatalogFacts(EntityMention[] modelEntities, SymbolGrounding? grounding)
    {
        if (grounding is null || grounding.Mentions.Count == 0)
            return modelEntities;
        var known = grounding.Mentions
            .Where(mention => mention.Exact)
            .Select(mention => SymbolCatalogSnapshot.NormalizeIdentity(mention.Text))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retyped = modelEntities
            .Select(entity => known.Contains(SymbolCatalogSnapshot.NormalizeIdentity(entity.Text))
                ? entity with { EntityType = "company", Scope = null }
                : entity)
            .ToList();
        var present = retyped
            .Select(entity => SymbolCatalogSnapshot.NormalizeIdentity(entity.Text))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        retyped.AddRange(grounding.Mentions
            .Where(mention => mention.Exact || !grounding.HasExactCompany)
            .Where(mention => !present.Contains(SymbolCatalogSnapshot.NormalizeIdentity(mention.Text)))
            .Select(mention => new EntityMention(
                mention.Text, mention.Start, mention.Length, QueryValueProvenance.UserExplicit, "company")));
        return retyped.Take(20).ToArray();
    }

    /// <summary>
    /// True when the model chose a capability that needs a product, typed a span as the product, and that span is
    /// a catalog company, so no product span is left once companies are typed as companies: what it took for the
    /// product was the company. A proposal that names no product at all is not vetoed; the missing product is
    /// asked for as before.
    /// </summary>
    public static bool ProductSpanWasACompany(
        IReadOnlyList<CapabilityCandidate> proposedCandidates,
        IReadOnlyList<EntityMention> proposedEntities,
        IReadOnlyList<EntityMention> groundedEntities,
        SymbolGrounding? grounding,
        IConversationalCapabilityRegistry registry) =>
        grounding is { HasExactCompany: true } &&
        proposedCandidates.Count > 0 &&
        registry.Find(proposedCandidates[0].CapabilityCode) is { } definition &&
        definition.RequiredSlots.Any(slot => slot.Name == "product") &&
        proposedEntities.Any(IsProduct) &&
        !groundedEntities.Any(IsProduct);

    public const string ModelCorrectionEvidenceCategory = "model-correction";
    public const string IgnoredModelCorrectionEvidenceCategory = "model-correction-ignored";

    /// <summary>
    /// Feature 178 slice 2 (requirement 6): a corrected symbol from the model counts only when it is one of the
    /// catalog candidates of a span the slice 1 policy would correct or ask about. When the policy accepts that same
    /// symbol nothing changes; when it asks, the symbol is preferred among the buttons
    /// (<c>model-correction</c>, value <c>word=&gt;symbol</c>). It never corrects on its own (OQ-314).
    /// </summary>
    public static IEnumerable<InterpretationEvidence> ModelCorrectionEvidence(
        IEnumerable<SemanticEntityProposal>? entities,
        SymbolPromptFacts? facts)
    {
        foreach (var entity in entities ?? [])
        {
            if (string.IsNullOrWhiteSpace(entity.CorrectedText))
                continue;
            var corrected = SymbolCatalogSnapshot.NormalizeIdentity(entity.CorrectedText);
            var typo = facts?.FindTypo(entity.Text);
            var reason = facts is null ? "no_facts"
                : !facts.AllowModelCorrection ? "switched_off"
                : typo is null ? "span_not_a_typo"
                : typo.Candidates.All(item => SymbolCatalogSnapshot.NormalizeIdentity(item.Symbol) != corrected) ? "not_a_candidate"
                : null;
            if (reason is not null)
            {
                yield return new InterpretationEvidence(
                    IgnoredModelCorrectionEvidenceCategory, $"{entity.Text}=>{entity.CorrectedText}:{reason}", QueryValueProvenance.ModelProposed);
                continue;
            }

            if (typo!.Decision == SymbolCorrectionDecision.Ask)
                yield return new InterpretationEvidence(
                    ModelCorrectionEvidenceCategory, $"{typo.Word}=>{corrected}", QueryValueProvenance.ModelProposed);
        }
    }

    /// <summary>The symbol the model preferred for an ambiguous typed word, from <see cref="ModelCorrectionEvidence"/>.</summary>
    public static string? PreferredSymbol(QueryInterpretation interpretation, string? typedMention)
    {
        var typed = SymbolCatalogSnapshot.NormalizeIdentity(typedMention);
        return interpretation.Evidence
            .Where(item => item.Category == ModelCorrectionEvidenceCategory)
            .Select(item => item.Value.Split("=>", 2))
            .Where(parts => parts.Length == 2 && (typed.Length == 0 || SymbolCatalogSnapshot.NormalizeIdentity(parts[0]) == typed))
            .Select(parts => parts[1])
            .FirstOrDefault();
    }

    private static bool IsProduct(EntityMention entity) =>
        string.Equals(entity.EntityType, "product", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(entity.Scope, "product", StringComparison.OrdinalIgnoreCase);
}

public sealed record SemanticArbitrationResult(
    IReadOnlyList<CapabilityCandidate> Candidates,
    IReadOnlyCollection<string> Vetoes,
    bool ModelConfidenceUsed,
    string PolicyVersion = SemanticArbitrationPolicy.Version);

public static class SemanticArbitrationPolicy
{
    public const string Version = "feature-128-arbitration-v1";
}

public static class SemanticArbitrationReasonCodes
{
    public const string ProductScopeVeto = "resolved_product_scope_vetoed_company_wide_product_revenue_mix";
    public const string ProductCapabilityWithoutExplicitProductScope = "product_capability_without_explicit_product_scope";
    public const string DeterministicCandidatePreferred = "deterministic_candidate_preferred_over_model_confidence";
}

public static class SemanticArbitrator
{
    public static SemanticArbitrationResult Arbitrate(
        QueryInterpretation deterministic,
        QueryInterpretation semantic,
        IConversationalCapabilityRegistry registry)
    {
        var vetoes = new List<string>();
        var semanticCandidates = semantic.CapabilityCandidates
            .Where(candidate => registry.Find(candidate.CapabilityCode) is { Enabled: true })
            .ToArray();
        if (semanticCandidates.Length == 0)
            vetoes.Add("llm_capability_unavailable_or_disabled");
        return new(semanticCandidates, vetoes, semanticCandidates.Length > 0);
    }
}

public sealed record CapabilityPromptProjection(
    string Code,
    int Version,
    string OutputType,
    IReadOnlyCollection<string> RequiredSlots,
    IReadOnlyCollection<string> OptionalSlots,
    IReadOnlyCollection<string> Aliases,
    IReadOnlyCollection<string> Examples);

public sealed record CapabilityMetadataProjection(
    string Code,
    int Version,
    string OutputType,
    IReadOnlyCollection<string> Aliases,
    IReadOnlyCollection<string> Examples,
    bool IncludeInGuidance);

public sealed class CapabilityRegistryProjection(IConversationalCapabilityRegistry registry)
{
    public IReadOnlyCollection<CapabilityPromptProjection> BuildPromptProjection(int maxItems = 20) =>
        registry.GetEnabled().Take(maxItems).Select(definition => new CapabilityPromptProjection(
            definition.Code,
            definition.Version,
            definition.OutputType,
            definition.RequiredSlots.Select(slot => slot.Name).ToArray(),
            definition.OptionalSlots.Select(slot => slot.Name).ToArray(),
            definition.Aliases.Select(alias => alias.Value).Take(6).ToArray(),
            definition.Examples.Select(example => example.Text).Take(4).ToArray())).ToArray();

    public IReadOnlyCollection<CapabilityMetadataProjection> BuildMetadataProjection(int maxItems = 20) =>
        registry.GetEnabled().Take(maxItems).Select(definition => new CapabilityMetadataProjection(
            definition.Code,
            definition.Version,
            definition.OutputType,
            definition.Aliases.Select(alias => alias.Value).Take(6).ToArray(),
            definition.Examples.Select(example => example.Text).Take(4).ToArray(),
            definition.SuggestionPolicy.IncludeInGuidance)).ToArray();

    public string BuildBoundedPrompt(int maxCharacters = 6000)
    {
        var builder = new StringBuilder("Enabled capabilities:\n");
        foreach (var item in BuildPromptProjection())
        {
            var line = $"- {item.Code}: output={item.OutputType}; required={string.Join(',', item.RequiredSlots)}; examples={string.Join(" | ", item.Examples)}\n";
            if (builder.Length + line.Length > maxCharacters)
                break;
            builder.Append(line);
        }
        return builder.ToString();
    }
}

public sealed record QueryInterpretationTelemetry(
    int RegistryVersion,
    int CandidateCount,
    string? WinningCapability,
    decimal WinningConfidence,
    InterpretationConfidenceBand ConfidenceBand,
    IReadOnlyCollection<string> EvidenceCategories,
    TimeSpan Duration,
    DialogueOutcome? Outcome = null,
    bool ValidationFailed = false);

public interface IQueryInterpretationTelemetrySink
{
    void Record(QueryInterpretationTelemetry telemetry);
}

public sealed class ActivityQueryInterpretationTelemetrySink : IQueryInterpretationTelemetrySink
{
    public void Record(QueryInterpretationTelemetry telemetry)
    {
        Activity.Current?.SetTag("query.registry_version", telemetry.RegistryVersion);
        Activity.Current?.SetTag("query.candidate_count", telemetry.CandidateCount);
        Activity.Current?.SetTag("query.winning_capability", telemetry.WinningCapability);
        Activity.Current?.SetTag("query.winning_confidence_band", telemetry.ConfidenceBand.ToString());
        Activity.Current?.SetTag("query.evidence_categories", string.Join(',', telemetry.EvidenceCategories.Take(10)));
        Activity.Current?.SetTag("query.interpretation_duration_ms", telemetry.Duration.TotalMilliseconds);
        Activity.Current?.SetTag("query.validation_failed", telemetry.ValidationFailed);
        if (telemetry.Outcome is not null)
            Activity.Current?.SetTag("workflow.outcome", telemetry.Outcome.ToString());
    }
}
