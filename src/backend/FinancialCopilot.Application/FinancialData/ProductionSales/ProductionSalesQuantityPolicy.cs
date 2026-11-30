using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Application.FinancialData.ProductionSales;

/// <summary>
/// The rule of the monthly production and sales quantities (change 077 «production-sales-quantity-chart»): one unit per
/// company, rows of that unit are added, nulls are not added, nothing is converted. Pure.
/// </summary>
public static class ProductionSalesQuantityPolicy
{
    public const int MaximumLastMonths = 12;

    /// <summary>From this share of the sales amount on, the left-out units are announced above the chart.</summary>
    public const decimal MaterialExcludedSharePercent = 20m;

    /// <summary>The first month an answer about <paramref name="latest"/> can need, whatever window is asked for.</summary>
    public static JalaliPeriod WindowStart(JalaliPeriod latest)
    {
        var previousYear = new JalaliPeriod(latest.Year - 1, 1);
        var lastMonths = AddMonths(latest, 1 - MaximumLastMonths - 12);
        return previousYear < lastMonths ? previousYear : lastMonths;
    }

    /// <param name="source">The stored rows of one company.</param>
    /// <param name="lastMonths">1 to 12 for a "last N months" question; null for the calendar-year window.</param>
    /// <param name="requestedMonthsNotSupported">The question asked for more months than the answer can show.</param>
    public static ProductionSalesOutcome Compute(
        ProductionSalesSource source,
        int? lastMonths = null,
        bool requestedMonthsNotSupported = false)
    {
        if (lastMonths is < 1 or > MaximumLastMonths) throw new ArgumentOutOfRangeException(nameof(lastMonths));
        if (source.LatestPeriod is not { } latest)
            return new(ProductionSalesStatus.NoProductReport, null);

        var start = WindowStart(latest);
        var rows = source.Rows
            .Where(row => !(row.Period < start) && !(row.Period > latest))
            .Select(row => new UnitRow(row, ProductionSalesUnit.Parse(row.Unit)!))
            .Where(item => item.Unit is not null)
            .ToArray();

        // The unit and the left-out share come from the two-year window, whatever months the question asks for, so one
        // company has one unit in all its answers. Rows without any quantity never decide the unit.
        var decisionStart = new JalaliPeriod(latest.Year - 1, 1);
        var decisionRows = rows.Where(item => !(item.Row.Period < decisionStart)).ToArray();
        var candidates = decisionRows
            .Where(item => item.Unit.IsSelectable && item.HasQuantity)
            .GroupBy(item => item.Unit.Key, StringComparer.Ordinal)
            .ToArray();
        if (candidates.Length == 0) return new(ProductionSalesStatus.NoUsableUnit, null);

        var chosen = candidates
            .Where(group => group.Any(item => NonZero(item.Row.ProductionQuantity)))
            .OrderByDescending(group => group.Sum(item => item.AbsoluteAmount))
            .ThenByDescending(group => group.Select(item => item.Row.Period).Distinct().Count())
            .ThenByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        if (chosen is null) return new(ProductionSalesStatus.NoProductionQuantity, null);

        var unitRows = rows.Where(item => item.Unit.Key == chosen.Key).ToArray();
        var unitLabel = MostUsedLabel(unitRows);
        var monthly = unitRows
            .GroupBy(item => item.Row.Period)
            .ToDictionary(group => group.Key, group => new ProductionSalesMonth(
                group.Key.Year,
                group.Key.Month,
                SumOrNull(group.Select(item => item.Row.ProductionQuantity)),
                SumOrNull(group.Select(item => item.Row.SalesQuantity))));
        ProductionSalesMonth At(JalaliPeriod period) =>
            monthly.TryGetValue(period, out var month) ? month : new(period.Year, period.Month, null, null);

        var pairs = BuildPairs(latest, lastMonths, At);
        var compared = pairs.Where(pair => pair.CurrentReported).ToArray();
        var excluded = BuildExcluded(decisionRows, chosen.Key);
        var productCount = decisionRows
            .Where(item => item.Unit.Key == chosen.Key && NonZero(item.Row.ProductionQuantity))
            .Select(item => item.Row.ProductKey)
            .Distinct(StringComparer.Ordinal)
            .Count();
        var (notice, notes) = ProductionSalesNotes.Compose(
            unitLabel, excluded, MissingMonths(compared), productCount, requestedMonthsNotSupported);
        var current = At(latest);
        var previousMonth = At(AddMonths(latest, -1));
        var sameMonth = At(AddMonths(latest, -12));

        return new(ProductionSalesStatus.Available, new ProductionSalesTrendResult(
            ProductionSalesTrendResult.CurrentSchemaVersion,
            source.CompanySymbol,
            source.CompanyName,
            unitLabel,
            latest.Year,
            latest.Month,
            lastMonths,
            BuildMonths(latest, lastMonths, At),
            pairs,
            Latest(current.Production, previousMonth.Production, sameMonth.Production),
            Latest(current.Sales, previousMonth.Sales, sameMonth.Sales),
            BuildCumulative(compared),
            excluded,
            notice,
            notes));
    }

    /// <summary>(current − base) / base; none when a side is missing or the base is not positive.</summary>
    public static decimal? ChangePercent(decimal? current, decimal? baseValue) =>
        current is { } value && baseValue is { } reference && reference > 0m
            ? (value - reference) / reference * 100m
            : null;

    public static JalaliPeriod AddMonths(JalaliPeriod period, int months)
    {
        var index = period.Year * 12 + period.Month - 1 + months;
        return new JalaliPeriod(index / 12, index % 12 + 1);
    }

    private static ProductionSalesMonthPair[] BuildPairs(
        JalaliPeriod latest, int? lastMonths, Func<JalaliPeriod, ProductionSalesMonth> at)
    {
        var first = lastMonths is { } count ? AddMonths(latest, 1 - count) : new JalaliPeriod(latest.Year, 1);
        return Enumerable.Range(0, lastMonths ?? 12)
            .Select(offset => AddMonths(first, offset))
            .Select(period => new ProductionSalesMonthPair(
                period > latest ? new(period.Year, period.Month, null, null) : at(period),
                at(AddMonths(period, -12)),
                !(period > latest)))
            .ToArray();
    }

    private static ProductionSalesMonth[] BuildMonths(
        JalaliPeriod latest, int? lastMonths, Func<JalaliPeriod, ProductionSalesMonth> at)
    {
        var first = lastMonths is { } count ? AddMonths(latest, 1 - count) : new JalaliPeriod(latest.Year - 1, 1);
        var length = (latest.Year - first.Year) * 12 + latest.Month - first.Month + 1;
        // Months before the first value are not gaps: the stored data starts there.
        return Enumerable.Range(0, length)
            .Select(offset => at(AddMonths(first, offset)))
            .SkipWhile(month => month.Production is null && month.Sales is null)
            .ToArray();
    }

    private static ProductionSalesCumulative BuildCumulative(IReadOnlyList<ProductionSalesMonthPair> compared)
    {
        var first = compared[0].Current;
        var last = compared[^1].Current;
        return new(
            new(first.Year, first.Month),
            new(last.Year, last.Month),
            Figure(compared, month => month.Production),
            Figure(compared, month => month.Sales),
            SalesToProduction(compared.Select(pair => pair.Current).ToArray()),
            SalesToProduction(compared.Select(pair => pair.Previous).ToArray()));
    }

    private static ProductionSalesCumulativeFigure Figure(
        IReadOnlyList<ProductionSalesMonthPair> compared, Func<ProductionSalesMonth, decimal?> value)
    {
        var current = SumOrNull(compared.Select(pair => value(pair.Current)));
        var previous = SumOrNull(compared.Select(pair => value(pair.Previous)));
        var complete = compared.All(pair => value(pair.Current) is not null && value(pair.Previous) is not null);
        return new(current, previous, complete ? ChangePercent(current, previous) : null);
    }

    private static decimal? SalesToProduction(IReadOnlyList<ProductionSalesMonth> months)
    {
        if (months.Any(month => month.Production is null || month.Sales is null)) return null;
        var production = months.Sum(month => month.Production!.Value);
        return production > 0m ? months.Sum(month => month.Sales!.Value) / production * 100m : null;
    }

    private static ProductionSalesExcludedUnit[] BuildExcluded(IReadOnlyList<UnitRow> rows, string chosenKey)
    {
        var total = rows.Sum(item => item.AbsoluteAmount);
        return rows
            .Where(item => item.Unit.Key != chosenKey)
            .GroupBy(item => item.Unit.Key, StringComparer.Ordinal)
            .Where(group => group.Any(item => item.AbsoluteAmount > 0m || item.HasQuantity))
            .Select(group => new ProductionSalesExcludedUnit(
                MostUsedLabel(group),
                total == 0m ? 0m : group.Sum(item => item.AbsoluteAmount) / total * 100m))
            .OrderByDescending(unit => unit.SharePercent)
            .ThenBy(unit => unit.Unit, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The compared months (both years) without a production or a sales value.</summary>
    private static ProductionSalesMonth[] MissingMonths(IReadOnlyList<ProductionSalesMonthPair> compared) =>
        compared.Select(pair => pair.Previous)
            .Concat(compared.Select(pair => pair.Current))
            .Where(month => month.Production is null || month.Sales is null)
            .OrderBy(month => month.Year)
            .ThenBy(month => month.Month)
            .ToArray();

    private static string MostUsedLabel(IEnumerable<UnitRow> rows) =>
        rows.GroupBy(item => item.Unit.Label, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .First().Key;

    private static ProductionSalesLatestFigure Latest(decimal? value, decimal? previousMonth, decimal? sameMonth) =>
        new(value, previousMonth, ChangePercent(value, previousMonth), sameMonth, ChangePercent(value, sameMonth));

    private static bool NonZero(decimal? value) => value is { } number && number != 0m;

    private static decimal? SumOrNull(IEnumerable<decimal?> values)
    {
        decimal? sum = null;
        foreach (var value in values)
            if (value is { } number)
                sum = (sum ?? 0m) + number;
        return sum;
    }

    private sealed record UnitRow(ProductionSalesRow Row, ProductionSalesUnit Unit)
    {
        public decimal AbsoluteAmount => Math.Abs(Row.SalesAmount ?? 0m);

        public bool HasQuantity => NonZero(Row.ProductionQuantity) || NonZero(Row.SalesQuantity);
    }
}
