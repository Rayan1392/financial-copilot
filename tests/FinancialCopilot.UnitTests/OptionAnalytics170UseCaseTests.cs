using System.Text.Json;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 170 task 2 — the analytics use cases over fakes (no database, no provider, no model).</summary>
public sealed class OptionAnalytics170UseCaseTests
{
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UnderlyingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid CallId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly OptionAnswersOptions Answers = new();

    private static readonly InstrumentStateOnDate Allowed =
        new(InstrumentTradingStatus.Allowed, new DailyPriceBand(9_500m, 10_500m));

    [Fact]
    public async Task ContractAnalysis_ComputesEveryFigureWithTheInputsLine()
    {
        var useCase = ContractUseCase(Snapshot(), states: AllAllowed());

        var outcome = await useCase.ExecuteAsync(new OptionContractAnalysisQuery("ضمخا9021", 5), CancellationToken.None);

        Assert.Equal(OptionAnalyticsFailure.None, outcome.Failure);
        var analysis = outcome.Analysis!;
        Assert.Equal("ضمخا9021", analysis.ContractSymbol);
        Assert.Equal(73, analysis.DaysToExpiry);
        Assert.Equal("mid", analysis.PriceBasis.Kind);
        Assert.Equal(310m, analysis.PriceBasis.Price);
        Assert.NotNull(analysis.TheoreticalValue.Value);
        Assert.NotNull(analysis.ImpliedVolatility.Value);
        Assert.NotNull(analysis.ImpliedVolatilityAtBid.Value);
        Assert.NotNull(analysis.ImpliedVolatilityAtAsk.Value);
        Assert.Equal("implied_at_basis", analysis.Greeks!.VolatilitySource);
        Assert.Equal(Math.Round(analysis.Greeks.PerShare.Delta * 1_000, 0), Math.Round(analysis.Greeks.PerContract.Delta, 0));
        Assert.Equal("market_basis", analysis.PriceSource);
        // Trade fee 0.103% since BUG-137.
        Assert.Equal(10_815.57m, analysis.BreakEven.Value);
        Assert.Equal(32.26m, analysis.SimpleLeverage.Value);
        Assert.Equal("out_of_the_money", analysis.Moneyness);
        Assert.Equal(310m * 1_000 * 5, analysis.PositionValue.Value);
        Assert.Equal([30, 60, 90], analysis.HistoricalVolatility.Select(window => window.WindowReturns));
        Assert.All(analysis.HistoricalVolatility, window => Assert.NotNull(window.Volatility));
        Assert.Empty(analysis.Flags);

        Assert.Equal(0.415m, analysis.Inputs.RiskFreeAnnualRate);
        Assert.Equal(new DateOnly(2026, 11, 1), analysis.Inputs.RiskFreeEffectiveFrom);
        Assert.Equal(90, analysis.Inputs.ModelVolatilityWindow);
        Assert.Equal("black_scholes_merton_q0", analysis.Inputs.Model);
        Assert.Equal(OptionUnderlyingClass.Share, analysis.Inputs.UnderlyingClass);
    }

    [Fact]
    public async Task ContractAnalysis_SameInputs_GiveTheSameJson()
    {
        var useCase = ContractUseCase(Snapshot(), states: AllAllowed());

        var first = JsonSerializer.Serialize((await useCase.ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis);
        var second = JsonSerializer.Serialize((await useCase.ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis);

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task ContractAnalysis_ReportsUnknownContractAndMissingUnderlyingPrice()
    {
        var unknown = await ContractUseCase(Snapshot(), AllAllowed()).ExecuteAsync(new("ضخود1234"), CancellationToken.None);
        var noPrice = await ContractUseCase(Snapshot() with { Underlying = null }, AllAllowed())
            .ExecuteAsync(new("ضمخا9021"), CancellationToken.None);

        Assert.Equal(OptionAnalyticsFailure.UnknownContract, unknown.Failure);
        Assert.Equal(OptionAnalyticsFailure.NoUnderlyingPrice, noPrice.Failure);
        Assert.Null(noPrice.Analysis);
    }

    [Theory]
    [InlineData("ضمخا۹۰۲۱")]
    [InlineData("ضمخا٩٠٢١")]
    public async Task ContractAnalysis_AcceptsPersianAndArabicDigits(string symbol) =>
        Assert.Equal(OptionAnalyticsFailure.None,
            (await ContractUseCase(Snapshot(), AllAllowed()).ExecuteAsync(new(symbol), CancellationToken.None)).Failure);

    [Theory]
    [InlineData(0)]
    [InlineData(100_001)]
    public async Task ContractAnalysis_RefusesQuantitiesOutOfBounds(int quantity) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            ContractUseCase(Snapshot(), AllAllowed()).ExecuteAsync(new("ضمخا9021", quantity), CancellationToken.None));

    [Fact]
    public async Task ContractAnalysis_HaltUnknownStatusAndBandLimitAreFlagged()
    {
        var states = new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.AllowedSuspended, new DailyPriceBand(9_000m, 10_000m))
        };

        var analysis = (await ContractUseCase(Snapshot(), states).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Equal(["underlying_halted", "contract_status_unknown", "underlying_at_upper_limit"], analysis.Flags);
    }

    [Fact]
    public async Task ContractAnalysis_ShortHistory_ShowsOnlyCompleteWindowsAndUsesTheLongestOne()
    {
        var analysis = (await ContractUseCase(Snapshot(), AllAllowed(), closes: Closes(41))
            .ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.NotNull(analysis.HistoricalVolatility[0].Volatility);
        Assert.Null(analysis.HistoricalVolatility[1].Volatility);
        Assert.Equal("insufficient_history", analysis.HistoricalVolatility[2].Missing);
        Assert.Equal(30, analysis.Inputs.ModelVolatilityWindow);
        Assert.Contains("historical_window_incomplete", analysis.Flags);
    }

    [Fact]
    public async Task ContractAnalysis_WithoutAnyRate_LeavesOutModelFiguresWithTheReason()
    {
        var calculator = new OptionAnalyticsCalculator(
            new FixedSeries(Closes(91)), new FixedStates(AllAllowed()), new OptionAnswersOptions { RiskFreeAnnualRate = null });
        var useCase = new OptionContractAnalyticsUseCase(new FakeReader(Snapshot()), calculator);

        var analysis = (await useCase.ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Null(analysis.TheoreticalValue.Value);
        Assert.Equal("no_risk_free_rate", analysis.TheoreticalValue.Missing);
        Assert.Equal("no_risk_free_rate", analysis.ImpliedVolatility.Missing);
        Assert.Null(analysis.Greeks);
        Assert.Equal("no_risk_free_rate", analysis.GreeksMissing);
        Assert.Null(analysis.Inputs.RiskFreeAnnualRate);
        Assert.Equal(32.26m, analysis.SimpleLeverage.Value);
    }

    [Fact]
    public async Task ContractAnalysis_StaleBookAndNoTradeToday_HaveNoMarketFigure()
    {
        var snapshot = Snapshot(orderBookObservedAt: ObservedAt.AddDays(-3), lastTradeDate: TradingDate.AddDays(-1));

        var analysis = (await ContractUseCase(snapshot, AllAllowed()).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Equal("none", analysis.PriceBasis.Kind);
        Assert.Equal("not_current", analysis.PriceBasis.Book);
        Assert.Equal("no_market_price", analysis.ImpliedVolatility.Missing);
        Assert.Equal("theoretical", analysis.PriceSource);
        Assert.Equal(["order_book_not_current", "not_traded_today"], analysis.Flags);
    }

    [Fact]
    public async Task HistoricalVolatility_CarriesTheLimitHitShareOfStoredBands()
    {
        var closes = Closes(91);
        // Bands stored for the last 10 days; the close sits on the upper limit on 3 of them.
        var bands = Enumerable.Range(0, 10).ToDictionary(
            offset => TradingDate.AddDays(-offset),
            offset =>
            {
                var close = closes[^(offset + 1)];
                return offset < 3 ? new DailyPriceBand(close * 0.95m, close) : new DailyPriceBand(close * 0.95m, close * 1.05m);
            });

        var analysis = (await ContractUseCase(Snapshot(), AllAllowed(), closes, bands).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        var hv30 = analysis.HistoricalVolatility[0];
        Assert.Equal(10, hv30.DaysWithBand);
        Assert.Equal(0.3m, hv30.LimitHitShare);
        Assert.True(hv30.LimitHitNote);
    }

    [Fact]
    public async Task Volatility_PicksTheNearestStrikePerExpiryAndSide()
    {
        var far = TradingDate.AddDays(101);
        var contracts = new[]
        {
            Contract("ضمخا9000", OptionSide.Call, 9_000m, TradingDate.AddDays(73)),
            Contract("ضمخا9021", OptionSide.Call, 10_000m, TradingDate.AddDays(73)),
            Contract("طمخا9021", OptionSide.Put, 10_000m, TradingDate.AddDays(73)),
            Contract("طمخا9030", OptionSide.Put, 11_000m, TradingDate.AddDays(73)),
            Contract("ضمخا9101", OptionSide.Call, 10_000m, far),
            Contract("ضمخا9102", OptionSide.Call, 10_500m, far)
        };
        var snapshot = Snapshot() with { Contracts = contracts, Underlying = new OptionUnderlyingQuote(10_100m, TradingDate, ObservedAt) };
        var useCase = new UnderlyingVolatilityUseCase(new FakeReader(snapshot), Calculator(AllAllowed()));

        var outcome = await useCase.ExecuteAsync("اخابر", CancellationToken.None);

        var rows = outcome.Analysis!.AtTheMoney;
        Assert.Equal(
            [("ضمخا9021", OptionSide.Call), ("طمخا9021", OptionSide.Put), ("ضمخا9101", OptionSide.Call)],
            rows.Select(row => (row.ContractSymbol, row.Side)));
        Assert.All(rows, row => Assert.Equal("mid", row.BasisKind));
        // The ATM put has a solvable IV; the call at K = 10,000 is quoted below its floor S − K e^(−rT) at r = ln 1.415.
        Assert.NotNull(rows[1].ImpliedVolatility.Value);
        Assert.Equal("below_intrinsic", rows[0].ImpliedVolatility.SolverFailure);
        Assert.Equal(3, outcome.Analysis.HistoricalVolatility.Count);
        Assert.Empty(outcome.Analysis.Flags);
        Assert.True(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Volatility, Volatility: outcome.Analysis).HasFigures());
    }

    [Fact]
    public async Task Volatility_WithoutContractsOrPrice_IsAFailure()
    {
        var none = await new UnderlyingVolatilityUseCase(new FakeReader(null), Calculator(AllAllowed())).ExecuteAsync("اخابر", CancellationToken.None);
        var noPrice = await new UnderlyingVolatilityUseCase(new FakeReader(Snapshot() with { Underlying = null }), Calculator(AllAllowed()))
            .ExecuteAsync("اخابر", CancellationToken.None);

        Assert.Equal(OptionAnalyticsFailure.NoOptionContracts, none.Failure);
        Assert.Equal(OptionAnalyticsFailure.NoUnderlyingPrice, noPrice.Failure);
    }

    [Fact]
    public async Task Chain_ReturnsOneSideSortedByStrike()
    {
        var contracts = new[]
        {
            Contract("طمخا9030", OptionSide.Put, 11_000m, TradingDate.AddDays(73)),
            Contract("ضمخا9021", OptionSide.Call, 10_500m, TradingDate.AddDays(73)),
            Contract("طمخا9021", OptionSide.Put, 10_000m, TradingDate.AddDays(73))
        };
        var useCase = new OptionChainAnalyticsUseCase(new FakeReader(Snapshot() with { Contracts = contracts }), Calculator(AllAllowed()));

        var outcome = await useCase.ExecuteAsync(new OptionChainAnalysisQuery("اخابر", null, OptionSide.Put), CancellationToken.None);

        Assert.Equal(["طمخا9021", "طمخا9030"], outcome.Analysis!.Rows.Select(row => row.ContractSymbol));
        Assert.Equal(TradingDate.AddDays(73), outcome.Analysis.ExpiryDate);
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    private static OptionContractAnalyticsUseCase ContractUseCase(
        OptionMarketSnapshot? snapshot,
        IReadOnlyDictionary<Guid, InstrumentStateOnDate> states,
        IReadOnlyList<decimal>? closes = null,
        IReadOnlyDictionary<DateOnly, DailyPriceBand>? bands = null) =>
        new(new FakeReader(snapshot), Calculator(states, closes, bands));

    private static OptionAnalyticsCalculator Calculator(
        IReadOnlyDictionary<Guid, InstrumentStateOnDate> states,
        IReadOnlyList<decimal>? closes = null,
        IReadOnlyDictionary<DateOnly, DailyPriceBand>? bands = null) =>
        new(new FixedSeries(closes ?? Closes(91)), new FixedStates(states, bands), Answers,
            new FixedRate(new DateOnly(2026, 11, 1), 0.415m));

    private static Dictionary<Guid, InstrumentStateOnDate> AllAllowed() => new()
    {
        [UnderlyingId] = Allowed,
        [CallId] = new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, null)
    };

    private static OptionMarketSnapshot Snapshot(DateTimeOffset? orderBookObservedAt = null, DateOnly? lastTradeDate = null) =>
        new(
            "اخابر",
            "IRO1MKBT0001",
            new OptionUnderlyingQuote(10_000m, TradingDate, ObservedAt),
            [TradingDate.AddDays(73)],
            [Contract("ضمخا9021", OptionSide.Call, 10_500m, TradingDate.AddDays(73), lastTradeDate ?? TradingDate, CallId)],
            orderBookObservedAt ?? ObservedAt,
            ObservedAt,
            UnderlyingId);

    private static OptionMarketContract Contract(
        string symbol, OptionSide side, decimal strike, DateOnly expiry, DateOnly? lastTradeDate = null, Guid? id = null)
    {
        Assert.True(OptionOrderBookLevel.TryCreate(1, 300m, 10, 1, 320m, 10, 1, out var level));
        return new OptionMarketContract(symbol, side, strike, expiry, 1_000, 100, 310m, [level!], lastTradeDate ?? TradingDate, id);
    }

    /// <summary>A deterministic close series ending on the trading date, oldest first.</summary>
    private static decimal[] Closes(int count) =>
        Enumerable.Range(0, count)
            .Select(index => Math.Round(10_000m * (decimal)Math.Exp(0.02 * Math.Sin(index * 1.7)), 2))
            .ToArray();

    private sealed class FakeReader(OptionMarketSnapshot? snapshot) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult(snapshot);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult(contractSymbol == "ضمخا9021"
                ? new OptionContractReference("ضمخا9021", "اخابر", OptionSide.Call, TradingDate.AddDays(73))
                : null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["اخابر"]);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

    /// <summary>Closes dated one per calendar day up to the as-of date (raw = adjusted: no event).</summary>
    private sealed class FixedSeries(IReadOnlyList<decimal> closes) : IAdjustedPriceService
    {
        public Task<AdjustedPriceResult> GetDailySeriesAsync(AdjustedPriceRequest request, CancellationToken cancellationToken)
        {
            var taken = closes.Skip(Math.Max(0, closes.Count - request.TradingDays)).ToArray();
            var points = taken
                .Select((close, index) => new AdjustedPricePoint(request.AsOf.AddDays(index - taken.Length + 1), close, 1m, close))
                .ToArray();
            return Task.FromResult(new AdjustedPriceResult(
                AdjustedPriceFailure.None, 1, request.Symbol, new AdjustedPriceSeries(request.AsOf, points, [], [])));
        }
    }

    private sealed class FixedStates(
        IReadOnlyDictionary<Guid, InstrumentStateOnDate> states,
        IReadOnlyDictionary<DateOnly, DailyPriceBand>? bands = null) : IInstrumentTradingStateReader
    {
        public Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, InstrumentStateOnDate>>(
                states.Where(pair => instrumentIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

        public Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
            Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult(bands ?? new Dictionary<DateOnly, DailyPriceBand>());
    }

    private sealed class FixedRate(DateOnly effectiveFrom, decimal rate) : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(RiskFreeRate.FromStored(rate, effectiveFrom, "test", null));
    }
}
