using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 168, change «option-volume-columns» against a migrated PostgreSQL database: which stored row a contract's traded
/// volume comes from, and what the query costs for the largest underlying.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OptionVolumeColumns168PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // 2026-12-01 12:40 IRST, after a Tuesday session.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T09:10:00Z");
    private static readonly DateTimeOffset Noon = DateTimeOffset.Parse("2026-12-01T08:30:00Z");
    private static readonly DateOnly Session = new(2026, 12, 1);
    private const string Provider = "TsetmcWebService";

    [SkippableFact]
    public async Task TradedVolume_IsTheSessionsDailyRow_ElseTheNewestIntradayRow()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddUnderlying(db);

        var running = AddContract(db, underlying, 1);
        AddIntraday(db, running, Session, Noon, 100);
        AddIntraday(db, running, Session, Noon.AddMinutes(10), 500);
        AddIntraday(db, running, Session, Noon.AddMinutes(20), 350); // trades cancelled: the total fell

        var daily = AddContract(db, underlying, 2);
        AddIntraday(db, daily, Session, Noon, 900);
        AddDaily(db, daily, Session, 870);

        var zero = AddContract(db, underlying, 3);
        AddDaily(db, zero, Session, 0);

        var otherSession = AddContract(db, underlying, 4);
        AddIntraday(db, otherSession, Session.AddDays(-1), Noon.AddDays(-1), 777);
        AddIntraday(db, otherSession, Session.AddDays(-1), Noon, 778); // an old row received again today
        AddDaily(db, otherSession, Session.AddDays(-1), 777);

        var none = AddContract(db, underlying, 5);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var snapshot = await Reader(db).GetAsync("وبملت", null, 3, default);

        var volumes = snapshot!.Contracts.ToDictionary(contract => contract.InstrumentId!.Value, contract => contract.TradedVolume);
        Assert.Equal(350, volumes[running]);
        Assert.Equal(870, volumes[daily]);
        Assert.Equal(0, volumes[zero]);
        Assert.Null(volumes[otherSession]);
        Assert.Null(volumes[none]);
    }

    [SkippableFact]
    public async Task TradedVolume_IsThatOfTheUnderlyingsSession_AndUnknownWithoutAQuote()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddUnderlying(db, Session.AddDays(-1));
        var contract = AddContract(db, underlying, 1);
        AddIntraday(db, contract, Session.AddDays(-1), Noon.AddDays(-1), 40);
        AddIntraday(db, contract, Session, Noon, 60);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var earlier = await Reader(db).GetAsync("وبملت", null, 3, default);
        await db.LatestMarketQuotes.ExecuteDeleteAsync();
        var without = await Reader(db).GetAsync("وبملت", null, 3, default);

        Assert.Equal(40, Assert.Single(earlier!.Contracts).TradedVolume);
        Assert.Null(Assert.Single(without!.Contracts).TradedVolume);
    }

    [SkippableFact]
    public async Task TheLargestUnderlying_IsReadFromTheIndex_InsideAWholeMarket()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddUnderlying(db);
        // 200 contracts and 800 other instruments, 200 rows each in this session and 20 in each of ten earlier ones:
        // 400,000 stored rows, 200,000 of the session, 200 of them wanted.
        var contracts = Enumerable.Range(1, 200).Select(index => AddContract(db, underlying, index)).ToArray();
        var others = Enumerable.Range(1, 800).Select(index => AddInstrument(db, 10_000 + index, $"س{index}", $"IRO1X{index:0000}")).ToArray();
        await db.SaveChangesAsync();
        var instruments = contracts.Concat(others).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "IntradayTradeSnapshots" ("Id", "ProviderName", "ExternalSnapshotId", "TradingInstrumentId", "TradingDate",
                "TradingTime", "ClosingPrice", "LastTradedPrice", "PriceChange", "PriceYesterday", "TotalTransactions", "Volume",
                "TotalCapital", "ReceivedAt")
            SELECT gen_random_uuid(), {Provider}, gen_random_uuid(), contract, {Session}::date - day,
                TIME '09:00' + step * INTERVAL '1 minute', 1, 1, 0, 1, 1, step, 1,
                {Noon}::timestamptz - INTERVAL '3 hours' - day * INTERVAL '1 day' + step * INTERVAL '1 minute'
            FROM unnest({instruments}) AS contract, generate_series(0, 10) AS day, generate_series(1, 200) AS step
            WHERE day = 0 OR step <= 20
            """);
        await db.Database.ExecuteSqlRawAsync("ANALYZE \"IntradayTradeSnapshots\"");
        db.ChangeTracker.Clear();
        var recorder = new ExplainRecorder();
        await using var measured = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>()
                .UseNpgsql(db.Database.GetConnectionString()).AddInterceptors(recorder).Options);

        var snapshot = await Reader(measured).GetAsync("وبملت", null, 3, default);

        Assert.Equal(200, snapshot!.Contracts.Count(contract => contract.TradedVolume == 200));
        // The server's own time, without the round trip of the test container.
        var plan = Assert.Single(recorder.Plans, text => text.Contains("IntradayTradeSnapshots", StringComparison.Ordinal));
        Assert.Contains("IX_IntradayTradeSnapshots_TradingInstrumentId_ReceivedAt", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan on \"IntradayTradeSnapshots\"", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowAgg", plan, StringComparison.Ordinal);
        Console.WriteLine("TradedVolume plan: " + plan);
    }

    /// <summary>Runs EXPLAIN ANALYZE of each traded-volume query just before it and keeps the plan.</summary>
    private sealed class ExplainRecorder : DbCommandInterceptor
    {
        public List<string> Plans { get; } = [];

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("\"Volume\"", StringComparison.Ordinal)) return result;
            var sql = command.CommandText;
            command.CommandText = "EXPLAIN (ANALYZE, COSTS OFF) " + sql;
            var lines = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                while (await reader.ReadAsync(cancellationToken))
                    lines.Add(reader.GetString(0));
            command.CommandText = sql;
            Plans.Add(string.Join('\n', lines));
            return result;
        }
    }

    private static EfCoreOptionChainReader Reader(FinancialIngestionDbContext db) => new(db, new FixedTimeProvider(Now));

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

    private static Guid AddUnderlying(FinancialIngestionDbContext db, DateOnly? quoteDate = null)
    {
        var id = AddInstrument(db, 1001, "وبملت", "IRO1BMLT0001");
        db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, TradingInstrumentId = id, LatestPrice = 1734,
            SourceKind = "Intraday", TradingDate = quoteDate ?? Session, AsOf = Now
        });
        return id;
    }

    private static Guid AddContract(FinancialIngestionDbContext db, Guid underlying, int index)
    {
        var id = AddInstrument(db, 2000 + index, $"ضملت{9000 + index}", $"IRO9BMLT{index:0000}");
        db.OptionContracts.Add(new OptionContractRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = id, UnderlyingInstrumentId = underlying, Side = "Call",
            StrikePrice = 1000 + index, ExpiryDate = Session.AddDays(8), BeginDate = Session.AddDays(-90), ContractSize = 1000,
            OpenInterest = 100, PreviousOpenInterest = 90, OpenInterestObservedAt = Now, FirstSeenAt = Now, LastSynchronizedAt = Now
        });
        return id;
    }

    private static void AddIntraday(FinancialIngestionDbContext db, Guid instrument, DateOnly date, DateTimeOffset receivedAt, decimal volume) =>
        db.IntradayTradeSnapshots.Add(new IntradayTradeSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalSnapshotId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = date, TradingTime = new TimeOnly(12, 0), LastTradedPrice = 711, ClosingPrice = 718, PriceYesterday = 727,
            Volume = volume, ReceivedAt = receivedAt
        });

    private static void AddDaily(FinancialIngestionDbContext db, Guid instrument, DateOnly date, decimal volume) =>
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = date, LastTradedPrice = 711, ClosingPrice = 718, PriceYesterday = 727, Volume = volume, SourceInsertedAt = Now
        });

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
