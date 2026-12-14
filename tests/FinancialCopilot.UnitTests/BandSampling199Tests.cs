using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Bands;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 B13: band percent from sampled limits, periods, and the per-market sampler.</summary>
public sealed class BandSampling199Tests
{
    [Theory]
    [InlineData(5810, 5980, 5640, 3.0)]     // فولاد 1405/09/22: 5810 × 1.03 = 5984.3 → 5980 (tick 10)
    [InlineData(10000, 10500, 9500, 5.0)]
    [InlineData(1000, 1029, 971, 3.0)]      // tick rounding on a cheap price
    [InlineData(2000, 2040, 1960, 2.0)]
    [InlineData(4000, 4100, 3900, 2.5)]
    public void Nominal_percent_of_a_regular_band(double yesterday, double upper, double lower, double expected) =>
        Assert.Equal((decimal)expected, BandPercentRules.NominalPercent(new BandSample(Day(0), (decimal)yesterday, (decimal)upper, (decimal)lower)));

    [Theory]
    [InlineData(10000, 10500, 9700)]   // asymmetric
    [InlineData(10000, 12000, 8000)]   // 20%: regular step but check it is accepted
    [InlineData(0, 10500, 9500)]       // no base price
    [InlineData(10000, 10315, 9685)]   // 3.15%: far from any step
    public void Irregular_bands_have_no_percent_except_wide_regular_ones(double yesterday, double upper, double lower)
    {
        var percent = BandPercentRules.NominalPercent(new BandSample(Day(0), (decimal)yesterday, (decimal)upper, (decimal)lower));
        if (upper == 12000) Assert.Equal(20m, percent);
        else Assert.Null(percent);
    }

    [Fact]
    public void Periods_start_at_the_first_sample_with_a_new_percent_and_the_last_stays_open()
    {
        var periods = BandPercentRules.Periods([(Day(0), 5m), (Day(10), 5m), (Day(11), null), (Day(20), 3m), (Day(30), 3m)]);
        Assert.Equal(2, periods.Count);
        Assert.Equal((Day(0), Day(19), 5m), (periods[0].From, periods[0].To!.Value, periods[0].Percent));
        Assert.Equal((Day(20), (DateOnly?)null, 3m), (periods[1].From, periods[1].To, periods[1].Percent));
    }

    [Fact]
    public async Task Sampler_finds_the_change_day_by_bisection_and_counts_calls()
    {
        // 100 market days; the market moved from 5% to 3% on day 57.
        var days = Enumerable.Range(0, 100).Select(Day).ToList();
        var source = new FakeSource(days);
        var limits = new FakeLimits(day => days.IndexOf(day) >= 57 ? 3m : 5m);
        var sampler = new BandSampler(source, limits, new FixedTime(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero)),
            (_, _) => Task.CompletedTask);

        var report = await sampler.RunAsync(new BandSamplingRequest(days[0], days[^1], ["IRO1"], StepMarketDays: 20), null, CancellationToken.None);

        var market = Assert.Single(report.Markets);
        Assert.Equal([new BandPeriodView(days[0], days[56], 5m), new BandPeriodView(days[57], null, 3m)], market.Periods);
        Assert.Equal(0, market.Disagreements);
        Assert.Equal(report.CallsMade, limits.Calls);
        Assert.True(report.CallsMade < 25, $"{report.CallsMade} calls");
        Assert.False(report.StoppedAtCallLimit);
    }

    [Fact]
    public async Task Sampler_stops_at_the_call_limit()
    {
        var days = Enumerable.Range(0, 100).Select(Day).ToList();
        var limits = new FakeLimits(_ => 5m);
        var sampler = new BandSampler(new FakeSource(days), limits, new FixedTime(DateTimeOffset.UnixEpoch), (_, _) => Task.CompletedTask);
        var report = await sampler.RunAsync(new BandSamplingRequest(days[0], days[^1], MaxCalls: 3), null, CancellationToken.None);
        Assert.Equal(3, report.CallsMade);
        Assert.True(report.StoppedAtCallLimit);
        Assert.NotNull(BandSampler.Validate(new BandSamplingRequest(Markets: ["IRO5"])));
    }

    [Fact]
    public void Applied_market_periods_are_part_of_the_data_version_and_empty_periods_change_nothing()
    {
        var none = AdjustedBarRefresher.DataVersion([], null);
        Assert.Equal(none, AdjustedBarRefresher.DataVersion([], null, []));
        var three = AdjustedBarRefresher.DataVersion([], null, [new PriceBandPeriod(Day(0), null, 3m)]);
        var five = AdjustedBarRefresher.DataVersion([], null, [new PriceBandPeriod(Day(0), null, 5m)]);
        Assert.NotEqual(none, three);
        Assert.NotEqual(three, five);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static DateOnly Day(int index) => new DateOnly(2020, 1, 1).AddDays(index);

    private sealed class FakeSource(IReadOnlyList<DateOnly> days) : IBandSamplingSource
    {
        public Task<IReadOnlyList<BandReference>> ReferencesAsync(string isinPrefix, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BandReference>>(
                [new BandReference(1, "a", days.Count, days[0], days[^1]), new BandReference(2, "b", days.Count, days[0], days[^1])]);

        public Task<IReadOnlyList<DateOnly>> MarketDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(days.Where(day => day >= from && day <= to).ToList());

        public Task<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>> BasePricesAsync(
            IReadOnlyCollection<long> insCodes, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>>(
                insCodes.ToDictionary(code => code, _ => (IReadOnlyDictionary<DateOnly, decimal>)days.ToDictionary(day => day, _ => 10000m)));
    }

    private sealed class FakeLimits(Func<DateOnly, decimal> percentOn) : IBookHistorySource
    {
        public int Calls;

        public Task<BookDayFetch> GetBestLimitsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ThresholdFetch> GetStaticThresholdAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            Calls++;
            var percent = percentOn(date);
            var key = int.Parse(date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return Task.FromResult(new ThresholdFetch(
                [new ThresholdRow(key - 1, 90000, 1, 1), new ThresholdRow(key, 90000, 10000 * (1 + percent / 100), 10000 * (1 - percent / 100))], 100, 1, null));
        }
    }
}
