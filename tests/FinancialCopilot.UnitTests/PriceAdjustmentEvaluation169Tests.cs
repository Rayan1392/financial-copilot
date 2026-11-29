using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 169 stage 2: event evaluation under the H3 boundary rule (OQ-203: the source date is a
/// non-trading assembly day), backward adjustment without look-ahead, the shared service, and the
/// evaluator on an in-memory store. Production-shaped cases come from the owner's check of 2026-11-29.
/// </summary>
public sealed class PriceAdjustmentEvaluation169Tests
{
    private static readonly DateOnly D = new(2026, 11, 2);

    // ── Event rules (H3) ────────────────────────────────────────────────────────

    [Fact]
    public void LastCloseBeforeAndNextBaseAfterTheSourceDate_VerifyTheEvent_AndTheNextTradingDayIsTheExDate()
    {
        // وصنعت: DEven 2026-11-23 (no trade), close 3780 on 11-21, base 3160 on 11-25.
        var id = Guid.NewGuid();
        var result = Assert.Single(PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(id, new DateOnly(2026, 11, 23), 3160, 3780)],
            [Day(2026, 11, 19, 3800, 3790), Day(2026, 11, 21, 3780, 3800), Day(2026, 11, 25, 3120, 3160)]));

        Assert.Equal((id, PriceAdjustmentEventStatus.Verified, new DateOnly(2026, 11, 25)), (result.Id, result.Status, result.ExDate));
        Assert.Contains("2026-11-21 3780", result.Note);
        Assert.True(PriceAdjustmentEventRules.IsApplied(result.Status));
    }

    [Theory]
    [InlineData(28940, 28900, PriceAdjustmentEventStatus.Verified)]          // حرهشا: 4 rials of rounding, inside 0.1%
    [InlineData(8670, 8400, PriceAdjustmentEventStatus.PartiallyVerified)]  // قتربت: stored close differs (missing days)
    [InlineData(9500, 8000, PriceAdjustmentEventStatus.Mismatch)]
    public void Verification_UsesOneRialOrPointOnePercent(decimal previousClose, decimal nextBase, PriceAdjustmentEventStatus expected)
    {
        var unadjusted = previousClose == 28940 ? 28936m : 8930m;
        var adjusted = previousClose == 28940 ? 28900m : 8400m;
        var result = Assert.Single(PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(Guid.NewGuid(), D, adjusted, unadjusted)],
            [Day(D.AddDays(-3), previousClose, previousClose), Day(D.AddDays(2), nextBase + 10, nextBase)]));

        Assert.Equal(expected, result.Status);
        Assert.Equal(expected != PriceAdjustmentEventStatus.Mismatch, PriceAdjustmentEventRules.IsApplied(result.Status));
    }

    [Fact]
    public void TwoEventsBeforeOneExDate_ThatChain_AreVerifiedTogether()
    {
        // تجلی: a dividend (2808 → 2804) and then a capital increase (2804 → 2267) before the next trade.
        var dividend = Guid.NewGuid();
        var increase = Guid.NewGuid();
        var results = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(increase, new DateOnly(2026, 11, 5), 2267, 2804), Candidate(dividend, new DateOnly(2026, 11, 2), 2804, 2808)],
            [Day(2026, 10, 28, 2808, 2800), Day(2026, 11, 7, 2335, 2267)]);

        Assert.All(results, item => Assert.Equal((PriceAdjustmentEventStatus.Verified, new DateOnly(2026, 11, 7)), (item.Status, item.ExDate)));
        Assert.All(results, item => Assert.StartsWith("Chain of 2 rows", item.Note));
        Assert.Equal(new[] { dividend, increase }.Order(), results.Select(item => item.Id).Order());
    }

    [Fact]
    public void RowsOfOneDate_ChainInAnyOrder_OrConflict()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        DailyPricePoint[] trades = [Day(D.AddDays(-1), 1000, 1000), Day(D.AddDays(1), 860, 850)];

        // A capital increase and a dividend on one day, listed in reverse order.
        var chained = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(first, D, 850, 900, ordinal: 0), Candidate(second, D, 900, 1000, ordinal: 1)], trades);
        Assert.All(chained, item => Assert.Equal(PriceAdjustmentEventStatus.Verified, item.Status));

        // Two rows that do not chain: the trades pick the one matching both sides.
        var picked = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(first, D, 850, 1000, ordinal: 0), Candidate(second, D, 800, 1000, ordinal: 1)], trades);
        Assert.Equal(PriceAdjustmentEventStatus.Verified, picked.Single(item => item.Id == first).Status);
        Assert.Equal(PriceAdjustmentEventStatus.Conflict, picked.Single(item => item.Id == second).Status);

        // Neither matches: both are a conflict and not applied.
        var unresolved = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(first, D, 700, 1000, ordinal: 0), Candidate(second, D, 800, 1000, ordinal: 1)], trades);
        Assert.All(unresolved, item => Assert.Equal(PriceAdjustmentEventStatus.Conflict, item.Status));
        Assert.All(unresolved, item => Assert.False(PriceAdjustmentEventRules.IsApplied(item.Status)));
    }

    [Fact]
    public void EventsBeforeTheStoredHistory_AndEventsAwaitingTheNextTrade_HaveNoExDate()
    {
        var old = Guid.NewGuid();
        var awaiting = Guid.NewGuid();
        var results = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(old, new DateOnly(2008, 11, 26), 2400, 2444), Candidate(awaiting, D, 900, 1000)],
            [Day(2026, 6, 1, 1000, 1000), Day(D.AddDays(-1), 1000, 990)]);

        var before = results.Single(item => item.Id == old);
        var pending = results.Single(item => item.Id == awaiting);
        Assert.Equal((PriceAdjustmentEventStatus.Unverified, (DateOnly?)null), (before.Status, before.ExDate));
        Assert.Equal((PriceAdjustmentEventStatus.PartiallyVerified, (DateOnly?)null), (pending.Status, pending.ExDate));
        Assert.Contains("awaiting", pending.Note);
    }

    [Fact]
    public void FactorRules_RejectOutOfBoundsAndUnverifiedIncreases()
    {
        DailyPricePoint[] trades = [Day(D.AddDays(-1), 1000, 1000), Day(D.AddDays(1), 2000, 2000)];

        var verifiedIncrease = Assert.Single(PriceAdjustmentEventRules.EvaluateInstrument([Candidate(Guid.NewGuid(), D, 2000, 1000)], trades));
        var partialIncrease = Assert.Single(PriceAdjustmentEventRules.EvaluateInstrument([Candidate(Guid.NewGuid(), D, 2000, 900)], trades));
        var tiny = Assert.Single(PriceAdjustmentEventRules.EvaluateInstrument([Candidate(Guid.NewGuid(), D, 5, 1000)],
            [Day(D.AddDays(-1), 1000, 1000), Day(D.AddDays(1), 5, 5)]));

        Assert.Equal(PriceAdjustmentEventStatus.Verified, verifiedIncrease.Status);
        Assert.Equal(PriceAdjustmentEventStatus.Rejected, partialIncrease.Status);
        Assert.Contains("above 1", partialIncrease.Note);
        Assert.Equal(PriceAdjustmentEventStatus.Rejected, tiny.Status);
    }

    [Fact]
    public void CrossFlowDuplicates_ShareOneResult_AndATradeOnTheSourceDateIsNoted()
    {
        var flow1 = Guid.NewGuid();
        var flow4 = Guid.NewGuid();
        var results = PriceAdjustmentEventRules.EvaluateInstrument(
            [Candidate(flow1, D, 900, 1000), Candidate(flow4, D, 900, 1000)],
            [Day(D.AddDays(-1), 1000, 1000), Day(D, 1000, 1000), Day(D.AddDays(1), 910, 900)]);

        Assert.Equal(2, results.Count);
        Assert.Single(results.Select(item => (item.Status, item.ExDate, item.Note)).Distinct());
        Assert.Contains("Traded on the source date", results[0].Note);
    }

    // ── Backward adjustment ─────────────────────────────────────────────────────

    [Fact]
    public void Adjust_ScalesClosesBeforeTheExDate_AndNothingAsOfAnEarlierDate()
    {
        DailyPricePoint[] raw = [Day(2026, 11, 1, 1000, 1000), Day(2026, 11, 2, 1010, 1000), Day(2026, 11, 4, 909, 909), Day(2026, 11, 5, 920, 909)];
        AppliedPriceAdjustment[] events = [new(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 4), 0.9m, PriceAdjustmentEventStatus.Verified)];

        var series = BackwardAdjustment.Adjust(raw, events, new DateOnly(2026, 11, 5));
        var earlier = BackwardAdjustment.Adjust(raw, events, new DateOnly(2026, 11, 3));

        Assert.Equal([900m, 909m, 909m, 920m], series.AdjustedCloses);
        Assert.Equal([0.9m, 0.9m, 1m, 1m], series.Points.Select(point => point.Factor));
        Assert.Equal([1000m, 1010m], earlier.AdjustedCloses);
        Assert.Empty(earlier.EventsApplied);
        Assert.False(series.HasProvisionalAdjustment);
    }

    [Fact]
    public void Adjust_NeverLooksAhead_ForAnyAsOfDate()
    {
        // Property check over a deterministic set of series and events: the series as of A equals the one
        // computed from data and events known by A only.
        var generator = new Random(169);
        for (var trial = 0; trial < 50; trial++)
        {
            var start = new DateOnly(2026, 1, 1);
            var raw = Enumerable.Range(0, 60)
                .Where(_ => generator.NextDouble() > 0.15)
                .Select(offset => Day(start.AddDays(offset), 1000 + generator.Next(-200, 200), null))
                .ToArray();
            var events = Enumerable.Range(0, generator.Next(0, 5))
                .Select(_ => start.AddDays(generator.Next(1, 70)))
                .Distinct()
                .Select(exDate => new AppliedPriceAdjustment(exDate.AddDays(-1), exDate, Math.Round((decimal)(0.5 + generator.NextDouble() / 2), 6), PriceAdjustmentEventStatus.Verified))
                .ToArray();

            foreach (var asOf in raw.Select(point => point.TradingDate))
            {
                var full = BackwardAdjustment.Adjust(raw, events, asOf);
                var known = BackwardAdjustment.Adjust(
                    raw.Where(point => point.TradingDate <= asOf).ToArray(),
                    events.Where(item => item.ExDate <= asOf).ToArray(),
                    asOf);
                Assert.Equal(known.Points, full.Points);
                Assert.All(full.Points, point => Assert.True(point.TradingDate <= asOf));
                Assert.All(full.EventsApplied, item => Assert.True(item.ExDate <= asOf));
            }
        }
    }

    [Fact]
    public void HistoricalVolatility_OfAdjustedCloses_IgnoresACapitalIncreaseInsideTheWindow()
    {
        // AC-08: the same returns with and without a 40% capital increase in the middle of the window.
        var start = new DateOnly(2026, 6, 1);
        var returns = Enumerable.Range(0, 90).Select(index => index % 3 == 0 ? 1.012m : index % 3 == 1 ? 0.993m : 1.004m).ToArray();
        var plain = new List<decimal> { 1000m };
        foreach (var step in returns) plain.Add(Math.Round(plain[^1] * step, 4));
        var exIndex = 45;
        var raw = plain.Select((close, index) => Day(start.AddDays(index), index >= exIndex ? Math.Round(close * 0.6m, 4) : close, null)).ToArray();
        AppliedPriceAdjustment[] events = [new(start.AddDays(exIndex - 1), start.AddDays(exIndex), 0.6m, PriceAdjustmentEventStatus.Verified)];

        var adjusted = BackwardAdjustment.Adjust(raw, events, start.AddDays(90));
        var rawVolatility = HistoricalVolatility.OfSeries(raw.Select(point => point.ClosingPrice).ToArray(), 20, 240).AnnualizedVolatility!.Value;
        var adjustedVolatility = HistoricalVolatility.OfSeries(adjusted.AdjustedCloses, 20, 240).AnnualizedVolatility!.Value;
        var plainVolatility = HistoricalVolatility.OfSeries(plain.Select(close => Math.Round(close * 0.6m, 4)).ToArray(), 20, 240).AnnualizedVolatility!.Value;

        Assert.Equal(plainVolatility, adjustedVolatility, 6);
        Assert.True(rawVolatility > adjustedVolatility * 3, $"raw {rawVolatility} adjusted {adjustedVolatility}");
    }

    [Fact]
    public void Adjust_UsesAProvisionalFactorForARecentUnexplainedBaseDrop_OnlyUntilTheEventIsKnown()
    {
        DailyPricePoint[] raw = [Day(2026, 11, 21, 3780, 3780), Day(2026, 11, 25, 3120, 3160)];
        var asOf = new DateOnly(2026, 11, 25);

        var lagging = BackwardAdjustment.Adjust(raw, [], asOf);
        var known = BackwardAdjustment.Adjust(raw,
            [new AppliedPriceAdjustment(new DateOnly(2026, 11, 23), asOf, 0.835978835979m, PriceAdjustmentEventStatus.Verified)], asOf);

        var provisional = Assert.Single(lagging.ProvisionalAdjustments);
        Assert.Equal((asOf, 3780m, 3160m), (provisional.ExDate, provisional.PreviousClose, provisional.PriceYesterday));
        Assert.Equal(3160m, lagging.Points[0].AdjustedClose);
        Assert.False(known.HasProvisionalAdjustment);
        Assert.Equal(3160m, known.Points[0].AdjustedClose);
    }

    // ── Shared service and evaluator ────────────────────────────────────────────

    [Fact]
    public async Task Service_ResolvesTheSymbol_BoundsTheWindow_AndReportsMissingData()
    {
        var reader = new FakePrices();
        var service = new AdjustedPriceService(reader, new FakeEvents());
        var asOf = new DateOnly(2026, 11, 25);

        var ok = await service.GetDailySeriesAsync(new AdjustedPriceRequest("شستا", null, asOf, 10), default);
        var unknown = await service.GetDailySeriesAsync(new AdjustedPriceRequest("ناشناخته", null, asOf, 10), default);
        var empty = await service.GetDailySeriesAsync(new AdjustedPriceRequest(null, 99, asOf, 10), default);

        Assert.Equal((AdjustedPriceFailure.None, 2400322364771558L, 2), (ok.Failure, ok.InsCode!.Value, ok.Series!.Points.Count));
        Assert.Equal((asOf, 10), reader.LastRequest);
        Assert.Equal(AdjustedPriceFailure.UnknownInstrument, unknown.Failure);
        Assert.Equal(AdjustedPriceFailure.NoPriceHistory, empty.Failure);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetDailySeriesAsync(new AdjustedPriceRequest("شستا", null, asOf, AdjustedPriceService.MaxTradingDays + 1), default));
    }

    [Fact]
    public async Task Evaluator_StoresStatusAndExDate_IsIdempotent_AndLeavesSupersededAndRejectedRows()
    {
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var now = DateTimeOffset.Parse("2026-11-29T14:00:00Z");
        var instrument = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = 1001, Symbol = "وصنعت", InstrumentIsin = "IRO1TEST0001", IsActive = true, LastSynchronizedAt = now
        };
        db.TradingInstruments.Add(instrument);
        foreach (var (day, close, basePrice) in new[] { (21, 3780m, 3800m), (25, 3120m, 3160m) })
            db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = instrument.Id, TradingDate = new DateOnly(2026, 11, day), ClosingPrice = close,
                PriceYesterday = basePrice, SourceInsertedAt = now
            });
        var active = Event(1001, new DateOnly(2026, 11, 23), 3160, 3780, "Pending");
        var superseded = Event(1001, new DateOnly(2026, 11, 23), 3150, 3780, "Superseded");
        var rejected = Event(1001, new DateOnly(2026, 11, 10), 0, 3780, "Rejected");
        db.PriceAdjustmentEvents.AddRange(active, superseded, rejected);
        await db.SaveChangesAsync();

        var evaluator = new EfCorePriceAdjustmentEvaluator(db, TimeProvider.System, NullLogger<EfCorePriceAdjustmentEvaluator>.Instance);
        var first = await evaluator.EvaluateAsync(default);
        var second = await evaluator.EvaluateAsync(default);

        Assert.Equal((1, 1, 1), (first.InstrumentsEvaluated, first.RowsEvaluated, first.RowsChanged));
        Assert.Equal(0, second.RowsChanged);
        Assert.Equal(1, first.StatusCounts["Verified"]);
        db.ChangeTracker.Clear();
        var stored = await db.PriceAdjustmentEvents.ToDictionaryAsync(row => row.Id);
        Assert.Equal(("Verified", (DateOnly?)new DateOnly(2026, 11, 25)), (stored[active.Id].Status, stored[active.Id].ExDate));
        Assert.Equal("Superseded", stored[superseded.Id].Status);
        Assert.Equal("Rejected", stored[rejected.Id].Status);

        var series = await new AdjustedPriceService(new EfCoreRawDailyPriceReader(db), new EfCorePriceAdjustmentEventStore(db))
            .GetDailySeriesAsync(new AdjustedPriceRequest("وصنعت", null, new DateOnly(2026, 11, 25), 10), default);
        Assert.Equal([3160m, 3120m], series.Series!.AdjustedCloses.Select(value => Math.Round(value, 2)));
    }

    private static PriceAdjustmentEventRow Event(long code, DateOnly date, decimal adjusted, decimal unadjusted, string status) => new()
    {
        Id = Guid.NewGuid(), Flow = 1, InsCode = code, SourceDate = date, AdjustedPrice = adjusted, UnadjustedPrice = unadjusted,
        Factor = adjusted > 0 ? Math.Round(adjusted / unadjusted, 12) : null, Status = status, Revision = 1,
        FirstSeenAt = DateTimeOffset.UnixEpoch, LastSeenAt = DateTimeOffset.UnixEpoch
    };

    private static PriceAdjustmentCandidate Candidate(Guid id, DateOnly date, decimal adjusted, decimal unadjusted, int ordinal = 0) =>
        new(id, date, ordinal, adjusted, unadjusted);

    private static DailyPricePoint Day(int year, int month, int day, decimal close, decimal? basePrice) =>
        new(new DateOnly(year, month, day), close, basePrice);

    private static DailyPricePoint Day(DateOnly date, decimal close, decimal? basePrice) => new(date, close, basePrice);

    private sealed class FakePrices : IRawDailyPriceReader
    {
        public (DateOnly AsOf, int Days) LastRequest { get; private set; }

        public Task<PriceInstrument?> FindBySymbolAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(symbol == "شستا" ? new PriceInstrument(2400322364771558, "شستا") : null);

        public Task<IReadOnlyList<DailyPricePoint>> GetDailyPricesAsync(long insCode, DateOnly asOf, int tradingDays, CancellationToken cancellationToken)
        {
            LastRequest = (asOf, tradingDays);
            return Task.FromResult<IReadOnlyList<DailyPricePoint>>(insCode == 2400322364771558
                ? [Day(2026, 11, 24, 3500, 3500), Day(2026, 11, 25, 3520, 3500)]
                : []);
        }
    }

    private sealed class FakeEvents : IPriceAdjustmentEventStore
    {
        public Task<IReadOnlyList<AppliedPriceAdjustment>> GetAppliedAsync(long insCode, DateOnly asOf, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AppliedPriceAdjustment>>([]);
    }
}
