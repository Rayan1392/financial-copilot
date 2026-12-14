using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 167, change «final-session-read» (BUG-079): the worker reads trades, indices and the option book once after the
/// close, bounded in attempts and time, and the practice session check does not follow it.
/// </summary>
public sealed class FinalSessionRead167Tests
{
    // Tuesday 2026-12-01, Tehran time.
    private static DateTimeOffset At(string time, int days = 0) =>
        new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(3.5)).AddDays(days).Add(TimeSpan.Parse(time));

    [Fact] // AC-01
    public async Task ReadsEachDatasetOnce_FromTheConfiguredTime()
    {
        var test = new Setup();

        await test.TickAsync(At("12:34:59"));
        Assert.Equal((0, 0, 0), test.Calls);
        await test.TickAsync(At("12:35"), At("12:36:30"), At("12:59"), At("13:00"), At("13:05"));

        Assert.Equal((1, 1, 1), test.Calls);
        Assert.Empty(test.Warnings);
    }

    [Fact] // AC-01
    public async Task ReadsAgainTheNextDay_AndNotOnThursdayOrFriday()
    {
        var test = new Setup();

        await test.TickAsync(At("12:40"), At("12:40", days: 1));
        Assert.Equal((2, 2, 2), test.Calls);
        await test.TickAsync(At("12:40", days: 2), At("12:40", days: 3));
        Assert.Equal((2, 2, 2), test.Calls);
        await test.TickAsync(At("12:40", days: 4));
        Assert.Equal((3, 3, 3), test.Calls);
    }

    [Fact] // AC-02
    public async Task AFailingDataset_IsTriedThreeTimesAMinuteApart_AndTheOthersAreRead()
    {
        var test = new Setup { Feed = { TradesFail = _ => true } };

        await test.TickAsync(At("12:35"), At("12:35:30"));
        Assert.Equal((1, 1, 1), test.Calls);
        await test.TickAsync(At("12:36"), At("12:36:59"));
        Assert.Equal((2, 1, 1), test.Calls);
        Assert.Empty(test.Warnings);
        await test.TickAsync(At("12:37"), At("12:38"), At("12:50"), At("13:00"));

        Assert.Equal((3, 1, 1), test.Calls);
        Assert.Contains("IntradayTrades", Assert.Single(test.Warnings), StringComparison.Ordinal);
    }

    [Fact] // AC-02
    public async Task ARetryThatSucceeds_EndsTheAttemptsWithoutAWarning()
    {
        var test = new Setup { Feed = { TradesFail = attempt => attempt == 1 } };

        await test.TickAsync(At("12:35"), At("12:36"), At("12:37"), At("13:01"));

        Assert.Equal((2, 1, 1), test.Calls);
        Assert.Empty(test.Warnings);
        Assert.Contains(test.Log.Entries, entry => entry.Level == LogLevel.Information &&
            entry.Text.Contains("final read of IntradayTrades: attempt 2 of 3 Succeeded", StringComparison.Ordinal));
    }

    [Fact] // AC-02
    public async Task NothingIsTriedAfterTheWindow_AndTheDayIsWarnedOnce()
    {
        var test = new Setup { Feed = { TradesFail = _ => true } };

        await test.TickAsync(At("12:59:30"), At("13:00:30"), At("13:01:30"), At("17:30"));

        Assert.Equal((1, 1, 1), test.Calls);
        Assert.Single(test.Warnings);
    }

    [Fact]
    public async Task AWorkerBusyThroughTheWindow_WarnsForEveryDataset()
    {
        var test = new Setup();

        await test.TickAsync(At("12:34"), At("13:10"));

        Assert.Equal((0, 0, 0), test.Calls);
        Assert.Equal(3, test.Warnings.Count);
    }

    [Fact]
    public async Task AStartAfterTheWindow_NeitherReadsNorWarns()
    {
        var test = new Setup();

        await test.TickAsync(At("13:00"), At("16:59"));

        Assert.Equal((0, 0, 0), test.Calls);
        Assert.Empty(test.Warnings);
    }

    [Fact]
    public async Task AnAnswerWithoutRows_IsNotAReadOfTheClose()
    {
        var test = new Setup { Feed = { Rows = 0 } };

        await test.TickAsync(At("12:35"), At("12:36"), At("12:37"));

        Assert.Equal((3, 3, 1), test.Calls);
        Assert.Equal(2, test.Warnings.Count);
    }

    [Fact] // FR2
    public async Task ASyncThatIsNotOperational_IsNeitherCalledNorWarnedAbout()
    {
        var test = new Setup { Feed = { IsOperational = false }, Book = { IsOperational = false } };

        await test.TickAsync(At("12:35"), At("12:36"), At("13:01"));

        Assert.Equal((0, 0, 0), test.Calls);
        Assert.Empty(test.Warnings);
        Assert.DoesNotContain(test.Log.Entries, entry => entry.Text.Contains("final read", StringComparison.Ordinal));
    }

    [Fact] // AC-02: the end-of-day block is not delayed or stopped.
    public async Task AFailingFinalRead_DoesNotStopTheEndOfDayBlock()
    {
        var test = new Setup { Feed = { TradesFail = _ => true }, Book = { Fails = true } };

        await test.TickAsync(At("12:35"), At("12:36"), At("12:37"), At("17:00"));

        Assert.Equal(1, test.Feed.EndOfDayRuns);
    }

    [Fact] // AC-03
    public async Task ThePracticeSessionCheck_FollowsTheSessionReadOnly()
    {
        var test = new Setup();

        await test.TickAsync(At("12:29:30"));
        Assert.Equal((1, 1), (test.Book.SessionReads, test.Practice.Runs));
        await test.TickAsync(At("12:35"));

        Assert.Equal((1, 1, 1), (test.Book.SessionReads, test.Book.FinalReads, test.Practice.Runs));
    }

    [Fact] // AC-01
    public async Task TheBookIsReadOnlyWithItsSwitch()
    {
        var test = new Setup { OrderBookEnabled = false };

        await test.TickAsync(At("12:35"), At("13:01"));

        Assert.Equal((1, 1, 0), test.Calls);
        Assert.Empty(test.Warnings);
    }

    [Fact] // AC-05
    public async Task SwitchedOff_TheWorkerCallsWhatItCalledBefore()
    {
        var test = new Setup { FinalReadEnabled = false };

        await test.TickAsync(At("12:30"), At("12:35"), At("12:59"), At("13:01"));

        Assert.Equal((1, 1), (test.Feed.Trades, test.Feed.Indices)); // the session read of 12:30
        Assert.Equal((1, 0), (test.Book.SessionReads, test.Book.FinalReads));
        Assert.Empty(test.Warnings);
    }

    [Fact] // Feature 207: from 1405/10/08 the close is 13:00 and the window 13:05–13:30.
    public async Task FromTheNewHours_TheReadFollowsTheLaterClose()
    {
        var test = new Setup();
        // 2026-12-29 is 28 days after 2026-12-01.
        await test.TickAsync(At("13:01", days: 28), At("13:04:59", days: 28));
        Assert.Equal((0, 0, 0), test.Calls);
        await test.TickAsync(At("13:05", days: 28), At("13:29", days: 28), At("13:31", days: 28));

        Assert.Equal((1, 1, 1), test.Calls);
        Assert.Empty(test.Warnings);
    }

    [Fact] // Feature 207: the session read keeps going until 13:00 from 1405/10/08, and not after 12:30 the day before.
    public async Task TheSessionRead_FollowsTheDaysClose()
    {
        var before = new Setup { FinalReadEnabled = false };
        await before.TickAsync(At("12:45", days: 27));
        Assert.Equal((0, 0), (before.Feed.Trades, before.Book.SessionReads));

        var after = new Setup { FinalReadEnabled = false };
        await after.TickAsync(At("12:45", days: 28));
        Assert.Equal((1, 1), (after.Feed.Trades, after.Book.SessionReads));
    }

    [Theory] // AC-05
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("29", true)]
    [InlineData("30", false)]
    [InlineData(null, true)]
    public void TheConfiguredTime_StaysBetweenTheSessionAndTheWindowsEnd(string? minutes, bool valid)
    {
        var options = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Enabled", "true"), .. minutes is null ? [] : new KeyValuePair<string, string?>[] { new("FinalReadMinutesAfterClose", minutes) }])
            .Build().Get<TsetmcPollingOptions>()!;

        Assert.Equal(valid, options.HasValidFinalRead);
        Assert.True(options.FinalReadEnabled);
    }

    private sealed class Setup
    {
        private readonly Clock _clock = new();
        private TsetmcPollingWorker? _worker;

        public FakeFeed Feed { get; } = new();
        public FakeBook Book { get; } = new();
        public FakePractice Practice { get; } = new();
        public ListLogger Log { get; } = new();
        public bool OrderBookEnabled { get; init; } = true;
        public bool FinalReadEnabled { get; init; } = true;

        public (int Trades, int Indices, int Book) Calls => (Feed.Trades, Feed.Indices, Book.FinalReads);

        public List<string> Warnings =>
            Log.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Text).ToList();

        public async Task TickAsync(params DateTimeOffset[] times)
        {
            _worker ??= new TsetmcPollingWorker(
                new ServiceCollection()
                    .AddSingleton<ITsetmcDirectFeedSyncService>(Feed)
                    .AddSingleton<IOptionMarketSyncService>(Book)
                    .AddSingleton<IRunPracticeSessionCheckUseCase>(Practice)
                    .BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new TsetmcPollingOptions
                {
                    Enabled = true, OptionOrderBookEnabled = OrderBookEnabled, FinalReadEnabled = FinalReadEnabled
                }),
                _clock, Log, new OptionPracticeOptions { EndOfDayEnabled = true, SessionFillEnabled = true });
            foreach (var time in times)
            {
                _clock.Now = time.ToUniversalTime();
                await _worker.RunTickAsync(CancellationToken.None);
            }
        }
    }

    private sealed class FakeFeed : ITsetmcDirectFeedSyncService
    {
        public bool IsOperational { get; set; } = true;
        public Func<int, bool> TradesFail { get; set; } = _ => false;
        public int Rows { get; set; } = 10;
        public int Trades { get; private set; }
        public int Indices { get; private set; }
        public int EndOfDayRuns { get; private set; }

        public Task<TsetmcSyncResult> SynchronizeIntradayTradesAsync(CancellationToken cancellationToken) =>
            TradesFail(++Trades) ? throw new TimeoutException("test failure") : Result("IntradayTrades");

        public Task<TsetmcSyncResult> SynchronizeIntradayIndicesAsync(CancellationToken cancellationToken)
        {
            Indices++;
            return Result("IntradayIndices");
        }

        public Task<TsetmcSyncResult> SynchronizeInstrumentsAsync(CancellationToken cancellationToken)
        {
            EndOfDayRuns++;
            return Result("Instruments");
        }

        public Task<TsetmcSyncResult> SynchronizeDailyTradesAsync(CancellationToken cancellationToken) => Result("DailyTrades");

        public Task<TsetmcSyncResult> SynchronizeDailyIndicesAsync(CancellationToken cancellationToken) => Result("DailyIndices");

        private Task<TsetmcSyncResult> Result(string dataset) =>
            Task.FromResult(new TsetmcSyncResult(dataset, Rows, Rows, TimeSpan.Zero));
    }

    private sealed class FakeBook : IOptionMarketSyncService
    {
        public bool IsOperational { get; set; } = true;
        public bool Fails { get; set; }
        public int SessionReads { get; private set; }
        public int FinalReads { get; private set; }

        public Task<OptionMarketSyncResult> SynchronizeContractsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<OptionMarketSyncResult> SynchronizeOrderBookAsync(CancellationToken cancellationToken)
        {
            SessionReads++;
            return Task.FromResult<OptionMarketSyncResult>(null!);
        }

        public Task<OptionMarketSyncResult> SynchronizeFinalOrderBookAsync(CancellationToken cancellationToken)
        {
            FinalReads++;
            return Fails ? throw new TimeoutException("test failure") : Task.FromResult<OptionMarketSyncResult>(null!);
        }
    }

    private sealed class FakePractice : IRunPracticeSessionCheckUseCase
    {
        public int Runs { get; private set; }

        public Task<PracticeSessionCheckResult> ExecuteAsync(DateTimeOffset syncStartedAt, CancellationToken cancellationToken)
        {
            Runs++;
            return Task.FromResult(new PracticeSessionCheckResult(
                0, 0, 0, 0, new Dictionary<PracticeOrderOutcome, int>(), false, TimeSpan.Zero));
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ListLogger : ILogger<TsetmcPollingWorker>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
