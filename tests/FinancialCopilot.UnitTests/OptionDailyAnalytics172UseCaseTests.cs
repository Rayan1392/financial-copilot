using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 172 tasks 2.3 and 2.5 — the daily snapshot and the backfill over fakes.</summary>
public sealed class OptionDailyAnalytics172UseCaseTests
{
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateTimeOffset BookAt = new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid UnderlyingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid CallId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid PutId = Guid.Parse("00000000-0000-0000-0000-000000000003");

    // ── Snapshot ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Snapshot_StoresOneEndOfDayRowPerLiveContract_WithTheCurrentBookAndTheDaysTrade()
    {
        var store = new RecordingStore();
        var history = new FakeHistory { Latest = TradingDate };
        history.Trades[CallId] = new OptionDailyTrade(312m, 40m, 12_480_000m);

        var result = await Snapshot(new FakeReader(new() { ["اخابر"] = Market() }), history, store).ExecuteAsync(null, CancellationToken.None);

        Assert.Equal(TradingDate, result.TradingDate);
        Assert.Equal(OptionSnapshotSource.EndOfDay, result.Source);
        Assert.Equal(1, result.Underlyings);
        Assert.Equal(2, result.Contracts);
        Assert.Equal(2, result.Inserted);
        var call = store.EndOfDay.Single(row => row.ContractInstrumentId == CallId);
        Assert.Equal(OptionSnapshotSource.EndOfDay, call.Source);
        Assert.Equal(TradingDate, call.TradingDate);
        Assert.Equal("mid", call.PriceBasisKind);
        Assert.Equal(310m, call.Price);
        Assert.Equal(10, call.BidDepth);
        Assert.Equal(100, call.OpenInterest);
        Assert.Equal(12_480_000m, call.TradeValue);
        Assert.NotNull(call.ImpliedVolatility);
        Assert.NotNull(call.Delta);
        Assert.NotNull(call.HistoricalVolatility90);
        Assert.Equal(TradingDate.AddYears(-OptionDailyAnalyticsSnapshotUseCase.RetentionYears), store.DeletedBefore);
    }

    [Fact]
    public async Task Snapshot_SkipsAnUnderlyingWithoutTheDatesPrice_AndAFailedOneDoesNotStopTheOthers()
    {
        var store = new RecordingStore();
        var reader = new FakeReader(new()
        {
            ["اخابر"] = Market(),
            ["فولاد"] = Market(symbol: "فولاد", quoteDate: TradingDate.AddDays(-1)),
            ["شستا"] = null
        }) { FailFor = "خودرو" };

        var result = await Snapshot(reader, new FakeHistory { Latest = TradingDate }, store).ExecuteAsync(null, CancellationToken.None);

        Assert.Equal(1, result.Underlyings);
        Assert.Equal(2, result.UnderlyingsSkipped);
        Assert.Equal(1, result.UnderlyingsFailed);
        Assert.Equal("خودرو", Assert.Single(result.Failures).UnderlyingSymbol);
        Assert.Equal(2, store.EndOfDay.Count);
    }

    /// <summary>
    /// BUG-070: far from the money near expiry, with no book and no trade, the theoretical value is almost zero and the
    /// leverage at it did not fit a decimal; the whole underlying lost its rows.
    /// </summary>
    [Theory]
    [InlineData(OptionSide.Call, 11_000)]
    [InlineData(OptionSide.Call, 13_000)]
    [InlineData(OptionSide.Call, 18_000)]
    [InlineData(OptionSide.Call, 40_000)]
    [InlineData(OptionSide.Put, 8_000)]
    [InlineData(OptionSide.Put, 5_000)]
    [InlineData(OptionSide.Put, 1_000)]
    public async Task Snapshot_StoresAnUnderlying_WithAContractWhoseTheoreticalValueIsAlmostZero(OptionSide side, int strike)
    {
        var farId = Guid.NewGuid();
        var market = Market();
        var far = Contract("ضمخا9999", side, strike, farId) with
        {
            ExpiryDate = TradingDate.AddDays(1), Levels = [], LastPrice = null, LastTradeDate = null
        };
        var store = new RecordingStore();

        var result = await Snapshot(
                new FakeReader(new() { ["اخابر"] = market with { Contracts = [.. market.Contracts, far] } }),
                new FakeHistory { Latest = TradingDate },
                store)
            .ExecuteAsync(null, CancellationToken.None);

        Assert.Empty(result.Failures);
        Assert.Equal(3, result.Contracts);
        var row = store.EndOfDay.Single(item => item.ContractInstrumentId == farId);
        Assert.NotNull(row.TheoreticalValue);
        Assert.Null(row.Price);
        Assert.Null(row.EffectiveLeverage);
    }

    [Fact]
    public async Task Snapshot_OfAPastDate_IsABackfillOfThatOneDate()
    {
        var backfill = new RecordingBackfill();
        var result = await Snapshot(new FakeReader(new()), new FakeHistory { Latest = TradingDate }, new RecordingStore(), backfill)
            .ExecuteAsync(TradingDate.AddDays(-3), CancellationToken.None);

        Assert.Equal(OptionSnapshotSource.Backfill, result.Source);
        var request = Assert.Single(backfill.Requests);
        Assert.Equal(TradingDate.AddDays(-3), request.From);
        Assert.Equal(TradingDate.AddDays(-3), request.To);
        Assert.False(request.DryRun);
        Assert.Equal(1, request.MaximumDates);
    }

    // ── Backfill ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Backfill_DryRun_WritesNothing_AndReportsCoveragePerUnderlying()
    {
        var store = new RecordingStore { MissingPerCall = 1 };
        var history = HistoryWithDays(TradingDate.AddDays(-2), TradingDate.AddDays(-1));

        var result = await Backfill(history, store).ExecuteAsync(
            new OptionSnapshotBackfillRequest(To: TradingDate.AddDays(-1)), CancellationToken.None);

        Assert.True(result.DryRun);
        Assert.Equal(2, result.DatesHandled);
        Assert.Equal(4, result.RowsComputed);
        Assert.Equal(2, result.RowsMissing);
        Assert.Equal(0, result.Inserted);
        Assert.Empty(store.Inserted);
        Assert.Empty(store.EndOfDay);
        var underlying = Assert.Single(result.Underlyings);
        Assert.Equal("اخابر", underlying.UnderlyingSymbol);
        Assert.Equal(2, underlying.DaysWithRows);
        Assert.Null(result.NextFrom);
    }

    [Fact]
    public async Task Backfill_InsertsMissingRowsFromClosingPrices_WithoutOpenInterest()
    {
        var store = new RecordingStore();
        var history = HistoryWithDays(TradingDate.AddDays(-1));

        var result = await Backfill(history, store).ExecuteAsync(
            new OptionSnapshotBackfillRequest(To: TradingDate.AddDays(-1), DryRun: false), CancellationToken.None);

        Assert.False(result.DryRun);
        Assert.Equal(2, result.Inserted);
        Assert.All(store.Inserted, row =>
        {
            Assert.Equal(OptionSnapshotSource.Backfill, row.Source);
            Assert.Equal("close", row.PriceBasisKind);
            Assert.Null(row.OpenInterest);
            Assert.Null(row.BidDepth);
            Assert.Equal(TradingDate.AddDays(-1), row.TradingDate);
            Assert.Equal(9_900m, row.UnderlyingPrice);
        });
        Assert.Equal(305m, store.Inserted.Single(row => row.ContractInstrumentId == CallId).Price);
        Assert.Empty(store.EndOfDay);
    }

    [Fact]
    public async Task Backfill_SkipsDatesBeforeAnAdjustment_AndContractsWhoseTermsChangedLater()
    {
        var store = new RecordingStore();
        var exDate = TradingDate.AddDays(-2);
        var history = HistoryWithDays(TradingDate.AddDays(-3), TradingDate.AddDays(-2), TradingDate.AddDays(-1));
        // The put's terms changed after the second date: on the first two dates its stored strike is not that day's.
        history.TermChangeOf[PutId] = new DateTimeOffset(TradingDate.AddDays(-1).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(3.5));

        var result = await Backfill(history, store, exDate).ExecuteAsync(
            new OptionSnapshotBackfillRequest(To: TradingDate.AddDays(-1), DryRun: false), CancellationToken.None);

        var underlying = Assert.Single(result.Underlyings);
        Assert.Equal(1, underlying.DaysSkippedForAdjustment);
        // Second date: the call only; third date: both.
        Assert.Equal(3, result.Inserted);
        Assert.DoesNotContain(store.Inserted, row => row.TradingDate < exDate);
        Assert.Single(store.Inserted, row => row.ContractInstrumentId == PutId);
    }

    [Fact]
    public async Task Backfill_UsesTheEarliestRate_BeforeTheFirstGovernedOne()
    {
        var store = new RecordingStore();
        var history = HistoryWithDays(TradingDate.AddDays(-1));
        history.FirstRate = RiskFreeRate.FromStored(0.35m, TradingDate, "test", null);

        await Backfill(history, store, rates: new NoRate()).ExecuteAsync(
            new OptionSnapshotBackfillRequest(To: TradingDate.AddDays(-1), DryRun: false), CancellationToken.None);

        Assert.All(store.Inserted, row =>
        {
            Assert.Equal(0.35m, row.RiskFreeRate);
            Assert.Equal(TradingDate, row.RiskFreeEffectiveFrom);
        });
    }

    [Fact]
    public async Task Backfill_IsBoundedPerCall_AndReturnsTheNextDate()
    {
        var days = Enumerable.Range(1, 5).Select(offset => TradingDate.AddDays(-6 + offset)).ToArray();
        var result = await Backfill(HistoryWithDays(days), new RecordingStore()).ExecuteAsync(
            new OptionSnapshotBackfillRequest(To: TradingDate, MaximumDates: 2), CancellationToken.None);

        Assert.Equal(2, result.DatesHandled);
        Assert.Equal(days[2], result.NextFrom);
    }

    // ── IV history in the volatility answer ─────────────────────────────────

    [Fact]
    public async Task Volatility_AddsTheHistoryPerSide_AndTheTextStatesCountsWindowAndBackfill()
    {
        var from = TradingDate.AddDays(-120);
        var observations = Enumerable.Range(0, 60)
            .Select(index => (OptionSide.Call, new FinancialCopilot.Domain.Financial.Options.Analytics.ImpliedVolatilityObservation(
                from.AddDays(index * 2), from.AddDays(index * 2 + 30), 10_000m, 10_000m, 0.30m + index * 0.01m, "ضمخا" + index, index < 40)))
            .Concat(Enumerable.Range(0, 10)
                .Select(index => (OptionSide.Put, new FinancialCopilot.Domain.Financial.Options.Analytics.ImpliedVolatilityObservation(
                    from.AddDays(index * 2), from.AddDays(index * 2 + 30), 10_000m, 10_000m, 0.40m, "طمخا" + index, false))))
            .ToArray();
        var store = new RecordingStore { Window = new OptionImpliedVolatilityWindow(from, TradingDate, observations) };

        var outcome = await new UnderlyingVolatilityUseCase(new FakeReader(new() { ["اخابر"] = Market() }), Calculator(), store)
            .ExecuteAsync("اخابر", CancellationToken.None);

        var history = outcome.Analysis!.ImpliedVolatilityHistory!;
        var call = history.Single(item => item.Side == OptionSide.Call);
        Assert.Equal(60, call.Observations);
        Assert.Equal(1m, call.Rank.Value);
        Assert.Equal(Math.Round(59m / 60m, 4), call.Percentile.Value);
        Assert.Equal(40, call.BackfilledObservations);
        var put = history.Single(item => item.Side == OptionSide.Put);
        Assert.Null(put.Rank.Value);
        Assert.Equal("insufficient_history", put.Rank.Missing);

        var text = FinancialCopilot.Application.AI.Orchestration.OptionAnalyticsTextComposer.Compose(
            new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Volatility, Volatility: outcome.Analysis));
        Assert.Contains("کمینه و بیشینهٔ بازه 30.0٪ تا 89.0٪؛ جایگاه آخرین مقدار میان این دو 100٪ است", text, StringComparison.Ordinal);
        Assert.Contains("در 98٪ روزهای بازه نوسان ضمنی کمتر از آخرین مقدار بوده است", text, StringComparison.Ordinal);
        Assert.Contains("تنها 10 روز داده هست؛ برای مقایسه با گذشته دست‌کم 60 روز لازم است", text, StringComparison.Ordinal);
        Assert.Contains("40 روز از این داده‌ها", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Volatility_WithoutAnySnapshot_HasNoHistory_AsBefore()
    {
        var outcome = await new UnderlyingVolatilityUseCase(new FakeReader(new() { ["اخابر"] = Market() }), Calculator(), new RecordingStore())
            .ExecuteAsync("اخابر", CancellationToken.None);
        Assert.Null(outcome.Analysis!.ImpliedVolatilityHistory);
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    private static OptionDailyAnalyticsSnapshotUseCase Snapshot(
        FakeReader reader, FakeHistory history, RecordingStore store, IOptionDailyAnalyticsBackfillUseCase? backfill = null) =>
        new(reader, history, store, Calculator(), backfill ?? new RecordingBackfill(), new FixedClock(Now));

    private static OptionDailyAnalyticsBackfillUseCase Backfill(
        FakeHistory history, RecordingStore store, DateOnly? exDate = null, IRiskFreeRateProvider? rates = null) =>
        new(history, store, Calculator(rates), new FixedSeries(exDate), new FixedClock(Now));

    private static OptionAnalyticsCalculator Calculator(IRiskFreeRateProvider? rates = null) =>
        new(new FixedSeries(null), new AllAllowed(), new OptionAnswersOptions(), rates ?? new FixedRate());

    private static FakeHistory HistoryWithDays(params DateOnly[] days)
    {
        var history = new FakeHistory { Latest = TradingDate };
        history.Dates.AddRange(days);
        return history;
    }

    private static OptionMarketSnapshot Market(string symbol = "اخابر", DateOnly? quoteDate = null) =>
        new(
            symbol,
            "IRO1MKBT0001",
            new OptionUnderlyingQuote(10_000m, quoteDate ?? TradingDate, BookAt),
            [TradingDate.AddDays(73)],
            [Contract("ضمخا9021", OptionSide.Call, 10_500m, CallId), Contract("طمخا9021", OptionSide.Put, 10_000m, PutId)],
            BookAt,
            BookAt,
            UnderlyingId);

    private static OptionMarketContract Contract(string symbol, OptionSide side, decimal strike, Guid id)
    {
        Assert.True(OptionOrderBookLevel.TryCreate(1, 300m, 10, 1, 320m, 10, 1, out var level));
        return new OptionMarketContract(symbol, side, strike, TradingDate.AddDays(73), 1_000, 100, 310m, [level!], TradingDate, id);
    }

    private static decimal[] Closes(int count) =>
        Enumerable.Range(0, count)
            .Select(index => Math.Round(10_000m * (decimal)Math.Exp(0.02 * Math.Sin(index * 1.7)), 2))
            .ToArray();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader(Dictionary<string, OptionMarketSnapshot?> markets) : IOptionMarketSnapshotReader
    {
        public string? FailFor { get; init; }

        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            underlyingSymbol == FailFor
                ? throw new InvalidOperationException("broken")
                : Task.FromResult(markets.GetValueOrDefault(underlyingSymbol));

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(markets.Keys.Concat(FailFor is null ? [] : [FailFor]).ToArray());

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

    private sealed class FakeHistory : IOptionAnalyticsHistoryReader
    {
        public DateOnly? Latest { get; init; }
        public Dictionary<Guid, OptionDailyTrade> Trades { get; } = [];
        public List<DateOnly> Dates { get; } = [];
        public Dictionary<Guid, DateTimeOffset> TermChangeOf { get; } = [];
        public RiskFreeRate? FirstRate { get; set; }

        public Task<DateOnly?> GetLatestUnderlyingTradingDateAsync(CancellationToken cancellationToken) => Task.FromResult(Latest);

        public Task<IReadOnlyDictionary<Guid, OptionDailyTrade>> GetDailyTradesAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, OptionDailyTrade>>(Trades);

        public Task<IReadOnlyList<DateOnly>> ListOptionTradingDatesAsync(DateOnly? from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Dates.Where(date => (from is null || date >= from) && date <= to).Order().ToArray());

        public Task<IReadOnlyList<OptionHistoricalUnderlying>> GetTradedContractsAsync(
            DateOnly tradingDate, string? underlyingSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OptionHistoricalUnderlying>>(
            [
                new OptionHistoricalUnderlying(
                    UnderlyingId, "اخابر", "IRO1MKBT0001", new OptionDailyTrade(9_900m, 1_000m, 9_900_000m),
                    [
                        new OptionHistoricalContract(CallId, "ضمخا9021", OptionSide.Call, 10_500m, 1_000, TradingDate.AddDays(73),
                            TradingDate.AddDays(-90), new OptionDailyTrade(305m, 20m, 6_100_000m), TermChangeOf.GetValueOrDefault(CallId) is var call && call != default ? call : null),
                        new OptionHistoricalContract(PutId, "طمخا9021", OptionSide.Put, 10_000m, 1_000, TradingDate.AddDays(73),
                            TradingDate.AddDays(-90), new OptionDailyTrade(420m, 15m, 6_300_000m), TermChangeOf.TryGetValue(PutId, out var put) ? put : null)
                    ])
            ]);

        public Task<RiskFreeRate?> GetFirstRiskFreeRateAsync(CancellationToken cancellationToken) => Task.FromResult(FirstRate);
    }

    private sealed class RecordingStore : IOptionDailyAnalyticsStore
    {
        public List<OptionDailySnapshot> EndOfDay { get; } = [];
        public List<OptionDailySnapshot> Inserted { get; } = [];
        public int MissingPerCall { get; init; }
        public OptionImpliedVolatilityWindow Window { get; init; } = new(null, null, []);
        public DateOnly? DeletedBefore { get; private set; }

        public Task<OptionSnapshotWriteResult> SaveEndOfDayAsync(IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken)
        {
            EndOfDay.AddRange(rows);
            return Task.FromResult(new OptionSnapshotWriteResult(rows.Count, 0, 0));
        }

        public Task<OptionSnapshotWriteResult> InsertMissingAsync(IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken)
        {
            Inserted.AddRange(rows);
            return Task.FromResult(new OptionSnapshotWriteResult(rows.Count, 0, 0));
        }

        public Task<int> CountMissingAsync(IReadOnlyCollection<(Guid ContractInstrumentId, DateOnly TradingDate)> keys, CancellationToken cancellationToken) =>
            Task.FromResult(MissingPerCall);

        public Task<DateOnly?> GetLatestEndOfDayDateAsync(CancellationToken cancellationToken) => Task.FromResult<DateOnly?>(null);

        public Task<DateOnly?> GetEarliestEndOfDayDateAsync(CancellationToken cancellationToken) => Task.FromResult<DateOnly?>(null);

        public Task<OptionScreenSource?> ReadScreenSourceAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionScreenSource?>(null);

        public Task<OptionImpliedVolatilityWindow> ReadImpliedVolatilityWindowAsync(string underlyingSymbol, int windowTradingDays, CancellationToken cancellationToken) =>
            Task.FromResult(Window);

        public Task<int> DeleteOlderThanAsync(DateOnly before, int maximumRows, CancellationToken cancellationToken)
        {
            DeletedBefore = before;
            return Task.FromResult(0);
        }
    }

    private sealed class RecordingBackfill : IOptionDailyAnalyticsBackfillUseCase
    {
        public List<OptionSnapshotBackfillRequest> Requests { get; } = [];

        public Task<OptionSnapshotBackfillResult> ExecuteAsync(OptionSnapshotBackfillRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new OptionSnapshotBackfillResult(false, request.From, request.To, 1, null, 0, 0, 0, 0, [], TimeSpan.Zero));
        }
    }

    /// <summary>Closes for historical volatility; with an ex-date, one applied adjustment on that day.</summary>
    private sealed class FixedSeries(DateOnly? exDate) : IAdjustedPriceService
    {
        public Task<AdjustedPriceResult> GetDailySeriesAsync(AdjustedPriceRequest request, CancellationToken cancellationToken)
        {
            var closes = Closes(Math.Min(request.TradingDays, 91));
            var points = closes
                .Select((close, index) => new AdjustedPricePoint(request.AsOf.AddDays(index - closes.Length + 1), close, 1m, close))
                .ToArray();
            IReadOnlyList<AppliedPriceAdjustment> events = exDate is { } date && date <= request.AsOf
                ? [new AppliedPriceAdjustment(date.AddDays(-1), date, 0.9m, PriceAdjustmentEventStatus.Verified)]
                : [];
            return Task.FromResult(new AdjustedPriceResult(
                AdjustedPriceFailure.None, 1, request.Symbol, new AdjustedPriceSeries(request.AsOf, points, events, [])));
        }
    }

    private sealed class AllAllowed : IInstrumentTradingStateReader
    {
        public Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, InstrumentStateOnDate>>(
                instrumentIds.ToDictionary(id => id, _ => new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, null)));

        public Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
            Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<DateOnly, DailyPriceBand>>(new Dictionary<DateOnly, DailyPriceBand>());
    }

    private sealed class FixedRate : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(RiskFreeRate.FromStored(0.415m, new DateOnly(2026, 1, 1), "test", null));
    }

    private sealed class NoRate : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(null);
    }
}
