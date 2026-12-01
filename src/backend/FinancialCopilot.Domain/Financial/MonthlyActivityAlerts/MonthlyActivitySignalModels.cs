namespace FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

/// <summary>A Jalali report month. <see cref="Ordinal"/> makes "previous month" and "same month last year" gap-safe.</summary>
public readonly record struct ReportMonth : IComparable<ReportMonth>
{
    public ReportMonth(int year, int month)
    {
        if (year is < 1300 or > 1600) throw new ArgumentOutOfRangeException(nameof(year), "Jalali year is out of range.");
        if (month is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(month), "Jalali month must be 1 to 12.");
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public int Ordinal => Year * 12 + (Month - 1);

    public ReportMonth AddMonths(int months)
    {
        var ordinal = Ordinal + months;
        return new ReportMonth(ordinal / 12, ordinal % 12 + 1);
    }

    public int CompareTo(ReportMonth other) => Ordinal.CompareTo(other.Ordinal);

    public override string ToString() => $"{Year:0000}/{Month:00}";
}

/// <summary>
/// Identity of a product line inside one company: normalised title plus normalised unit. The provider
/// supplies no stable product code, so a renamed product has a new key (see the rename guard of the policy).
/// </summary>
public sealed record ProductLineKey
{
    public ProductLineKey(string normalizedTitle, string normalizedUnit)
    {
        if (string.IsNullOrWhiteSpace(normalizedTitle)) throw new ArgumentException("Product title is required.", nameof(normalizedTitle));
        NormalizedTitle = normalizedTitle.Trim();
        NormalizedUnit = (normalizedUnit ?? string.Empty).Trim();
    }

    public string NormalizedTitle { get; }

    public string NormalizedUnit { get; }

    public override string ToString() => $"{NormalizedTitle}|{NormalizedUnit}";
}

/// <summary>One line of a monthly report as the provider published it; quantities and amount may be missing.</summary>
public sealed record ReportedProductLine(
    ProductLineKey Key,
    string Title,
    string? Unit,
    decimal? ProductionQuantity,
    decimal? SalesQuantity,
    decimal? SalesAmount);

/// <summary>The figures of one product in one month, after non-product lines are removed and same-key lines are summed.</summary>
public sealed record ProductFigure(
    ProductLineKey Key,
    string Title,
    string Unit,
    decimal ProductionQuantity,
    decimal SalesQuantity,
    decimal SalesAmount);

/// <summary>The product figures of one company in one month. Only this type decides which lines count.</summary>
public sealed class MonthProductFigures
{
    private readonly Dictionary<ProductLineKey, ProductFigure> _byKey;

    private MonthProductFigures(ReportMonth month, IReadOnlyList<ProductFigure> products)
    {
        Month = month;
        Products = products;
        SalesAmount = products.Sum(product => product.SalesAmount);
        _byKey = products.ToDictionary(product => product.Key);
    }

    public ReportMonth Month { get; }

    public IReadOnlyList<ProductFigure> Products { get; }

    public decimal SalesAmount { get; }

    public bool HasProducts => Products.Count > 0;

    public ProductFigure? Find(ProductLineKey key) => _byKey.GetValueOrDefault(key);

    /// <summary>
    /// A line counts when it has a unit, a positive production or sales quantity, and is not a non-product line
    /// (<see cref="NonProductLineClassifier"/>). Lines with the same key are summed.
    /// </summary>
    public static MonthProductFigures FromLines(ReportMonth month, IEnumerable<ReportedProductLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var products = lines
            .Where(line => line.Unit is not null
                           && (line.SalesQuantity > 0m || line.ProductionQuantity > 0m)
                           && !NonProductLineClassifier.IsNonProductLine(line.Title))
            .GroupBy(line => line.Key)
            .Select(group => new ProductFigure(
                group.Key,
                group.Select(line => line.Title).Min(StringComparer.Ordinal)!,
                group.First().Unit!,
                group.Sum(line => line.ProductionQuantity ?? 0m),
                group.Sum(line => line.SalesQuantity ?? 0m),
                group.Sum(line => line.SalesAmount ?? 0m)))
            .OrderBy(product => product.Key.ToString(), StringComparer.Ordinal)
            .ToArray();
        return new MonthProductFigures(month, products);
    }
}

public enum MonthlyActivitySignalKind
{
    CompanySalesAmount,
    ProductionQuantity,
    SalesQuantity,
    NewProduct
}

/// <summary><see cref="Important"/> is sent only in the wider mode; <see cref="Big"/> in both modes.</summary>
public enum MonthlyActivitySignalLevel
{
    None = 0,
    Important = 1,
    Big = 2
}

public enum MonthlyActivitySignalDirection
{
    None,
    Rise,
    Fall
}

/// <summary>
/// <paramref name="Ratio"/> is the ratio to the 12-month average (company sales amount: after dividing by the
/// market median). For a new product it is the product's share of the month's sales amount.
/// </summary>
public sealed record MonthlyActivitySignal(
    MonthlyActivitySignalKind Kind,
    MonthlyActivitySignalLevel Level,
    MonthlyActivitySignalDirection Direction,
    ProductLineKey? Product,
    string? ProductTitle,
    string? ProductUnit,
    decimal Ratio,
    decimal? PreviousMonthRatio,
    decimal? LastYearRatio);

public enum MonthlyActivityEvaluationStatus
{
    Evaluated,
    NoProductLines,
    InsufficientHistory
}

/// <summary>The company-level figures of a report, known before the market median is.</summary>
public sealed record CompanyMonthMeasure(
    MonthlyActivityEvaluationStatus Status,
    decimal SalesAmount,
    decimal? Average12MonthSalesAmount,
    int EarlierMonths,
    decimal? RatioToAverage);

public sealed record MonthlyActivityEvaluation(
    CompanyMonthMeasure Measure,
    decimal? MarketMedian,
    IReadOnlyList<MonthlyActivitySignal> Signals)
{
    public MonthlyActivitySignalLevel HighestLevel =>
        Signals.Count == 0 ? MonthlyActivitySignalLevel.None : Signals.Max(signal => signal.Level);
}

/// <summary>Thresholds as ratios: a rise must reach the ratio, a fall must reach its inverse.</summary>
public sealed record MonthlyActivitySignalThresholds(
    decimal ImportantRatio,
    decimal BigAmountRatio,
    decimal BigQuantityRatio,
    decimal LastYearConfirmRatio,
    decimal PreviousMonthConfirmRatio,
    decimal MajorProductShare,
    decimal ImportantNewProductShare,
    decimal BigNewProductShare,
    int MinimumEarlierMonths)
{
    /// <summary>The values accepted at Gate A (design section 3), measured by the backtest.</summary>
    public static MonthlyActivitySignalThresholds Default { get; } = new(
        ImportantRatio: 1.5m,
        BigAmountRatio: 2.0m,
        BigQuantityRatio: 3.0m,
        LastYearConfirmRatio: 1.3m,
        PreviousMonthConfirmRatio: 1.2m,
        MajorProductShare: 0.10m,
        ImportantNewProductShare: 0.02m,
        BigNewProductShare: 0.10m,
        MinimumEarlierMonths: 6);

    public bool IsValid() =>
        ImportantRatio > 1m
        && BigAmountRatio >= ImportantRatio
        && BigQuantityRatio >= ImportantRatio
        && LastYearConfirmRatio >= 1m
        && PreviousMonthConfirmRatio >= 1m
        && MajorProductShare is > 0m and <= 1m
        && ImportantNewProductShare is > 0m and <= 1m
        && BigNewProductShare >= ImportantNewProductShare && BigNewProductShare <= 1m
        && MinimumEarlierMonths is >= 1 and <= 12;
}
