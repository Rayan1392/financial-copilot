using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.ValueObjects;

namespace FinancialCopilot.Application.Scanner;

public enum ScannerColumnType
{
    Symbol,
    CompanyName,
    LatestPrice,
    DailyChangePercent,
    MarketCap,
    Metric
}

public enum CellFreshnessStatus
{
    Live,
    PreviousTradingDay,
    Persisted,
    Missing
}

public sealed record ScannerTableColumn(
    string Identifier,
    string DisplayName,
    ScannerColumnType ColumnType,
    string? MetricCode = null);

public sealed record ScannerTableCell(
    decimal? Value,
    string? FormattedValue,
    CellFreshnessStatus FreshnessStatus,
    DateTimeOffset? SourceTimestamp,
    DateOnly? TradingDate = null,
    string? TradingDatePersian = null,
    string? SourceLabel = null);

public sealed record ScannerTableRow(
    string SymbolCode,
    string? CompanyName,
    IReadOnlyDictionary<string, ScannerTableCell> Cells,
    double Score,
    IReadOnlyCollection<string> MatchedConditionMetrics,
    /// <summary>
    /// Physical source that owns this symbol's company row (e.g. <c>NoavaranArchiveSql</c>). Optional;
    /// surfaced so explainable answers can cite archive provenance for historical rows (spec 052 AC #10).
    /// </summary>
    string? SourceProvider = null,
    string? ExternalCompanyId = null,
    SalesGrowthRowMetadata? SalesGrowthMetadata = null,
    /// <summary>Feature 204 phase 3 / F199 F3: explain-why of each expression condition; null when the plan has none.</summary>
    IReadOnlyList<ScannerExpressionExplanation>? ExpressionExplanations = null,
    /// <summary>F199 F2: one Persian line per crossing condition (which crossing, when, confirmed or not); null when none.</summary>
    IReadOnlyList<string>? SignalExplanations = null);

public sealed record SalesGrowthRowMetadata(
    DateOnly CurrentPeriod,
    DateOnly? BaselinePeriod,
    IReadOnlyCollection<DateOnly> BaselineWindow,
    string Unit,
    string Scale,
    IReadOnlyCollection<SalesGrowthInputEvidence> Evidence,
    DateTimeOffset? LatestObservedAtUtc,
    string? FreshnessSource,
    decimal? Threshold,
    ConditionOperator Operator,
    FilterOrigin Origin,
    SalesGrowthPolicyVersions Policies,
    string MatchReason);

public sealed record SalesGrowthTableMetadata(
    DateOnly TargetCommonPeriod,
    int CoverageNumerator,
    int CoverageDenominator,
    decimal CoveragePercent,
    SalesGrowthCommonPeriodSelectionStatus SelectionStatus,
    CalculationPolicyVersion TargetPeriodPolicyVersion,
    CalculationPolicyVersion CalculationPolicyVersion,
    bool MixedPeriods,
    string? SelectionReason,
    // Change named-month-top-growth: the user named the target month; the newest month that meets the coverage
    // policy is offered when the named month is not fully reported.
    bool TargetPeriodRequested = false,
    DateOnly? NewestCompleteCommonPeriod = null);

public sealed record ScannerExecutionFacts(
    DateTimeOffset ExecutedAt,
    TimeSpan Duration,
    int TotalSymbolsEvaluated,
    int MatchingSymbolCount,
    bool FromCache,
    int Page = 1,
    int PageSize = 20,
    int TotalPages = 1,
    int EligibleSymbolCount = 0,
    int EvaluatedSymbolCount = 0,
    IReadOnlyDictionary<string, int>? ExcludedByReason = null);

public sealed record ScannerTableResult(
    Guid PlanId,
    IReadOnlyCollection<ScannerTableColumn> Columns,
    IReadOnlyCollection<ScannerTableRow> Rows,
    ScannerExecutionFacts ExecutionFacts,
    IReadOnlyCollection<string> MissingDataWarnings,
    SalesGrowthTableMetadata? SalesGrowthMetadata = null,
    ScannerExecutionIssue? Issue = null);

public enum ScannerExecutionIssueKind
{
    /// <summary>A criterion cannot be answered from the active data source.</summary>
    Unavailable,

    /// <summary>The plan needs user input before it can run (for example a monetary unit).</summary>
    ClarificationRequired
}

/// <summary>Feature 148: why a scan did not run, with the user-facing message. Absent for a normal result.</summary>
public sealed record ScannerExecutionIssue(ScannerExecutionIssueKind Kind, string ReasonCode, string Message);

public sealed record ScannerExecutionRequest(
    ScannerQueryPlan Plan,
    DateOnly AsOf,
    int Page = 1,
    int PageSize = 20,
    // Optional execution-time context used only for missing-answer feedback collection (spec 028).
    // Null values disable feedback for this call; supplied by the AI facade orchestrator.
    string? ActorId = null,
    string? QueryText = null,
    ScannerUniverseScope? Universe = null);

// Symbols (F199 F5): optional symbol scope, e.g. the user's watchlist (033); Persian or Arabic letters; matched against
// the company's ticker, TSE symbol and company symbol.
public sealed record ScannerUniverseScope(
    string? IndustryCode = null,
    string? InstrumentClass = null,
    int MaximumSymbols = 5_000,
    IReadOnlyCollection<string>? Symbols = null);

public interface IScannerExecutionService
{
    Task<ScannerTableResult> ExecuteAsync(
        ScannerExecutionRequest request,
        CancellationToken cancellationToken);
}

public interface IScannerResultColumnPolicy
{
    IReadOnlyCollection<ScannerTableColumn> BuildColumns(ScannerQueryPlan plan);
}

public interface IScannerResultRanker
{
    IReadOnlyCollection<ScannerTableRow> Rank(
        IReadOnlyCollection<ScannerTableRow> rows,
        ScannerQueryPlan plan);
}

public interface IMarketQuoteResolver
{
    Task<BatchMarketQuoteResult> ResolveAsync(
        IReadOnlyCollection<SymbolCode> symbols,
        CancellationToken cancellationToken);
}
