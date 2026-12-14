using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 0, B5–B6: adjusted bars stored by generation over SQLite.</summary>
public sealed class AdjustedBarStore199Tests : IAsyncLifetime
{
    private const long Share = 1001;
    private static readonly DateOnly Start = new(2026, 10, 3); // Saturday
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);

    private readonly Guid _directId = Guid.NewGuid();
    private readonly Guid _bridgeId = Guid.NewGuid();
    private readonly Guid _indexId = Guid.NewGuid();
    private SqliteConnection _connection = null!;
    private FinancialIngestionDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        _db.TradingInstruments.AddRange(
            new TradingInstrumentRow { Id = _directId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = Share, Symbol = "فولاد", IsActive = true, LastSynchronizedAt = Now },
            new TradingInstrumentRow { Id = _bridgeId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "StockMarketDb", InstrumentCode = Share, Symbol = "فولاد", IsActive = true, LastSynchronizedAt = Now.AddYears(-1) },
            new TradingInstrumentRow { Id = _indexId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 9001, Symbol = "شاخص", IsActive = true, LastSynchronizedAt = Now });
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static DateOnly Day(int index) => Start.AddDays(index);

    private void AddDay(int index, decimal close, decimal? first = 100, Guid? instrument = null, string provider = "TsetmcWebService")
    {
        _db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = provider, ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument ?? _directId,
            TradingDate = Day(index), ClosingPrice = close, LastTradedPrice = close, PriceYesterday = close,
            PriceFirst = first, PriceMin = first is null ? null : close - 5, PriceMax = first is null ? null : close + 5,
            Volume = 1000, TotalTransactions = 10, SourceInsertedAt = Now
        });
        _db.DailyIndexSnapshots.Add(new DailyIndexSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", TradingInstrumentId = _indexId, TradingDate = Day(index),
            Value = 1, SourceKind = "test", ObservedAt = Now
        });
    }

    private AdjustedBarRefresher Refresher()
    {
        _db.ChangeTracker.Clear();
        return new AdjustedBarRefresher(
            new EfCoreAdjustedBarInputs(_db, new EfCorePriceAdjustmentEventStore(_db)),
            new EfCoreAdjustedBarStore(_db, new FixedTime(Now)),
            AdjustedBarSettings.Default);
    }

    private EfCoreAdjustedBarStore Store() => new(_db, new FixedTime(Now));

    [Fact]
    public async Task FirstBuild_ThenUnchanged_ThenAppendsANewDay()
    {
        for (var i = 0; i < 5; i++)
            AddDay(i, 100 + i);
        await _db.SaveChangesAsync();

        var first = await Refresher().RefreshAsync(Share, Day(10), false, default);
        var again = await Refresher().RefreshAsync(Share, Day(10), false, default);
        AddDay(5, 110);
        await _db.SaveChangesAsync();
        var appended = await Refresher().RefreshAsync(Share, Day(10), false, default);

        Assert.Equal((AdjustedBarRefreshOutcome.NewGeneration, 1, 5), (first.Outcome, first.Generation, first.BarsWritten));
        Assert.Equal(AdjustedBarRefreshOutcome.Unchanged, again.Outcome);
        Assert.Equal((AdjustedBarRefreshOutcome.Appended, 1, 1), (appended.Outcome, appended.Generation, appended.BarsWritten));
        var bars = await Store().ReadCurrentAsync(Share, 100, default);
        Assert.Equal(6, bars.Count);
        Assert.Equal(1, (await Store().SummaryAsync(default)).Instruments);
    }

    [Fact]
    public async Task NewEvent_MakesANewGeneration_AndKeepsTheOldOneUnchanged()
    {
        // 15 days, so the drop on day 3 is older than the provisional-factor look-back and stays unadjusted at first.
        for (var i = 0; i < 15; i++)
            AddDay(i, i < 3 ? 100 : 50);
        await _db.SaveChangesAsync();
        await Refresher().RefreshAsync(Share, Day(20), false, default);

        _db.PriceAdjustmentEvents.Add(new PriceAdjustmentEventRow
        {
            Id = Guid.NewGuid(), Flow = 1, InsCode = Share, SourceDate = Day(3), ExDate = Day(3),
            AdjustedPrice = 50, UnadjustedPrice = 100, Factor = 0.5m, Status = "Verified", Revision = 1, LastSeenAt = Now, FirstSeenAt = Now
        });
        await _db.SaveChangesAsync();
        var result = await Refresher().RefreshAsync(Share, Day(20), false, default);

        Assert.Equal((AdjustedBarRefreshOutcome.NewGeneration, 2), (result.Outcome, result.Generation));
        Assert.Equal("adjustment changed", result.Reason);
        var current = await Store().ReadCurrentAsync(Share, 100, default);
        Assert.Equal(50m, current[0].Close);
        var old = await _db.AdjustedDailyBars.AsNoTracking().Where(row => row.Generation == 1).OrderBy(row => row.TradingDate).ToListAsync();
        Assert.Equal(100m, old[0].Close);
        Assert.Equal(1, await _db.AdjustedBarGenerations.CountAsync(row => row.SupersededAt != null));
    }

    [Fact]
    public async Task StoredAdjustedClose_EqualsAdjustedPriceService_WithTwoSourcesOnADay()
    {
        for (var i = 0; i < 6; i++)
            AddDay(i, i < 3 ? 100 : 50);
        // The bridge row of day 1 has a higher close and no open/high/low: close follows Feature 169 (higher), the rest the direct row.
        AddDay(1, 101, first: null, instrument: _bridgeId, provider: "StockMarketDb");
        _db.DailyIndexSnapshots.RemoveRange(_db.DailyIndexSnapshots.Local.Where(row => row.TradingDate == Day(1)).Skip(1));
        _db.PriceAdjustmentEvents.Add(new PriceAdjustmentEventRow
        {
            Id = Guid.NewGuid(), Flow = 1, InsCode = Share, SourceDate = Day(3), ExDate = Day(3),
            AdjustedPrice = 50, UnadjustedPrice = 100, Factor = 0.5m, Status = "Verified", Revision = 1, LastSeenAt = Now, FirstSeenAt = Now
        });
        await _db.SaveChangesAsync();

        await Refresher().RefreshAsync(Share, Day(10), false, default);
        var stored = await Store().ReadCurrentAsync(Share, 100, default);
        var service = new AdjustedPriceService(new EfCoreRawDailyPriceReader(_db), new EfCorePriceAdjustmentEventStore(_db));
        var reference = await service.GetDailySeriesAsync(new AdjustedPriceRequest(null, Share, Day(10), 100), default);

        Assert.Equal(reference.Series!.Points.Select(point => point.AdjustedClose), stored.Select(bar => bar.Close));
        Assert.Equal(101m, stored[1].RawClose);
        Assert.Equal(100m, stored[1].RawOpen);
    }

    [Fact]
    public async Task BackfilledOlderDay_MakesANewGeneration()
    {
        for (var i = 2; i < 5; i++)
            AddDay(i, 100);
        await _db.SaveChangesAsync();
        await Refresher().RefreshAsync(Share, Day(10), false, default);
        AddDay(0, 100);
        await _db.SaveChangesAsync();

        var result = await Refresher().RefreshAsync(Share, Day(10), false, default);

        Assert.Equal(AdjustedBarRefreshOutcome.NewGeneration, result.Outcome);
        Assert.Equal("older days were added (back-fill)", result.Reason);
    }

    [Fact]
    public void Plan_FlagsOnlyChangesDoNotChurn_AndMissedDaysCountMarketDaysBetweenBars()
    {
        var bar = new RawDailyBar(Day(0), 1, 2, 1, 1, 1, 1, 10);
        var built = TechnicalBarBuilder.Build([bar], [], Day(0), TechnicalBarContext.Without());
        var version = AdjustedBarRefresher.DataVersion(built);
        var stored = new StoredBarGeneration(1, version, Day(0), [AdjustedBarRefresher.Key(built[0])]);

        var (append, reason) = AdjustedBarRefresher.Plan(stored, version, built);

        Assert.NotNull(append);
        Assert.Empty(append);
        Assert.Null(reason);
        var missed = AdjustedBarRefresher.MissedMarketDays([Day(0), Day(9)], [Day(0), Day(1), Day(2), Day(5), Day(9)]);
        Assert.Equal(3, missed[Day(9)]);
    }

    [Fact]
    public void Options_ParseBandPeriodsAndRejectOverlaps()
    {
        Assert.True(TechnicalBarsOptions.TryParsePeriods(["2016-03-20..2020-01-01=5", "2020-01-02..=3"], out var periods));
        Assert.Equal(2, periods.Count);
        Assert.False(TechnicalBarsOptions.TryParsePeriods(["2016-03-20..2020-01-01=5", "2019-01-01..=3"], out _));
        Assert.False(TechnicalBarsOptions.TryParsePeriods(["2016-03-20=5"], out _));
        Assert.False(new TechnicalBarsOptions { RunAtTehran = "25:00" }.IsValid);
        Assert.True(new TechnicalBarsOptions().IsValid);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
