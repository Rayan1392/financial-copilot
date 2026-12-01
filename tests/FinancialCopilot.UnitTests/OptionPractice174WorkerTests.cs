using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 174: the polling worker calls the practice only after the step it depends on succeeded, only when its switch
/// is on, and goes on when the practice fails.
/// </summary>
public sealed class OptionPractice174WorkerTests
{
    private static readonly DateOnly Date = new(2026, 12, 1);

    // Tuesday 17:05 and 10:00 Tehran time: only the end-of-day block, or only the intraday block, runs.
    private const string Evening = "2026-12-01T13:35:00Z";
    private const string Morning = "2026-12-01T06:30:00Z";

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    public async Task EndOfDay_FollowsASnapshotWhenSwitchedOn(bool practiceEnabled, bool snapshotEnabled, int expectedRuns)
    {
        var test = new Setup { Options = new() { EndOfDayEnabled = practiceEnabled }, Polling = new() { OptionAnalyticsSnapshotEnabled = snapshotEnabled } };
        await test.RunOnceAsync(Evening);
        Assert.Equal(Enumerable.Repeat(Date, expectedRuns), test.EndOfDay.Dates);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task EndOfDay_IsSkippedWhenTheSnapshotFailedOrHadNoDate(bool throws, bool withoutDate)
    {
        var test = new Setup { Snapshot = new() { Throws = throws, WithoutDate = withoutDate } };
        await test.RunOnceAsync(Evening);
        Assert.Empty(test.EndOfDay.Dates);
    }

    [Fact]
    public async Task EndOfDay_Failing_DoesNotStopTheLoop()
    {
        var test = new Setup { EndOfDay = new() { Throws = true } };
        var worker = await test.RunOnceAsync(Evening);
        Assert.Single(test.EndOfDay.Dates);
        Assert.Null(worker.ExecuteTask?.Exception);
    }

    [Fact]
    public async Task EndOfDay_WarnsWhenThePracticeIsBehindTheSnapshots()
    {
        var test = new Setup { EndOfDay = new() { NewestSnapshot = Date.AddDays(1) } };
        await test.RunOnceAsync(Evening);
        Assert.Contains(test.Log.Entries, entry => entry.Level == LogLevel.Warning && entry.Text.Contains("behind", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)] // the session check needs the end-of-day run
    [InlineData(false, true, 0)]
    public async Task SessionCheck_FollowsAnOrderBookSyncWhenSwitchedOn(bool session, bool endOfDay, int expectedRuns)
    {
        var test = new Setup { Options = new() { SessionFillEnabled = session, EndOfDayEnabled = endOfDay } };
        await test.RunOnceAsync(Morning);
        Assert.Equal(1, test.Sync.OrderBooks);
        Assert.Equal(expectedRuns, test.Session.Starts.Count);
    }

    [Fact]
    public async Task SessionCheck_ReceivesTheMomentBeforeTheSync()
    {
        var test = new Setup();
        await test.RunOnceAsync(Morning);
        Assert.True(Assert.Single(test.Session.Starts) < test.Sync.OrderBookAt);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task SessionCheck_IsSkippedWhenTheSyncFailedOrDidNotRun(bool throws, bool operational)
    {
        var test = new Setup { Sync = new() { Throws = throws, IsOperational = operational } };
        await test.RunOnceAsync(Morning);
        Assert.Empty(test.Session.Starts);
    }

    [Fact]
    public async Task SessionCheck_Failing_DoesNotStopTheLoop()
    {
        var test = new Setup { Session = new() { Throws = true } };
        var worker = await test.RunOnceAsync(Morning);
        Assert.Single(test.Session.Starts);
        Assert.Null(worker.ExecuteTask?.Exception);
    }

    [Fact]
    public async Task SwitchedOff_ThePracticeIsNeverResolved()
    {
        var test = new Setup { Options = new(), WithoutPractice = true };
        await test.RunOnceAsync(Morning);
        await test.RunOnceAsync(Evening);
        Assert.DoesNotContain(test.Log.Entries, entry => entry.Text.Contains("practice", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class Setup
    {
        public OptionPracticeOptions Options { get; init; } = new() { EndOfDayEnabled = true, SessionFillEnabled = true };
        public TsetmcPollingOptions Polling { get; init; } = new() { OptionAnalyticsSnapshotEnabled = true };
        public FakeEndOfDay EndOfDay { get; init; } = new();
        public FakeSession Session { get; init; } = new();
        public FakeSnapshot Snapshot { get; init; } = new();
        public FakeSync Sync { get; init; } = new();
        public bool WithoutPractice { get; init; }
        public ListLogger Log { get; } = new();

        public async Task<TsetmcPollingWorker> RunOnceAsync(string utc)
        {
            var clock = new TickingClock(DateTimeOffset.Parse(utc));
            Sync.Clock = clock;
            var services = new ServiceCollection()
                .AddSingleton<IOptionDailyAnalyticsSnapshotUseCase>(Snapshot)
                .AddSingleton<IOptionMarketSyncService>(Sync);
            if (!WithoutPractice)
                services.AddSingleton<IRunPracticeEndOfDayUseCase>(EndOfDay).AddSingleton<IRunPracticeSessionCheckUseCase>(Session);
            var worker = new TsetmcPollingWorker(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                Microsoft.Extensions.Options.Options.Create(new TsetmcPollingOptions
                {
                    Enabled = true, OptionOrderBookEnabled = true,
                    OptionAnalyticsSnapshotEnabled = Polling.OptionAnalyticsSnapshotEnabled
                }),
                clock,
                Log,
                Options);
            // The first iteration runs to the timer wait without yielding, because every fake answers at once.
            await worker.StartAsync(CancellationToken.None);
            for (var i = 0; i < 40 && worker.ExecuteTask is null; i++) await Task.Delay(25);
            await Task.Delay(200);
            await worker.StopAsync(CancellationToken.None);
            return worker;
        }
    }

    private sealed class FakeEndOfDay : IRunPracticeEndOfDayUseCase
    {
        public bool Throws { get; init; }
        public DateOnly? NewestSnapshot { get; init; }
        public List<DateOnly> Dates { get; } = [];

        public Task<PracticeEndOfDayResult> ExecuteAsync(DateOnly date, CancellationToken cancellationToken)
        {
            Dates.Add(date);
            return Throws
                ? throw new InvalidOperationException("test failure")
                : Task.FromResult(new PracticeEndOfDayResult(
                    date, NewestSnapshot, 0, 0, new Dictionary<PracticeOrderOutcome, int>(), 0, 0, false, TimeSpan.Zero));
        }
    }

    private sealed class FakeSession : IRunPracticeSessionCheckUseCase
    {
        public bool Throws { get; init; }
        public List<DateTimeOffset> Starts { get; } = [];

        public Task<PracticeSessionCheckResult> ExecuteAsync(DateTimeOffset syncStartedAt, CancellationToken cancellationToken)
        {
            Starts.Add(syncStartedAt);
            return Throws
                ? throw new InvalidOperationException("test failure")
                : Task.FromResult(new PracticeSessionCheckResult(
                    1, 1, 0, 0, new Dictionary<PracticeOrderOutcome, int> { [PracticeOrderOutcome.Filled] = 1 }, false, TimeSpan.Zero));
        }
    }

    private sealed class FakeSnapshot : IOptionDailyAnalyticsSnapshotUseCase
    {
        public bool Throws { get; init; }
        public bool WithoutDate { get; init; }

        public Task<OptionSnapshotRunResult> ExecuteAsync(DateOnly? tradingDate, CancellationToken cancellationToken) =>
            Throws
                ? throw new InvalidOperationException("test failure")
                : Task.FromResult(OptionSnapshotRunResult.Empty(
                    WithoutDate ? null : Date, OptionSnapshotSource.EndOfDay, TimeSpan.Zero));
    }

    private sealed class FakeSync : IOptionMarketSyncService
    {
        public bool Throws { get; init; }
        public bool IsOperational { get; init; } = true;
        public TimeProvider Clock { get; set; } = TimeProvider.System;
        public int OrderBooks { get; private set; }
        public DateTimeOffset OrderBookAt { get; private set; }

        public Task<OptionMarketSyncResult> SynchronizeContractsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<OptionMarketSyncResult> SynchronizeOrderBookAsync(CancellationToken cancellationToken)
        {
            OrderBooks++;
            OrderBookAt = Clock.GetUtcNow();
            return Throws ? throw new InvalidOperationException("test failure") : Task.FromResult<OptionMarketSyncResult>(null!);
        }

        public Task<OptionMarketSyncResult> SynchronizeFinalOrderBookAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>One tick later at every reading, so an order of readings can be asserted.</summary>
    private sealed class TickingClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now = _now.AddTicks(1);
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
