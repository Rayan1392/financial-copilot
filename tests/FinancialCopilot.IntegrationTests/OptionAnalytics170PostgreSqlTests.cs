using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Options;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 170 against a migrated PostgreSQL database: the trading-state reader and the contract lookup translate to
/// SQL, and the snapshot carries the instrument identities and last-trade dates the analytics need.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OptionAnalytics170PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // 2026-11-28 10:00 IRST, a Saturday (trading day, inside the session).
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-28T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 11, 28);
    private const string Provider = "TsetmcWebService";

    [SkippableFact]
    public async Task TradingStateReader_ReadsStatusAndBands()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var instrument = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        db.InstrumentTradingStates.AddRange(
            State(instrument, Today, 1400m, 1500m, "Allowed"),
            State(instrument, Today.AddDays(-1), 1390m, 1490m, "NotARealStatus"),
            State(instrument, Today.AddDays(-2), null, null, "Prohibited"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var reader = new EfCoreInstrumentTradingStateReader(db);

        var today = (await reader.GetOnDateAsync([instrument, Guid.NewGuid()], Today, default)).Single();
        var unknownStatus = (await reader.GetOnDateAsync([instrument], Today.AddDays(-1), default))[instrument];
        var noBand = (await reader.GetOnDateAsync([instrument], Today.AddDays(-2), default))[instrument];
        var bands = await reader.GetBandsAsync(instrument, Today.AddDays(-10), Today, default);

        Assert.Equal(instrument, today.Key);
        Assert.Equal(InstrumentTradingStatus.Allowed, today.Value.Status);
        Assert.Equal(new DailyPriceBand(1400m, 1500m), today.Value.Band);
        Assert.Null(unknownStatus.Status);
        Assert.Equal(InstrumentTradingStatus.Prohibited, noBand.Status);
        Assert.Null(noBand.Band);
        Assert.Equal([Today.AddDays(-1), Today], bands.Keys.Order());
        Assert.Empty(await reader.GetOnDateAsync([], Today, default));
    }

    [SkippableFact]
    public async Task ContractLookupAndSnapshot_CarryTheIdentitiesAndTheLastTradeDate()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
        var call = AddInstrument(db, 2001, "ضمخا9025", "IRO9MKBT0A01");
        var expired = AddInstrument(db, 2002, "ضمخا9001", "IRO9MKBT0A02");
        AddQuote(db, underlying, 1489, Today);
        AddQuote(db, call, 176, Today.AddDays(-2));
        AddContract(db, call, underlying, 1400, Today.AddDays(11));
        AddContract(db, expired, underlying, 1400, Today.AddDays(-1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var reader = new EfCoreOptionChainReader(db, new FixedTimeProvider(Now));

        var reference = await reader.FindContractAsync("ضمخا9025", default);
        var snapshot = await reader.GetAsync("اخابر", null, 3, default);

        Assert.NotNull(reference);
        Assert.Equal(("ضمخا9025", "اخابر"), (reference.ContractSymbol, reference.UnderlyingSymbol));
        Assert.Null(await reader.FindContractAsync("ضمخا9001", default)); // expired
        Assert.NotNull(snapshot);
        Assert.Equal(underlying, snapshot.UnderlyingInstrumentId);
        var contract = Assert.Single(snapshot.Contracts);
        Assert.Equal(call, contract.InstrumentId);
        Assert.Equal(Today.AddDays(-2), contract.LastTradeDate);
        Assert.Equal(176m, contract.LastPrice);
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

    private static void AddQuote(FinancialIngestionDbContext db, Guid instrumentId, decimal price, DateOnly tradingDate) =>
        db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, TradingInstrumentId = instrumentId, LatestPrice = price,
            SourceKind = "Intraday", TradingDate = tradingDate, AsOf = Now
        });

    private static void AddContract(FinancialIngestionDbContext db, Guid instrument, Guid underlying, decimal strike, DateOnly expiry) =>
        db.OptionContracts.Add(new OptionContractRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = instrument, UnderlyingInstrumentId = underlying, Side = "Call",
            StrikePrice = strike, ExpiryDate = expiry, BeginDate = expiry.AddDays(-90), ContractSize = 1000,
            OpenInterest = 100, PreviousOpenInterest = 90, OpenInterestObservedAt = Now, FirstSeenAt = Now, LastSynchronizedAt = Now
        });

    private static InstrumentTradingStateRow State(Guid instrumentId, DateOnly day, decimal? lower, decimal? upper, string status) => new()
    {
        Id = Guid.NewGuid(), TradingInstrumentId = instrumentId, TradingDate = day, LowerLimit = lower, UpperLimit = upper,
        Status = status, ObservedAt = Now
    };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
