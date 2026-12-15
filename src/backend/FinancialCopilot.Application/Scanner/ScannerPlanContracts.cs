using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Application.Scanner;

public enum FilterOrigin
{
    Explicit,        // condition was directly stated by the user
    InferredDefault, // condition was added by documented parser default policy
    Clarified        // condition was originally ambiguous, resolved through clarification
}

public enum ConditionOperator
{
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Equal,
    NotEqual
}

// A single resolved and validated screening condition.
// MetricReference carries the canonical MetricCode, version, and policy evidence
// so Story 009 (explainability) can state exactly which financial definition was used.
public sealed record ScannerCondition(
    ScannerMetricReference MetricReference,
    ConditionOperator Operator,
    decimal Threshold,
    FilterOrigin Origin,
    string? OriginReason = null);

// Feature 204 phase 3: a Market Filter Expression condition. Stored as the parser's canonical text plus the grammar
// version (FilterLanguage.Version), never as the user's words. Universe is a MarketUniversePolicy code; AsOf null means
// the latest day with stored end-of-day data. Combined with the other conditions by AND.
public sealed record ScannerExpressionCondition(
    string Expression,
    string LanguageVersion,
    string Universe,
    DateOnly? AsOf,
    PriceAdjustmentBasis PriceBasis,
    FilterOrigin Origin,
    string? OriginReason = null);

// Feature 199 F2: a stored technical event condition (an MA crossing: price × SMA/EMA, golden/death cross) that
// occurred within the last WithinBars market dates of its timeframe. SignalType is a MaCrossovers.StandardPairs code.
// Read from TechnicalSignals (close basis); failed crossings never match. Combined with the other conditions by AND.
public sealed record ScannerSignalCondition(
    string SignalType,
    CrossDirection Direction,
    TechnicalTimeframe Timeframe,
    int WithinBars,
    bool ConfirmedOnly,
    FilterOrigin Origin,
    string? OriginReason = null);

public sealed record ScannerColumnRequest(
    string Identifier,
    bool IsUserRequested);

// A metric term the LLM proposed but the backend could not uniquely resolve.
// Populated when ClarificationRequired is true.
public sealed record ScannerClarificationItem(
    string UserTerminology,
    string Reason,
    IReadOnlyCollection<string> Candidates);

// Fully validated scanner query plan. Contains canonical MetricCode values,
// resolved definition/version references, and policy context.
// No SQL, no raw user expressions, no vendor-specific artifacts.
public sealed record ScannerQueryPlan(
    Guid PlanId,
    string OriginalUserQuery,
    string Language,
    IReadOnlyCollection<ScannerCondition> Conditions,
    IReadOnlyCollection<ScannerColumnRequest> RequestedColumns,
    bool ClarificationRequired,
    string? ClarificationMessage,
    IReadOnlyCollection<ScannerClarificationItem> ClarificationItems,
    IReadOnlyCollection<string> ColumnOverflowWarnings,
    DateTimeOffset ParsedAt,
    string PolicyVersion,
    SalesGrowthScannerPlan? SalesGrowth = null,
    IReadOnlyCollection<ScannerExpressionCondition>? ExpressionConditions = null,
    IReadOnlyCollection<ScannerSignalCondition>? SignalConditions = null)
{
    public const int MaxDisplayColumns = 10;
}

public sealed record ScannerParseRequest(
    string UserQuery,
    string Language,
    string CorrelationId,
    Guid TenantId,
    DateOnly AsOf);

public sealed record ScannerParseResult(
    ScannerQueryPlan Plan,
    bool Succeeded,
    string? FailureReason = null);

// Raw JSON structure returned by the LLM before backend validation.
// Not exposed outside the parser layer.
public sealed record LlmConditionCandidate(
    string UserTerminology,
    string Language,
    string Operator,
    decimal Threshold,
    string? PeriodHint,
    string? GrowthComparison,
    bool InferredDefault,
    string? InferredReason = null);

public sealed record LlmScannerParseOutput(
    string DetectedLanguage,
    IReadOnlyCollection<LlmConditionCandidate> Conditions,
    IReadOnlyCollection<string> RequestedColumns,
    bool ClarificationRequired,
    string? ClarificationMessage,
    LlmMarketExpressionCandidate? MarketExpression = null);

// Feature 204 phase 4: the model's proposed Market Filter Expression, as written, before validation.
public sealed record LlmMarketExpressionCandidate(
    string? Expression,
    string? Universe,
    string? AsOf,
    string? PriceBasis);

public interface IScannerQueryParser
{
    Task<ScannerParseResult> ParseAsync(
        ScannerParseRequest request,
        CancellationToken cancellationToken);
}

public interface IScannerQueryPlanValidator
{
    // Validates a plan produced by the LLM parser. Returns a validation failure
    // message if the plan is invalid, or null if it is valid.
    string? Validate(ScannerQueryPlan plan);
}
