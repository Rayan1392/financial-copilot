using System.Data;
using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Technical;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 0, step A: the read-only TSETMC history-depth probe.</summary>
public sealed class TechnicalHistoryProbe199Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PlanDates_FourPerJalaliYear_UsesDay20OfFarvardinAndDay15OfOtherMonths()
    {
        // Jalali 1404 = 2025-03-21 .. 2026-03-20.
        var dates = TechnicalHistoryProbe.PlanDates(new DateOnly(2025, 3, 21), new DateOnly(2026, 3, 20), 4);

        Assert.Equal(["1404/01/20", "1404/04/15", "1404/07/15", "1404/10/15"], dates.Select(TechnicalHistoryProbe.ToJalali));
        Assert.Equal(dates.OrderBy(date => date), dates);
    }

    [Fact]
    public void PlanDates_KeepsOnlyDatesInsideTheRange()
    {
        var dates = TechnicalHistoryProbe.PlanDates(new DateOnly(2025, 8, 1), new DateOnly(2025, 12, 1), 12);

        Assert.All(dates, date => Assert.InRange(date, new DateOnly(2025, 8, 1), new DateOnly(2025, 12, 1)));
        Assert.Equal(4, dates.Count);
    }

    [Theory]
    [InlineData(0, 10, 0, "SamplesPerYear")]
    [InlineData(4, 0, 0, "MaxCalls")]
    [InlineData(4, 10, -1, "DelayBetweenCallsMs")]
    public void Validate_RejectsOutOfRangeValues(int samples, int maxCalls, int delay, string field)
    {
        var reason = TechnicalHistoryProbe.Validate(new TechnicalHistoryProbeRequest(SamplesPerYear: samples, MaxCalls: maxCalls, DelayBetweenCallsMs: delay));

        Assert.NotNull(reason);
        Assert.Contains(field, reason);
    }

    [Fact]
    public void Validate_RejectsDuplicateOrUnknownFlows()
    {
        Assert.NotNull(TechnicalHistoryProbe.Validate(new TechnicalHistoryProbeRequest(Flows: [1, 1])));
        Assert.NotNull(TechnicalHistoryProbe.Validate(new TechnicalHistoryProbeRequest(Flows: [8])));
        Assert.Null(TechnicalHistoryProbe.Validate(new TechnicalHistoryProbeRequest(Flows: [1, 2])));
    }

    [Fact]
    public async Task Run_SkipsWeekendAndHolidayToTheFirstTradingDay_ThenReadsOtherFlowsAndIndices()
    {
        // 1404/07/15 = 2025-10-07 (Tuesday). Make it a holiday; 2025-10-08 (Wednesday) trades.
        var holiday = new DateOnly(2025, 10, 7);
        var tradingDay = new DateOnly(2025, 10, 8);
        var source = new FakeSource(date => date == tradingDay ? new DailyTradeSample(100, 90, 80, 100, 99) : Empty);
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), NoDelay);

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(holiday, holiday, 4, [1, 2], IncludeColumnCheck: false), null, CancellationToken.None);

        var date = Assert.Single(report.Dates);
        Assert.Equal(tradingDay, date.TradingDate);
        Assert.Equal([1, 2], date.Flows.Select(flow => (int)flow.Flow));
        Assert.Equal([(holiday, (byte)1), (tradingDay, (byte)1), (tradingDay, (byte)2)], source.TradeCalls);
        Assert.Equal([tradingDay], source.IndexCalls);
        Assert.Equal(tradingDay, report.EarliestDateWithTrades);
        Assert.Equal(tradingDay, report.EarliestDateWithOhlc);
        Assert.Equal(4, report.CallsMade);
    }

    [Fact]
    public async Task Run_NoTradingDayWithinFiveWeekdays_RecordsNoTradingDateAndReadsNothingElse()
    {
        var source = new FakeSource(_ => Empty);
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), NoDelay);
        var planned = new DateOnly(2018, 4, 9);

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(planned, planned, 4, [1, 2], IncludeColumnCheck: false), null, CancellationToken.None);

        var date = Assert.Single(report.Dates);
        Assert.Null(date.TradingDate);
        Assert.Equal(TechnicalHistoryProbe.MaxHolidayAttempts, source.TradeCalls.Count);
        Assert.All(source.TradeCalls, call => Assert.False(TechnicalHistoryProbe.IsWeekend(call.Date)));
        Assert.Empty(source.IndexCalls);
        Assert.Null(report.EarliestDateWithTrades);
    }

    [Fact]
    public async Task Run_StopsAtTheCallLimitAndSaysSo()
    {
        var source = new FakeSource(_ => new DailyTradeSample(10, 10, 10, 10, 10));
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), NoDelay);

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(new DateOnly(2020, 3, 20), new DateOnly(2026, 3, 19), 4, MaxCalls: 7), null, CancellationToken.None);

        Assert.Equal(7, report.CallsMade);
        Assert.True(report.StoppedAtCallLimit);
        Assert.Equal(7, source.TradeCalls.Count + source.IndexCalls.Count + source.ColumnCalls.Count);
    }

    [Fact]
    public async Task Run_AFailedCallIsRecordedAndTheProbeGoesOn()
    {
        var tradingDay = new DateOnly(2025, 10, 7);
        var source = new FakeSource(_ => new DailyTradeSample(10, 10, 0, 10, 10)) { FailFlow = 2 };
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), NoDelay);

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(tradingDay, tradingDay, 4, [1, 2, 4], IncludeColumnCheck: false), null, CancellationToken.None);

        var flows = Assert.Single(report.Dates).Flows;
        Assert.Contains("boom", flows.Single(flow => flow.Flow == 2).Error);
        Assert.NotNull(flows.Single(flow => flow.Flow == 4).Sample);
        Assert.Null(report.EarliestDateWithOhlc);
        var year = report.Years.Single(summary => summary.Flow == 2);
        Assert.Equal(1, year.Errors);
    }

    [Fact]
    public async Task Run_SummarisesPerJalaliYearAndFlow_AndListsVolumeColumns()
    {
        var source = new FakeSource(_ => new DailyTradeSample(200, 190, 150, 200, 198))
        {
            Columns = ["InsCode", "LVal18AFC", "BaseVol", "QTotTran5J", "MaxVolume", "ZTitad"]
        };
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), NoDelay);

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(new DateOnly(2025, 3, 21), new DateOnly(2026, 3, 20), 2, [1]), null, CancellationToken.None);

        var year = Assert.Single(report.Years);
        Assert.Equal(1404, year.JalaliYear);
        Assert.Equal(2, year.SampleDates);
        Assert.Equal(400, year.Rows);
        Assert.Equal(75.0m, year.OhlcCompletenessPercent);
        Assert.Equal(TechnicalHistoryProbe.ColumnChecks.Count, report.Columns.Count);
        Assert.All(report.Columns, columns => Assert.Equal(["BaseVol", "MaxVolume"], columns.VolumeColumns));
        var indices = Assert.Single(report.IndexYears);
        Assert.Equal(2, indices.DatesWithRows);
    }

    [Fact]
    public async Task Run_CancelledReturnsThePartialReport()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new FakeSource(_ => new DailyTradeSample(10, 10, 10, 10, 10)) { AfterTrade = () => cancellation.Cancel() };
        var probe = new TechnicalHistoryProbe(source, new FixedTime(Now), (_, token) => Task.Delay(0, token));

        var report = await probe.RunAsync(
            new TechnicalHistoryProbeRequest(new DateOnly(2024, 3, 20), new DateOnly(2026, 3, 19), 4, [1, 2]), null, cancellation.Token);

        Assert.True(report.Cancelled);
        Assert.NotNull(report.FinishedAt);
    }

    [Fact]
    public void Summarise_CountsRowsInstrumentsAndOhlcCompleteness()
    {
        var day = new DateOnly(2025, 10, 7);
        TsetmcDailyTradeRecord Row(long code, decimal first, decimal min, decimal max) =>
            new(code, "x", day, 100, 101, 99, first, min, max, 1, 10, 1000, 100_000);

        var sample = TsetmcTechnicalHistorySource.Summarise([Row(1, 98, 97, 102), Row(1, 98, 97, 102), Row(2, 0, 0, 0)]);

        Assert.Equal(new DailyTradeSample(3, 2, 2, 3, 3), sample);
    }

    [Fact]
    public void ColumnNames_ListsEachColumnOnceAcrossTables()
    {
        var ds = new DataSet();
        var first = ds.Tables.Add("a");
        first.Columns.Add("InsCode");
        first.Columns.Add("BaseVol");
        var second = ds.Tables.Add("b");
        second.Columns.Add("InsCode");
        second.Columns.Add("ZTitad");

        Assert.Equal(["InsCode", "BaseVol", "ZTitad"], TsetmcWebServiceClient.ColumnNames(ds));
    }

    private static readonly DailyTradeSample Empty = new(0, 0, 0, 0, 0);

    private static Task NoDelay(TimeSpan _, CancellationToken __) => Task.CompletedTask;

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSource(Func<DateOnly, DailyTradeSample> trades) : ITechnicalHistorySource
    {
        public List<(DateOnly Date, byte Flow)> TradeCalls { get; } = [];
        public List<DateOnly> IndexCalls { get; } = [];
        public List<(string Method, byte Flow)> ColumnCalls { get; } = [];
        public byte? FailFlow { get; init; }
        public Action? AfterTrade { get; init; }
        public IReadOnlyList<string> Columns { get; init; } = ["InsCode"];

        public Task<DailyTradeSample> GetDailyTradeSampleAsync(DateOnly date, byte flow, CancellationToken cancellationToken)
        {
            TradeCalls.Add((date, flow));
            AfterTrade?.Invoke();
            if (flow == FailFlow)
                throw new InvalidOperationException("boom");
            return Task.FromResult(trades(date));
        }

        public Task<DailyIndexSample> GetDailyIndexSampleAsync(DateOnly date, CancellationToken cancellationToken)
        {
            IndexCalls.Add(date);
            return Task.FromResult(new DailyIndexSample(40, 38));
        }

        public Task<IReadOnlyList<string>> GetResponseColumnsAsync(string method, byte flow, CancellationToken cancellationToken)
        {
            ColumnCalls.Add((method, flow));
            return Task.FromResult(Columns);
        }
    }
}
