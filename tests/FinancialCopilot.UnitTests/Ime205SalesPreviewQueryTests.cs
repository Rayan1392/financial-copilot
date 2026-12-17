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

        public Task<Guid?> FindCompanyAsync(string symbol, CancellationToken ct) =>
            Task.FromResult<Guid?>(symbol == "شاراک" ? Company : null);
    }

    private static ImeCompanyMonth Month(int yearMonth, ImeSalesGroup group, decimal value) =>
        new(Company, yearMonth, group, value, 0, 1, "تن", value, 20, 5, 1, null, null);

    [Fact]
    public async Task Spot_export_and_forward_all_feed_the_estimate()
    {
        var reader = new FakeReader();
        foreach (var month in new[] { 140503, 140504, 140505, 140506, 140507, 140508 })
        {
            reader.Months.Add(Month(month, ImeSalesGroup.Spot, 50));
            reader.Months.Add(Month(month, ImeSalesGroup.Export, 10));
            reader.Months.Add(Month(month, ImeSalesGroup.Forward, 40)); // BUG-168: سلف counts (OQ-604)
            reader.Codal[month] = 100;
        }

        reader.Months.Add(Month(140509, ImeSalesGroup.Spot, 25));
        reader.Months.Add(Month(140509, ImeSalesGroup.Export, 5));
        reader.Months.Add(Month(140509, ImeSalesGroup.Forward, 20));
        reader.MarketDays[140509] = 10;
        reader.MarketDays[140508] = 20;

        var query = new ImeSalesPreviewQuery(reader, new ImeSalesPreviewThresholds(), new FixedTime(Now));
        var page = await query.ListAsync(140509, CancellationToken.None);

        Assert.False(page.MonthClosed);
        Assert.Equal(10, page.ElapsedTradingDays);
        var row = Assert.Single(page.Rows);
        Assert.Equal(25m, row.SpotValue);
        Assert.Equal(5m, row.ExportValue);
        Assert.Equal(20m, row.ForwardValue);
        Assert.Equal(50m, row.SalesValue);
        Assert.Equal(100m, row.Preview.ProjectedValue); // 50 × 20 ÷ 10
        Assert.Equal(1.0m, row.Preview.MedianShare);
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

    /// <summary>Six closed months at a 60% share and Azar 1405 so far: 10 of Aban's 20 market days.</summary>
    private static FakeReader SixMonthsAndAzar()
    {
        var reader = new FakeReader();
        foreach (var month in new[] { 140503, 140504, 140505, 140506, 140507, 140508 })
        {
            reader.Months.Add(Month(month, ImeSalesGroup.Spot, 50_000_000));
            reader.Months.Add(Month(month, ImeSalesGroup.Export, 10_000_000));
            reader.Codal[month] = 100_000_000;
        }

        reader.Months.Add(new ImeCompanyMonth(Company, 140509, ImeSalesGroup.Spot, 25_000_000, 0, 1_000, "تن", 26_000, 10, 5, 1, null, null));
        reader.Months.Add(Month(140509, ImeSalesGroup.Export, 5_000_000));
        reader.MarketDays[140509] = 10;
        reader.MarketDays[140508] = 20;
        return reader;
    }

    private static GetImeSalesPreviewCardUseCase UseCase(FakeReader reader) =>
        new(reader, new ImeSalesPreviewQuery(reader, new ImeSalesPreviewThresholds(), new FixedTime(Now)), new FixedTime(Now));

    [Fact]
    public async Task Chat_card_shows_the_month_the_estimate_the_coverage_and_the_disclaimer()
    {
        var result = await UseCase(SixMonthsAndAzar()).ExecuteAsync("شاراک", null, CancellationToken.None);

        var card = Assert.IsType<ImeSalesPreviewCard>(result.Card);
        Assert.Equal(140509, card.YearMonth);
        Assert.Equal("آذر ۱۴۰۵", card.MonthLabelFa);
        Assert.False(card.MonthClosed);
        Assert.Equal(30_000_000m, card.SalesValue);
        Assert.Equal(100_000_000m, card.Estimate!.Mid);
        Assert.Equal(60m, card.CoverageSharePercent);
        Assert.Equal(6, card.History.Count);
        Assert.Equal(26_000m, card.AveragePriceThousandRial);
        Assert.Contains("حدود ۶۰٫۰٪", card.CoverageLineFa);
        Assert.Equal(ImeSalesPreviewCardBuilder.DisclaimerFa, card.DisclaimerFa);

        var text = ImeSalesPreviewTextComposer.Compose(card);
        Assert.Contains("فروش شاراک در بورس کالا — آذر ۱۴۰۵ (تا امروز، ۱۰ روز معاملاتی)", text);
        Assert.Contains("• فروش در بورس کالا: ۳ میلیارد تومان (۱٬۰۰۰ تن)", text);
        Assert.Contains("نقدی و نسیه ۲٫۵ · صادراتی ۰٫۵", text);
        Assert.Contains("تخمین فروش گزارش ماهانهٔ آذر ۱۴۰۵: حدود ۱۰ میلیارد تومان", text);
        Assert.Contains(ImeSalesPreviewCardBuilder.DisclaimerFa, text);
    }

    [Fact]
    public async Task A_forward_only_seller_gets_its_sales_and_an_estimate()
    {
        // BUG-168: فولاد sells only by سلف; the preview used to show 0 and «no sales this month».
        var reader = new FakeReader();
        foreach (var month in new[] { 140503, 140504, 140505, 140506, 140507, 140508 })
        {
            reader.Months.Add(new ImeCompanyMonth(Company, month, ImeSalesGroup.Forward, 70_000_000, 0, 2_000, "تن", 35_000, 20, 10, 1, null, null));
            reader.Codal[month] = 100_000_000;
        }

        reader.Months.Add(new ImeCompanyMonth(Company, 140509, ImeSalesGroup.Forward, 35_000_000, 0, 1_000, "تن", 35_000, 10, 5, 1, null, null));
        reader.MarketDays[140509] = 10;
        reader.MarketDays[140508] = 20;

        var card = Assert.IsType<ImeSalesPreviewCard>((await UseCase(reader).ExecuteAsync("شاراک", null, CancellationToken.None)).Card);

        Assert.Equal(0m, card.SpotValue);
        Assert.Equal(35_000_000m, card.SalesValue);
        Assert.Equal(1_000m, card.SpotQuantity); // quantity of the main channel, سلف here
        Assert.Equal(100_000_000m, card.Estimate!.Mid); // 35 × 20 ÷ 10 ÷ 0.7
        Assert.Equal(70m, card.CoverageSharePercent);
        Assert.All(card.History, point => Assert.Equal(70_000_000m, point.ImeValue));
        var text = ImeSalesPreviewTextComposer.Compose(card);
        Assert.Contains("• فروش در بورس کالا: ۳٫۵ میلیارد تومان (۱٬۰۰۰ تن)", text);
        Assert.DoesNotContain("در برآورد نیست", text);
    }

    [Fact]
    public async Task A_share_without_a_mapped_producer_gets_the_no_sales_reply()
    {
        var result = await UseCase(SixMonthsAndAzar()).ExecuteAsync("فولاد", null, CancellationToken.None);

        Assert.Null(result.Card);
        Assert.Equal(ImeSalesPreviewFailure.NoImeSales, result.Failure);
    }

    [Fact]
    public async Task A_named_month_answers_that_month()
    {
        var result = await UseCase(SixMonthsAndAzar()).ExecuteAsync("شاراک", 140508, CancellationToken.None);

        Assert.Equal(140508, result.Card!.YearMonth);
        Assert.True(result.Card.MonthClosed);
        Assert.Equal(100_000_000m, result.Card.CodalSales);
    }

    [Fact]
    public async Task Monthly_answer_row_shows_the_month_after_the_latest_Codal_report_only_while_Codal_has_none()
    {
        var reader = SixMonthsAndAzar();
        var row = await UseCase(reader).RowAfterAsync("شاراک", 140508, CancellationToken.None);

        Assert.NotNull(row);
        Assert.Equal(140509, row.YearMonth);
        Assert.StartsWith("پیش‌نمایش آذر ۱۴۰۵ از بورس کالا: ۱٬۰۰۰ تن، ۳ میلیارد تومان", row.TextFa);
        Assert.Contains("تخمین فروش گزارش آذر ۱۴۰۵: ", row.TextFa);

        // Codal already published Azar: the monthly answer shows the report itself (AC-8).
        reader.Codal[140509] = 90_000_000;
        Assert.Null(await UseCase(reader).RowAfterAsync("شاراک", 140508, CancellationToken.None));
        // No month after the current one.
        Assert.Null(await UseCase(reader).RowAfterAsync("شاراک", 140509, CancellationToken.None));
    }
}
