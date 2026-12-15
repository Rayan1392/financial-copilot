using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using FinancialCopilot.Infrastructure.Financial.Technical;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 0: read-only probe of TSETMC's per-day order book and price limits.</summary>
public sealed class BookHistoryProbe199Tests
{
    // Saturday 2026-12-12 12:00 Tehran → yesterday is Friday 12-11, so the first sampled weekday is Wednesday 12-09.
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 8, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    private static BookEventRow Row(long refId, int time, int level, long bidVolume, decimal bidPrice, decimal askPrice, long askVolume) =>
        new(refId, time, level, bidVolume, 1, bidPrice, askPrice, 1, askVolume);

    [Fact]
    public void BookAt_ReplaysDeltasAndIgnoresEventsAfterTheClose()
    {
        IReadOnlyList<BookEventRow> rows =
        [
            Row(1, 90000, 1, 100, 1000, 1010, 50),
            Row(1, 90000, 2, 200, 990, 1020, 60),
            Row(2, 100000, 1, 150, 1000, 1010, 40), // level 1 changes, level 2 carried forward
            Row(3, 130000, 1, 999, 1100, 0, 0)       // next-session order
        ];

        var book = OrderBookReplay.BookAt(rows, OrderBookReplay.SessionCloseOn(new DateOnly(2026, 12, 13)));

        Assert.NotNull(book);
        Assert.Equal(100000, book.Value.Time);
        Assert.Equal([150L, 200L], book.Value.Levels.Select(level => level.BidVolume));
        Assert.Equal(3, OrderBookReplay.CountSnapshots(rows));
    }

    [Theory] // Feature 207: 12:30 until 1405/10/07, 13:00 from 1405/10/08.
    [InlineData("2026-12-28", 123000)]
    [InlineData("2026-12-29", 130000)]
    public void SessionClose_FollowsTheDayOfTheBook(string date, int expected) =>
        Assert.Equal(expected, OrderBookReplay.SessionCloseOn(DateOnly.Parse(date)));

    [Fact]
    public void Summarise_BestBidAtUpperLimitWithOnlyUntradableAsks_IsBuyQueue()
    {
        // Upper limit 30200: the ask at 30500 is above it and cannot trade today.
        IReadOnlyList<BookEventRow> levels = [Row(1, 122500, 1, 906378, 30200, 30500, 182), Row(1, 122500, 2, 660298, 30190, 30530, 182)];

        var summary = OrderBookReplay.Summarise(122500, levels, upper: 30200, lower: 28460);

        Assert.Equal(OrderBookReplay.BuyQueue, summary.Queue);
        Assert.Equal(906378, summary.QueueVolume);
    }

    [Fact]
    public void Summarise_TradableAskBelowTheLimit_IsNoQueue()
    {
        IReadOnlyList<BookEventRow> levels = [Row(1, 122500, 1, 1000, 30200, 30200, 10)];

        Assert.Null(OrderBookReplay.Summarise(122500, levels, upper: 30200, lower: 28460).Queue);
        Assert.Null(OrderBookReplay.Summarise(122500, levels, upper: null, lower: null).Queue);
    }

    [Fact]
    public void Summarise_BestAskAtLowerLimitWithNoBid_IsSellQueue()
    {
        IReadOnlyList<BookEventRow> levels = [Row(1, 122900, 1, 0, 0, 28460, 5000), Row(1, 122900, 2, 0, 0, 28470, 100)];

        var summary = OrderBookReplay.Summarise(122900, levels, upper: 30200, lower: 28460);

        Assert.Equal(OrderBookReplay.SellQueue, summary.Queue);
        Assert.Equal(5000, summary.QueueVolume);
    }

    [Fact]
    public void LimitsOn_TakesTheLatestRecordOfThatDayOnly()
    {
        IReadOnlyList<ThresholdRow> rows = [new(20261103, 1, 29420, 27720), new(20261104, 60721, 30200, 28460), new(20261104, 1, 1, 1)];

        Assert.Equal((30200m, 28460m), OrderBookReplay.LimitsOn(rows, new DateOnly(2026, 11, 4)));
        Assert.Equal((null, null), OrderBookReplay.LimitsOn(rows, new DateOnly(2026, 11, 5)));
    }

    [Fact]
    public void Validate_RejectsOutOfRangeRequests()
    {
        Assert.NotNull(BookHistoryProbe.Validate(new BookHistoryProbeRequest(MaxCalls: 0)));
        Assert.NotNull(BookHistoryProbe.Validate(new BookHistoryProbeRequest(DelayBetweenCallsMs: 10)));
        Assert.NotNull(BookHistoryProbe.Validate(new BookHistoryProbeRequest(InstrumentCodes: [])));
        Assert.NotNull(BookHistoryProbe.Validate(new BookHistoryProbeRequest(DaysBack: [-1])));
        Assert.Null(BookHistoryProbe.Validate(new BookHistoryProbeRequest()));
    }

    [Fact]
    public async Task Run_StepsBackOverAnEmptyDay_ThenReadsThatDaysLimits()
    {
        var tuesday = new DateOnly(2026, 12, 8);
        var source = new FakeSource(date => date == tuesday
            ? [Row(1, 122500, 1, 500, 30200, 30500, 10)]
            : []);
        var probe = new BookHistoryProbe(source, new FixedTime(Now), (_, _) => Task.CompletedTask);

        var report = await probe.RunAsync(new BookHistoryProbeRequest(InstrumentCodes: [1], DaysBack: [0]), null, CancellationToken.None);

        var sample = Assert.Single(report.Samples);
        Assert.Equal(Wednesday, sample.RequestedDate);
        Assert.Equal(tuesday, sample.Date);
        Assert.Equal(OrderBookReplay.BuyQueue, sample.Close?.Queue);
        Assert.Equal([(1L, Wednesday), (1L, tuesday)], source.BookCalls);
        Assert.Equal([tuesday], source.ThresholdCalls);
        Assert.Equal(3, report.CallsMade);
        Assert.Equal(tuesday, report.EarliestDateWithBook);
        Assert.Equal(1, Assert.Single(report.Ages).Queues);
    }

    [Fact]
    public async Task Run_StopsAtTheCallLimit()
    {
        var source = new FakeSource(_ => []);
        var probe = new BookHistoryProbe(source, new FixedTime(Now), (_, _) => Task.CompletedTask);

        var report = await probe.RunAsync(new BookHistoryProbeRequest(MaxCalls: 7), null, CancellationToken.None);

        Assert.True(report.StoppedAtCallLimit);
        Assert.Equal(7, report.CallsMade);
        Assert.Null(report.EarliestDateWithBook);
    }

    [Fact]
    public void CdnParse_ReadsTsetmcFieldNamesAndRejectsAMissingList()
    {
        const string json = """{"bestLimitsHistory":[{"idn":0,"dEven":0,"hEven":122459,"refID":16373054501,"number":1,"qTitMeDem":905771,"zOrdMeDem":122,"pMeDem":30200.0,"pMeOf":30500.0,"zOrdMeOf":1,"qTitMeOf":182}]}""";

        var rows = TsetmcBookHistoryCdnClient.Parse<TsetmcBookHistoryCdnClient.BookJsonRow>(json, "bestLimitsHistory", out var error);

        Assert.Null(error);
        var row = Assert.Single(rows!);
        Assert.Equal(16373054501, row.RefId);
        Assert.Equal(905771, row.QTitMeDem);
        Assert.Null(TsetmcBookHistoryCdnClient.Parse<TsetmcBookHistoryCdnClient.BookJsonRow>("{}", "bestLimitsHistory", out error));
        Assert.NotNull(error);
    }

    private sealed class FakeSource(Func<DateOnly, IReadOnlyList<BookEventRow>> book) : IBookHistorySource
    {
        public List<(long, DateOnly)> BookCalls { get; } = [];
        public List<DateOnly> ThresholdCalls { get; } = [];

        public Task<BookDayFetch> GetBestLimitsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            BookCalls.Add((instrumentCode, date));
            return Task.FromResult(new BookDayFetch(book(date), 100, 5, null));
        }

        public Task<ThresholdFetch> GetStaticThresholdAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            ThresholdCalls.Add(date);
            var day = date.Year * 10_000 + date.Month * 100 + date.Day;
            return Task.FromResult(new ThresholdFetch([new ThresholdRow(day, 60000, 30200, 28460)], 50, 2, null));
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
