using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 205 Slice B: the pure estimate (FR-8) and month-to-date comparison (FR-7).</summary>
public sealed class Ime205SalesPreviewTests
{
    private static readonly ImeSalesPreviewThresholds Defaults = new();

    private static ImeCalibrationMonth Month(int yearMonth, decimal ime, decimal codal) => new(yearMonth, ime, codal);

    private static readonly IReadOnlyList<ImeCalibrationMonth> StableHistory =
    [
        Month(140508, 60, 100), Month(140507, 50, 100), Month(140506, 55, 100),
        Month(140505, 52, 100), Month(140504, 58, 100), Month(140503, 54, 100), Month(140502, 10, 100) // 7th: ignored
    ];

    [Fact]
    public void Closed_month_uses_its_value_and_the_median_of_the_last_six_shares()
    {
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, true, 110m, 20, 21, StableHistory), Defaults);

        Assert.Equal(ImeEstimateBlock.None, preview.Block);
        Assert.Equal(6, preview.CalibrationUsed.Count);
        Assert.DoesNotContain(preview.CalibrationUsed, month => month.YearMonth == 140502);
        Assert.Equal(110m, preview.ProjectedValue);
        Assert.Equal(0.545m, preview.MedianShare); // (0.54 + 0.55) / 2
        Assert.Equal(0.50m, preview.MinShare);
        Assert.Equal(0.60m, preview.MaxShare);
        Assert.Equal(110m / 0.60m, preview.Estimate!.Low);
        Assert.Equal(110m / 0.545m, preview.Estimate.Mid);
        Assert.Equal(220m, preview.Estimate.High);
    }

    [Fact]
    public void Mid_month_value_is_projected_by_market_trading_days()
    {
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, false, 50m, 10, 20, StableHistory), Defaults);
        Assert.Equal(100m, preview.ProjectedValue);
        Assert.NotNull(preview.Estimate);
    }

    [Fact]
    public void Too_few_elapsed_days_gives_no_projection_and_says_why()
    {
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, false, 50m, 4, 20, StableHistory), Defaults);
        Assert.Equal(ImeEstimateBlock.TooFewElapsedTradingDays, preview.Block);
        Assert.Null(preview.ProjectedValue);
        Assert.Null(preview.Estimate);
        Assert.Equal(0.545m, preview.MedianShare); // the history is still shown
    }

    [Fact]
    public void Fewer_than_three_calibration_months_gives_no_estimate()
    {
        IReadOnlyList<ImeCalibrationMonth> history = [Month(140508, 60, 100), Month(140507, 50, 100), Month(140506, 0, 100), Month(140505, 50, 0)];
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, true, 110m, 20, 21, history), Defaults);
        Assert.Equal(ImeEstimateBlock.TooFewCalibrationMonths, preview.Block);
        Assert.Equal(2, preview.CalibrationUsed.Count);
        Assert.Equal(110m, preview.ProjectedValue);
    }

    [Fact]
    public void A_spread_above_the_limit_gives_no_estimate()
    {
        IReadOnlyList<ImeCalibrationMonth> history = [Month(140508, 90, 100), Month(140507, 50, 100), Month(140506, 55, 100)];
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, true, 110m, 20, 21, history), Defaults);
        Assert.Equal(ImeEstimateBlock.UnstableShare, preview.Block); // 0.9 / 0.5 = 1.8 > 1.6
    }

    [Fact]
    public void No_ime_sales_and_months_outside_the_lookback_or_after_the_target_are_left_out()
    {
        var none = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, true, 0m, 20, 21, StableHistory), Defaults);
        Assert.Equal(ImeEstimateBlock.NoImeSales, none.Block);

        IReadOnlyList<ImeCalibrationMonth> history = [Month(140409, 50, 100), Month(140408, 50, 100), Month(140510, 50, 100), Month(140508, 50, 100)];
        var preview = ImeSalesPreviewCalculator.Calculate(new ImeSalesPreviewInput(140509, true, 10m, 20, 21, history), Defaults);
        Assert.Equal([140508, 140409], preview.CalibrationUsed.Select(month => month.YearMonth));
    }

    [Fact]
    public void Month_to_date_compares_the_same_number_of_market_days_or_the_whole_shorter_month()
    {
        var day = new DateOnly(2026, 10, 23);
        DateOnly[] marketDays = [day, day.AddDays(1), day.AddDays(2), day.AddDays(5)];
        ImeDailyValue[] daily = [new(day, 10, 1), new(day.AddDays(1), 20, 2), new(day.AddDays(2), 30, 3), new(day.AddDays(5), 40, 4)];

        var first2 = ImeSalesPreviewCalculator.Compare(45m, 2, 140508, marketDays, daily)!;
        Assert.Equal(30m, first2.Value);
        Assert.Equal(3m, first2.Quantity);
        Assert.False(first2.WholeMonthUsed);
        Assert.Equal(50m, first2.ValueChangePercent);

        var longer = ImeSalesPreviewCalculator.Compare(200m, 9, 140508, marketDays, daily)!;
        Assert.True(longer.WholeMonthUsed);
        Assert.Equal(4, longer.TradingDaysCompared);
        Assert.Equal(100m, longer.Value);

        Assert.Null(ImeSalesPreviewCalculator.Compare(1m, 2, 140508, [], []));
    }

    [Theory]
    [InlineData(140509, -1, 140508)]
    [InlineData(140501, -1, 140412)]
    [InlineData(140509, -12, 140409)]
    [InlineData(140412, 1, 140501)]
    public void Shamsi_months_add_across_years(int start, int months, int expected) =>
        Assert.Equal(expected, ImeSalesPreviewCalculator.AddMonths(start, months));
}
