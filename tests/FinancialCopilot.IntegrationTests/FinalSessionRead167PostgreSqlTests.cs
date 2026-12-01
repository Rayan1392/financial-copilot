using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 167, change «final-session-read» (BUG-079) against PostgreSQL: the guard of the book after the close, and that
/// the price of the close stays when the daily row arrives.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class FinalSessionRead167PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private const string Provider = "TsetmcWebService";
    private const string BookState = TsetmcOptionFeedSyncService.SyncStatePrefix + TsetmcOptionFeedSyncService.OrderBookDataset;
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    // The sync reads the calendar of the real clock for the daily rows; the times of the day are fixed.
    private static readonly DateTimeOffset SessionRead = new(Today.ToDateTime(new TimeOnly(8, 59, 30)), TimeSpan.Zero);
    private static readonly DateTimeOffset FinalRead = new(Today.ToDateTime(new TimeOnly(9, 5)), TimeSpan.Zero);
    private static readonly DateTimeOffset EndOfDay = new(Today.ToDateTime(new TimeOnly(13, 30)), TimeSpan.Zero);

    [SkippableTheory]
    [InlineData(0)] // the provider still answers, but not for any contract with a stored book
    [InlineData(1)] // one of four
    public async Task TheBook_RefusesAnAnswerForFewerThanHalfOfTheStoredContracts(int answered)
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        await StoreBookAsync(db);
        var before = await BookAsync(db);
        var watermark = (await StateAsync(db)).Watermark;

        var feed = new BookFeed { Rows = [.. Enumerable.Range(1, answered).Select(index => Level(2000 + index, 777)), Level(2005, 5)] };
        var refusal = await Assert.ThrowsAsync<FinancialProviderException>(
            () => BookSync(db, feed, FinalRead).SynchronizeFinalOrderBookAsync(default));

        db.ChangeTracker.Clear();
        Assert.Equal(FinancialProviderErrorCode.InvalidResponse, refusal.Code);
        Assert.Equal(before, await BookAsync(db));
        var state = await StateAsync(db);
        Assert.Equal((watermark, FinalRead), (state.Watermark, state.LastRunCompletedAt));
    }

    [SkippableFact]
    public async Task TheBook_AcceptsExactlyHalf_AndReplacesTheStoredBook()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        await StoreBookAsync(db);

        var result = await BookSync(db, new() { Rows = [Level(2001, 777), Level(2002, 778)] }, FinalRead)
            .SynchronizeFinalOrderBookAsync(default);

        db.ChangeTracker.Clear();
        Assert.Equal((2, 2), (result.RowsPersisted, result.RowsRemoved));
        Assert.Equal([(2001L, 777m, FinalRead), (2002L, 778m, FinalRead)], await BookAsync(db));
        Assert.Equal(FinalRead, (await StateAsync(db)).Watermark);
    }

    [SkippableFact]
    public async Task TheBook_HasNoGuardWithoutAStoredBook_NorInTheSession()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        await StoreContractsAsync(db);

        await BookSync(db, new() { Rows = [Level(2001, 700)] }, FinalRead).SynchronizeFinalOrderBookAsync(default);
        db.ChangeTracker.Clear();
        Assert.Equal([(2001L, 700m, FinalRead)], await BookAsync(db));

        await BookSync(db, new() { Rows = [.. Enumerable.Range(2001, 4).Select(code => Level(code, 701))] }, FinalRead)
            .SynchronizeOrderBookAsync(default);
        db.ChangeTracker.Clear();
        await BookSync(db, new() { Rows = [Level(2004, 702)] }, FinalRead).SynchronizeOrderBookAsync(default);
        db.ChangeTracker.Clear();
        Assert.Equal([(2004L, 702m, FinalRead)], await BookAsync(db));
    }

    [SkippableFact] // AC-06
    public async Task TheQuote_IsThatOfTheFinalRead_AndTheDailyRowDoesNotReplaceIt()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var feed = new TradeFeed { Intraday = [Trade(new(12, 29, 46), 1734)] };
        await TradeSync(db, feed, SessionRead).SynchronizeIntradayTradesAsync(default);
        db.ChangeTracker.Clear();
        feed.Intraday = [Trade(new(12, 30, 0), 1731)];
        await TradeSync(db, feed, FinalRead).SynchronizeIntradayTradesAsync(default);
        db.ChangeTracker.Clear();
        feed.Daily = [new(1001, "وبملت", Today, 1720, 1729, 1700, 1740, 1710, 1700, 1705, 1, 1, 1)];
        await TradeSync(db, feed, EndOfDay).SynchronizeDailyTradesAsync(default);
        db.ChangeTracker.Clear();

        var quote = await db.LatestMarketQuotes.AsNoTracking().SingleAsync();
        Assert.Equal((1731m, "Intraday", FinalRead), (quote.LatestPrice, quote.SourceKind, quote.AsOf));
        if (Today.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday))
            Assert.Equal(1, await db.DailyInstrumentTrades.CountAsync());
    }

    private static async Task StoreContractsAsync(FinancialIngestionDbContext db)
    {
        var underlying = AddInstrument(db, 1001, "وبملت");
        for (var index = 1; index <= 5; index++)
            db.OptionContracts.Add(new OptionContractRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = AddInstrument(db, 2000 + index, $"ضملت{index}"),
                UnderlyingInstrumentId = underlying, Side = "Call", StrikePrice = 1000 + index, ExpiryDate = Today.AddDays(20),
                BeginDate = Today.AddDays(-60), ContractSize = 1000, OpenInterest = 1, PreviousOpenInterest = 1,
                OpenInterestObservedAt = SessionRead, FirstSeenAt = SessionRead, LastSynchronizedAt = SessionRead
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    /// <summary>Contracts 2001 to 2004 have a stored book; 2005 has none.</summary>
    private static async Task StoreBookAsync(FinancialIngestionDbContext db)
    {
        await StoreContractsAsync(db);
        await BookSync(db, new() { Rows = [.. Enumerable.Range(2001, 4).Select(code => Level(code, 700))] }, SessionRead)
            .SynchronizeOrderBookAsync(default);
        db.ChangeTracker.Clear();
    }

    private static TsetmcBestLimitRecord Level(long code, decimal ask) =>
        new(code, 1, 5, 1, ask - 10, ask, 1, 5, new TimeOnly(12, 29));

    private static TsetmcIntradayTradeRecord Trade(TimeOnly time, decimal price) =>
        new(1001, Today, time, 1, 1, 1, price, price, 0, price, price, price, 1700);

    private static async Task<List<(long Code, decimal? Ask, DateTimeOffset ObservedAt)>> BookAsync(FinancialIngestionDbContext db) =>
        (await db.OptionOrderBookLevels.AsNoTracking()
            .Join(db.TradingInstruments, level => level.TradingInstrumentId, instrument => instrument.Id,
                (level, instrument) => new { instrument.InstrumentCode, level.AskPrice, level.ObservedAt })
            .OrderBy(row => row.InstrumentCode)
            .ToListAsync())
        .Select(row => (row.InstrumentCode, (decimal?)row.AskPrice, row.ObservedAt))
        .ToList();

    private static Task<StockMarketSyncStateRow> StateAsync(FinancialIngestionDbContext db) =>
        db.StockMarketSyncStates.AsNoTracking().SingleAsync(row => row.Dataset == BookState);

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, InstrumentIsin = $"IRO9BMLT{code:0000}", IsActive = true, LastSynchronizedAt = SessionRead
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static IOptions<TsetmcWebServiceOptions> Settings => Options.Create(new TsetmcWebServiceOptions
    {
        Enabled = true, UserName = "u", Password = "p", IntradayTradeFlows = [1], DailyTradeFromDate = Today.ToString("yyyyMMdd")
    });

    private static TsetmcOptionFeedSyncService BookSync(FinancialIngestionDbContext db, BookFeed feed, DateTimeOffset now) =>
        new(db, feed, Settings, new FixedTimeProvider(now), NullLogger<TsetmcOptionFeedSyncService>.Instance);

    private static TsetmcDirectFeedSyncService TradeSync(FinancialIngestionDbContext db, TradeFeed feed, DateTimeOffset now) =>
        new(db, feed, new NoPayloads(), Settings, new NoOpScannerCache(), new NoMarketViewCache(), new FixedTimeProvider(now),
            NullLogger<TsetmcDirectFeedSyncService>.Instance);

    private sealed class BookFeed : ITsetmcOptionWebServiceClient
    {
        public IReadOnlyList<TsetmcBestLimitRecord> Rows { get; init; } = [];

        public Task<IReadOnlyList<TsetmcOptionRecord>> GetOptionContractsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TsetmcBestLimitRecord>> GetBestLimitsAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult(Rows);
    }

    private sealed class TradeFeed : ITsetmcWebServiceClient
    {
        public IReadOnlyList<TsetmcIntradayTradeRecord> Intraday { get; set; } = [];
        public IReadOnlyList<TsetmcDailyTradeRecord> Daily { get; set; } = [];

        public Task<IReadOnlyList<TsetmcInstrumentRecord>> GetInstrumentsAsync(byte flow, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TsetmcIntradayTradeRecord>> GetIntradayTradesAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult(flow == 1 ? Intraday : []);

        public Task<IReadOnlyList<TsetmcDailyTradeRecord>> GetDailyTradesAsync(DateOnly date, byte flow, CancellationToken cancellationToken) =>
            Task.FromResult(flow == 1 && date == Today ? Daily : []);

        public Task<IReadOnlyList<TsetmcDailyIndexRecord>> GetDailyIndicesAsync(DateOnly date, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TsetmcIntradayIndexRecord>> GetIntradayIndicesAsync(byte flow, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoPayloads : IProviderRawPayloadStore
    {
        public Task StoreAsync(ProviderRawPayload payload, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ProviderRawPayload?> FindByChecksumAsync(string providerName, string checksum, CancellationToken cancellationToken) =>
            Task.FromResult<ProviderRawPayload?>(null);
    }

    private sealed class NoMarketViewCache : IMarketViewCache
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
