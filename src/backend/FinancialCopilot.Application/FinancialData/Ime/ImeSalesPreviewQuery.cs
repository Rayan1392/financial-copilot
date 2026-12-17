using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>Read port of Slice B: the stored monthly aggregate, market days, daily values and Codal monthly sales.</summary>
public interface IImeSalesPreviewReader
{
    /// <summary>Stored monthly rows of the companies (all mapped companies when null) for months in [from, to].</summary>
    Task<IReadOnlyList<ImeCompanyMonth>> MonthsAsync(IReadOnlyCollection<Guid>? companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken);

    /// <summary>Days in the range with at least one sold physical trade (the market's trading days).</summary>
    Task<IReadOnlyList<DateOnly>> MarketDaysAsync(ImeDateRange range, CancellationToken cancellationToken);

    /// <summary>A company's sold value (spot and export, thousand rial) and quantity per day.</summary>
    Task<IReadOnlyList<ImeDailyValue>> CompanyDailyAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken);

    /// <summary>Codal monthly sales in thousand rial, per company and Shamsi month.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, decimal>>> CodalSalesAsync(
        IReadOnlyCollection<Guid> companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, ImeMappedCompanyView>> CompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken);

    /// <summary>
    /// Slice C: the company an IME producer is mapped to under this exchange symbol; null when none. When several company
    /// rows carry the symbol, the one with the largest stored IME value.
    /// </summary>
    Task<Guid?> FindCompanyAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>A company's preview for one month; money in thousand rial.</summary>
public sealed record ImeSalesPreviewRow(
    ImeMappedCompanyView Company,
    decimal SpotValue,
    decimal ExportValue,
    decimal ForwardValue,
    decimal MatchingValue,
    int CompanyTradingDays,
    ImeSalesPreview Preview,
    decimal? CodalSales,
    decimal? EstimateErrorPercent)
{
    /// <summary>BUG-168 (OQ-604): the IME sales of the month, every market and contract type, سلف included.</summary>
    public decimal SalesValue => SpotValue + ExportValue + ForwardValue;
}

public sealed record ImeSalesPreviewPage(
    int YearMonth,
    bool MonthClosed,
    int ElapsedTradingDays,
    int PreviousMonthTradingDays,
    IReadOnlyList<ImeSalesPreviewRow> Rows);

public sealed record ImeSalesPreviewDetail(
    ImeSalesPreviewPage Month,
    ImeSalesPreviewRow Row,
    ImePeriodComparison? VersusPreviousMonth,
    ImePeriodComparison? VersusSameMonthLastYear,
    IReadOnlyList<ImeCompanyMonth> History,
    IReadOnlyDictionary<int, decimal> CodalHistory);

/// <summary>
/// Feature 205 B3: the preview of a month for every mapped company (admin list) or one company (detail). The IME value
/// that feeds the estimate is spot plus export plus forward (BUG-168, OQ-604: many companies, such as فولاد, sell only by
/// سلف; each company is calibrated on its own Codal history). Read-only.
/// </summary>
public sealed class ImeSalesPreviewQuery(IImeSalesPreviewReader reader, ImeSalesPreviewThresholds thresholds, TimeProvider timeProvider)
{
    public async Task<ImeSalesPreviewPage> ListAsync(int yearMonth, CancellationToken cancellationToken)
    {
        var (month, rows) = await BuildAsync(null, yearMonth, cancellationToken);
        return month with { Rows = rows.OrderByDescending(row => row.SalesValue).ToList() };
    }

    public async Task<ImeSalesPreviewDetail?> GetAsync(Guid companyId, int yearMonth, CancellationToken cancellationToken)
    {
        var (month, rows) = await BuildAsync([companyId], yearMonth, cancellationToken);
        var row = rows.SingleOrDefault();
        if (row is null) return null;

        var monthRange = ImeShamsiDate.MonthRange(yearMonth);
        var targetDays = await reader.MarketDaysAsync(monthRange, cancellationToken);
        var previous = ImeShamsiDate.PreviousMonth(yearMonth);
        var lastYear = ImeSalesPreviewCalculator.AddMonths(yearMonth, -12);
        var value = row.SalesValue;
        var versusPrevious = await CompareAsync(companyId, value, targetDays.Count, previous, cancellationToken);
        var versusLastYear = await CompareAsync(companyId, value, targetDays.Count, lastYear, cancellationToken);

        var from = ImeSalesPreviewCalculator.AddMonths(yearMonth, -thresholds.CalibrationLookbackMonths);
        var history = await reader.MonthsAsync([companyId], from, yearMonth, cancellationToken);
        var codal = await reader.CodalSalesAsync([companyId], from, yearMonth, cancellationToken);
        return new ImeSalesPreviewDetail(
            month, row, versusPrevious, versusLastYear, history,
            codal.TryGetValue(companyId, out var byMonth) ? byMonth : new Dictionary<int, decimal>());
    }

    private async Task<ImePeriodComparison?> CompareAsync(Guid companyId, decimal value, int elapsed, int earlier, CancellationToken cancellationToken)
    {
        var range = ImeShamsiDate.MonthRange(earlier);
        var days = await reader.MarketDaysAsync(range, cancellationToken);
        var daily = await reader.CompanyDailyAsync(companyId, range, cancellationToken);
        return ImeSalesPreviewCalculator.Compare(value, elapsed, earlier, days, daily);
    }

    private async Task<(ImeSalesPreviewPage Month, IReadOnlyList<ImeSalesPreviewRow> Rows)> BuildAsync(
        IReadOnlyCollection<Guid>? companyIds, int yearMonth, CancellationToken cancellationToken)
    {
        if (!ImeShamsiDate.IsValidYearMonth(yearMonth))
            throw new ArgumentOutOfRangeException(nameof(yearMonth), yearMonth, "Expected a Shamsi yyyyMM month.");

        var currentMonth = ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(timeProvider.GetUtcNow()));
        var closed = yearMonth < currentMonth;
        var elapsed = (await reader.MarketDaysAsync(ImeShamsiDate.MonthRange(yearMonth), cancellationToken)).Count;
        var previousDays = (await reader.MarketDaysAsync(ImeShamsiDate.MonthRange(ImeShamsiDate.PreviousMonth(yearMonth)), cancellationToken)).Count;

        var from = ImeSalesPreviewCalculator.AddMonths(yearMonth, -thresholds.CalibrationLookbackMonths);
        var months = await reader.MonthsAsync(companyIds, from, yearMonth, cancellationToken);
        var ids = companyIds ?? months.Where(month => month.YearMonth == yearMonth).Select(month => month.CompanyId).Distinct().ToList();
        var codal = ids.Count == 0
            ? new Dictionary<Guid, IReadOnlyDictionary<int, decimal>>()
            : await reader.CodalSalesAsync(ids, from, yearMonth, cancellationToken);
        var companies = ids.Count == 0
            ? new Dictionary<Guid, ImeMappedCompanyView>()
            : await reader.CompaniesAsync(ids, cancellationToken);

        var byCompany = months.ToLookup(month => month.CompanyId);
        var rows = new List<ImeSalesPreviewRow>(ids.Count);
        foreach (var id in ids)
        {
            if (!companies.TryGetValue(id, out var company)) continue;
            var own = byCompany[id].ToList();
            var codalByMonth = codal.TryGetValue(id, out var found) ? found : new Dictionary<int, decimal>();
            decimal Value(int month, ImeSalesGroup group) =>
                own.Where(row => row.YearMonth == month && row.Group == group).Sum(row => row.ValueThousandRial);
            decimal SalesValue(int month) =>
                Value(month, ImeSalesGroup.Spot) + Value(month, ImeSalesGroup.Export) + Value(month, ImeSalesGroup.Forward);

            var target = own.Where(row => row.YearMonth == yearMonth).ToList();
            var candidates = own.Select(row => row.YearMonth).Distinct()
                .Where(month => month < yearMonth && codalByMonth.ContainsKey(month))
                .Select(month => new ImeCalibrationMonth(month, SalesValue(month), codalByMonth[month]))
                .ToList();
            var preview = ImeSalesPreviewCalculator.Calculate(
                new ImeSalesPreviewInput(yearMonth, closed, SalesValue(yearMonth), elapsed, previousDays, candidates), thresholds);
            decimal? codalSales = codalByMonth.TryGetValue(yearMonth, out var reported) ? reported : null;
            decimal? error = codalSales is > 0 && preview.Estimate is { } estimate
                ? (estimate.Mid - codalSales.Value) / codalSales.Value * 100m
                : null;
            rows.Add(new ImeSalesPreviewRow(
                company,
                Value(yearMonth, ImeSalesGroup.Spot),
                Value(yearMonth, ImeSalesGroup.Export),
                Value(yearMonth, ImeSalesGroup.Forward),
                target.Where(row => row.Group is ImeSalesGroup.Spot or ImeSalesGroup.Export or ImeSalesGroup.Forward).Sum(row => row.MatchingValueThousandRial),
                target.Where(row => row.Group is ImeSalesGroup.Spot or ImeSalesGroup.Export or ImeSalesGroup.Forward).Select(row => row.TradingDays).DefaultIfEmpty(0).Max(),
                preview,
                codalSales,
                error));
        }

        return (new ImeSalesPreviewPage(yearMonth, closed, elapsed, previousDays, rows), rows);
    }
}
