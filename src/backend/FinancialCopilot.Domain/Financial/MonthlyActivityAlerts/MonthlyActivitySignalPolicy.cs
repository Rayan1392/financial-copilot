namespace FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

/// <summary>
/// The rules that turn one company's monthly report into signals (Feature 175, design section 3 and D2).
/// Pure: no store, no clock. <c>docs/sql-queries/monthly-production-sales-alert-backtest.sql</c> states the
/// same rules as SQL and is the reference for expected results.
/// </summary>
public static class MonthlyActivitySignalPolicy
{
    private const int WindowMonths = 12;

    /// <summary>
    /// The company figures of the month against its previous 12 months. A month without product lines is not an
    /// earlier month. The result does not need the market median, so it can feed the median itself.
    /// </summary>
    public static CompanyMonthMeasure Measure(
        MonthProductFigures current,
        IReadOnlyCollection<MonthProductFigures> history,
        MonthlyActivitySignalThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(thresholds);
        var window = Window(current, history);

        if (!current.HasProducts)
        {
            return new CompanyMonthMeasure(MonthlyActivityEvaluationStatus.NoProductLines, 0m, null, window.Count, null);
        }

        if (window.Count < thresholds.MinimumEarlierMonths)
        {
            return new CompanyMonthMeasure(
                MonthlyActivityEvaluationStatus.InsufficientHistory, current.SalesAmount, null, window.Count, null);
        }

        var average = window.Sum(month => month.SalesAmount) / window.Count;
        return new CompanyMonthMeasure(
            MonthlyActivityEvaluationStatus.Evaluated,
            current.SalesAmount,
            average,
            window.Count,
            Divide(current.SalesAmount, average));
    }

    /// <summary>
    /// The signals of the month. <paramref name="marketMedian"/> is the median of
    /// <see cref="CompanyMonthMeasure.RatioToAverage"/> over the market; without it no sales-amount signal is raised.
    /// </summary>
    public static MonthlyActivityEvaluation Evaluate(
        MonthProductFigures current,
        IReadOnlyCollection<MonthProductFigures> history,
        decimal? marketMedian,
        MonthlyActivitySignalThresholds thresholds)
    {
        var measure = Measure(current, history, thresholds);
        if (measure.Status != MonthlyActivityEvaluationStatus.Evaluated)
        {
            return new MonthlyActivityEvaluation(measure, marketMedian, []);
        }

        var window = Window(current, history);
        var previous = window.SingleOrDefault(month => month.Month.Ordinal == current.Month.Ordinal - 1);
        var lastYear = window.SingleOrDefault(month => month.Month.Ordinal == current.Month.Ordinal - WindowMonths);
        var signals = new List<MonthlyActivitySignal>();

        AddCompanyAmountSignal(signals, current, previous, measure, marketMedian, thresholds);

        var windowAmount = window.Sum(month => month.SalesAmount);
        foreach (var product in current.Products)
        {
            var earlier = window.Select(month => month.Find(product.Key)).Where(figure => figure is not null).ToArray();
            if (earlier.Length == 0)
            {
                AddNewProductSignal(signals, product, current, previous, thresholds);
                continue;
            }

            var share = Divide(earlier.Sum(figure => figure!.SalesAmount), windowAmount);
            if (share is null || share < thresholds.MajorProductShare)
            {
                continue;
            }

            var before = previous?.Find(product.Key);
            var yearAgo = lastYear?.Find(product.Key);
            AddQuantitySignal(
                signals, MonthlyActivitySignalKind.ProductionQuantity, product,
                product.ProductionQuantity,
                earlier.Sum(figure => figure!.ProductionQuantity) / window.Count,
                before?.ProductionQuantity, yearAgo?.ProductionQuantity,
                thresholds, thresholds.BigQuantityRatio);
            // Sales quantity belongs to the wider mode only (owner decision, OQ-260): it never reaches the big level.
            AddQuantitySignal(
                signals, MonthlyActivitySignalKind.SalesQuantity, product,
                product.SalesQuantity,
                earlier.Sum(figure => figure!.SalesQuantity) / window.Count,
                before?.SalesQuantity, yearAgo?.SalesQuantity,
                thresholds, bigRatio: null);
        }

        return new MonthlyActivityEvaluation(measure, marketMedian, signals);
    }

    private static void AddCompanyAmountSignal(
        List<MonthlyActivitySignal> signals,
        MonthProductFigures current,
        MonthProductFigures? previous,
        CompanyMonthMeasure measure,
        decimal? marketMedian,
        MonthlyActivitySignalThresholds thresholds)
    {
        if (marketMedian is not > 0m || measure.RatioToAverage is not { } ratioToAverage)
        {
            return;
        }

        var ratio = ratioToAverage / marketMedian.Value;
        var previousMonthRatio = Divide(current.SalesAmount, previous?.SalesAmount);
        var direction = Direction(ratio, thresholds.ImportantRatio, [(previousMonthRatio, thresholds.PreviousMonthConfirmRatio)]);
        if (direction == MonthlyActivitySignalDirection.None)
        {
            return;
        }

        signals.Add(new MonthlyActivitySignal(
            MonthlyActivitySignalKind.CompanySalesAmount,
            Reaches(ratio, thresholds.BigAmountRatio) ? MonthlyActivitySignalLevel.Big : MonthlyActivitySignalLevel.Important,
            direction, null, null, null, ratio, previousMonthRatio, null));
    }

    private static void AddQuantitySignal(
        List<MonthlyActivitySignal> signals,
        MonthlyActivitySignalKind kind,
        ProductFigure product,
        decimal quantity,
        decimal averageQuantity,
        decimal? previousQuantity,
        decimal? lastYearQuantity,
        MonthlyActivitySignalThresholds thresholds,
        decimal? bigRatio)
    {
        if (Divide(quantity, averageQuantity) is not { } ratio)
        {
            return;
        }

        var previousMonthRatio = Divide(quantity, previousQuantity);
        var lastYearRatio = Divide(quantity, lastYearQuantity);
        var direction = Direction(
            ratio,
            thresholds.ImportantRatio,
            [(previousMonthRatio, thresholds.PreviousMonthConfirmRatio), (lastYearRatio, thresholds.LastYearConfirmRatio)]);
        if (direction == MonthlyActivitySignalDirection.None)
        {
            return;
        }

        signals.Add(new MonthlyActivitySignal(
            kind,
            bigRatio is { } big && Reaches(ratio, big) ? MonthlyActivitySignalLevel.Big : MonthlyActivitySignalLevel.Important,
            direction, product.Key, product.Title, product.Unit, ratio, previousMonthRatio, lastYearRatio));
    }

    private static void AddNewProductSignal(
        List<MonthlyActivitySignal> signals,
        ProductFigure product,
        MonthProductFigures current,
        MonthProductFigures? previous,
        MonthlyActivitySignalThresholds thresholds)
    {
        var share = Divide(product.SalesAmount, current.SalesAmount);
        if (share is null || share < thresholds.ImportantNewProductShare)
        {
            return;
        }

        // Rename guard (OQ-253): a product of the same unit that was reported last month and is missing now
        // most likely carries a new title, so nothing is raised.
        var probableRename = previous is not null && previous.Products.Any(earlier =>
            earlier.Key.NormalizedUnit == product.Key.NormalizedUnit && current.Find(earlier.Key) is null);
        if (probableRename)
        {
            return;
        }

        signals.Add(new MonthlyActivitySignal(
            MonthlyActivitySignalKind.NewProduct,
            share >= thresholds.BigNewProductShare ? MonthlyActivitySignalLevel.Big : MonthlyActivitySignalLevel.Important,
            MonthlyActivitySignalDirection.None, product.Key, product.Title, product.Unit, share.Value, null, null));
    }

    /// <summary>
    /// A rise needs the ratio and every confirmation at or above its threshold; a fall needs each at or below the
    /// inverse. A missing confirmation means no signal.
    /// </summary>
    private static MonthlyActivitySignalDirection Direction(
        decimal ratio,
        decimal threshold,
        (decimal? Ratio, decimal Threshold)[] confirmations)
    {
        if (ratio >= threshold && confirmations.All(c => c.Ratio is { } value && value >= c.Threshold))
        {
            return MonthlyActivitySignalDirection.Rise;
        }

        if (ratio * threshold <= 1m && confirmations.All(c => c.Ratio is { } value && value * c.Threshold <= 1m))
        {
            return MonthlyActivitySignalDirection.Fall;
        }

        return MonthlyActivitySignalDirection.None;
    }

    private static bool Reaches(decimal ratio, decimal threshold) => ratio >= threshold || ratio * threshold <= 1m;

    private static decimal? Divide(decimal numerator, decimal? denominator) =>
        denominator is null or 0m ? null : numerator / denominator.Value;

    private static IReadOnlyList<MonthProductFigures> Window(
        MonthProductFigures current,
        IReadOnlyCollection<MonthProductFigures> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var window = history
            .Where(month => month.HasProducts
                            && month.Month.Ordinal < current.Month.Ordinal
                            && month.Month.Ordinal >= current.Month.Ordinal - WindowMonths)
            .ToArray();
        if (window.Select(month => month.Month).Distinct().Count() != window.Length)
        {
            throw new ArgumentException("History holds the same month twice.", nameof(history));
        }

        return window;
    }
}

/// <summary>Which market median a report is measured against (design D7, OQ-256).</summary>
public enum MarketMedianSource
{
    None,
    SameMonth,
    PreviousMonth
}

public sealed record MarketMedian(decimal? Value, MarketMedianSource Source);

public static class MarketMedianPolicy
{
    /// <summary>
    /// The same month's median once it has enough reports; before that the previous month's; otherwise none.
    /// </summary>
    public static MarketMedian Decide(
        IReadOnlyCollection<decimal> sameMonthRatios,
        IReadOnlyCollection<decimal> previousMonthRatios,
        int minimumReports)
    {
        ArgumentNullException.ThrowIfNull(sameMonthRatios);
        ArgumentNullException.ThrowIfNull(previousMonthRatios);
        if (minimumReports < 1) throw new ArgumentOutOfRangeException(nameof(minimumReports));

        if (sameMonthRatios.Count >= minimumReports)
        {
            return new MarketMedian(Median(sameMonthRatios), MarketMedianSource.SameMonth);
        }

        return previousMonthRatios.Count >= minimumReports
            ? new MarketMedian(Median(previousMonthRatios), MarketMedianSource.PreviousMonth)
            : new MarketMedian(null, MarketMedianSource.None);
    }

    public static decimal Median(IReadOnlyCollection<decimal> values)
    {
        if (values.Count == 0) throw new ArgumentException("A median needs at least one value.", nameof(values));
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
    }
}
