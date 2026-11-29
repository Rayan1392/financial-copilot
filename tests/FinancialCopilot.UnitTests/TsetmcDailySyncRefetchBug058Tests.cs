using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-058: a day stored from an incomplete TSETMC answer is completed by the next daily sync,
/// because the sync requests the latest stored trading dates again. The sync ends at the real
/// clock's date, so the trading days here are the latest ones on the real clock.
/// </summary>
public sealed class TsetmcDailySyncRefetchBug058Tests
{
    private const long CodeA = 1001;
    private const long CodeB = 1002;
    private const long IndexA = 9001;
    private const long IndexB = 9002;

    private static readonly IReadOnlyList<DateOnly> Days = LatestTradingDays(3);
    private static DateOnly Newest => Days[^1];

    [Fact]
    public async Task DailyTrades_AddTheMissingRowsOfAnIncompleteStoredDay_AndUpdateTheOthers_AC01_AC02()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { DailyTrades = Trades(missingOnNewest: CodeB, newestCloseOfA: 100) };
        await Sync(db, feed).SynchronizeDailyTradesAsync(default);
        Assert.DoesNotContain(await StoredTradesAsync(db), row => row.Code == CodeB && row.Date == Newest);

        feed.DailyTrades = Trades(missingOnNewest: null, newestCloseOfA: 105);
        await Sync(db, feed).SynchronizeDailyTradesAsync(default);

        var rows = await StoredTradesAsync(db);
        Assert.Contains(rows, row => row.Code == CodeB && row.Date == Newest);
        Assert.Equal(105m, rows.Single(row => row.Code == CodeA && row.Date == Newest).Close);
        Assert.Equal(rows.Count, rows.Select(row => (row.Code, row.Date)).Distinct().Count());
        Assert.Equal(Days.Count * 2, rows.Count);
        Assert.Contains(Days[0], feed.RequestedTradeDates);
    }

    [Fact]
    public async Task DailyIndices_AddTheMissingRowsOfAnIncompleteStoredDay_AndUpdateTheOthers_AC03()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { DailyIndices = Indices(missingOnNewest: IndexB, newestValueOfA: 2000) };
        await Sync(db, feed, now: DateTimeOffset.UtcNow.AddMinutes(-5)).SynchronizeDailyIndicesAsync(default);

        feed.DailyIndices = Indices(missingOnNewest: null, newestValueOfA: 2100);
        await Sync(db, feed).SynchronizeDailyIndicesAsync(default);

        var rows = await db.DailyIndexSnapshots.AsNoTracking()
            .Join(db.TradingInstruments, index => index.TradingInstrumentId, instrument => instrument.Id,
                (index, instrument) => new { Code = instrument.InstrumentCode, Date = index.TradingDate, index.Value })
            .ToListAsync();
        Assert.Contains(rows, row => row.Code == IndexB && row.Date == Newest);
        Assert.Equal(2100m, rows.Single(row => row.Code == IndexA && row.Date == Newest).Value);
        Assert.Equal(Days.Count * 2, rows.Count);
    }

    [Fact]
    public async Task ZeroWindow_KeepsTheOldStart_DayAfterTheNewestStoredDate_AC04()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { DailyTrades = Trades(missingOnNewest: CodeB, newestCloseOfA: 100) };
        await Sync(db, feed).SynchronizeDailyTradesAsync(default);
        feed.RequestedTradeDates.Clear();

        feed.DailyTrades = Trades(missingOnNewest: null, newestCloseOfA: 100);
        await Sync(db, feed, refetchDays: 0).SynchronizeDailyTradesAsync(default);

        Assert.All(feed.RequestedTradeDates, date => Assert.True(date > Newest));
        Assert.DoesNotContain(await StoredTradesAsync(db), row => row.Code == CodeB && row.Date == Newest);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(99, TsetmcWebServiceOptions.MaxDailyRefetchTradingDays)]
    public void RefetchWindow_IsCappedToItsAllowedRange_AC04(int configured, int effective) =>
        Assert.Equal(effective, new TsetmcWebServiceOptions { DailyRefetchTradingDays = configured }.EffectiveDailyRefetchTradingDays);

    [Fact]
    public async Task EmptyTable_StartsAtTheConfiguredFromDate_AC05()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed();

        await Sync(db, feed, fromDate: Days[1]).SynchronizeDailyTradesAsync(default);

        Assert.Equal(Days[1], feed.RequestedTradeDates.Min());
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static Func<DateOnly, byte, IReadOnlyList<TsetmcDailyTradeRecord>> Trades(long? missingOnNewest, decimal newestCloseOfA) =>
        (date, flow) =>
        {
            if (flow != 1 || !Days.Contains(date)) return [];
            var rows = new List<TsetmcDailyTradeRecord>();
            foreach (var code in new[] { CodeA, CodeB })
            {
                if (date == Newest && code == missingOnNewest) continue;
                var close = date == Newest && code == CodeA ? newestCloseOfA : 100;
                rows.Add(new TsetmcDailyTradeRecord(code, $"S{code}", date, close, close, 100, 100, 100, 100, 0, 1, 1, 100));
            }
            return rows;
        };

    private static Func<DateOnly, IReadOnlyList<TsetmcDailyIndexRecord>> Indices(long? missingOnNewest, decimal newestValueOfA) =>
        date =>
        {
            if (!Days.Contains(date)) return [];
            return new[] { IndexA, IndexB }
                .Where(code => !(date == Newest && code == missingOnNewest))
                .Select(code => new TsetmcDailyIndexRecord(code, date, date == Newest && code == IndexA ? newestValueOfA : 1000, null, null, null))
                .ToList();
        };

    private static async Task<List<(long Code, DateOnly Date, decimal Close)>> StoredTradesAsync(FinancialIngestionDbContext db) =>
        (await db.DailyInstrumentTrades.AsNoTracking()
            .Join(db.TradingInstruments, trade => trade.TradingInstrumentId, instrument => instrument.Id,
                (trade, instrument) => new { instrument.InstrumentCode, trade.TradingDate, trade.ClosingPrice })
            .ToListAsync())
        .Select(row => (row.InstrumentCode, row.TradingDate, row.ClosingPrice))
        .ToList();

    /// <summary>The latest <paramref name="count"/> Iranian trading days (Saturday–Wednesday) up to today (UTC), oldest first.</summary>
    private static IReadOnlyList<DateOnly> LatestTradingDays(int count)
    {
        var days = new List<DateOnly>();
        for (var date = DateOnly.FromDateTime(DateTime.UtcNow); days.Count < count; date = date.AddDays(-1))
        {
            if (date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday)) days.Add(date);
        }
        days.Reverse();
        return days;
    }

    private static FinancialIngestionDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static TsetmcDirectFeedSyncService Sync(
        FinancialIngestionDbContext db, FakeFeed feed, int refetchDays = 3, DateOnly? fromDate = null, DateTimeOffset? now = null) =>
        new(db, feed, new NoOpPayloadStore(),
            Options.Create(new TsetmcWebServiceOptions
            {
                Enabled = true, UserName = "u", Password = "p",
                DailyRefetchTradingDays = refetchDays,
                DailyTradeFromDate = (fromDate ?? Days[0]).ToString("yyyyMMdd"),
                DailyIndexFromDate = (fromDate ?? Days[0]).ToString("yyyyMMdd")
            }),
            new NoOpScannerCache(), new NoOpMarketViewCache(), new FixedTimeProvider(now ?? DateTimeOffset.UtcNow),
            NullLogger<TsetmcDirectFeedSyncService>.Instance);

    private sealed class FakeFeed : ITsetmcWebServiceClient
    {
        public Func<DateOnly, byte, IReadOnlyList<TsetmcDailyTradeRecord>> DailyTrades { get; set; } = (_, _) => [];
        public Func<DateOnly, IReadOnlyList<TsetmcDailyIndexRecord>> DailyIndices { get; set; } = _ => [];
        public HashSet<DateOnly> RequestedTradeDates { get; } = [];

        public Task<IReadOnlyList<TsetmcInstrumentRecord>> GetInstrumentsAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TsetmcInstrumentRecord>>([]);

        public Task<IReadOnlyList<TsetmcIntradayTradeRecord>> GetIntradayTradesAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TsetmcIntradayTradeRecord>>([]);

        public Task<IReadOnlyList<TsetmcDailyTradeRecord>> GetDailyTradesAsync(DateOnly date, byte flow, CancellationToken cancellationToken)
        {
            RequestedTradeDates.Add(date);
            return Task.FromResult(DailyTrades(date, flow));
        }

        public Task<IReadOnlyList<TsetmcDailyIndexRecord>> GetDailyIndicesAsync(DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(DailyIndices(date));

        public Task<IReadOnlyList<TsetmcIntradayIndexRecord>> GetIntradayIndicesAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TsetmcIntradayIndexRecord>>([]);
    }

    private sealed class NoOpPayloadStore : IProviderRawPayloadStore
    {
        public Task StoreAsync(ProviderRawPayload payload, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ProviderRawPayload?> FindByChecksumAsync(string providerName, string checksum, CancellationToken cancellationToken) =>
            Task.FromResult<ProviderRawPayload?>(null);
    }

    private sealed class NoOpMarketViewCache : IMarketViewCache
    {
        public Task<MarketSummary?> GetSummaryAsync(CancellationToken cancellationToken) => Task.FromResult<MarketSummary?>(null);

        public Task SetSummaryAsync(MarketSummary summary, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task InvalidateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
