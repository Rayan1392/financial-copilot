using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 215 phase C1 task 2: chart bars (monthly grouping, basis, paging, live line, query statuses).</summary>
public sealed class ChartBars215Tests
{
    private static readonly TechnicalInstrumentRef Share = new(1, "فولاد", "فولاد مبارکه", false);
    private static readonly TechnicalInstrumentRef Index = new(2, "شاخص کل", "شاخص کل", true);

    [Fact]
    public void Monthly_bars_follow_shamsi_months()
    {
        // 1405/01/30 = 2026-04-19 (Farvardin, 31 days), 1405/02/01 = 2026-04-21 is Ordibehesht.
        var bars = new[]
        {
            Bar(new DateOnly(2026, 4, 18), 100, 110, 95, 105, 1000),
            Bar(new DateOnly(2026, 4, 19), 105, 120, 100, 118, 2000),
            Bar(new DateOnly(2026, 4, 21), 118, 119, 90, 92, 3000),
            Bar(new DateOnly(2026, 4, 22), 92, 99, 91, 97, 500)
        };

        var monthly = TechnicalSeries.Daily(bars, PriceBasis.Close).ToMonthly();

        Assert.Equal(TechnicalTimeframe.Monthly, monthly.Timeframe);
        Assert.Equal(2, monthly.Count);
        Assert.Equal(new DateOnly(2026, 4, 19), monthly.Dates[0]);
        Assert.Equal([100d, 118d], monthly.Open);
        Assert.Equal([120d, 119d], monthly.High);
        Assert.Equal([95d, 90d], monthly.Low);
        Assert.Equal([118d, 97d], monthly.Close);
        Assert.Equal([3000d, 3500d], monthly.Volume);
        Assert.Equal(140501, TechnicalSeries.ShamsiMonthKey(new DateOnly(2026, 4, 20)));
        Assert.Equal(140502, TechnicalSeries.ShamsiMonthKey(new DateOnly(2026, 4, 21)));
    }

    [Fact]
    public void Weekly_and_daily_series_cannot_be_grouped_again()
    {
        var weekly = TechnicalSeries.Daily([Bar(new DateOnly(2026, 4, 18), 1, 1, 1, 1, 1)], PriceBasis.Close).ToWeekly();
        Assert.Throws<InvalidOperationException>(() => weekly.ToMonthly());
    }

    [Fact]
    public void Raw_basis_keeps_exchange_prices_and_adjusted_uses_the_factor()
    {
        var raw = new RawDailyBar(new DateOnly(2026, 4, 18), 200, 220, 190, 210, 211, 200, 1000);
        var adjusted = new AdjustedDailyBar(raw, 0.5m, 100, 110, 95, 105, 105.5m, 0.5m, 2000, BarFactFlags.DerivedAdjustment, BarDefectFlags.None);

        var adjustedSeries = ChartBarsQuery.Series([adjusted], ChartPriceBasis.Adjusted, hasVolume: true);
        var rawSeries = ChartBarsQuery.Series([adjusted], ChartPriceBasis.Raw, hasVolume: true);

        Assert.Equal(105d, adjustedSeries.Close[0]);
        Assert.Equal(2000d, adjustedSeries.Volume[0]);
        Assert.Equal(210d, rawSeries.Close[0]);
        Assert.Equal(220d, rawSeries.High[0]);
        Assert.Equal(1000d, rawSeries.Volume[0]);
    }

    [Fact]
    public void Pages_go_backwards_from_the_newest_bar()
    {
        var input = Input(Share.InsCode, Days(new DateOnly(2026, 1, 3), 10));

        var newest = ChartBarsQuery.Page(Share, input, Request(limit: 4), defaultLimit: 500);
        Assert.Equal(4, newest.Bars.Count);
        Assert.True(newest.HasMore);
        Assert.Equal(input.Bars[^1].TradingDate, newest.Bars[^1].Date);
        Assert.Equal(input.Bars[^1].TradingDate, newest.NewestDate);

        var older = ChartBarsQuery.Page(Share, input, Request(before: newest.Bars[0].Date, limit: 4), 500);
        Assert.Equal(4, older.Bars.Count);
        Assert.True(older.Bars[^1].Date < newest.Bars[0].Date);

        var oldest = ChartBarsQuery.Page(Share, input, Request(before: older.Bars[0].Date, limit: 4), 500);
        Assert.Equal(2, oldest.Bars.Count);
        Assert.False(oldest.HasMore);
        Assert.Equal(newest.Version, oldest.Version);
    }

    [Fact]
    public void Bars_carry_shamsi_dates_flags_and_no_volume_for_an_index()
    {
        var flagged = Bar(new DateOnly(2026, 4, 21), 10, 10, 10, 10, 0) with
        {
            Facts = BarFactFlags.LimitClose | BarFactFlags.PostHalt,
            Defects = BarDefectFlags.MissingOhlc
        };
        var input = Input(Index.InsCode, [flagged]);

        var page = ChartBarsQuery.Page(Index, input, Request(), 500);

        var bar = Assert.Single(page.Bars);
        Assert.Equal("1405/02/01", bar.ShamsiDate);
        Assert.Null(bar.Volume);
        Assert.Equal(["LimitClose", "PostHalt", "MissingOhlc"], bar.Flags);
        Assert.True(page.Instrument.IsIndex);
    }

    [Fact]
    public void Version_changes_with_a_new_day_or_a_new_adjustment()
    {
        var bars = Days(new DateOnly(2026, 1, 3), 5);
        var version = ChartBarsQuery.Version(Input(1, bars), ChartPriceBasis.Adjusted);

        Assert.NotEqual(version, ChartBarsQuery.Version(Input(1, Days(new DateOnly(2026, 1, 3), 6)), ChartPriceBasis.Adjusted));
        Assert.NotEqual(version, ChartBarsQuery.Version(Input(1, [bars[0] with { Factor = 0.7m }, .. bars.Skip(1)]), ChartPriceBasis.Adjusted));
        Assert.NotEqual(version, ChartBarsQuery.Version(Input(1, bars), ChartPriceBasis.Raw));
        Assert.Equal(version, ChartBarsQuery.Version(Input(1, bars), ChartPriceBasis.Adjusted));
    }

    [Fact]
    public void Live_line_only_for_a_newer_day_or_a_moved_price()
    {
        var newest = new DateOnly(2026, 12, 16);
        Assert.Null(ChartBarsQuery.LiveFrom(Quote(6000, newest), newest, 6000));
        Assert.NotNull(ChartBarsQuery.LiveFrom(Quote(6050, newest), newest, 6000));
        Assert.Null(ChartBarsQuery.LiveFrom(Quote(6050, newest.AddDays(-1)), newest, 6000));
        var live = ChartBarsQuery.LiveFrom(Quote(6100, newest.AddDays(1)), newest, 6000);
        Assert.Equal(6100, live!.Price);
        Assert.True(live.Live);
    }

    [Fact]
    public async Task Query_reports_unknown_symbols_bad_limits_and_missing_bars()
    {
        var settings = new ChartSettings(ChartAudience.All, MaxBars: 1500);
        var query = Query(new Lookup(Share), new Store([]), settings);

        Assert.Equal(ChartBarsStatus.InvalidRequest, (await query.GetAsync(Request(limit: 5000), default)).Status);
        Assert.Equal(ChartBarsStatus.InvalidRequest, (await query.GetAsync(Request() with { Symbol = null }, default)).Status);
        Assert.Equal(ChartBarsStatus.UnknownSymbol, (await query.GetAsync(Request() with { Symbol = "نامعلوم" }, default)).Status);
        Assert.Equal(ChartBarsStatus.NoBars, (await query.GetAsync(Request(), default)).Status);
    }

    [Fact]
    public async Task Query_returns_weekly_bars_by_code_and_caches_the_series()
    {
        var days = Days(new DateOnly(2026, 1, 3), 15);
        var store = new Store(days);
        var cache = new CountingCache();
        var query = new ChartBarsQuery(new Lookup(Share), Reader(store), cache, new ChartSettings(ChartAudience.All));

        var first = await query.GetAsync(Request() with { Symbol = null, InsCode = Share.InsCode, Timeframe = TechnicalTimeframe.Weekly }, default);
        var second = await query.GetAsync(Request(), default);

        Assert.Equal(ChartBarsStatus.Ready, first.Status);
        Assert.Equal(TechnicalTimeframe.Weekly, first.Page!.Timeframe);
        Assert.True(first.Page.Bars.Count is >= 3 and <= 4);
        Assert.Equal(15, second.Page!.Bars.Count);
        Assert.Equal(1, cache.Loads);
    }

    [Fact]
    public void Settings_bound_the_page_size()
    {
        Assert.True(new ChartSettings().IsValid);
        Assert.False(new ChartSettings(MaxBars: 100).IsValid);
        Assert.False(new ChartSettings(CacheMinutes: 120).IsValid);
        Assert.Equal(260, new ChartSettings().DefaultLimit(TechnicalTimeframe.Weekly));
        Assert.Equal(120, new ChartSettings().DefaultLimit(TechnicalTimeframe.Monthly));
    }

    [Fact]
    public async Task Missing_last_is_explained_before_any_charge_and_wrong_basis_is_stale()
    {
        var bars = Days(new DateOnly(2026, 1, 1), 60);
        bars[12] = bars[12] with { Last = null };
        var input = Input(Share.InsCode, bars);
        var version = ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted, PriceBasis.Last);
        var ledger = new ChartLedger();
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser, Guid.NewGuid());
        var query = new ChartStructureQuery(new Lookup(Share), Reader(new Store(bars)), new LayersReader(),
            new ChartStructureBilling(ledger, TimeProvider.System));
        var request = new DivergenceRequest(Share.Symbol, version, "Daily", "Adjusted", "Last");
        Assert.Equal(StructureStatus.Stale, (await query.OpenAsync(new(Share.Symbol, version), actor, "test", default)).Status);
        Assert.Equal(StructureStatus.MissingLast, (await query.OpenAsync(new(Share.Symbol, version, "Last"), actor, "test", default)).Status);
        Assert.Equal("MissingLast", (await query.PatternsAsync(request, actor, true, true, "test", default)).Status);
        Assert.Equal("MissingLast", (await query.ScanAsync(request, actor, new HashSet<string> { "RSI" }, "test", default)).Status);
        Assert.Empty(ledger.Keys);
    }

    [Fact]
    public async Task Structure_only_charges_for_available_matching_layers()
    {
        var bars = Days(new DateOnly(2026, 1, 1), 50);
        var input = Input(Share.InsCode, bars);
        var request = new ChartStructureRequest(Share.Symbol, ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted));
        var ledger = new ChartLedger();
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser, Guid.NewGuid());
        var reader = new LayersReader();
        var query = new ChartStructureQuery(new Lookup(Share), Reader(new Store(bars)), reader,
            new ChartStructureBilling(ledger, TimeProvider.System));
        async Task<StructureStatus> Open() => (await query.OpenAsync(request, actor, "test", default)).Status;
        Assert.Equal(StructureStatus.Processing, await Open());
        reader.Layers = [];
        Assert.Equal(StructureStatus.Empty, await Open());
        var previous = bars[20];
        bars[20] = previous with { High = previous.High + 1 };
        Assert.Equal(StructureStatus.Stale, await Open());
        Assert.Empty(ledger.Keys);
        bars[20] = previous;
        reader.Layers = [new ChartOverlay(new(FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure.ShapeKind.Zone,
            true, 0, 100, 101, 0, bars[10].TradingDate, [], []), true, 2, 1, 1)];
        var visible = reader.Layers[0];
        reader.Layers = [visible with { DistancePercent = null }];
        Assert.Equal(StructureStatus.Empty, await Open());
        Assert.Empty(ledger.Keys);
        reader.Layers = [visible];
        Assert.Equal(StructureStatus.Ready, await Open());
        Assert.Equal(StructureStatus.Ready, await Open());
        Assert.Single(ledger.Keys);
    }

    [Fact]
    public async Task Daily_charge_reuses_identity_and_rolls_over_at_Tehran_midnight()
    {
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser, Guid.NewGuid());
        var ledger = new ChartLedger();
        var clock = new ChartClock { Now = new DateTimeOffset(2026, 12, 17, 20, 29, 59, TimeSpan.Zero) };
        var service = new ChartStructureBilling(ledger, clock);
        await service.ChargeAsync(actor, 10, "a", default);
        await service.ChargeAsync(actor with { ActorId = Guid.NewGuid() }, 10, "b", default);
        Assert.Single(ledger.Keys);
        clock.Now = clock.Now.AddSeconds(1);
        await service.ChargeAsync(actor, 10, "c", default);
        await service.ChargeAsync(actor, 11, "d", default);
        await service.ChargeAsync(actor with { UserId = Guid.NewGuid() }, 11, "e", default);
        Assert.Equal(4, ledger.Keys.Count);
    }

    private sealed class ChartClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class LayersReader : IChartStructureReader
    {
        public IReadOnlyList<ChartOverlay>? Layers { get; set; }
        public Task<ChartStructureData?> ReadAsync(StructureRevision revision, CancellationToken token) =>
            Task.FromResult(Layers is null ? null : new ChartStructureData(revision, "Range", Layers));
    }

    private sealed class ChartLedger : IBillingFacadeHook
    {
        public HashSet<Guid> Keys { get; } = [];
        public Task<string?> FindReservationStatusAsync(Guid id, CancellationToken token) =>
            Task.FromResult(Keys.Contains(id) ? "Committed" : null);
        public Task<BillingReservationHandle?> TryReserveAsync(BillingReservationRequest r, CancellationToken token) =>
            Task.FromResult<BillingReservationHandle?>(new BillingReservationHandle("r", r.CorrelationId, Guid.NewGuid(),
                r.TenantId, r.ActorId, null, null, r.OperationCode, BillingOperationId: r.BillingOperationId));
        public Task<UsageAccountingResult?> FinalizeAsync(BillingReservationHandle handle, BillingFinalizationRequest request,
            CancellationToken token)
        {
            Assert.Equal(1m, ChartStructureBilling.FixedCredits(request.CompletionStatus));
            Assert.True(Keys.Add(handle.BillingOperationId!.Value));
            return Task.FromResult<UsageAccountingResult?>(null);
        }
        public Task ReleaseAsync(BillingReservationHandle handle, CancellationToken token) => Task.CompletedTask;
    }

    [Theory]
    [InlineData(TechnicalTimeframe.Daily)]
    [InlineData(TechnicalTimeframe.Weekly)]
    [InlineData(TechnicalTimeframe.Monthly)]
    public void Price_source_is_independent_of_adjustment(TechnicalTimeframe tf)
    {
        var date = new DateOnly(2026, 4, 18);
        var raw = new RawDailyBar(date, 200, 220, 190, 210, 212, 200, 1000);
        var bar = new AdjustedDailyBar(raw, 0.5m, 100, 110, 95, 105, 106, 0.5m, 2000,
            BarFactFlags.DerivedAdjustment, BarDefectFlags.None);
        var input = Input(1, [bar]);
        foreach (var basis in new[] { ChartPriceBasis.Raw, ChartPriceBasis.Adjusted })
        {
            var req = Request() with { Basis = basis, Timeframe = tf };
            var close = ChartBarsQuery.Page(Share, input, req, 10);
            var last = ChartBarsQuery.Page(Share, input, req with { PriceSource = PriceBasis.Last }, 10);
            Assert.Equal(basis == ChartPriceBasis.Raw ? 210d : 105d, close.Bars.Single().Close);
            Assert.Equal(basis == ChartPriceBasis.Raw ? 212d : 106d, last.Bars.Single().Close);
            Assert.NotEqual(close.Version, last.Version);
            Assert.False(last.Bars.Single().CloseFallback);
        }
    }

    [Fact]
    public void Missing_source_details_and_corrections_survive_grouping()
    {
        var bars = Days(new DateOnly(2026, 4, 18), 2);
        var request = Request() with { Timeframe = TechnicalTimeframe.Weekly, PriceSource = PriceBasis.Last };
        ChartBarsPage Page() => ChartBarsQuery.Page(Share, Input(1, bars), request, 10);
        bars[0] = bars[0] with { Last = null };
        var first = Page();
        Assert.Single(first.Bars.Single().FallbackDates!);
        Assert.False(first.Bars.Single().CloseFallback);
        bars[1] = bars[1] with { Last = 0 };
        var missing = Page();
        Assert.True(missing.LastUnavailable);
        Assert.True(missing.Bars.Single().CloseFallback);
        Assert.Equal((double)bars[1].Close, missing.Bars.Single().Close);
        bars[0] = bars[0] with { Last = 123 };
        Assert.NotEqual(missing.Version, Page().Version);
    }

    private static ChartBarsRequest Request(DateOnly? before = null, int? limit = null) =>
        new("فولاد", null, TechnicalTimeframe.Daily, ChartPriceBasis.Adjusted, before, limit);

    private static AdjustedDailyBar Bar(DateOnly date, decimal open, decimal high, decimal low, decimal close, long volume) =>
        new(new RawDailyBar(date, open, high, low, close, close, null, volume), 1m, open, high, low, close, close, 1m, volume,
            BarFactFlags.None, BarDefectFlags.None);

    /// <summary>Saturday–Wednesday trading days from <paramref name="start"/>.</summary>
    private static List<AdjustedDailyBar> Days(DateOnly start, int count)
    {
        var bars = new List<AdjustedDailyBar>();
        for (var date = start; bars.Count < count; date = date.AddDays(1))
        {
            if (date.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
                continue;
            var price = 100 + bars.Count;
            bars.Add(Bar(date, price, price + 2, price - 2, price + 1, 1000 + bars.Count));
        }

        return bars;
    }

    private static TechnicalInput Input(long insCode, IReadOnlyList<AdjustedDailyBar> bars) => new(insCode, bars, [], []);

    private static MarketQuoteObservation Quote(decimal price, DateOnly date) =>
        new(new SymbolCode("فولاد"), price, 1.5m, new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero),
            MarketQuoteSource.LiveQuote, null!, date);

    private static ChartBarsQuery Query(ITechnicalInstrumentLookup lookup, Store store, ChartSettings settings) =>
        new(lookup, Reader(store), new CountingCache(), settings);

    private static TechnicalInputReader Reader(Store store) => new(store, new NoLinks(), new TechnicalInputSettings());

    private sealed class Lookup(TechnicalInstrumentRef instrument) : ITechnicalInstrumentLookup
    {
        public Task<TechnicalInstrumentRef?> FindAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(symbol == instrument.Symbol ? instrument : null);

        public Task<TechnicalInstrumentRef?> FindByCodeAsync(long insCode, CancellationToken cancellationToken) =>
            Task.FromResult(insCode == instrument.InsCode ? instrument : null);
    }

    private sealed class CountingCache : IChartSeriesCache
    {
        private readonly Dictionary<long, TechnicalInput?> _items = [];
        public int Loads { get; private set; }

        public async Task<TechnicalInput?> GetOrLoadAsync(long insCode, Func<CancellationToken, Task<TechnicalInput?>> load, CancellationToken cancellationToken)
        {
            if (_items.TryGetValue(insCode, out var cached))
                return cached;
            Loads++;
            return _items[insCode] = await load(cancellationToken);
        }
    }

    private sealed class NoLinks : IInsCodeLinkStore
    {
        public Task<IReadOnlyList<InsCodeLink>> ListAsync(InsCodeLinkStatus? status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InsCodeLink>>([]);
        public Task<InsCodeLinkDetail?> GetAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<InsCodeLinkScanSave> SaveScanAsync(IReadOnlyList<InsCodeLinkProposal> proposals, DateTimeOffset scannedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveDecisionAsync(Guid id, InsCodeLinkDecision decision, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Only <see cref="IAdjustedBarStore.ReadCurrentAsync"/> is used by the reader.</summary>
    private sealed class Store(IReadOnlyList<AdjustedDailyBar> bars) : IAdjustedBarStore
    {
        public Task<IReadOnlyList<AdjustedDailyBarView>> ReadCurrentAsync(long insCode, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdjustedDailyBarView>>(bars.TakeLast(days).Select(bar => new AdjustedDailyBarView(
                bar.TradingDate, 1, bar.Open, bar.High, bar.Low, bar.Close, bar.Last, bar.Volume, bar.Factor, bar.Raw.Open,
                bar.Raw.High, bar.Raw.Low, bar.Raw.Close, bar.Raw.Last, bar.Raw.Volume, bar.Facts.ToString(), bar.Defects.ToString())).ToList());

        public Task<StoredBarGeneration?> GetCurrentAsync(long insCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AppendAsync(long insCode, int generation, DateOnly asOf, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> SaveGenerationAsync(long insCode, string dataVersion, DateOnly asOf, string? reason, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AdjustedBarStoreSummary> SummaryAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
