using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 B11 groundwork: the read-only instrument-kind census.</summary>
public sealed class InstrumentKindCensus199Tests
{
    private static readonly DateOnly AsOf = new(2026, 12, 13);

    private static CensusInstrument Row(long code, string isin, string market, string kind, bool active = true, string provider = "TsetmcWebService", string symbol = "x") =>
        new(code, provider, isin, symbol, symbol, market, kind, active);

    [Fact]
    public void Groups_by_raw_codes_counts_each_code_once_and_reports_bar_coverage()
    {
        var rows = new[]
        {
            Row(1, "IRO1FOLD0001", "300", "1", symbol: "فولاد"),
            Row(1, "IRO1FOLD0001", "300", "1", provider: "StockMarketDb", symbol: "فولاد"),
            Row(2, "IRO1MSMI0001", "300", "1", symbol: "فملی"),
            Row(3, "IRO1OLD00001", "300", "1", active: false, symbol: "قدیمی"),
            Row(4, "IRT1AYAN0001", "305", "1", symbol: "آگاس"),
            Row(5, "", " ", "", symbol: "بی‌کد")
        };
        var stats = new[]
        {
            new CensusBarStats(1, 2400, AsOf.AddDays(-1)),
            new CensusBarStats(2, 150, AsOf.AddDays(-2)),
            new CensusBarStats(3, 900, AsOf.AddYears(-2)),
            new CensusBarStats(4, 300, AsOf.AddDays(-40))
        };

        var census = InstrumentKindCensusBuilder.Build(rows, stats, new InstrumentKindCensusRequest(200, 2, 30), AsOf, AsOf.AddDays(-30));

        Assert.Equal(5, census.Instruments);
        Assert.Equal(1, census.InstrumentsWithoutBars);
        Assert.Equal(3, census.Groups.Count);

        var shares = census.Groups[0];
        Assert.Equal(("300", "1", "IRO1"), (shares.MarketCode, shares.InstrumentKind, shares.IsinPrefix));
        Assert.Equal(3, shares.Instruments);
        Assert.Equal(2, shares.Active);
        Assert.Equal(3, shares.WithBars);
        Assert.Equal(2, shares.WithMinimumBars);
        Assert.Equal(2, shares.TradedRecently);
        Assert.Equal(["فولاد", "فملی"], shares.Examples.Select(item => item.Symbol));

        var fund = census.Groups.Single(group => group.IsinPrefix == "IRT1");
        Assert.Equal(0, fund.TradedRecently);
        Assert.Equal(1, fund.WithMinimumBars);

        var empty = census.Groups.Single(group => group.MarketCode == "(empty)");
        Assert.Equal(("(empty)", "(empty)"), (empty.InstrumentKind, empty.IsinPrefix));
        Assert.Equal(0, empty.WithBars);
    }

    [Theory]
    [InlineData(0, 5, 30)]
    [InlineData(200, 51, 30)]
    [InlineData(200, 5, 0)]
    public void Rejects_out_of_range_requests(int minimumBars, int examples, int recentDays) =>
        Assert.NotNull(new InstrumentKindCensusRequest(minimumBars, examples, recentDays).Validate());

    [Fact]
    public async Task Ef_source_counts_distinct_positive_close_days_across_providers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var now = new DateTimeOffset(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);
        Guid direct = Guid.NewGuid(), bridge = Guid.NewGuid();
        db.TradingInstruments.AddRange(
            new TradingInstrumentRow { Id = direct, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 7, InstrumentIsin = "IRO1FOLD0001", MarketCode = "300", InstrumentKind = "1", Symbol = "فولاد", IsActive = true, LastSynchronizedAt = now },
            new TradingInstrumentRow { Id = bridge, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "StockMarketDb", InstrumentCode = 7, Symbol = "فولاد", IsActive = true, LastSynchronizedAt = now });

        void Trade(Guid instrument, DateOnly day, decimal close) => db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = "p", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = day, ClosingPrice = close, LastTradedPrice = close, PriceYesterday = close, SourceInsertedAt = now
        });
        Trade(direct, AsOf.AddDays(-3), 100);
        Trade(bridge, AsOf.AddDays(-3), 100);
        Trade(bridge, AsOf.AddDays(-4), 100);
        Trade(direct, AsOf.AddDays(-1), 0);
        await db.SaveChangesAsync();

        var source = new EfCoreInstrumentKindCensusSource(db);
        var stats = Assert.Single(await source.ListBarStatsAsync(CancellationToken.None));
        Assert.Equal(new CensusBarStats(7, 2, AsOf.AddDays(-3)), stats);

        var census = InstrumentKindCensusBuilder.Build(
            await source.ListInstrumentsAsync(CancellationToken.None), [stats], new InstrumentKindCensusRequest(2), AsOf, AsOf.AddDays(-30));
        var group = Assert.Single(census.Groups);
        Assert.Equal(("300", "IRO1", 1, 1), (group.MarketCode, group.IsinPrefix, group.Instruments, group.WithMinimumBars));
    }
}
