using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.Technical.Bands;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 B13 change "ETF band groups": funds of IRT1/IRT3 get the band of their type.</summary>
public sealed class BandGroups199Tests : IAsyncLifetime
{
    private const long Leveraged = 501;
    private const long Ordinary = 502;
    private const long Unclassified = 503;
    private static readonly DateOnly Day = new(2026, 12, 6);
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<long, Guid> _ids = [];
    private SqliteConnection _connection = null!;
    private FinancialIngestionDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        foreach (var (code, symbol, isin) in new[] { (Leveraged, "اهرم", "IRT1AHRM0001"), (Ordinary, "دارایکم", "IRT1DARA0001"), (Unclassified, "نو", "IRT1NOWW0001") })
        {
            var id = Guid.NewGuid();
            _ids[code] = id;
            _db.TradingInstruments.Add(new TradingInstrumentRow
            {
                Id = id, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = code, InstrumentIsin = isin,
                Symbol = symbol, MarketCode = "NO", IsActive = true, LastSynchronizedAt = Now
            });
            for (var day = 0; day < 3; day++)
                _db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
                {
                    Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = id,
                    TradingDate = Day.AddDays(day), ClosingPrice = 1000, LastTradedPrice = 1000, PriceYesterday = 1000, PriceFirst = 1000,
                    PriceMin = 990, PriceMax = 1010, Volume = 1000, TotalTransactions = 10, SourceInsertedAt = Now
                });
        }

        Period("IRT1", 3m);
        Period("IRT1:LEV", 6m);
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private void Period(string market, decimal percent) =>
        _db.TechnicalBandPeriods.Add(new TechnicalBandPeriodRow
        {
            Id = Guid.NewGuid(), Market = market, From = Day.AddYears(-1), Percent = percent, Source = "test", AppliedBy = "test", AppliedAt = Now
        });

    private Categories Store() => new(new Dictionary<Guid, FundCategory>
    {
        [_ids[Leveraged]] = FundCategory.Leveraged,
        [_ids[Ordinary]] = FundCategory.EquityIndex
    });

    [Theory]
    [InlineData("IRT1", FundCategory.Leveraged, "IRT1:LEV")]
    [InlineData("IRT3", FundCategory.EquityActive, "IRT3:EQ")]
    [InlineData("IRT1", FundCategory.Gold, "IRT1:COM")]
    [InlineData("IRT1", FundCategory.Mixed, null)]
    [InlineData("IRTK", FundCategory.Gold, null)]
    [InlineData("IRO1", FundCategory.Leveraged, null)]
    public void Group_key_is_market_plus_fund_type_only_for_split_markets(string market, FundCategory category, string? expected) =>
        Assert.Equal(expected, BandGroupRules.GroupKey(market, category));

    [Fact]
    public void Group_keys_parse_back_and_are_accepted_by_the_sampler()
    {
        Assert.All(BandGroupRules.GroupKeys, key => Assert.True(key.Length <= 8, key));
        var (market, categories) = BandGroupRules.Parse("IRT1:LEV");
        Assert.Equal("IRT1", market);
        Assert.Equal([FundCategory.Leveraged], categories);
        Assert.Empty(BandGroupRules.Parse("IRO1").Categories);
        Assert.Null(BandSampler.Validate(new BandSamplingRequest(Markets: BandGroupRules.GroupKeys)));
        Assert.NotNull(BandSampler.Validate(new BandSamplingRequest(Markets: ["IRT1:XX"])));
    }

    [Fact]
    public async Task Bars_use_the_group_period_and_fall_back_to_the_market_without_a_type()
    {
        var inputs = new EfCoreAdjustedBarInputs(_db, new EfCorePriceAdjustmentEventStore(_db), Store());

        Assert.Equal(6m, Assert.Single((await inputs.LoadAsync(Leveraged, Day.AddDays(5), CancellationToken.None)).MarketBandPeriods!).Percent);
        Assert.Equal(3m, Assert.Single((await inputs.LoadAsync(Ordinary, Day.AddDays(5), CancellationToken.None)).MarketBandPeriods!).Percent);
        Assert.Equal(3m, Assert.Single((await inputs.LoadAsync(Unclassified, Day.AddDays(5), CancellationToken.None)).MarketBandPeriods!).Percent);
        // Without the category store (older wiring) every fund keeps its market's periods.
        var plain = new EfCoreAdjustedBarInputs(_db, new EfCorePriceAdjustmentEventStore(_db));
        Assert.Equal(3m, Assert.Single((await plain.LoadAsync(Leveraged, Day.AddDays(5), CancellationToken.None)).MarketBandPeriods!).Percent);
    }

    [Fact]
    public async Task Group_references_are_funds_of_that_type_only()
    {
        var source = new EfCoreBandSamplingSource(_db, Store());

        Assert.Equal([Leveraged], (await source.ReferencesAsync("IRT1:LEV", 5, CancellationToken.None)).Select(item => item.InsCode));
        Assert.Equal([Ordinary], (await source.ReferencesAsync("IRT1:EQ", 5, CancellationToken.None)).Select(item => item.InsCode));
        Assert.Empty(await source.ReferencesAsync("IRT1:COM", 5, CancellationToken.None));
        Assert.Equal(3, (await source.ReferencesAsync("IRT1", 5, CancellationToken.None)).Count);
    }

    private sealed class Categories(IReadOnlyDictionary<Guid, FundCategory> byInstrument) : IFundClassificationStore
    {
        public Task<IReadOnlyList<FundClassification>> LoadAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundClassification>>(byInstrument
                .Select(item => FundClassification.Restore(FundListingKey.ForInstrument(item.Key), item.Value, null,
                    FundClassificationSource.Admin, "test", null, null, Now, Now))
                .ToList());

        public Task SaveAsync(IReadOnlyCollection<FundClassification> classifications, FundCategoryAuditEntry? audit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
