using System.Net;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Options;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 169 stage 4: price band and trading status, and the governed risk-free rate history.
/// </summary>
public sealed class MarketData169Tests
{
    // 2026-11-29 10:30 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T07:00:00Z");
    private static readonly DateOnly Today = new(2026, 11, 29);

    // ── Client ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ClientReadsBandAndStateColumnsAndKeepsRowsWithoutThem()
    {
        var client = Client(request =>
        {
            var action = request.Content!.Headers.GetValues("SOAPAction").Single();
            return action.EndsWith("StaticThresholds")
                ? Soap("StaticThresholds", """
                    <Row diffgr:id="R1"><InsCode>1001</InsCode><DEven>20261129</DEven><HEven>83000</HEven><PSGelStaMax>1560</PSGelStaMax><PSGelStaMin>1412</PSGelStaMin></Row>
                    <Row diffgr:id="R2"><InsCode>1002</InsCode><DEven>20261129</DEven></Row>
                    """)
                : Soap("InstrumentsState", """
                    <Row diffgr:id="R1"><InsCode>1001</InsCode><DEven>20261012</DEven><HEven>123000</HEven><CEtaval>AS</CEtaval></Row>
                    """);
        });

        var bands = await client.GetPriceBandsAsync(1, default);
        var states = await client.GetInstrumentStatesAsync(1, default);

        Assert.Equal(new TsetmcPriceBandRecord(1001, Today, new TimeOnly(8, 30), 1560, 1412), bands[0]);
        Assert.Equal((1002L, (decimal?)null, (decimal?)null), (bands[1].InsCode, bands[1].UpperLimit, bands[1].LowerLimit));
        Assert.Equal(new TsetmcInstrumentStateRecord(1001, new DateOnly(2026, 10, 12), new TimeOnly(12, 30), "AS"), states[0]);
    }

    // ── Domain ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("A", InstrumentTradingStatus.Allowed, true)]
    [InlineData(" as ", InstrumentTradingStatus.AllowedSuspended, false)]
    [InlineData("AR", InstrumentTradingStatus.AllowedReserved, false)]
    [InlineData("IS", InstrumentTradingStatus.ProhibitedSuspended, false)]
    [InlineData("XX", InstrumentTradingStatus.Unknown, false)]
    [InlineData(null, InstrumentTradingStatus.Unknown, false)]
    public void TsetmcStateCodesTranslateToTheLocalStatus(string? code, InstrumentTradingStatus status, bool tradable)
    {
        Assert.Equal(status, InstrumentTradingStatusCodes.FromTsetmcCode(code));
        Assert.Equal(tradable, status.IsTradable());
    }

    [Fact]
    public void APriceBandNeedsPositiveOrderedLimits()
    {
        Assert.NotNull(DailyPriceBand.TryCreate(1412, 1560));
        Assert.NotNull(DailyPriceBand.TryCreate(1500, 1500));
        Assert.Null(DailyPriceBand.TryCreate(1560, 1412));
        Assert.Null(DailyPriceBand.TryCreate(0, 1560));
        Assert.Null(DailyPriceBand.TryCreate(null, 1560));
    }

    [Fact]
    public void ARiskFreeRateIsValidatedAndGivesTheContinuousRate()
    {
        Assert.Equal(RiskFreeRateRejection.None, RiskFreeRate.TryCreate(0.415m, Today, " fund yield ", " ", out var rate));
        Assert.Equal(("fund yield", (string?)null), (rate!.Source, rate.Note));
        Assert.Equal(Math.Log(1.415), rate.ContinuouslyCompoundedRate, 12);

        Assert.Equal(RiskFreeRateRejection.RateOutOfRange, RiskFreeRate.TryCreate(-0.01m, Today, "s", null, out _));
        Assert.Equal(RiskFreeRateRejection.RateOutOfRange, RiskFreeRate.TryCreate(2.01m, Today, "s", null, out _));
        Assert.Equal(RiskFreeRateRejection.MissingEffectiveDate, RiskFreeRate.TryCreate(0.3m, default, "s", null, out _));
        Assert.Equal(RiskFreeRateRejection.MissingSource, RiskFreeRate.TryCreate(0.3m, Today, "  ", null, out _));
        Assert.Equal(RiskFreeRateRejection.SourceTooLong, RiskFreeRate.TryCreate(0.3m, Today, new string('s', 129), null, out _));
        Assert.Equal(RiskFreeRateRejection.NoteTooLong, RiskFreeRate.TryCreate(0.3m, Today, "s", new string('n', 513), out _));
    }

    // ── Risk-free rate history ─────────────────────────────────────────────────

    [Fact]
    public async Task TheRateInForceIsTheLatestEffectiveOnTheDateAndACorrectionWins()
    {
        await using var db = CreateDb();
        db.RiskFreeRates.Add(new RiskFreeRateRow
        {
            Id = RiskFreeRateRow.SeedId, EffectiveFrom = new DateOnly(2026, 11, 28), AnnualEffectiveRate = 0.415m,
            Source = "seed", SetBy = "seed", CreatedAt = Now.AddDays(-1)
        });
        await db.SaveChangesAsync();
        var store = new EfCoreRiskFreeRateStore(db, new FixedTimeProvider(Now));
        var useCase = new SetRiskFreeRateUseCase(store);

        var (stored, rejection) = await useCase.ExecuteAsync(0.38m, new DateOnly(2026, 12, 10), "fund yield", null, "admin", default);
        var (rejected, reason) = await useCase.ExecuteAsync(3m, new DateOnly(2026, 12, 10), "fund yield", null, "admin", default);
        await new SetRiskFreeRateUseCase(new EfCoreRiskFreeRateStore(db, new FixedTimeProvider(Now.AddMinutes(5))))
            .ExecuteAsync(0.39m, new DateOnly(2026, 12, 10), "fund yield, corrected", null, "admin", default);

        Assert.Equal((RiskFreeRateRejection.None, "admin"), (rejection, stored!.SetBy));
        Assert.Null(rejected);
        Assert.Equal(RiskFreeRateRejection.RateOutOfRange, reason);
        Assert.Null(await store.GetEffectiveRateAsync(new DateOnly(2026, 11, 27), default));
        Assert.Equal(0.415m, (await store.GetEffectiveRateAsync(new DateOnly(2026, 12, 9), default))!.AnnualEffectiveRate);
        var corrected = await store.GetEffectiveRateAsync(new DateOnly(2027, 1, 1), default);
        Assert.Equal((0.39m, "fund yield, corrected"), (corrected!.AnnualEffectiveRate, corrected.Source));
        Assert.Equal(3, await db.RiskFreeRates.CountAsync());
    }

    // ── Trading-state sync ─────────────────────────────────────────────────────

    [Fact]
    public async Task SyncStoresBandAndStatusOfContractsAndUnderlyingsOnly()
    {
        await using var db = CreateDb();
        var (underlying, call) = await SeedChainAsync(db);
        db.InstrumentTradingStates.Add(new InstrumentTradingStateRow
        {
            Id = Guid.NewGuid(), TradingInstrumentId = underlying, TradingDate = Today.AddDays(-731), ObservedAt = Now.AddDays(-731)
        });
        await db.SaveChangesAsync();
        var feed = new FakeStateFeed
        {
            Bands =
            [
                new(1001, Today, new TimeOnly(8, 0), 1500, 1400),
                new(1001, Today, new TimeOnly(8, 30), 1560, 1412),
                new(2001, Today, null, 150, 160),
                new(7777, Today, null, 10, 9)
            ],
            States =
            [
                new(1001, new DateOnly(2026, 10, 12), null, "A"),
                new(2001, Today, new TimeOnly(10, 0), "as"),
                new(7777, Today, null, "A")
            ]
        };

        var result = await Sync(db, feed).SynchronizeAsync(default);
        var again = await Sync(db, feed, Now.AddMinutes(5)).SynchronizeAsync(default);

        Assert.Equal((Today, 4, 3, 1, 2, 2, 1), (result.TradingDate, result.BandRowsRead, result.StateRowsRead,
            result.RowsMalformed, result.RowsIgnored, result.InstrumentsUpdated, result.RowsRemoved));
        Assert.Empty(result.FailedFlows);
        Assert.Equal(0, again.RowsRemoved);

        db.ChangeTracker.Clear();
        var rows = await db.InstrumentTradingStates.ToListAsync();
        Assert.Equal(2, rows.Count);
        var underlyingRow = rows.Single(row => row.TradingInstrumentId == underlying);
        Assert.Equal(((decimal?)1412m, (decimal?)1560m, "A", "Allowed", (DateOnly?)new DateOnly(2026, 10, 12), Now.AddMinutes(5)),
            (underlyingRow.LowerLimit, underlyingRow.UpperLimit, underlyingRow.StatusCode, underlyingRow.Status,
                underlyingRow.StatusSince, underlyingRow.ObservedAt));
        var callRow = rows.Single(row => row.TradingInstrumentId == call);
        // The call's band was malformed (upper below lower); only its status is stored.
        Assert.Equal(((decimal?)null, "AS", "AllowedSuspended"), (callRow.UpperLimit, callRow.StatusCode, callRow.Status));
    }

    [Fact]
    public async Task AFailedFlowIsReportedAndTheOthersStillWrite()
    {
        await using var db = CreateDb();
        var (underlying, _) = await SeedChainAsync(db);
        var feed = new FakeStateFeed
        {
            Bands = [new(1001, Today, null, 1560, 1412)],
            FailingFlows = [3]
        };

        var result = await Sync(db, feed).SynchronizeAsync(default);

        Assert.Equal([(byte)3], result.FailedFlows);
        Assert.Equal(1, result.InstrumentsUpdated);
        Assert.Equal(1560m, (await db.InstrumentTradingStates.SingleAsync(row => row.TradingInstrumentId == underlying)).UpperLimit);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private static async Task<(Guid Underlying, Guid Call)> SeedChainAsync(FinancialIngestionDbContext db)
    {
        var underlying = AddInstrument(db, 1001);
        var call = AddInstrument(db, 2001);
        var expired = AddInstrument(db, 2002);
        AddInstrument(db, 7777);
        db.OptionContracts.Add(Contract(call, underlying, Today.AddDays(10)));
        db.OptionContracts.Add(Contract(expired, underlying, Today.AddDays(-1)));
        await db.SaveChangesAsync();
        return (underlying, call);

        static OptionContractRow Contract(Guid id, Guid underlyingId, DateOnly expiry) => new()
        {
            Id = Guid.NewGuid(), TradingInstrumentId = id, UnderlyingInstrumentId = underlyingId, Side = "Call",
            StrikePrice = 1400, ContractSize = 1000, BeginDate = Today.AddMonths(-2), ExpiryDate = expiry
        };
    }

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code, Symbol = $"S{code}", InstrumentIsin = $"IRO1TEST{code:0000}", IsActive = true,
            LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static FinancialIngestionDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static TsetmcInstrumentStateSyncService Sync(FinancialIngestionDbContext db, FakeStateFeed feed, DateTimeOffset? now = null) =>
        new(db, feed, Options.Create(new TsetmcWebServiceOptions { Enabled = true, UserName = "u", Password = "p" }),
            new FixedTimeProvider(now ?? Now), NullLogger<TsetmcInstrumentStateSyncService>.Instance);

    private static TsetmcWebServiceClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHandler(respond)) { BaseAddress = new Uri("http://tsetmc.test/service.asmx") },
            Options.Create(new TsetmcWebServiceOptions { UserName = "u", Password = "p", RetryCount = 1 }),
            NullLogger<TsetmcWebServiceClient>.Instance);

    private static HttpResponseMessage Soap(string action, string rows) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent($"""
                <?xml version="1.0" encoding="utf-8"?>
                <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
                  <soap:Body>
                    <{action}Response xmlns="http://tsetmc.com/">
                      <{action}Result>
                        <diffgr:diffgram xmlns:msdata="urn:schemas-microsoft-com:xml-msdata" xmlns:diffgr="urn:schemas-microsoft-com:xml-diffgram-v1">
                          <Data xmlns="">{rows}</Data>
                        </diffgr:diffgram>
                      </{action}Result>
                    </{action}Response>
                  </soap:Body>
                </soap:Envelope>
                """.TrimStart(), Encoding.UTF8, "text/xml")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class FakeStateFeed : ITsetmcInstrumentStateWebServiceClient
    {
        public IReadOnlyList<TsetmcPriceBandRecord> Bands { get; set; } = [];
        public IReadOnlyList<TsetmcInstrumentStateRecord> States { get; set; } = [];
        public IReadOnlyList<byte> FailingFlows { get; set; } = [];

        // Every flow returns the same rows here; later flows only confirm what earlier ones gave.
        public Task<IReadOnlyList<TsetmcPriceBandRecord>> GetPriceBandsAsync(byte flow, CancellationToken cancellationToken) =>
            FailingFlows.Contains(flow) ? Fail<TsetmcPriceBandRecord>() : Task.FromResult(flow == 1 ? Bands : []);

        public Task<IReadOnlyList<TsetmcInstrumentStateRecord>> GetInstrumentStatesAsync(byte flow, CancellationToken cancellationToken) =>
            FailingFlows.Contains(flow) ? Fail<TsetmcInstrumentStateRecord>() : Task.FromResult(flow == 1 ? States : []);

        private static Task<IReadOnlyList<T>> Fail<T>() =>
            Task.FromException<IReadOnlyList<T>>(new FinancialProviderException(
                FinancialProviderErrorCode.RemoteUnavailable, "TSETMC failed."));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
