using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 177: the market watch worker reads inside its window, compares only while the web service is polling,
/// makes no call when switched off, and goes on when a read or a comparison fails.
/// </summary>
public sealed class TsetmcMarketWatch177WorkerTests
{
    // Tuesday 2026-12-01 in Tehran time (UTC+03:30); Thursday 2026-12-03 has no session.
    private const string TuesdayMorning = "2026-12-01T06:30:00Z";      // 10:00
    private const string TuesdayAfterClose = "2026-12-01T09:10:00Z";   // 12:40
    private const string TuesdayAfterWindow = "2026-12-01T09:20:00Z";  // 12:50
    private const string TuesdayBeforeOpen = "2026-12-01T05:20:00Z";   // 08:50
    private const string ThursdayMorning = "2026-12-03T06:30:00Z";     // 10:00

    [Theory]
    [InlineData(TuesdayMorning, 1, 1)]
    [InlineData(TuesdayAfterClose, 1, 0)]     // still read until 12:45, no longer compared with the closed web service
    [InlineData(TuesdayAfterWindow, 0, 0)]
    [InlineData(TuesdayBeforeOpen, 0, 0)]
    [InlineData(ThursdayMorning, 1, 1)]       // one full read to see the provider's date
    // Feature 207: from Tuesday 1405/10/08 (2026-12-29) the close is 13:00 and the reads end at 13:15.
    [InlineData("2026-12-29T09:10:00Z", 1, 1)] // 12:40: still in session, compared
    [InlineData("2026-12-29T09:40:00Z", 1, 0)] // 13:10: read, no longer compared
    [InlineData("2026-12-29T09:50:00Z", 0, 0)] // 13:20: after the window
    public async Task ReadsAndComparesInsideTheWindow(string utc, int reads, int comparisons)
    {
        var test = new Setup();
        await test.RunOnceAsync(utc);
        Assert.Equal((reads, comparisons), (test.Session.Reads.Count, test.Comparer.Comparisons));
    }

    [Fact]
    public async Task OnATradingDayEveryReadIsAllowed_OnAnOffDayOnlyAFullRead()
    {
        var tuesday = new Setup();
        var thursday = new Setup();
        await tuesday.RunOnceAsync(TuesdayMorning);
        await thursday.RunOnceAsync(ThursdayMorning);
        Assert.Equal([false], tuesday.Session.Reads);
        Assert.Equal([true], thursday.Session.Reads);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public async Task SwitchedOff_NoReadIsMade(bool enabled, bool shadow, bool shares)
    {
        var test = new Setup { Session = new() { Schedule = Schedule(enabled, shadow, shares) } };
        await test.RunOnceAsync(TuesdayMorning);
        Assert.Empty(test.Session.Reads);
        Assert.Equal(0, test.Comparer.Comparisons + test.Comparer.Removals);
    }

    [Fact]
    public async Task OnlyTheShareCountSwitchedOn_OnlyFullReadsAndNoComparison()
    {
        var test = new Setup { Session = new() { Schedule = Schedule(true, shadow: false, shares: true) } };
        await test.RunOnceAsync(TuesdayMorning);
        Assert.Equal([true], test.Session.Reads);
        Assert.Equal(0, test.Comparer.Comparisons + test.Comparer.Removals);
    }

    [Theory]
    [InlineData(MarketWatchReadOutcome.Failed)]
    [InlineData(MarketWatchReadOutcome.Refused)]
    [InlineData(MarketWatchReadOutcome.Skipped)]
    public async Task AReadThatWasNotAccepted_IsNotCompared(MarketWatchReadOutcome outcome)
    {
        var test = new Setup { Session = new() { Outcome = outcome } };
        await test.RunOnceAsync(TuesdayMorning);
        Assert.Single(test.Session.Reads);
        Assert.Equal(0, test.Comparer.Comparisons);
    }

    [Fact]
    public async Task ProviderDateNotToday_IsRecordedEvenAfterTheWebServiceClose()
    {
        var test = new Setup { Session = new() { DateIsToday = false } };
        await test.RunOnceAsync(TuesdayAfterClose);
        Assert.Equal(1, test.Comparer.Comparisons);
    }

    [Fact]
    public async Task AFailingReadOrComparison_DoesNotStopTheLoop()
    {
        var read = new Setup { Session = new() { Throws = true } };
        var comparison = new Setup { Comparer = new() { Throws = true } };
        var first = await read.RunOnceAsync(TuesdayMorning);
        var second = await comparison.RunOnceAsync(TuesdayMorning);

        Assert.Null(first.ExecuteTask?.Exception);
        Assert.Null(second.ExecuteTask?.Exception);
        Assert.Equal(0, read.Comparer.Comparisons);
        Assert.Contains(read.Log.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains(comparison.Log.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task OldComparisonsAreRemovedOnceADay_OnlyInShadowMode()
    {
        var test = new Setup();
        await test.RunOnceAsync(TuesdayAfterWindow);
        Assert.Equal(1, test.Comparer.Removals);
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(0, true)]
    [InlineData(-1, false)]    // would end before the web service does
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void SessionEnd_IsValidated(int minutes, bool valid) =>
        Assert.Equal(valid, new TsetmcMarketWatchWorkerOptions { SessionEndMinutesAfterClose = minutes }.HasValidSessionEnd);

    [Theory] // Feature 207: 15 minutes after the day's close.
    [InlineData("2026-12-28", "12:45")]
    [InlineData("2026-12-29", "13:15")]
    public void SessionEnd_FollowsTheDaysClose(string day, string expected) =>
        Assert.Equal(TimeOnly.Parse(expected), new TsetmcMarketWatchWorkerOptions().SessionEndOn(DateOnly.Parse(day)));

    private static MarketWatchSchedule Schedule(bool enabled, bool shadow, bool shares) =>
        new(enabled, shadow, shares, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(600), TimeSpan.FromSeconds(60));

    private sealed class Setup
    {
        public FakeSession Session { get; init; } = new();
        public FakeComparer Comparer { get; init; } = new();
        public ListLogger Log { get; } = new();

        public async Task<TsetmcMarketWatchWorker> RunOnceAsync(string utc)
        {
            var services = new ServiceCollection()
                .AddSingleton<IMarketWatchSession>(Session)
                .AddSingleton<IMarketWatchShadowComparer>(Comparer);
            var worker = new TsetmcMarketWatchWorker(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                Microsoft.Extensions.Options.Options.Create(new TsetmcMarketWatchWorkerOptions()),
                new FixedClock(DateTimeOffset.Parse(utc)),
                Log);
            // The first iteration runs to the timer wait without yielding, because every fake answers at once.
            await worker.StartAsync(CancellationToken.None);
            for (var i = 0; i < 40 && worker.ExecuteTask is null; i++) await Task.Delay(25);
            await Task.Delay(200);
            await worker.StopAsync(CancellationToken.None);
            return worker;
        }
    }

    private sealed class FakeSession : IMarketWatchSession
    {
        public MarketWatchSchedule Schedule { get; init; } = TsetmcMarketWatch177WorkerTests.Schedule(true, true, false);
        public MarketWatchReadOutcome Outcome { get; init; } = MarketWatchReadOutcome.Accepted;
        public bool DateIsToday { get; init; } = true;
        public bool Throws { get; init; }
        public List<bool> Reads { get; } = [];

        public Task<MarketWatchReadResult> ReadAsync(bool fullOnly, CancellationToken cancellationToken)
        {
            Reads.Add(fullOnly);
            return Throws
                ? throw new InvalidOperationException("test failure")
                : Task.FromResult(new MarketWatchReadResult(
                    Outcome, MarketWatchReadKind.Full, 1, 1, 0, null, DateIsToday, 0, TimeSpan.Zero));
        }
    }

    private sealed class FakeComparer : IMarketWatchShadowComparer
    {
        public bool Throws { get; init; }
        public int Comparisons { get; private set; }
        public int Removals { get; private set; }

        public Task<MarketWatchComparisonResult?> CompareAsync(CancellationToken cancellationToken)
        {
            Comparisons++;
            return Throws
                ? throw new InvalidOperationException("test failure")
                : Task.FromResult<MarketWatchComparisonResult?>(
                    new MarketWatchComparisonResult(default, null, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        }

        public Task<int> RemoveOldComparisonsAsync(CancellationToken cancellationToken)
        {
            Removals++;
            return Task.FromResult(0);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ListLogger : ILogger<TsetmcMarketWatchWorker>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
