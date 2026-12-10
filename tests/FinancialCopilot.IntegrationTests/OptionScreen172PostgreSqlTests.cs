using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Options;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 172 against a migrated PostgreSQL database: the snapshot table's unique key and write rules, retention, the
/// screen and IV-window reads, the history reader, and the screener's latency over a full-market data set (AC-06).
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OptionScreen172PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // 2026-11-30 09:30 IRST, a Monday.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-30T06:00:00Z");
    private static readonly DateOnly Today = new(2026, 11, 30);
    private const string Provider = "TsetmcWebService";

    [SkippableFact]
    public async Task Writes_InsertUpdateOrLeaveRows_AndTheBackfillNeverReplacesAnEndOfDayRow()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        AddContract(db, call, underlying, 1_400m, Today.AddDays(60));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var store = new EfCoreOptionDailyAnalyticsStore(db);

        var first = await store.SaveEndOfDayAsync([Row(call, underlying, Today, 0.45m)], Now, default);
        var rerun = await store.SaveEndOfDayAsync([Row(call, underlying, Today, 0.45m)], Now.AddMinutes(5), default);
        var changed = await store.SaveEndOfDayAsync([Row(call, underlying, Today, 0.47m)], Now.AddMinutes(10), default);
        var backfill = await store.InsertMissingAsync(
            [Row(call, underlying, Today, 0.30m, OptionSnapshotSource.Backfill), Row(call, underlying, Today.AddDays(-1), 0.31m, OptionSnapshotSource.Backfill)],
            Now, default);

        Assert.Equal(new OptionSnapshotWriteResult(1, 0, 0), first);
        Assert.Equal(new OptionSnapshotWriteResult(0, 0, 1), rerun);
        Assert.Equal(new OptionSnapshotWriteResult(0, 1, 0), changed);
        Assert.Equal(new OptionSnapshotWriteResult(1, 0, 1), backfill);
        var stored = await db.OptionDailyAnalytics.AsNoTracking().OrderBy(row => row.TradingDate).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.Equal((0.31m, "Backfill"), (stored[0].ImpliedVolatility!.Value, stored[0].Source));
        Assert.Equal((0.47m, "EndOfDay"), (stored[1].ImpliedVolatility!.Value, stored[1].Source));
        Assert.Equal(0, await store.CountMissingAsync([(call, Today), (call, Today.AddDays(-1))], default));
        Assert.Equal(1, await store.CountMissingAsync([(call, Today.AddDays(-2))], default));
        Assert.Equal(Today, await store.GetLatestEndOfDayDateAsync(default));

        // A second row for the same contract and day is refused by the database.
        await Assert.ThrowsAsync<DbUpdateException>(async () =>
        {
            db.OptionDailyAnalytics.Add(new OptionDailyAnalyticsRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = call, UnderlyingInstrumentId = underlying, TradingDate = Today,
                Side = "Call", StrikePrice = 1_400m, ContractSize = 1_000, ExpiryDate = Today.AddDays(60), UnderlyingPrice = 1_480m,
                PriceBasisKind = "mid", Flags = string.Empty, ModelVersion = 1, Source = "EndOfDay", ComputedAt = Now
            });
            await db.SaveChangesAsync();
        });
    }

    [SkippableFact]
    public async Task Retention_DeletesOnlyOldRows_InBoundedBatches()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        AddContract(db, call, underlying, 1_400m, Today.AddDays(60));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var store = new EfCoreOptionDailyAnalyticsStore(db);
        await store.InsertMissingAsync(
            Enumerable.Range(1, 5).Select(days => Row(call, underlying, Today.AddYears(-3).AddDays(-days), 0.4m, OptionSnapshotSource.Backfill))
                .Append(Row(call, underlying, Today, 0.4m)).ToArray(),
            Now, default);

        Assert.Equal(3, await store.DeleteOlderThanAsync(Today.AddYears(-3), 3, default));
        Assert.Equal(2, await store.DeleteOlderThanAsync(Today.AddYears(-3), 3, default));
        Assert.Equal(0, await store.DeleteOlderThanAsync(Today.AddYears(-3), 3, default));
        Assert.Equal(1, await db.OptionDailyAnalytics.CountAsync());
    }

    [SkippableFact]
    public async Task ScreenSource_ReadsTheLatestEndOfDaySnapshot_WithCurrentBooksAndTimes()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        AddContract(db, call, underlying, 1_400m, Today.AddDays(60));
        db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
        {
            TradingInstrumentId = call, Level = 1, BidPrice = 170, BidVolume = 30, BidOrderCount = 1, AskPrice = 180, AskVolume = 20,
            AskOrderCount = 1, ProviderTime = new TimeOnly(9, 25), ObservedAt = Now
        });
        db.StockMarketSyncStates.Add(new StockMarketSyncStateRow
        {
            Dataset = "Tsetmc_OptionOrderBook", Watermark = Now, LastRunStartedAt = Now, LastRunCompletedAt = Now
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var store = new EfCoreOptionDailyAnalyticsStore(db);
        await store.SaveEndOfDayAsync([Row(call, underlying, Today.AddDays(-2), 0.40m), Row(call, underlying, Today.AddDays(-1), 0.45m)], Now, default);

        var source = await store.ReadScreenSourceAsync(null, default);
        var limited = await store.ReadScreenSourceAsync("اخابر", default);
        var other = await store.ReadScreenSourceAsync("فولاد", default);

        Assert.NotNull(source);
        Assert.Equal(Today.AddDays(-1), source!.SnapshotDate);
        var row = Assert.Single(source.Rows);
        Assert.Equal(("ضمخا9025", "اخابر"), (row.ContractSymbol, row.UnderlyingSymbol));
        Assert.Equal(0.45m, row.Snapshot.ImpliedVolatility);
        Assert.Equal(new OptionCurrentBook(170, 30, 180, 20, 100), source.Books[call]);
        Assert.Equal(Now, source.OrderBookObservedAt);
        Assert.Equal(Now, source.OpenInterestObservedAt);
        Assert.Single(limited!.Rows);
        Assert.Empty(other!.Rows);
    }

    [SkippableFact]
    public async Task ImpliedVolatilityWindow_ReadsOnlyEligibleRowsOfTheLastSnapshotDays()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var near = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        var far = AddInstrument(db, 2002, "ضمخا9026", "IRO9MKBT0A02");
        AddContract(db, near, underlying, 1_400m, Today.AddDays(60));
        AddContract(db, far, underlying, 3_000m, Today.AddDays(60));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var store = new EfCoreOptionDailyAnalyticsStore(db);
        var days = Enumerable.Range(0, 5).Select(offset => Today.AddDays(-offset)).ToArray();
        await store.InsertMissingAsync(
            days.SelectMany(day => new[]
            {
                Row(near, underlying, day, 0.40m, day < Today.AddDays(-2) ? OptionSnapshotSource.Backfill : OptionSnapshotSource.EndOfDay),
                // Strike twice the price: never a series contract.
                Row(far, underlying, day, 0.90m, OptionSnapshotSource.EndOfDay, strike: 3_000m)
            }).ToArray(),
            Now, default);

        var window = await store.ReadImpliedVolatilityWindowAsync("اخابر", 3, default);

        Assert.Equal((Today.AddDays(-2), Today), (window.WindowFrom!.Value, window.WindowTo!.Value));
        Assert.Equal(3, window.Observations.Count);
        Assert.All(window.Observations, item => Assert.Equal("ضمخا9025", item.Observation.ContractSymbol));
        Assert.Empty((await store.ReadImpliedVolatilityWindowAsync("فولاد", 3, default)).Observations);
    }

    [SkippableFact]
    public async Task HistoryReader_ReadsTradedContractsWithTheUnderlyingCloseAndTheFirstRate()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        var idle = AddInstrument(db, 2002, "ضمخا9026", "IRO9MKBT0A02");
        AddContract(db, call, underlying, 1_400m, Today.AddDays(60));
        AddContract(db, idle, underlying, 1_500m, Today.AddDays(60));
        var day = Today.AddDays(-1);
        AddTrade(db, underlying, day, 1_480m, 5_000_000m);
        AddTrade(db, call, day, 176m, 300m);
        AddTrade(db, idle, day, 0m, 0m);
        db.RiskFreeRates.AddRange(
            new RiskFreeRateRow { Id = Guid.NewGuid(), AnnualEffectiveRate = 0.40m, EffectiveFrom = Today.AddDays(-10), Source = "test", CreatedAt = Now },
            new RiskFreeRateRow { Id = Guid.NewGuid(), AnnualEffectiveRate = 0.42m, EffectiveFrom = Today.AddDays(-3), Source = "test", CreatedAt = Now });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var reader = new EfCoreOptionAnalyticsHistoryReader(db, new FixedTimeProvider(Now));

        var groups = await reader.GetTradedContractsAsync(day, null, default);
        var dates = await reader.ListOptionTradingDatesAsync(null, Today, default);
        var rate = await reader.GetFirstRiskFreeRateAsync(default);

        var group = Assert.Single(groups);
        Assert.Equal("اخابر", group.UnderlyingSymbol);
        Assert.Equal(1_480m, group.UnderlyingTrade!.ClosingPrice);
        var contract = Assert.Single(group.Contracts);
        Assert.Equal(("ضمخا9025", 176m), (contract.Symbol, contract.Trade.ClosingPrice));
        Assert.Equal([day], dates);
        Assert.Equal(0.40m, rate!.AnnualEffectiveRate);
        Assert.Empty(await reader.GetTradedContractsAsync(day, "فولاد", default));
    }

    /// <summary>AC-06: p95 of the whole-market screen under 500 ms over about 2,000 contracts.</summary>
    [SkippableFact]
    public async Task Screener_OverTheWholeMarket_HasP95Under500Ms()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlyings = Enumerable.Range(0, 40).Select(index => AddInstrument(db, 10_000 + index, "پایه" + index, $"IRO1P{index:0000}01")).ToArray();
        var rows = new List<OptionDailySnapshot>();
        for (var index = 0; index < 2_000; index++)
        {
            var underlying = underlyings[index % underlyings.Length];
            var contract = AddInstrument(db, 50_000 + index, "ضپا" + index.ToString("0000"), $"IRO9P{index:000000}");
            AddContract(db, contract, underlying, 1_000m + index % 50 * 20, Today.AddDays(10 + index % 200));
            db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
            {
                TradingInstrumentId = contract, Level = 1, BidPrice = 100 + index % 30, BidVolume = 10, BidOrderCount = 1,
                AskPrice = 104 + index % 30, AskVolume = 10, AskOrderCount = 1, ProviderTime = new TimeOnly(9, 25), ObservedAt = Now
            });
            rows.Add(Row(contract, underlying, Today, 0.3m + index % 40 / 100m, strike: 1_000m + index % 50 * 20));
        }

        db.StockMarketSyncStates.Add(new StockMarketSyncStateRow
        {
            Dataset = "Tsetmc_OptionOrderBook", Watermark = Now, LastRunStartedAt = Now, LastRunCompletedAt = Now
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (var batch in rows.Chunk(500))
            await new EfCoreOptionDailyAnalyticsStore(db).SaveEndOfDayAsync(batch, Now, default);

        OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(MaximumRelativeSpread: 0.1m, Limit: 50), out var criteria);
        // The fixture turns connection pooling off, so each of the screener's queries would pay for a new connection
        // (about 70 ms through Docker Desktop). Production uses Npgsql's default pool; measure the same way.
        var pooled = new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = true }.ConnectionString)
            .Options;
        var timings = new List<double>();
        for (var run = 0; run < 21; run++)
        {
            await using var scope = new FinancialIngestionDbContext(pooled);
            var useCase = new OptionScreenerUseCase(
                new EfCoreOptionDailyAnalyticsStore(scope), new EfCoreOptionChainReader(scope, new FixedTimeProvider(Now)), new FixedTimeProvider(Now));
            var watch = Stopwatch.StartNew();
            var outcome = await useCase.ExecuteAsync(new OptionScreenQuery(criteria!), default);
            watch.Stop();
            Assert.Equal(50, outcome.Analysis!.Rows.Count);
            if (run > 0) timings.Add(watch.Elapsed.TotalMilliseconds); // the first run warms the model and the pool
        }

        var p95 = timings.Order().ElementAt((int)Math.Ceiling(timings.Count * 0.95) - 1);
        Assert.True(p95 < 500, $"p95 {p95:F0} ms");
    }

    private static OptionDailySnapshot Row(
        Guid contract, Guid underlying, DateOnly day, decimal impliedVolatility,
        OptionSnapshotSource source = OptionSnapshotSource.EndOfDay, decimal strike = 1_400m) =>
        new(contract, underlying, day, OptionSide.Call, strike, 1_000, Today.AddDays(60), 1_480m, source == OptionSnapshotSource.Backfill ? "close" : "mid",
            175m, source == OptionSnapshotSource.Backfill ? null : 170m, source == OptionSnapshotSource.Backfill ? null : 180m, null, null, null,
            source == OptionSnapshotSource.Backfill ? null : 100, 300m, 52_500_000m, 160m, null, -0.0857m, impliedVolatility, null, null, null,
            0.38m, 0.40m, 0.41m, 0.71m, 0.0012m, -0.9m, 2.4m, 1.1m, null, 6.0m, 0.415m, Today.AddDays(-30), [], 1, source);

    /// <summary>BUG-140: an underlying whose company carries a Latin TSE symbol («BMLT») is listed by both names.</summary>
    [SkippableFact]
    public async Task IsListedUnderlying_MatchesTheInstrumentSymbol_WhenTheCompanySymbolIsLatin()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var company = new NormalizedCompanyRow
        {
            Id = Guid.NewGuid(), Name = "بانک ملت", ProviderName = "NoavaranCurrentApi", ExternalCompanyId = "bmlt",
            Ticker = "BMLT", CompanySymbol = "BMLT", TseSymbol = "BMLT", PrecedencyRight = 0, LastSynchronizedAt = Now
        };
        db.Companies.Add(company);
        var underlying = AddInstrument(db, 1001, "وبملت", "IRO1BMLT0001");
        await db.SaveChangesAsync();
        var underlyingRow = await db.TradingInstruments.SingleAsync(row => row.Id == underlying);
        underlyingRow.NormalizedCompanyId = company.Id;
        var call = AddInstrument(db, 2001, "ضملت9025", "IRO9BMLT0A01");
        AddContract(db, call, underlying, 1_400m, Today.AddDays(60));
        var expiredUnderlying = AddInstrument(db, 1002, "فولاد", "IRO1FOLD0001");
        var expiredCall = AddInstrument(db, 2002, "ضفلا9001", "IRO9FOLD0A01");
        AddContract(db, expiredCall, expiredUnderlying, 500m, Today.AddDays(-1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        IOptionMarketSnapshotReader reader = new EfCoreOptionChainReader(db, new FixedTimeProvider(Now));

        Assert.Equal(["BMLT"], await reader.ListUnderlyingSymbolsAsync(default));
        Assert.True(await reader.IsListedUnderlyingAsync("وبملت", default));
        Assert.True(await reader.IsListedUnderlyingAsync("BMLT", default));
        Assert.False(await reader.IsListedUnderlyingAsync("فولاد", default));
        Assert.False(await reader.IsListedUnderlyingAsync(" ", default));
        // BUG-142: both names, so the fixed-rule reading finds «وبملت» anywhere in a question.
        Assert.Equal(["BMLT", "وبملت"], await reader.ListUnderlyingNamesAsync(default));
    }

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code, Symbol = symbol, InstrumentIsin = isin, IsActive = true, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static void AddContract(FinancialIngestionDbContext db, Guid instrument, Guid underlying, decimal strike, DateOnly expiry) =>
        db.OptionContracts.Add(new OptionContractRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = instrument, UnderlyingInstrumentId = underlying, Side = "Call",
            StrikePrice = strike, ExpiryDate = expiry, BeginDate = expiry.AddDays(-120), ContractSize = 1000,
            OpenInterest = 100, PreviousOpenInterest = 90, OpenInterestObservedAt = Now, FirstSeenAt = Now, LastSynchronizedAt = Now
        });

    private static void AddTrade(FinancialIngestionDbContext db, Guid instrument, DateOnly day, decimal close, decimal volume) =>
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = day, ClosingPrice = close, LastTradedPrice = close, Volume = volume, TotalCapital = close * volume,
            SourceInsertedAt = Now
        });

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
