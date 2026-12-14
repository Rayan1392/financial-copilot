using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.FinancialData.Ingestion;

// ---------------------------------------------------------------------------
// Query input
// ---------------------------------------------------------------------------

public enum MonthlyActivityTrendMeasure
{
    SalesAmount,
    ProductionQuantity,
    SalesQuantity
}

public sealed record MonthlyActivityTrendQuery(
    string UserMessage,
    string? SymbolOrCompanyName,
    int? LatestReportYear = null,
    int? LatestReportMonth = null,
    MonthlyActivityTrendMeasure Measure = MonthlyActivityTrendMeasure.SalesAmount,
    bool IncludeChartPayload = true,
    int? LastAvailableMonths = null,
    IReadOnlyCollection<string>? RequestedOperations = null,
    IReadOnlyCollection<string>? UnsupportedParts = null);

// ---------------------------------------------------------------------------
// Chart point — one fiscal month across both years
// ---------------------------------------------------------------------------

public sealed record MonthlyActivityTrendChartPoint(
    int FiscalMonthIndex,
    string FiscalMonthNameFa,
    int? PreviousFiscalYear,
    decimal? PreviousFiscalYearSalesAmount,
    int? CurrentFiscalYear,
    decimal? CurrentFiscalYearSalesAmount,
    decimal? Average12MonthSalesAmount,
    bool IsCurrentYearReported,
    bool IsPreviousYearReported);

// ---------------------------------------------------------------------------
// Insight — a single deterministic observation derived from persisted values
// ---------------------------------------------------------------------------

public enum MonthlyActivityTrendInsightKind
{
    YoYGrowth,
    VsAverage12Month,
    YtdProgress,
    MissingData,
    DataQuality
}

public sealed record MonthlyActivityTrendInsight(
    MonthlyActivityTrendInsightKind Kind,
    string TextFa);

// ---------------------------------------------------------------------------
// Missing data point — flagged period with no persisted data
// ---------------------------------------------------------------------------

public sealed record MonthlyActivityTrendMissingDataPoint(
    int Year,
    int Month,
    string ReasonFa);

// ---------------------------------------------------------------------------
// Response
// ---------------------------------------------------------------------------

public sealed record MonthlyActivityTrendResponse(
    string CompanySymbol,
    string? CompanyName,
    int LatestReportYear,
    int LatestReportMonth,
    string UnitLabelFa,
    decimal? LatestMonthlySalesAmount,
    decimal? SameMonthPreviousYearSalesAmount,
    decimal? Average12MonthSalesAmount,
    decimal? SalesAmountYoYGrowthPercent,
    decimal? SalesVsAverage12MonthPercent,
    decimal? YtdSalesAmount,
    decimal? YtdPreviousMonthSalesAmount,
    IReadOnlyList<MonthlyActivityTrendChartPoint> ChartPoints,
    IReadOnlyList<MonthlyActivityTrendInsight> Insights,
    IReadOnlyList<MonthlyActivityTrendMissingDataPoint> MissingDataPoints,
    string SourceProviderName,
    DateTimeOffset CalculatedAtUtc)
{
    public decimal? SalesAmountMomGrowthPercent { get; init; }

    /// <summary>
    /// Sales of the immediately preceding Jalali calendar month, in the same unit as the chart. Null when that month has
    /// no snapshot, in which case <see cref="SalesAmountMomGrowthPercent"/> is also null.
    /// </summary>
    public decimal? PreviousMonthSalesAmount { get; init; }
    public string? RequestedPeriod { get; init; }
    public IReadOnlyCollection<string> RequestedOperations { get; init; } = [];
    public IReadOnlyCollection<string> UnsupportedParts { get; init; } = [];

    /// <summary>
    /// Feature 205 FR-10: the commodity exchange preview of the month after <see cref="LatestReportMonth"/>, while it has
    /// IME trades and no Codal report; null otherwise and when <c>ImeSalesPreview:Enabled</c> is off. Free (OQ-529).
    /// </summary>
    public FinancialCopilot.Application.FinancialData.Ime.ImeMonthlyPreviewRow? ImePreview { get; init; }
}

// ---------------------------------------------------------------------------
// Use-case interface (Application owns it; Infrastructure implements)
// ---------------------------------------------------------------------------

public interface IMonthlyActivityTrendQueryUseCase
{
    Task<MonthlyActivityTrendResponse?> ExecuteAsync(
        MonthlyActivityTrendQuery query,
        CancellationToken ct = default);
}

public interface IMonthlySalesProductFollowUpSuggestionService
{
    Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(
        MonthlyActivityTrendResponse trend,
        CancellationToken ct = default);

    Task<IReadOnlySet<string>> FindRateProductTitlesAsync(
        string companySymbol,
        JalaliPeriod period,
        CancellationToken ct = default);
}
