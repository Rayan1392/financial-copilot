using System.Net;
using System.Text;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 169 stage 1: TSETMC AdjPrice parsing, the reconciliation rules for the stored adjustment
/// history, the boundary check of the provider's date, and the sync service on an in-memory store.
/// </summary>
public sealed class PriceAdjustment169Tests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T14:00:00Z");
    private static readonly DateOnly Day = new(2026, 10, 4);

    // ── Client: recorded response shape (no credentials) ────────────────────────

    [Fact]
    public async Task ClientParsesAdjPriceRowsAndKeepsMalformedOnes()
    {
        string? body = null;
        var client = Client(request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return AdjPriceResponse("""
                <TseAdjPrice diffgr:id="TseAdjPrice1" msdata:rowOrder="0">
                  <InsCode>85474012727019</InsCode><DEven>20081126</DEven>
                  <PClosing>2444</PClosing><PClosingNoAdj>2444</PClosingNoAdj>
                </TseAdjPrice>
                <TseAdjPrice diffgr:id="TseAdjPrice2" msdata:rowOrder="1">
                  <InsCode>35425587644337450</InsCode><DEven>20261004</DEven>
                  <PClosing>1830.5</PClosing><PClosingNoAdj>2150</PClosingNoAdj>
                </TseAdjPrice>
                <TseAdjPrice diffgr:id="TseAdjPrice3" msdata:rowOrder="2">
                  <InsCode>35425587644337450</InsCode><DEven>0</DEven>
                  <PClosing>1</PClosing><PClosingNoAdj>1</PClosingNoAdj>
                </TseAdjPrice>
                """);
        });

        var rows = await client.GetAdjPriceAsync(2, default);

        Assert.Contains("<Flow>2</Flow>", body);
        Assert.Equal(3, rows.Count);
        Assert.Equal(new TsetmcAdjPriceRecord(85474012727019, new DateOnly(2008, 11, 26), 2444, 2444), rows[0]);
        Assert.Equal(new TsetmcAdjPriceRecord(35425587644337450, Day, 1830.5m, 2150), rows[1]);
        Assert.Null(rows[2].Date);
    }

    [Fact]
    public async Task ClientTurnsAnHtmlErrorPageIntoAProviderFailure()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html><body>Access denied</body></html>", Encoding.UTF8, "text/html")
        });

        var failure = await Assert.ThrowsAsync<FinancialProviderException>(() => client.GetAdjPriceAsync(1, default));
        Assert.Equal(FinancialProviderErrorCode.RemoteUnavailable, failure.Code);
    }

    [Theory]
    [InlineData(new byte[0], true)]
    [InlineData(new byte[] { 1, 2, 4 }, true)]
    [InlineData(new byte[] { 3 }, true)]
    [InlineData(new byte[] { 5 }, false)]
    [InlineData(new byte[] { 1, 1 }, false)]
    public void AdjPriceFlowsAreValidated(byte[] flows, bool valid)
    {
        var options = new TsetmcWebServiceOptions { AdjPriceFlows = flows };
        Assert.Equal(valid, options.HasValidAdjPriceFlows);
        if (flows.Length == 0) Assert.Equal(new byte[] { 1, 2, 4 }, options.EffectiveAdjPriceFlows);
    }

    // ── Domain: event row and reconciliation ───────────────────────────────────

    [Fact]
    public void FactorIsAdjustedOverUnadjustedWithTwelveSignificantDigits()
    {
        Assert.Equal(0.851395348837m, Row(1, Day, 1830.5m, 2150).Factor);
        Assert.Equal(1m, Row(1, Day, 2444, 2444).Factor);
        Assert.Equal(2.5m, Row(1, Day, 5000, 2000).Factor);
        Assert.Null(Row(1, Day, 0, 2150).Factor);
        Assert.Equal(PriceAdjustmentEventStatus.Rejected, Row(1, Day, 1830, -1).InitialStatus);
        Assert.Equal(PriceAdjustmentEventStatus.Pending, Row(1, Day, 1830, 2150).InitialStatus);
    }

    [Fact]
    public void FirstSyncStoresEveryGroupAndCountsExactDuplicatesOnce()
    {
        var plan = PriceAdjustmentReconciliation.Plan(
            [Row(1, Day, 900, 1000), Row(1, Day, 900, 1000), Row(1, Day, 810, 900), Row(2, Day, 50, 0)],
            []);

        Assert.False(plan.IsRefused);
        Assert.Equal((4, 1), (plan.RowsRead, plan.DuplicateRows));
        Assert.Equal(2, plan.NewGroups.Count);
        var group = plan.NewGroups.Single(item => item.Key.InsCode == 1);
        Assert.Equal(1, group.Revision);
        // Ordinals follow the unadjusted price, so the same set always gets the same ordinals.
        Assert.Equal([(0, 810m, 900m), (1, 900m, 1000m)],
            group.Rows.Select(row => (row.GroupOrdinal, row.Source.AdjustedPrice, row.Source.UnadjustedPrice)));
        Assert.Equal(1, plan.RowsRejected);
    }

    [Fact]
    public void SameResponseAgainChangesNothing()
    {
        var stored = new[] { Stored(1, Day, 1, (900, 1000), (810, 900)) };

        var plan = PriceAdjustmentReconciliation.Plan([Row(1, Day, 810, 900), Row(1, Day, 900, 1000)], stored);

        Assert.Empty(plan.NewGroups);
        Assert.Empty(plan.RevisedGroups);
        Assert.Empty(plan.MissingGroups);
        Assert.False(Assert.Single(plan.UnchangedGroups).ReappearedAfterMissing);
    }

    [Fact]
    public void ChangedPricesSupersedeTheWholeGroupWithTheNextRevision()
    {
        var stored = Stored(1, Day, 2, (900, 1000));

        var plan = PriceAdjustmentReconciliation.Plan([Row(1, Day, 905, 1000), Row(1, Day, 810, 905)], [stored]);

        var revised = Assert.Single(plan.RevisedGroups);
        Assert.Equal(3, revised.Revision);
        Assert.Equal([stored.Rows[0].Id], revised.SupersededRowIds);
        Assert.Equal(2, revised.Rows.Count);
        Assert.Equal(stored.Rows[0].Id, revised.Rows[0].SupersedesId);
        Assert.Null(revised.Rows[1].SupersedesId);
    }

    [Fact]
    public void AGroupTheSourceDropsIsMarkedMissingAndReappearsLater()
    {
        var kept = Enumerable.Range(1, 9).Select(code => Stored(code, Day, 1, (900, 1000))).ToList();
        var dropped = Stored(10, Day, 1, (900, 1000));

        var plan = PriceAdjustmentReconciliation.Plan(
            kept.Select(group => Row(group.Key.InsCode, Day, 900, 1000)).ToArray(), [.. kept, dropped]);
        Assert.Equal([dropped.Key], plan.MissingGroups.Select(group => group.Key));

        var back = PriceAdjustmentReconciliation.Plan(
            [Row(10, Day, 900, 1000)], [dropped with { IsMissingFromSource = true }]);
        Assert.True(Assert.Single(back.UnchangedGroups).ReappearedAfterMissing);
        Assert.Empty(back.MissingGroups);
    }

    [Fact]
    public void AnEmptyOrShrunkResponseIsRefused()
    {
        var stored = Enumerable.Range(1, 10).Select(code => Stored(code, Day, 1, (900, 1000))).ToArray();

        Assert.Equal(PriceAdjustmentReconciliationRefusal.EmptyResponse,
            PriceAdjustmentReconciliation.Plan([], stored).Refusal);
        // 7 of 10 rows: 30% fewer.
        Assert.Equal(PriceAdjustmentReconciliationRefusal.ResponseShrank,
            PriceAdjustmentReconciliation.Plan(Rows(1, 7), stored).Refusal);
        // 8 of 10 rows: exactly 20% fewer is accepted.
        var accepted = PriceAdjustmentReconciliation.Plan(Rows(1, 8), stored);
        Assert.False(accepted.IsRefused);
        Assert.Equal(2, accepted.MissingGroups.Count);
        // Rows already missing are not part of the baseline.
        var withMissing = stored.Select((group, index) => index < 5 ? group with { IsMissingFromSource = true } : group).ToArray();
        Assert.False(PriceAdjustmentReconciliation.Plan(Rows(6, 10), withMissing).IsRefused);

        static PriceAdjustmentSourceRow[] Rows(int from, int to) =>
            Enumerable.Range(from, to - from + 1).Select(code => Row(code, Day, 900, 1000)).ToArray();
    }

    // ── Domain: boundary check ─────────────────────────────────────────────────

    [Fact]
    public void BoundaryCheckPicksTheReadingTheTradesSupport()
    {
        // H1 world: close on the source date is the unadjusted price, the next day's base price is the adjusted one.
        var h1 = Enumerable.Range(1, 100).Select(code => Observation(code, close: 1000, nextBase: 900, previousClose: 1003, baseOnDate: 1001)).ToList();
        h1.Add(Observation(999, close: 1000, nextBase: 700, previousClose: 1003, baseOnDate: 1001));

        var report = AdjustmentBoundaryCheck.Evaluate(h1);

        Assert.Equal(AdjustmentBoundaryVerdict.SourceDateIsLastDayBeforeEvent, report.Verdict);
        var first = report.PriceChangingEvents[0];
        Assert.Equal(AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent, first.Hypothesis);
        Assert.Equal((101, 100, 1, 0), (first.Checked, first.BothSidesMatched, first.OnlyCloseMatched, first.NeitherMatched));
        Assert.Equal(0.9901m, first.MatchRate);
        var second = report.PriceChangingEvents[1];
        Assert.Equal((101, 0, 101), (second.Checked, second.BothSidesMatched, second.NeitherMatched));
        Assert.Equal([999L], report.Mismatches.Select(item => item.InsCode));

        // One more mismatch puts H1 below 99%: no rule is chosen.
        h1.Add(Observation(998, close: 1000, nextBase: 700, previousClose: 1003, baseOnDate: 1001));
        Assert.Equal(AdjustmentBoundaryVerdict.Undecided, AdjustmentBoundaryCheck.Evaluate(h1).Verdict);
    }

    [Fact]
    public void BoundaryCheckStaysUndecidedWithoutEnoughEvidence()
    {
        var few = Enumerable.Range(1, 10).Select(code => Observation(code, close: 1000, nextBase: 900, previousClose: 1003, baseOnDate: 1001)).ToArray();
        var noTrades = new[] { Observation(50, close: null, nextBase: null, previousClose: null, baseOnDate: null) };
        var factorOne = new[] { Observation(60, close: 1000, nextBase: 1000, previousClose: 1000, baseOnDate: 1000, adjusted: 1000) };

        var report = AdjustmentBoundaryCheck.Evaluate([.. few, .. noTrades, .. factorOne]);

        Assert.Equal(AdjustmentBoundaryVerdict.Undecided, report.Verdict);
        Assert.Equal((12, 1, 10, 1), (report.EventsConsidered, report.EventsWithoutTradeOnSourceDate,
            report.PriceChangingEventCount, report.FactorOneEventCount));
        Assert.Equal(1, report.FactorOneEvents[0].BothSidesMatched);
    }

    // ── Sync service on an in-memory store ─────────────────────────────────────

    [Fact]
    public async Task SyncStoresRevisesAndMarksMissingWithoutTouchingTrades()
    {
        await using var db = CreateDb();
        var instrumentId = AddInstrument(db, 1001);
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(),
            TradingInstrumentId = instrumentId, TradingDate = Day, ClosingPrice = 2150, PriceYesterday = 2100
        });
        await db.SaveChangesAsync();
        var feed = new FakeAdjPriceFeed
        {
            Rows =
            [
                new(1001, Day, 1830, 2150), new(1001, Day, 1830, 2150), new(1002, Day, 500, 600),
                new(1003, Day.AddDays(-30), 0, 600), new(0, Day, 1, 1), new(1004, null, 1, 1)
            ]
        };

        var first = Single(await Sync(db, feed).SynchronizeAsync(1, default));
        var repeat = Single(await Sync(db, feed).SynchronizeAsync(1, default));
        feed.Rows = [new(1001, Day, 1835, 2150), new(1002, Day, 500, 600), new(1005, Day, 70, 80)];
        var revised = Single(await Sync(db, feed).SynchronizeAsync(1, default));

        Assert.Equal(PriceAdjustmentFlowOutcome.Succeeded, first.Outcome);
        Assert.Equal((6, 2, 1, 3, 1, 2), (first.RowsRead, first.RowsMalformed, first.RowsDuplicate, first.GroupsNew,
            first.RowsRejected, first.RowsUnresolved));
        Assert.Equal((0, 0, 3, 0), (repeat.GroupsNew, repeat.GroupsRevised, repeat.GroupsUnchanged, repeat.GroupsMissing));
        Assert.Equal((1, 1, 1, 1), (revised.GroupsNew, revised.GroupsRevised, revised.GroupsUnchanged, revised.GroupsMissing));

        db.ChangeTracker.Clear();
        var events = await db.PriceAdjustmentEvents.OrderBy(row => row.InsCode).ThenBy(row => row.Revision).ToListAsync();
        Assert.Equal(
            [
                (1001L, 1, "Superseded", 1830m),
                (1001L, 2, "Pending", 1835m),
                (1002L, 1, "Pending", 500m),
                (1003L, 1, "MissingFromSource", 0m),
                (1005L, 1, "Pending", 70m)
            ],
            events.Select(row => (row.InsCode, row.Revision, row.Status, row.AdjustedPrice)));
        Assert.Equal(instrumentId, events[0].TradingInstrumentId);
        Assert.Equal(events[0].Id, events[1].SupersedesId);
        Assert.Equal(0.851162790698m, events[0].Factor);
        Assert.All(events, row => Assert.Null(row.ExDate));

        var trade = await db.DailyInstrumentTrades.SingleAsync();
        Assert.Equal((2150m, 2100m), (trade.ClosingPrice, trade.PriceYesterday));
        var state = await db.StockMarketSyncStates.SingleAsync(row => row.Dataset == "Tsetmc_AdjPrice_Flow1");
        Assert.NotNull(state.Watermark);
    }

    [Fact]
    public async Task ALaterInstrumentSyncResolvesStoredEvents()
    {
        await using var db = CreateDb();
        var feed = new FakeAdjPriceFeed { Rows = [new(1001, Day, 1830, 2150)] };
        Assert.Equal(1, Single(await Sync(db, feed).SynchronizeAsync(1, default)).RowsUnresolved);

        var instrumentId = AddInstrument(db, 1001);
        await db.SaveChangesAsync();
        var second = Single(await Sync(db, feed).SynchronizeAsync(1, default));

        Assert.Equal(0, second.RowsUnresolved);
        db.ChangeTracker.Clear();
        Assert.Equal(instrumentId, (await db.PriceAdjustmentEvents.SingleAsync()).TradingInstrumentId);
    }

    [Fact]
    public async Task AFailedFlowLeavesEventsAndWatermarkAndTheOtherFlowsRun()
    {
        await using var db = CreateDb();
        var feed = new FakeAdjPriceFeed { Rows = Enumerable.Range(1, 10).Select(code => new TsetmcAdjPriceRecord(code, Day, 900, 1000)).ToArray() };
        await Sync(db, feed).SynchronizeAsync(1, default);
        var watermark = (await db.StockMarketSyncStates.AsNoTracking().SingleAsync()).Watermark;

        feed.Rows = feed.Rows.Take(5).ToArray();
        var shrank = Single(await Sync(db, feed, Now.AddDays(1)).SynchronizeAsync(1, default));
        feed.FailingFlows = [1];
        var both = await Sync(db, feed, Now.AddDays(2)).SynchronizeAsync(null, default);

        Assert.Equal(PriceAdjustmentFlowOutcome.ResponseShrank, shrank.Outcome);
        Assert.Contains("10 stored", shrank.Error);
        Assert.False(both.AllSucceeded);
        Assert.Equal(
            [(1, PriceAdjustmentFlowOutcome.ProviderFailed), (2, PriceAdjustmentFlowOutcome.Succeeded), (4, PriceAdjustmentFlowOutcome.Succeeded)],
            both.Flows.Select(flow => ((int)flow.Flow, flow.Outcome)));

        db.ChangeTracker.Clear();
        Assert.Equal(10, await db.PriceAdjustmentEvents.CountAsync(row => row.Flow == 1 && row.Status == "Pending"));
        var flow1 = await db.StockMarketSyncStates.SingleAsync(row => row.Dataset == "Tsetmc_AdjPrice_Flow1");
        Assert.Equal(watermark, flow1.Watermark);
        Assert.Equal(Now.AddDays(2), flow1.LastRunCompletedAt);
    }

    [Fact]
    public async Task AnUnknownFlowIsRejected()
    {
        await using var db = CreateDb();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Sync(db, new FakeAdjPriceFeed()).SynchronizeAsync(5, default));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private static PriceAdjustmentFlowSyncResult Single(PriceAdjustmentSyncResult result) => Assert.Single(result.Flows);

    private static PriceAdjustmentSourceRow Row(long code, DateOnly date, decimal adjusted, decimal unadjusted) =>
        new(code, date, adjusted, unadjusted);

    private static StoredPriceAdjustmentGroup Stored(long code, DateOnly date, int revision, params (decimal Adjusted, decimal Unadjusted)[] prices) =>
        new(new PriceAdjustmentGroupKey(code, date), revision, false,
            prices.OrderBy(price => price.Unadjusted)
                .Select((price, ordinal) => new StoredPriceAdjustmentRow(Guid.NewGuid(), ordinal, price.Adjusted, price.Unadjusted))
                .ToArray());

    private static AdjustmentBoundaryObservation Observation(
        long code, decimal? close, decimal? nextBase, decimal? previousClose, decimal? baseOnDate, decimal adjusted = 900) =>
        new(code, Day, adjusted, 1000, close, baseOnDate, Day.AddDays(-1), previousClose, Day.AddDays(1), nextBase);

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

    // Reconciliation only: evaluation has its own tests (PriceAdjustmentEvaluation169Tests).
    private static TsetmcAdjPriceSyncService Sync(FinancialIngestionDbContext db, FakeAdjPriceFeed feed, DateTimeOffset? now = null) =>
        new(db, feed, Options.Create(new TsetmcWebServiceOptions { Enabled = true, UserName = "u", Password = "p" }),
            new FixedTimeProvider(now ?? Now), NullLogger<TsetmcAdjPriceSyncService>.Instance, new NoEvaluation());

    private sealed class NoEvaluation : IPriceAdjustmentEvaluator
    {
        public Task<PriceAdjustmentEvaluationResult> EvaluateAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PriceAdjustmentEvaluationResult(0, 0, 0, new Dictionary<string, int>(), TimeSpan.Zero));
    }

    private static TsetmcWebServiceClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHandler(respond)) { BaseAddress = new Uri("http://tsetmc.test/service.asmx") },
            Options.Create(new TsetmcWebServiceOptions { UserName = "u", Password = "p", RetryCount = 1 }),
            NullLogger<TsetmcWebServiceClient>.Instance);

    /// <summary>Shape of a real AdjPrice response (schema and diffgram), with test rows.</summary>
    private static HttpResponseMessage AdjPriceResponse(string rows) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent($"""
                <?xml version="1.0" encoding="utf-8"?>
                <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
                  <soap:Body>
                    <AdjPriceResponse xmlns="http://tsetmc.com/">
                      <AdjPriceResult>
                        <xs:schema id="TseAdjPrice" xmlns="" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
                          <xs:element name="TseAdjPrice" msdata:IsDataSet="true" msdata:UseCurrentLocale="true">
                            <xs:complexType>
                              <xs:choice minOccurs="0" maxOccurs="unbounded">
                                <xs:element name="TseAdjPrice">
                                  <xs:complexType>
                                    <xs:sequence>
                                      <xs:element name="InsCode" type="xs:long" minOccurs="0" />
                                      <xs:element name="DEven" type="xs:int" minOccurs="0" />
                                      <xs:element name="PClosing" type="xs:decimal" minOccurs="0" />
                                      <xs:element name="PClosingNoAdj" type="xs:decimal" minOccurs="0" />
                                    </xs:sequence>
                                  </xs:complexType>
                                </xs:element>
                              </xs:choice>
                            </xs:complexType>
                          </xs:element>
                        </xs:schema>
                        <diffgr:diffgram xmlns:msdata="urn:schemas-microsoft-com:xml-msdata" xmlns:diffgr="urn:schemas-microsoft-com:xml-diffgram-v1">
                          <TseAdjPrice xmlns="">{rows}</TseAdjPrice>
                        </diffgr:diffgram>
                      </AdjPriceResult>
                    </AdjPriceResponse>
                  </soap:Body>
                </soap:Envelope>
                """.TrimStart(), Encoding.UTF8, "text/xml")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class FakeAdjPriceFeed : ITsetmcAdjPriceWebServiceClient
    {
        public IReadOnlyList<TsetmcAdjPriceRecord> Rows { get; set; } = [];
        public IReadOnlyList<byte> FailingFlows { get; set; } = [];

        public Task<IReadOnlyList<TsetmcAdjPriceRecord>> GetAdjPriceAsync(byte flow, CancellationToken cancellationToken) =>
            FailingFlows.Contains(flow)
                ? Task.FromException<IReadOnlyList<TsetmcAdjPriceRecord>>(new FinancialProviderException(
                    FinancialProviderErrorCode.RemoteUnavailable, "TSETMC AdjPrice failed."))
                : Task.FromResult(Rows);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
