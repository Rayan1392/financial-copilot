using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 205 B3: the preview query composes stored months, market days and Codal sales.</summary>
public sealed class Ime205SalesPreviewQueryTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero); // 1405/09/23 Tehran

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader : IImeSalesPreviewReader
    {
        public List<ImeCompanyMonth> Months { get; } = [];
        public Dictionary<int, decimal> Codal { get; } = [];
        public Dictionary<int, int> MarketDays { get; } = [];

        public Task<IReadOnlyList<ImeCompanyMonth>> MonthsAsync(IReadOnlyCollection<Guid>? companyIds, int from, int to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ImeCompanyMonth>>(Months.Where(month => month.YearMonth >= from && month.YearMonth <= to).ToList());

        public Task<IReadOnlyList<DateOnly>> MarketDaysAsync(ImeDateRange range, CancellationToken ct)
        {
            var count = MarketDays.GetValueOrDefault(ImeShamsiDate.YearMonthOf(range.From));
            return Task.FromResult<IReadOnlyList<DateOnly>>(Enumerable.Range(0, count).Select(range.From.AddDays).ToList());
        }

        public Task<IReadOnlyList<ImeDailyValue>> CompanyDailyAsync(Guid companyId, ImeDateRange range, CancellationToken ct)
        {
            var count = MarketDays.GetValueOrDefault(ImeShamsiDate.YearMonthOf(range.From));
            return Task.FromResult<IReadOnlyList<ImeDailyValue>>(Enumerable.Range(0, count).Select(day => new ImeDailyValue(range.From.AddDays(day), 10, 1)).ToList());
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, decimal>>> CodalSalesAsync(
            IReadOnlyCollection<Guid> companyIds, int from, int to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, decimal>>>(
                new Dictionary<Guid, IReadOnlyDictionary<int, decimal>> { [Company] = Codal });

        public Task<IReadOnlyDictionary<Guid, ImeMappedCompanyView>> CompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ImeMappedCompanyView>>(
                new Dictionary<Guid, ImeMappedCompanyView> { [Company] = new(Company, "پتروشیمی شازند", "شاراک", "NoavaranAmin", "1001") });
    }

    private static ImeCompanyMonth Month(int yearMonth, ImeSalesGroup group, decimal value) =>
        new(Company, yearMonth, group, value, 0, 1, "تن", value, 20, 5, 1, null, null);

    [Fact]
    public async Task Spot_plus_export_feeds_the_estimate_and_forward_stays_apart()
    {
        var reader = new FakeReader();
        foreach (var month in new[] { 140503, 140504, 140505, 140506, 140507, 140508 })
        {
            reader.Months.Add(Month(month, ImeSalesGroup.Spot, 50));
            reader.Months.Add(Month(month, ImeSalesGroup.Export, 10));
            reader.Months.Add(Month(month, ImeSalesGroup.Forward, 500));
            reader.Codal[month] = 100;
        }

        reader.Months.Add(Month(140509, ImeSalesGroup.Spot, 25));
        reader.Months.Add(Month(140509, ImeSalesGroup.Export, 5));
        reader.Months.Add(Month(140509, ImeSalesGroup.Forward, 999));
        reader.MarketDays[140509] = 10;
        reader.MarketDays[140508] = 20;

        var query = new ImeSalesPreviewQuery(reader, new ImeSalesPreviewThresholds(), new FixedTime(Now));
        var page = await query.ListAsync(140509, CancellationToken.None);

        Assert.False(page.MonthClosed);
        Assert.Equal(10, page.ElapsedTradingDays);
        var row = Assert.Single(page.Rows);
        Assert.Equal(25m, row.SpotValue);
        Assert.Equal(5m, row.ExportValue);
        Assert.Equal(999m, row.ForwardValue);
        Assert.Equal(60m, row.Preview.ProjectedValue); // 30 × 20 ÷ 10
        Assert.Equal(0.6m, row.Preview.MedianShare);
        Assert.Equal(100m, row.Preview.Estimate!.Mid);
        Assert.Null(row.CodalSales);

        var closed = await query.ListAsync(140508, CancellationToken.None);
        var aban = Assert.Single(closed.Rows);
        Assert.True(closed.MonthClosed);
        Assert.Equal(100m, aban.CodalSales);
        Assert.Equal(0m, aban.EstimateErrorPercent);

        var detail = await query.GetAsync(Company, 140509, CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal(100m, detail.VersusPreviousMonth!.Value); // first 10 of 20 days × 10
        Assert.False(detail.VersusPreviousMonth.WholeMonthUsed);
        Assert.Null(detail.VersusSameMonthLastYear);
        Assert.Equal(6, detail.CodalHistory.Count);
    }
}
