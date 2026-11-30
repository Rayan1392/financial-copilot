using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Application.FinancialData.ProductionSales;

/// <summary>
/// Change 077 «production-sales-quantity-chart»: switch of the monthly production and sales quantity answer. Off means
/// every message keeps the route and the answer it had before the change.
/// </summary>
public sealed class ProductionSalesTrendOptions
{
    public const string SectionName = "ProductionSalesTrend";

    public bool Enabled { get; set; }
}

/// <summary>One line item of an accepted single-month product report. Quantities are in <see cref="Unit"/>.</summary>
public sealed record ProductionSalesRow(
    JalaliPeriod Period,
    string ProductKey,
    string? Unit,
    decimal? ProductionQuantity,
    decimal? SalesQuantity,
    decimal? SalesAmount);

/// <summary>The stored rows one answer is computed from.</summary>
/// <param name="LatestPeriod">The month of the company's latest accepted product report; null when it has none.</param>
/// <param name="HasServiceReports">The company has accepted monthly service reports (no quantities).</param>
public sealed record ProductionSalesSource(
    string ExternalCompanyId,
    string CompanySymbol,
    string? CompanyName,
    JalaliPeriod? LatestPeriod,
    IReadOnlyList<ProductionSalesRow> Rows,
    bool HasServiceReports);

/// <summary>Reads one company's monthly product line items for the window of the answer.</summary>
public interface IProductionSalesQuantityReader
{
    /// <summary>Null when the symbol is not exactly one company of the monthly data source.</summary>
    Task<ProductionSalesSource?> ReadAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>Receives every computed outcome, for one structured log entry per answer. Never sees the user's text.</summary>
public interface IProductionSalesTrendObserver
{
    void Computed(ProductionSalesSource? source, ProductionSalesOutcome outcome, string correlationId);
}

public enum ProductionSalesStatus
{
    Available,
    NoUsableUnit,
    NoProductionQuantity,
    NoProductReport
}

public sealed record ProductionSalesMonthRef(int Year, int Month);

/// <summary>Null is a missing value; it is never shown as zero.</summary>
public sealed record ProductionSalesMonth(int Year, int Month, decimal? Production, decimal? Sales);

/// <summary>One calendar month of the window next to the same month one year before.</summary>
/// <param name="CurrentReported">False for a month after the latest report; its current values are then null.</param>
public sealed record ProductionSalesMonthPair(
    ProductionSalesMonth Current,
    ProductionSalesMonth Previous,
    bool CurrentReported);

public sealed record ProductionSalesLatestFigure(
    decimal? Value,
    decimal? PreviousMonth,
    decimal? PreviousMonthChangePercent,
    decimal? SameMonthPreviousYear,
    decimal? SameMonthPreviousYearChangePercent);

/// <param name="ChangePercent">Null unless every compared month has a value in both years.</param>
public sealed record ProductionSalesCumulativeFigure(decimal? Current, decimal? Previous, decimal? ChangePercent);

/// <summary>The reported months of the current window against the same months one year before.</summary>
public sealed record ProductionSalesCumulative(
    ProductionSalesMonthRef From,
    ProductionSalesMonthRef To,
    ProductionSalesCumulativeFigure Production,
    ProductionSalesCumulativeFigure Sales,
    decimal? CurrentSalesToProductionPercent,
    decimal? PreviousSalesToProductionPercent);

public sealed record ProductionSalesExcludedUnit(string Unit, decimal SharePercent);

/// <summary>The stored and returned answer.</summary>
/// <param name="LastMonths">The asked number of months, or null for the calendar-year window.</param>
/// <param name="Months">Every month of the window in order, from the first month with a value.</param>
/// <param name="Notice">Shown above the chart; null when nothing material is left out.</param>
public sealed record ProductionSalesTrendResult(
    int SchemaVersion,
    string CompanySymbol,
    string? CompanyName,
    string Unit,
    int LatestYear,
    int LatestMonth,
    int? LastMonths,
    IReadOnlyList<ProductionSalesMonth> Months,
    IReadOnlyList<ProductionSalesMonthPair> Pairs,
    ProductionSalesLatestFigure LatestProduction,
    ProductionSalesLatestFigure LatestSales,
    ProductionSalesCumulative Cumulative,
    IReadOnlyList<ProductionSalesExcludedUnit> ExcludedUnits,
    string? Notice,
    IReadOnlyList<string> Notes)
{
    public const int CurrentSchemaVersion = 1;
}

public sealed record ProductionSalesOutcome(ProductionSalesStatus Status, ProductionSalesTrendResult? Result);

/// <summary>A typed non-answer, rendered as one sentence.</summary>
public sealed record ProductionSalesTrendUnavailable(string CompanySymbol, ProductionSalesStatus Status);
