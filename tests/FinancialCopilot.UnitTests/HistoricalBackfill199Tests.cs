using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 0, B2: historical daily backfill (policy and the TSETMC service over SQLite).</summary>
public sealed class HistoricalBackfill199Tests
{
    private const string Provider = "TsetmcWebService";
    private const long KnownShare = 1001;
    private const long DelistedShare = 2002;
    private const long KnownIndex = 9001;

    // Friday 2026-12-11 13:30 Tehran: outside every quiet window.
    private static readonly DateTimeOffset Friday = DateTimeOffset.Parse("2026-12-11T10:00:00Z");

    // Saturday 2016-04-09 .. Wednesday 2016-04-13; Monday 2016-04-11 is made a holiday.
    private static readonly DateOnly From = new(2016, 4, 9);
    private static readonly DateOnly To = new(2016, 4, 13);
    private static readonly DateOnly Holiday = new(2016, 4, 11);

    // ---------------------------------------------------------------- policy

    [Fact]
    public void ResolveRange_DefaultsToThe1395StartAndTheDayBeforeTheLiveFeed()
    {
        var (from, to, error) = HistoricalBackfillPolicy.ResolveRange(
            new HistoricalBackfillRequest(), new DateOnly(2026, 8, 4), new DateOnly(2026, 12, 11));

        Assert.Null(error);
        Assert.Equal(new DateOnly(2016, 3, 20), from);
        Assert.Equal(new DateOnly(2026, 8, 3), to);
    }

    [Fact]
    public void ResolveRange_RejectsTodayAndReversedRanges()
    {
        var today = new DateOnly(2026, 12, 11);
        Assert.NotNull(HistoricalBackfillPolicy.ResolveRange(new(To: today), null, today).Error);
        Assert.NotNull(HistoricalBackfillPolicy.ResolveRange(new(From: To, To: From), null, today).Error);
        Assert.NotNull(HistoricalBackfillPolicy.ResolveRange(new(From: new DateOnly(2001, 1, 1)), null, today).Error);
        Assert.Equal(today.AddDays(-1), HistoricalBackfillPolicy.ResolveRange(new(), null, today).To);
    }

    [Fact]
    public void NextDate_SkipsThursdayAndFriday()
    {
        var wednesday = new DateOnly(2016, 4, 13);
        Assert.Equal(new DateOnly(2016, 4, 16), HistoricalBackfillPolicy.NextDate(wednesday, From));
        Assert.Equal(From, HistoricalBackfillPolicy.NextDate(null, From));
        Assert.Equal(new DateOnly(2016, 4, 16), HistoricalBackfillPolicy.NextDate(null, new DateOnly(2016, 4, 14)));
    }

    [Fact]
    public void IsQuiet_CoversTradingWeekdaysOnly()
    {
        var windows = HistoricalBackfillPolicy.ParseQuietWindows(["08:30-13:30"]);
        Assert.True(HistoricalBackfillPolicy.IsQuiet(DateTimeOffset.Parse("2026-12-12T06:00:00Z"), windows)); // Sat 09:30
        Assert.False(HistoricalBackfillPolicy.IsQuiet(DateTimeOffset.Parse("2026-12-12T11:00:00Z"), windows)); // Sat 14:30
        Assert.False(HistoricalBackfillPolicy.IsQuiet(DateTimeOffset.Parse("2026-12-11T06:00:00Z"), windows)); // Fri 09:30
        Assert.Throws<FormatException>(() => HistoricalBackfillPolicy.ParseQuietWindows(["13:30-08:30"]));
        Assert.Throws<FormatException>(() => HistoricalBackfillPolicy.ParseQuietWindows(["9-10"]));
    }

    [Fact]
    public void Compare_ReportsOnlyKnownDifferingValues()
    {
        var stored = new DailyTradeValues(100, 101, 99, null, null, null, 5000);
        var provider = new DailyTradeValues(100, 102, 99, 98, 97, 103, 5000);

        var differences = HistoricalBackfillPolicy.Compare(stored, provider);

        var only = Assert.Single(differences);
        Assert.Equal(("Last", 101m, 102m), only);
    }

    // ---------------------------------------------------------------- service

    [Fact]
    public async Task DryRun_ReadsAndCountsButStoresNothing()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = fixture.Service();

        var start = await service.StartAsync(new(From, To, DryRun: true), "owner", CancellationToken.None);
        Assert.Equal(HistoricalBackfillStartOutcome.Started, start.Outcome);
        Assert.Equal(HistoricalBackfillSliceOutcome.Finished, await RunToEndAsync(fixture));

        var run = Assert.Single(await fixture.Db.HistoricalBackfillRuns.AsNoTracking().ToListAsync());
        Assert.Equal(nameof(HistoricalBackfillStatus.Completed), run.Status);
        Assert.False(run.Active);
        Assert.Equal(5, run.DatesProcessed);
        Assert.Equal(1, run.Holidays);
        Assert.Equal(4, run.TradeRowsInserted); // would insert: the known share on four trading days
        Assert.Equal(4, run.OrphanRows);
        Assert.Equal(0, await fixture.Db.DailyInstrumentTrades.CountAsync());
        Assert.Equal(0, await fixture.Db.DailyIndexSnapshots.CountAsync());
        Assert.Equal(0, await fixture.Db.HistoricalOrphanDailyBars.CountAsync());
        Assert.Equal(0, await fixture.Db.MarketCalendarDays.CountAsync());
        Assert.Equal(0, await fixture.Db.TradingInstruments.CountAsync(row => row.InstrumentCode == DelistedShare));
    }

    [Fact]
    public async Task RealRun_InsertsMissingRowsKeepsStoredOnesAndRecordsDifferences()
    {
        await using var fixture = await Fixture.CreateAsync();
        // The live feed already stored Sunday with a different close; a bridge row exists for Saturday.
        var sunday = From.AddDays(1);
        fixture.Db.DailyInstrumentTrades.Add(Trade(fixture.ShareId, Provider, TsetmcDailyTradeIds.For(KnownShare, sunday), sunday, close: 555));
        fixture.Db.DailyInstrumentTrades.Add(Trade(fixture.BridgeShareId, "StockMarketDb", Guid.NewGuid(), From, close: 1000));
        await fixture.Db.SaveChangesAsync();

        var start = await fixture.Service().StartAsync(new(From, To, DryRun: false), "owner", CancellationToken.None);
        Assert.Equal(HistoricalBackfillStartOutcome.Started, start.Outcome);
        await RunToEndAsync(fixture);

        var run = await fixture.Db.HistoricalBackfillRuns.AsNoTracking().SingleAsync();
        Assert.Equal(nameof(HistoricalBackfillStatus.Completed), run.Status);
        Assert.Equal(To, run.Cursor);
        Assert.Equal(4, run.TradingDays);
        Assert.Equal(1, run.Holidays);
        Assert.Equal(3, run.TradeRowsInserted); // four trading days minus the stored Sunday
        Assert.Equal(1, run.TradeRowsExisting);
        Assert.Equal(4, run.OrphanRows);
        Assert.Equal(4, run.IndexRowsInserted);
        Assert.Equal(1, run.Discrepancies);
        Assert.Equal(5 * 3, run.Calls); // two flows + indices per weekday

        // Stored Sunday row is untouched; the difference is recorded instead.
        var sundayRow = await fixture.Db.DailyInstrumentTrades.AsNoTracking()
            .SingleAsync(row => row.ProviderName == Provider && row.TradingDate == sunday);
        Assert.Equal(555m, sundayRow.ClosingPrice);
        var discrepancy = await fixture.Db.HistoricalBackfillDiscrepancies.AsNoTracking().SingleAsync();
        Assert.Equal(("Close", 555m, 1000m), (discrepancy.Field, discrepancy.StoredValue!.Value, discrepancy.ProviderValue!.Value));

        // The bridge row stays and the direct-feed row is added beside it, on the preferred catalog row.
        var saturday = await fixture.Db.DailyInstrumentTrades.AsNoTracking().Where(row => row.TradingDate == From).ToListAsync();
        Assert.Equal(2, saturday.Count);
        var added = saturday.Single(row => row.ProviderName == Provider);
        Assert.Equal(fixture.ShareId, added.TradingInstrumentId);
        Assert.Equal(TsetmcDailyTradeIds.For(KnownShare, From), added.ExternalTradeId);
        Assert.Equal(990m, added.PriceFirst);
        Assert.Equal(1010m, added.PriceMax);

        // Delisted code: orphan table, never a catalog stub.
        Assert.Equal(0, await fixture.Db.TradingInstruments.CountAsync(row => row.InstrumentCode == DelistedShare));
        Assert.Equal(4, await fixture.Db.HistoricalOrphanDailyBars.CountAsync(row => row.InsCode == DelistedShare));

        var calendar = await fixture.Db.MarketCalendarDays.AsNoTracking().OrderBy(row => row.TradingDate).ToListAsync();
        Assert.Equal(5, calendar.Count);
        Assert.False(calendar.Single(row => row.TradingDate == Holiday).HasTrades);
        Assert.Equal(4, await fixture.Db.DailyIndexSnapshots.CountAsync(row => row.SourceKind == "TechnicalBackfill"));

        // A second run over the same range adds nothing.
        await fixture.Service().StartAsync(new(From, To, DryRun: false), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);
        var second = await fixture.Db.HistoricalBackfillRuns.AsNoTracking().Where(row => row.Id != run.Id).SingleAsync();
        Assert.Equal(0, second.TradeRowsInserted);
        Assert.Equal(0, second.IndexRowsInserted);
        Assert.Equal(0, second.OrphanRows);
        Assert.Equal(4, second.TradeRowsExisting);
    }

    [Fact]
    public async Task FillMissingOhlc_CompletesEmptyFieldsOnlyAndNeverChangesStoredValues()
    {
        await using var fixture = await Fixture.CreateAsync();
        var sunday = From.AddDays(1);
        var closeOnly = Trade(fixture.ShareId, Provider, TsetmcDailyTradeIds.For(KnownShare, From), From, close: 1000);
        var partial = Trade(fixture.ShareId, Provider, TsetmcDailyTradeIds.For(KnownShare, sunday), sunday, close: 1000);
        partial.PriceMax = 1234; // stored value, must stay
        fixture.Db.DailyInstrumentTrades.AddRange(closeOnly, partial);
        await fixture.Db.SaveChangesAsync();

        // Without the switch nothing changes.
        await fixture.Service().StartAsync(new(From, sunday, DryRun: false), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);
        Assert.Null((await fixture.Db.DailyInstrumentTrades.AsNoTracking().SingleAsync(row => row.Id == closeOnly.Id)).PriceFirst);

        // Dry run only counts.
        await fixture.Service().StartAsync(new(From, sunday, DryRun: true, FillMissingOhlc: true), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);
        Assert.Null((await fixture.Db.DailyInstrumentTrades.AsNoTracking().SingleAsync(row => row.Id == closeOnly.Id)).PriceFirst);

        var started = await fixture.Service().StartAsync(
            new(From, sunday, DryRun: false, FillMissingOhlc: true), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);

        var run = (await fixture.Service().GetAsync(started.Run!.Id, CancellationToken.None))!;
        Assert.True(run.FillMissingOhlc);
        Assert.Equal(2, run.TradeRowsOhlcFilled);
        Assert.Equal(0, run.TradeRowsInserted);
        var filled = await fixture.Db.DailyInstrumentTrades.AsNoTracking().SingleAsync(row => row.Id == closeOnly.Id);
        Assert.Equal((990m, 980m, 1010m), (filled.PriceFirst!.Value, filled.PriceMin!.Value, filled.PriceMax!.Value));
        Assert.Equal(1000m, filled.ClosingPrice);
        var kept = await fixture.Db.DailyInstrumentTrades.AsNoTracking().SingleAsync(row => row.Id == partial.Id);
        Assert.Equal((990m, 980m, 1234m), (kept.PriceFirst!.Value, kept.PriceMin!.Value, kept.PriceMax!.Value));
        Assert.Equal(1, run.Discrepancies); // the stored 1234 high differs from the provider's 1010
    }

    [Fact]
    public async Task ReplaceIndexValues_OverwritesDifferingDirectFeedValuesAndKeepsTheOldOne()
    {
        await using var fixture = await Fixture.CreateAsync();
        var indexId = await fixture.Db.TradingInstruments.Where(row => row.InstrumentCode == KnownIndex).Select(row => row.Id).SingleAsync();
        var tenth = new DailyIndexSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, TradingInstrumentId = indexId, TradingDate = From,
            Value = 7_500, SourceKind = "IntradayClose", ObservedAt = Friday.AddDays(-1)
        };
        var same = new DailyIndexSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, TradingInstrumentId = indexId, TradingDate = From.AddDays(1),
            Value = 75_000, SourceKind = "IntradayClose", ObservedAt = Friday.AddDays(-1)
        };
        fixture.Db.DailyIndexSnapshots.AddRange(tenth, same);
        await fixture.Db.SaveChangesAsync();

        await fixture.Service().StartAsync(new(From, From.AddDays(1), DryRun: true, ReplaceIndexValues: true), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);
        Assert.Equal(7_500m, (await fixture.Db.DailyIndexSnapshots.AsNoTracking().SingleAsync(row => row.Id == tenth.Id)).Value);

        var started = await fixture.Service().StartAsync(
            new(From, From.AddDays(1), DryRun: false, ReplaceIndexValues: true), "owner", CancellationToken.None);
        await RunToEndAsync(fixture);

        var run = (await fixture.Service().GetAsync(started.Run!.Id, CancellationToken.None))!;
        Assert.Equal(1, run.IndexRowsReplaced);
        var fixedRow = await fixture.Db.DailyIndexSnapshots.AsNoTracking().SingleAsync(row => row.Id == tenth.Id);
        Assert.Equal((75_000m, 75_500m, 74_800m, "TechnicalBackfill"), (fixedRow.Value!.Value, fixedRow.High!.Value, fixedRow.Low!.Value, fixedRow.SourceKind));
        Assert.Equal("IntradayClose", (await fixture.Db.DailyIndexSnapshots.AsNoTracking().SingleAsync(row => row.Id == same.Id)).SourceKind);
        var kept = await fixture.Db.HistoricalBackfillDiscrepancies.AsNoTracking().SingleAsync(row => row.RunId == run.Id);
        Assert.Equal((7_500m, 75_000m), (kept.StoredValue!.Value, kept.ProviderValue!.Value));
    }

    [Fact]
    public async Task FailedDate_StoresNothingWaitsThenSkipsIntoTheFailedList()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Client.FailingDates.Add(From);
        var clock = fixture.Clock;
        await fixture.Service().StartAsync(new(From, From, DryRun: false), "owner", CancellationToken.None);

        Assert.Equal(HistoricalBackfillSliceOutcome.Waiting, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));
        var run = await fixture.Db.HistoricalBackfillRuns.AsNoTracking().SingleAsync();
        Assert.Equal(1, run.CurrentDateAttempts);
        Assert.NotNull(run.RetryAfter);
        Assert.Null(run.Cursor);
        Assert.Equal(0, await fixture.Db.DailyInstrumentTrades.CountAsync());

        // Still waiting before the retry time.
        Assert.Equal(HistoricalBackfillSliceOutcome.Waiting, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));

        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HistoricalBackfillSliceOutcome.Waiting, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HistoricalBackfillSliceOutcome.Finished, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));

        run = await fixture.Db.HistoricalBackfillRuns.AsNoTracking().SingleAsync();
        Assert.Equal(nameof(HistoricalBackfillStatus.Completed), run.Status);
        Assert.Equal(1, run.FailedDates);
        Assert.Equal("2016-04-09", run.FailedDateList);
        Assert.Equal(0, run.DatesProcessed);
        Assert.Equal(0, await fixture.Db.DailyInstrumentTrades.CountAsync());
    }

    [Fact]
    public async Task OneActiveRun_CancelStopsBeforeTheNextDate()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = fixture.Service();
        var started = await service.StartAsync(new(From, To, DryRun: false), "owner", CancellationToken.None);
        var again = await fixture.Service().StartAsync(new(From, To), "owner", CancellationToken.None);
        Assert.Equal(HistoricalBackfillStartOutcome.AlreadyRunning, again.Outcome);
        Assert.Equal(started.Run!.Id, again.Run!.Id);

        Assert.True(await fixture.Service().CancelAsync(started.Run.Id, "owner", CancellationToken.None));
        Assert.Equal(HistoricalBackfillStatus.CancelRequested, (await fixture.Service().GetAsync(started.Run.Id, CancellationToken.None))!.Status);

        Assert.Equal(HistoricalBackfillSliceOutcome.Finished, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));
        var run = await fixture.Db.HistoricalBackfillRuns.AsNoTracking().SingleAsync();
        Assert.Equal(nameof(HistoricalBackfillStatus.Cancelled), run.Status);
        Assert.Equal("owner", run.CancelRequestedBy);
        Assert.Equal(0, run.Calls);
        Assert.False(await fixture.Service().CancelAsync(started.Run.Id, "owner", CancellationToken.None));
        Assert.Equal(HistoricalBackfillStartOutcome.Started,
            (await fixture.Service().StartAsync(new(From, To), "owner", CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task QuietWindow_MakesNoProviderCall()
    {
        await using var fixture = await Fixture.CreateAsync(DateTimeOffset.Parse("2026-12-12T06:00:00Z")); // Sat 09:30
        await fixture.Service().StartAsync(new(From, To, DryRun: false), "owner", CancellationToken.None);

        Assert.Equal(HistoricalBackfillSliceOutcome.Waiting, await fixture.Service().ProcessNextSliceAsync(CancellationToken.None));
        Assert.Equal(0, fixture.Client.Calls);
    }

    [Fact]
    public async Task Start_IsRefusedWithoutTsetmcCredentials()
    {
        await using var fixture = await Fixture.CreateAsync(userName: string.Empty);
        var result = await fixture.Service().StartAsync(new(From, To), "owner", CancellationToken.None);
        Assert.Equal(HistoricalBackfillStartOutcome.NotOperational, result.Outcome);
    }

    [Fact]
    public void DailyTradeIds_AreStablePerCodeAndDay()
    {
        Assert.Equal(TsetmcDailyTradeIds.For(KnownShare, From), TsetmcDailyTradeIds.For(KnownShare, From));
        Assert.NotEqual(TsetmcDailyTradeIds.For(KnownShare, From), TsetmcDailyTradeIds.For(KnownShare, To));
        Assert.NotEqual(TsetmcDailyTradeIds.For(KnownShare, From), TsetmcDailyTradeIds.For(DelistedShare, From));
    }

    private static async Task<HistoricalBackfillSliceOutcome> RunToEndAsync(Fixture fixture)
    {
        for (var i = 0; i < 20; i++)
        {
            var outcome = await fixture.Service().ProcessNextSliceAsync(CancellationToken.None);
            if (outcome != HistoricalBackfillSliceOutcome.Progressed)
                return outcome;
        }

        throw new InvalidOperationException("The run did not finish.");
    }

    private static DailyInstrumentTradeRow Trade(Guid instrumentId, string provider, Guid externalId, DateOnly date, decimal close) => new()
    {
        Id = Guid.NewGuid(),
        ProviderName = provider,
        ExternalTradeId = externalId,
        TradingInstrumentId = instrumentId,
        TradingDate = date,
        ClosingPrice = close,
        LastTradedPrice = 1005,
        PriceYesterday = 1000,
        Volume = 5000,
        SourceInsertedAt = Friday.AddDays(-1)
    };

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly string _userName;

        private Fixture(SqliteConnection connection, FinancialIngestionDbContext db, MutableClock clock, string userName)
        {
            _connection = connection;
            Db = db;
            Clock = clock;
            _userName = userName;
        }

        public FinancialIngestionDbContext Db { get; }

        public MutableClock Clock { get; }

        public FakeClient Client { get; } = new();

        public Guid ShareId { get; } = Guid.NewGuid();

        public Guid BridgeShareId { get; } = Guid.NewGuid();

        public static async Task<Fixture> CreateAsync(DateTimeOffset? now = null, string userName = "user")
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
                .UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();
            var fixture = new Fixture(connection, db, new MutableClock(now ?? Friday), userName);
            db.TradingInstruments.AddRange(
                new TradingInstrumentRow
                {
                    Id = fixture.ShareId, ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
                    InstrumentCode = KnownShare, Symbol = "فولاد", IsActive = true, LastSynchronizedAt = Friday
                },
                new TradingInstrumentRow
                {
                    Id = fixture.BridgeShareId, ProviderName = "StockMarketDb", ExternalInstrumentId = Guid.NewGuid(),
                    InstrumentCode = KnownShare, Symbol = "فولاد", IsActive = true, LastSynchronizedAt = Friday.AddYears(-1)
                },
                new TradingInstrumentRow
                {
                    Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
                    InstrumentCode = KnownIndex, Symbol = "شاخص کل", IsActive = true, LastSynchronizedAt = Friday
                });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return fixture;
        }

        /// <summary>A fresh service over the same database, like one worker scope.</summary>
        public TsetmcHistoricalBackfillService Service()
        {
            Db.ChangeTracker.Clear();
            return new TsetmcHistoricalBackfillService(
                Db,
                Client,
                Options.Create(new TsetmcWebServiceOptions { Enabled = true, UserName = _userName, Password = "secret" }),
                Options.Create(new TechnicalBackfillOptions
                {
                    Flows = [1, 2], DelayBetweenCallsMs = 0, DatesPerSlice = 2, MaxAttemptsPerDate = 3, RetryAfterMinutes = 10,
                    QuietWindowsTehran = ["08:30-13:30"]
                }),
                Clock,
                NullLogger<TsetmcHistoricalBackfillService>.Instance,
                (_, _) => Task.CompletedTask);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeClient : ITsetmcWebServiceClient
    {
        public HashSet<DateOnly> FailingDates { get; } = [];

        public int Calls { get; private set; }

        public Task<IReadOnlyList<TsetmcDailyTradeRecord>> GetDailyTradesAsync(DateOnly date, byte flow, CancellationToken cancellationToken)
        {
            Calls++;
            if (FailingDates.Contains(date))
                throw new FinancialProviderException(FinancialProviderErrorCode.RemoteUnavailable, "TSETMC down");
            if (date == Holiday)
                return Task.FromResult<IReadOnlyList<TsetmcDailyTradeRecord>>([]);
            IReadOnlyList<TsetmcDailyTradeRecord> rows = flow switch
            {
                1 => [Record(KnownShare, "فولاد", date)],
                2 => [Record(DelistedShare, "قدیمی", date)],
                _ => []
            };
            return Task.FromResult(rows);
        }

        public Task<IReadOnlyList<TsetmcDailyIndexRecord>> GetDailyIndicesAsync(DateOnly date, CancellationToken cancellationToken)
        {
            Calls++;
            IReadOnlyList<TsetmcDailyIndexRecord> rows = date == Holiday ? [] : [new TsetmcDailyIndexRecord(KnownIndex, date, 75_000, 75_500, 74_800, 0.4m)];
            return Task.FromResult(rows);
        }

        private static TsetmcDailyTradeRecord Record(long insCode, string symbol, DateOnly date) =>
            new(insCode, symbol, date, ClosingPrice: 1000, LastTradedPrice: 1005, PriceYesterday: 1000, PriceFirst: 990,
                PriceMin: 980, PriceMax: 1010, PriceChange: 5, TotalTransactions: 12, Volume: 5000, TotalCapital: 5_000_000);

        public Task<IReadOnlyList<TsetmcInstrumentRecord>> GetInstrumentsAsync(byte flow, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TsetmcIntradayTradeRecord>> GetIntradayTradesAsync(byte flow, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TsetmcIntradayIndexRecord>> GetIntradayIndicesAsync(byte flow, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
