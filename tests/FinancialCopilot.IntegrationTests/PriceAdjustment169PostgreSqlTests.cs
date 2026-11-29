using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using FinancialCopilot.Infrastructure.Financial.Options;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 169 stage 1 against a migrated PostgreSQL database: the AdjPrice sync translates and its
/// constraints hold across revisions, and both read-only diagnostics run on real SQL.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class PriceAdjustment169PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T14:00:00Z");
    private static readonly DateOnly Today = new(2026, 11, 29);
    private const string Provider = "TsetmcWebService";
    private const long UnderlyingCode = 1001;

    [SkippableFact]
    public async Task SyncRevisionsAndDiagnosticsWorkOnPostgreSql()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, UnderlyingCode, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        db.OptionContracts.Add(new OptionContractRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = call, UnderlyingInstrumentId = underlying, Side = "Call",
            StrikePrice = 1400, ContractSize = 1000, BeginDate = Today.AddMonths(-2), ExpiryDate = Today.AddDays(20),
            FirstSeenAt = Now, LastSynchronizedAt = Now, OpenInterestObservedAt = Now
        });

        // 35 trading days. Day 20 is the last day before a capital increase (H1 reading): its close is
        // the unadjusted price and the next day's base price is the adjusted one.
        var days = Enumerable.Range(0, 35).Select(offset => Today.AddDays(-60 + offset)).ToArray();
        var sourceDate = days[20];
        for (var index = 0; index < days.Length; index++)
        {
            var close = index <= 20 ? 2150m : 1840m;
            var baseline = index == 21 ? 1830m : index <= 20 ? 2150m : 1840m;
            db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(), ProviderName = Provider, ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = underlying, TradingDate = days[index], ClosingPrice = close,
                LastTradedPrice = close, PriceYesterday = baseline, SourceInsertedAt = Now
            });
        }

        await db.SaveChangesAsync();

        var feed = new Feed
        {
            Rows =
            [
                new(UnderlyingCode, sourceDate, 1830, 2150),
                new(UnderlyingCode, new DateOnly(2008, 11, 26), 2444, 2444),
                new(UnderlyingCode, sourceDate, 1830, 2150),
                new(9999, sourceDate, 0, 100)
            ]
        };

        var first = Assert.Single((await Sync(db, feed).SynchronizeAsync(1, default)).Flows);
        var repeat = Assert.Single((await Sync(db, feed).SynchronizeAsync(1, default)).Flows);
        feed.Rows = [new(UnderlyingCode, sourceDate, 1831, 2150), new(UnderlyingCode, new DateOnly(2008, 11, 26), 2444, 2444), new(9999, sourceDate, 0, 100)];
        var revised = Assert.Single((await Sync(db, feed).SynchronizeAsync(1, default)).Flows);
        feed.Rows = [new(UnderlyingCode, sourceDate, 1830, 2150), new(UnderlyingCode, new DateOnly(2008, 11, 26), 2444, 2444), new(9999, sourceDate, 0, 100)];
        var revisedBack = Assert.Single((await Sync(db, feed).SynchronizeAsync(1, default)).Flows);

        Assert.Equal((3, 1, 1, 1), (first.GroupsNew, first.RowsDuplicate, first.RowsRejected, first.RowsUnresolved));
        Assert.Equal((0, 3), (repeat.GroupsNew, repeat.GroupsUnchanged));
        Assert.Equal(1, revised.GroupsRevised);
        Assert.Equal(1, revisedBack.GroupsRevised);

        db.ChangeTracker.Clear();
        var history = await db.PriceAdjustmentEvents
            .Where(row => row.InsCode == UnderlyingCode && row.SourceDate == sourceDate)
            .OrderBy(row => row.Revision)
            .Select(row => new { row.Revision, row.Status, row.AdjustedPrice, row.Factor })
            .ToListAsync();
        // Stage 2: the sync evaluates every event under H3. The last close before the source date is the
        // unadjusted price and the next day's base price the adjusted one, so the event is verified and its
        // ex-date is the next trading day.
        Assert.Equal(
            [(1, "Superseded", 1830m), (2, "Superseded", 1831m), (3, "Verified", 1830m)],
            history.Select(row => (row.Revision, row.Status, row.AdjustedPrice)));
        Assert.Equal(0.851162790698m, history[2].Factor);
        Assert.Equal(days[21], await db.PriceAdjustmentEvents
            .Where(row => row.Revision == 3 && row.InsCode == UnderlyingCode).Select(row => row.ExDate).SingleAsync());
        Assert.Equal("Unverified", await db.PriceAdjustmentEvents
            .Where(row => row.SourceDate == new DateOnly(2008, 11, 26)).Select(row => row.Status).SingleAsync());
        Assert.NotNull(revisedBack);

        // The shared adjusted series on PostgreSQL: symbol lookup, raw reader and event store. As of the
        // source date nothing is adjusted (no look-ahead); from the ex-date on, earlier closes are.
        var service = new AdjustedPriceService(new EfCoreRawDailyPriceReader(db), new EfCorePriceAdjustmentEventStore(db));
        var before = await service.GetDailySeriesAsync(new AdjustedPriceRequest("اخابر", null, sourceDate, 30), default);
        var after = await service.GetDailySeriesAsync(new AdjustedPriceRequest("اخابر", null, days[^1], 30), default);
        Assert.Equal(AdjustedPriceFailure.None, before.Failure);
        Assert.Equal(UnderlyingCode, before.InsCode);
        Assert.All(before.Series!.Points, point => Assert.Equal(point.RawClose, point.AdjustedClose));
        Assert.Equal(30, after.Series!.Points.Count);
        Assert.All(after.Series.Points.Where(point => point.TradingDate < days[21]), point => Assert.Equal(1830m, point.AdjustedClose));
        Assert.All(after.Series.Points.Where(point => point.TradingDate >= days[21]), point => Assert.Equal(1840m, point.AdjustedClose));
        Assert.Equal(sourceDate, Assert.Single(after.Series.EventsApplied).SourceDate);

        var listed = await new EfCorePriceAdjustmentEventStore(db).ListAsync(
            new PriceAdjustmentEventQuery(PriceAdjustmentEventStatus.Verified, UnderlyingCode, 10), default);
        Assert.Equal(1, listed.Matching);
        Assert.Equal("اخابر", Assert.Single(listed.Events).Symbol);
        Assert.Equal(2, listed.StatusCounts["Superseded"]);

        // The status check constraint backs the domain's states.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE \"PriceAdjustmentEvents\" SET \"Status\" = 'Applied' WHERE \"InsCode\" = 9999"));

        var diagnostics = new EfCorePriceAdjustmentDiagnostics(db, new FixedTimeProvider(Now));
        var boundary = await diagnostics.CheckBoundaryAsync(default);

        // The rejected row is left out; the 2008 row has no stored trades.
        Assert.Equal((2, 1, 1, 0), (boundary.EventsConsidered, boundary.EventsWithoutTradeOnSourceDate,
            boundary.PriceChangingEventCount, boundary.FactorOneEventCount));
        var h1 = boundary.PriceChangingEvents.Single(item => item.Hypothesis == AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent);
        var h2 = boundary.PriceChangingEvents.Single(item => item.Hypothesis == AdjustmentBoundaryHypothesis.SourceDateIsExDate);
        Assert.Equal((1, 1), (h1.Checked, h1.BothSidesMatched));
        Assert.Equal((1, 0), (h2.Checked, h2.BothSidesMatched));
        // One event is far below the minimum evidence.
        Assert.Equal(AdjustmentBoundaryVerdict.Undecided, boundary.Verdict);

        var coverage = await diagnostics.GetOptionUnderlyingCoverageAsync(default);
        var line = Assert.Single(coverage.Underlyings);
        Assert.Equal(Today, coverage.AsOfDate);
        Assert.Equal(("اخابر", UnderlyingCode, 1, 35, days[0], days[^1], 2),
            (line.Symbol, line.InsCode, line.OpenContracts, line.TradingDaysStored, line.FirstTradingDate,
                line.LastTradingDate, line.ActiveAdjustmentEvents));
        Assert.Equal((true, false, false), (line.Hv30Possible, line.Hv60Possible, line.Hv90Possible));

        // Raw trades are never written by the sync.
        Assert.Equal(35, await db.DailyInstrumentTrades.CountAsync(row => row.ClosingPrice == 2150 || row.ClosingPrice == 1840));
    }

    [SkippableFact]
    public async Task MigrationSeedsTheRateAndTheStage4TablesHoldTheirConstraints()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var store = new EfCoreRiskFreeRateStore(db, new FixedTimeProvider(Now));

        var seeded = await store.GetEffectiveRateAsync(Today, default);
        Assert.Equal((0.415m, new DateOnly(2026, 11, 28)), (seeded!.AnnualEffectiveRate, seeded.EffectiveFrom));
        Assert.Null(await store.GetEffectiveRateAsync(new DateOnly(2026, 11, 27), default));

        var instrument = AddInstrument(db, UnderlyingCode, "اخابر", "IRO1MKBT0001");
        db.InstrumentTradingStates.Add(new InstrumentTradingStateRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = instrument, TradingDate = Today, LowerLimit = 1412, UpperLimit = 1560,
            StatusCode = "A", Status = "Allowed", ObservedAt = Now
        });
        db.OptionContractTermChanges.Add(new OptionContractTermChangeRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = instrument, ObservedAt = Now, OldStrikePrice = 1400,
            NewStrikePrice = 1250, OldContractSize = 1000, NewContractSize = 1120, OldExpiryDate = Today, NewExpiryDate = Today
        });
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = Today, ClosingPrice = 1489, PriceFirst = 1470, PriceMin = 1455, PriceMax = 1502, SourceInsertedAt = Now
        });
        await db.SaveChangesAsync();

        // A second row for the same instrument and day, or an inverted band, is refused by the database.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE \"InstrumentTradingStates\" SET \"LowerLimit\" = 2000"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO \"RiskFreeRates\" (\"Id\", \"EffectiveFrom\", \"AnnualEffectiveRate\", \"Source\", \"SetBy\", \"CreatedAt\") VALUES (gen_random_uuid(), DATE '2026-12-01', 2.5, 's', 'x', now())"));
        db.ChangeTracker.Clear();
        db.InstrumentTradingStates.Add(new InstrumentTradingStateRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = instrument, TradingDate = Today, ObservedAt = Now
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        var stored = await db.DailyInstrumentTrades.SingleAsync();
        Assert.Equal((1470m, 1455m, 1502m), (stored.PriceFirst, stored.PriceMin, stored.PriceMax));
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

    private static TsetmcAdjPriceSyncService Sync(FinancialIngestionDbContext db, Feed feed) =>
        new(db, feed, Options.Create(new TsetmcWebServiceOptions { Enabled = true, UserName = "u", Password = "p" }),
            new FixedTimeProvider(Now), NullLogger<TsetmcAdjPriceSyncService>.Instance,
            new EfCorePriceAdjustmentEvaluator(db, new FixedTimeProvider(Now), NullLogger<EfCorePriceAdjustmentEvaluator>.Instance));

    private sealed class Feed : ITsetmcAdjPriceWebServiceClient
    {
        public IReadOnlyList<TsetmcAdjPriceRecord> Rows { get; set; } = [];

        public Task<IReadOnlyList<TsetmcAdjPriceRecord>> GetAdjPriceAsync(byte flow, CancellationToken cancellationToken) =>
            Task.FromResult(Rows);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
