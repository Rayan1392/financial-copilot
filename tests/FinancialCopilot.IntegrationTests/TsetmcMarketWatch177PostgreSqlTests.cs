using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 177 against a migrated PostgreSQL database: the migration applies and reverts, the share count and the
/// shadow comparison translate to SQL, and the comparison leaves the market tables alone.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class TsetmcMarketWatch177PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // Tuesday 2026-12-01, 10:00 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 12, 1);
    private const string Provider = "TsetmcWebService";
    private const string MigrationBefore = "20261201100521_Feature175MonthlyActivityAlerts";

    [SkippableFact]
    public async Task ShareCountAndComparisonWorkOnPostgreSql()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var share = AddInstrument(db, 1001, "فولاد");
        var option = AddInstrument(db, 2001, "ضهرم9024");
        db.IntradayTradeSnapshots.Add(new IntradayTradeSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalSnapshotId = Guid.NewGuid(), TradingInstrumentId = share,
            TradingDate = Today, TradingTime = new TimeOnly(10, 0, 0), ClosingPrice = 5970, LastTradedPrice = 5880,
            PriceYesterday = 5910, PriceChange = -30, TotalTransactions = 44076, Volume = 2804264430, TotalCapital = 16748043629850,
            ReceivedAt = Now
        });
        db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
        {
            TradingInstrumentId = option, Level = 1, BidPrice = 170, BidVolume = 20, AskPrice = 178, AskVolume = 10, ObservedAt = Now
        });
        db.InstrumentTradingStates.Add(new InstrumentTradingStateRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = share, TradingDate = Today, LowerLimit = 5740, UpperLimit = 6080, ObservedAt = Now
        });
        db.MarketWatchShadowComparisons.Add(new MarketWatchShadowComparisonRow
        {
            Id = Guid.NewGuid(), ComparedAt = Now.AddDays(-31), TradingDate = Today.AddDays(-31), ReadKind = "Full"
        });
        await db.SaveChangesAsync();
        MarketWatchInstrumentRow[] rows =
        [
            new(1001, "IRO1FOLD0001", "فولاد", "فولاد مبارکه اصفهان", 5910, 1, 6080, 5740, 1_935_000_000_000, 300,
                new MarketWatchPriceRow(1001, new TimeOnly(10, 0, 0), 5900, 5970, 5881, 44076, 2804264430, 16748043629850, 5780, 6080)),
            new(2001, "IRO9AHRM0G51", "ضهرم9024", "اختیارخ اهرم", 60425, 3, 500000, 1, 1000, 311,
                new MarketWatchPriceRow(2001, new TimeOnly(10, 0, 0), 53220, 59518, 60224, 90, 292, 17379184000, 53220, 63200))
        ];
        var state = new MarketWatchSessionState();
        state.AcceptFull(
            new MarketWatchAnswer(rows, [], [new MarketWatchBookLevel(2001, 1, 1, 2, 170, 178, 20, 10)], 1000, 0),
            Today, Today, Now, TimeSpan.FromMilliseconds(300));
        var comparer = new MarketWatchShadowComparer(
            db, state, Options.Create(new TsetmcMarketWatchOptions()), Options.Create(new TsetmcWebServiceOptions()),
            new FixedTimeProvider(Now));

        var changed = await new InstrumentShareCountWriter(db, NullLogger<InstrumentShareCountWriter>.Instance)
            .WriteAsync(rows, Now, default);
        var result = await comparer.CompareAsync(default);
        var removed = await comparer.RemoveOldComparisonsAsync(default);

        db.ChangeTracker.Clear();
        Assert.Equal(1, changed);
        Assert.Equal(1_935_000_000_000m, (await db.TradingInstruments.SingleAsync(row => row.Id == share)).TotalShares);
        Assert.Null((await db.TradingInstruments.SingleAsync(row => row.Id == option)).TotalShares);
        Assert.NotNull(result);
        Assert.Equal((1, 0, 1, 1, 0, 1, 0), (result.Matched, result.Equal, result.Different, result.BookLevelsCompared,
            result.BookLevelsDifferent, result.BandsCompared, result.BandsDifferent));
        Assert.Equal(1, removed);
        var comparison = await db.MarketWatchShadowComparisons.SingleAsync();
        Assert.Contains("LastTradedPrice", comparison.SampleDifferences);            // 5880 stored, 5881 in the market watch
        Assert.Equal(1, await db.IntradayTradeSnapshots.CountAsync());                // the market tables are as they were
        Assert.Equal(0, await db.LatestMarketQuotes.CountAsync());
        Assert.Equal(1, await db.OptionOrderBookLevels.CountAsync());
    }

    [SkippableFact]
    public async Task MigrationRevertsAndAppliesAgain()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(MigrationBefore);
        var columnsAfterDown = await ShareColumnsAsync(db);
        var tableAfterDown = await TableExistsAsync(db);
        await migrator.MigrateAsync();

        Assert.Equal(0, columnsAfterDown);
        Assert.False(tableAfterDown);
        Assert.Equal(2, await ShareColumnsAsync(db));
        Assert.True(await TableExistsAsync(db));
    }

    private static Task<int> ShareColumnsAsync(FinancialIngestionDbContext db) =>
        db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns " +
            "WHERE table_name = 'TradingInstruments' AND column_name IN ('TotalShares', 'TotalSharesObservedAt')").SingleAsync();

    private static async Task<bool> TableExistsAsync(FinancialIngestionDbContext db) =>
        await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name = 'MarketWatchShadowComparisons'")
            .SingleAsync() == 1;

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code, Symbol = symbol, InstrumentIsin = "", IsActive = true, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
