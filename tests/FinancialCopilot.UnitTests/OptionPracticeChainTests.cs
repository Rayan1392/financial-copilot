using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 174 broker-style-terminal: the shared two-sided chain, with fakes only.</summary>
public sealed class OptionPracticeChainTests
{
    private static readonly DateOnly Expiry = new(2026, 12, 9);
    private static readonly DateOnly Session = new(2026, 12, 1);
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 6, 0, 0, TimeSpan.Zero);

    // ── Builder ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Chain_puts_calls_and_puts_on_their_sides_by_strike_and_opens_at_the_nearest_strike()
    {
        var market = new FakeChainMarket
        {
            Market = Market(
                Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m),
                Contract("طمخا9001", PracticeOptionSide.Put, 1_400m),
                Contract("ضمخا9002", PracticeOptionSide.Call, 1_500m),
                Contract("طمخا9003", PracticeOptionSide.Put, 1_600m))
        };

        var chain = (await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default)).Chain!;

        Assert.Equal([1_400m, 1_500m, 1_600m], chain.Rows.Select(row => row.Strike));
        Assert.Equal(("ضمخا9001", "طمخا9001"), (chain.Rows[0].Call!.Symbol, chain.Rows[0].Put!.Symbol));
        Assert.Null(chain.Rows[1].Put);
        Assert.Null(chain.Rows[2].Call);
        Assert.Equal(1_500m, chain.AtTheMoneyStrike);
        Assert.Equal(4, chain.ContractCount);
        Assert.Equal(Now, chain.ComputedAt);
    }

    [Fact]
    public async Task Two_contracts_of_one_side_with_the_same_strike_give_two_lines_with_like_sizes_together()
    {
        var market = new FakeChainMarket
        {
            Market = Market(
                Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m, size: 1_000),
                Contract("ضمخا9101", PracticeOptionSide.Call, 1_400m, size: 1_150),
                Contract("طمخا9101", PracticeOptionSide.Put, 1_400m, size: 1_150))
        };

        var chain = (await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default)).Chain!;

        Assert.Equal(2, chain.Rows.Count);
        Assert.All(chain.Rows, row => Assert.Equal(1_400m, row.Strike));
        Assert.Equal(("ضمخا9101", "طمخا9101"), (chain.Rows[0].Call!.Symbol, chain.Rows[0].Put!.Symbol));
        Assert.Equal("ضمخا9001", chain.Rows[1].Call!.Symbol);
        Assert.Null(chain.Rows[1].Put);
    }

    [Fact]
    public void Changes_are_computed_inside_one_session_and_are_null_without_a_price()
    {
        var full = new PracticeSessionPrices(Session, 110m, 105m, 100m);
        Assert.Equal((10m, 5m), (full.LastChangePercent, full.ClosingChangePercent));
        Assert.Equal(-33.33m, new PracticeSessionPrices(Session, 2m, null, 3m).LastChangePercent);

        var noYesterday = new PracticeSessionPrices(Session, 110m, 105m, null);
        Assert.Equal((null, null), (noYesterday.LastChangePercent, noYesterday.ClosingChangePercent));
        var noLast = new PracticeSessionPrices(Session, null, 105m, 100m);
        Assert.Equal((null, 5m), (noLast.LastChangePercent, noLast.ClosingChangePercent));
    }

    [Fact]
    public async Task Underlying_change_is_given_only_when_its_session_row_is_of_the_quoted_date()
    {
        var market = new FakeChainMarket
        {
            Market = Market(Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m)) with
            {
                UnderlyingSession = new PracticeSessionPrices(Session, 1_480m, 1_470m, 1_400m)
            }
        };
        Assert.Equal(5.71m, (await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default)).Chain!.UnderlyingChangePercent);

        market.Market = market.Market with { UnderlyingSession = new PracticeSessionPrices(Session.AddDays(-1), 1_480m, 1_470m, 1_400m) };
        Assert.Null((await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default)).Chain!.UnderlyingChangePercent);
    }

    [Fact]
    public async Task Figures_are_matched_by_normalised_symbol_and_a_missing_figure_stays_null()
    {
        var market = new FakeChainMarket
        {
            // Stored with the Arabic Ye; the figures come keyed by the Persian form.
            Market = Market(Contract("ضمخاي9001", PracticeOptionSide.Call, 1_400m), Contract("طمخا9001", PracticeOptionSide.Put, 1_400m)),
            Figures = new Dictionary<string, PracticeContractFigures> { ["ضمخای9001"] = new(120m, 0.42m, 0.6m) }
        };

        var chain = (await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default)).Chain!;

        Assert.True(chain.FiguresAvailable);
        Assert.Equal((120m, 0.42m), (chain.Rows[0].Call!.Figures.TheoreticalValue, chain.Rows[0].Call!.Figures.ImpliedVolatility));
        Assert.Equal(PracticeContractFigures.None, chain.Rows[0].Put!.Figures);
    }

    [Fact]
    public async Task Failing_figures_leave_the_chain_without_them()
    {
        var market = new FakeChainMarket { Market = Market(Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m)), Figures = null };

        var outcome = await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), default);

        Assert.Equal(PracticeChainFailure.None, outcome.Failure);
        Assert.False(outcome.Chain!.FiguresAvailable);
        Assert.Equal(PracticeContractFigures.None, outcome.Chain.Rows[0].Call!.Figures);
    }

    [Fact]
    public async Task Slow_figures_are_left_out_after_their_limit()
    {
        var market = new FakeChainMarket { Market = Market(Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m)), FiguresHang = true };

        var started = DateTime.UtcNow;
        var outcome = await Builder(market, new OptionPracticeOptions { ChainFiguresSeconds = 1 })
            .BuildAsync(PracticeChainKey.Of("اخابر", null), default);

        Assert.False(outcome.Chain!.FiguresAvailable);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_cancelled_caller_is_not_mistaken_for_slow_figures()
    {
        var market = new FakeChainMarket { Market = Market(Contract("ضمخا9001", PracticeOptionSide.Call, 1_400m)), FiguresHang = true };
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", null), cancelled.Token));
    }

    [Fact]
    public async Task Unknown_underlying_and_unknown_expiry_are_told_apart()
    {
        var market = new FakeChainMarket { Market = null };
        Assert.Equal(PracticeChainFailure.UnknownUnderlying,
            (await Builder(market).BuildAsync(PracticeChainKey.Of("ناشناخته", null), default)).Failure);
        Assert.Equal(PracticeChainFailure.UnknownUnderlying,
            (await Builder(market).BuildAsync(PracticeChainKey.Of("  ", null), default)).Failure);
        Assert.Equal(1, market.Reads);

        market.Market = Market() with { Expiry = Expiry.AddDays(1) };
        Assert.Equal(PracticeChainFailure.UnknownExpiry,
            (await Builder(market).BuildAsync(PracticeChainKey.Of("اخابر", Expiry.AddDays(1)), default)).Failure);
    }

    [Fact]
    public void A_key_is_the_normalised_symbol_and_the_expiry()
    {
        Assert.Equal(PracticeChainKey.Of("اخابر", Expiry), PracticeChainKey.Of(" اخابر‌ ", Expiry));
        Assert.Equal(PracticeChainKey.Of("كرمان", null), PracticeChainKey.Of("کرمان", null));
        Assert.NotEqual(PracticeChainKey.Of("اخابر", Expiry), PracticeChainKey.Of("اخابر", null));
    }

    [Theory]
    [InlineData(15, 100, 10, 5, true)]
    [InlineData(0, 100, 10, 5, false)]
    [InlineData(15, 0, 10, 5, false)]
    [InlineData(15, 100, 61, 5, false)]
    [InlineData(15, 100, 10, 10, false)]
    [InlineData(15, 100, 10, 0, false)]
    public void Chain_settings_are_validated(int cacheSeconds, int entries, int waitSeconds, int figuresSeconds, bool valid) =>
        Assert.Equal(valid, new OptionPracticeOptions
        {
            ChainCacheSeconds = cacheSeconds, ChainCacheEntries = entries, ChainWaitSeconds = waitSeconds, ChainFiguresSeconds = figuresSeconds
        }.IsValid());

    // ── Shared cache ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Fifty_callers_of_one_chain_cause_one_computation()
    {
        var computer = new FakeComputer { Gate = new TaskCompletionSource() };
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions(), new Clock(Now));

        var callers = Enumerable.Range(0, 50).Select(index => cache.ExecuteAsync(index % 2 == 0 ? "اخابر" : "اخابر ", null, default)).ToArray();
        computer.Gate.SetResult();
        var outcomes = await Task.WhenAll(callers);

        Assert.Equal(1, computer.Calls);
        Assert.All(outcomes, outcome => Assert.Same(outcomes[0], outcome));
    }

    [Fact]
    public async Task A_caller_that_gives_up_fails_no_other_caller()
    {
        var computer = new FakeComputer { Gate = new TaskCompletionSource() };
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions(), new Clock(Now));
        using var first = new CancellationTokenSource();

        var leaving = cache.ExecuteAsync("اخابر", null, first.Token);
        var staying = cache.ExecuteAsync("اخابر", null, default);
        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => leaving);
        computer.Gate.SetResult();

        Assert.NotNull((await staying).Chain);
        Assert.Equal(1, computer.Calls);
        Assert.False(computer.LastToken.IsCancellationRequested);
    }

    [Fact]
    public async Task A_failed_computation_is_not_kept()
    {
        var computer = new FakeComputer { FailNext = true };
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions(), new Clock(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ExecuteAsync("اخابر", null, default));
        Assert.NotNull((await cache.ExecuteAsync("اخابر", null, default)).Chain);

        Assert.Equal(2, computer.Calls);
    }

    [Fact]
    public async Task A_chain_not_found_is_not_kept()
    {
        var computer = new FakeComputer { NotFound = true };
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions(), new Clock(Now));

        await cache.ExecuteAsync("ناشناخته", null, default);
        await cache.ExecuteAsync("ناشناخته", null, default);

        Assert.Equal((2, 0), (computer.Calls, cache.Count));
    }

    [Fact]
    public async Task A_kept_chain_is_computed_again_after_its_lifetime()
    {
        var clock = new Clock(Now);
        var computer = new FakeComputer();
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions(), clock);

        await cache.ExecuteAsync("اخابر", null, default);
        clock.Advance(TimeSpan.FromSeconds(14));
        await cache.ExecuteAsync("اخابر", null, default);
        Assert.Equal(1, computer.Calls);

        clock.Advance(TimeSpan.FromSeconds(1));
        await cache.ExecuteAsync("اخابر", null, default);
        Assert.Equal(2, computer.Calls);
    }

    [Fact]
    public async Task The_cache_keeps_at_most_its_entry_limit_and_drops_the_oldest()
    {
        var clock = new Clock(Now);
        var computer = new FakeComputer();
        var cache = new CachedPracticeChainUseCase(computer, new OptionPracticeOptions { ChainCacheEntries = 2 }, clock);

        foreach (var symbol in (string[])["اخابر", "فملی", "خودرو"])
        {
            await cache.ExecuteAsync(symbol, null, default);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(2, cache.Count);
        await cache.ExecuteAsync("فملی", null, default);
        Assert.Equal(3, computer.Calls);
        await cache.ExecuteAsync("اخابر", null, default);
        Assert.Equal(4, computer.Calls);
    }

    [Fact]
    public async Task A_caller_stops_waiting_after_the_wait_limit()
    {
        var computer = new FakeComputer { Gate = new TaskCompletionSource() };
        var cache = new CachedPracticeChainUseCase(
            computer, new OptionPracticeOptions { ChainWaitSeconds = 1 }, TimeProvider.System);

        await Assert.ThrowsAsync<TimeoutException>(() => cache.ExecuteAsync("اخابر", null, default));
        computer.Gate.SetResult();
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    private static PracticeChainBuilder Builder(FakeChainMarket market, OptionPracticeOptions? options = null) =>
        new(market, options ?? new OptionPracticeOptions(), new Clock(Now));

    private static PracticeChainContract Contract(string symbol, PracticeOptionSide side, decimal strike, int size = 1_000) =>
        new(Guid.NewGuid(), symbol, side, strike, size, new PracticeLevel(99m, 10, 101m, 12), new PracticeSessionPrices(Session, 100m, 98m, 95m), 40);

    private static PracticeChainMarket Market(params PracticeChainContract[] contracts) =>
        new("اخابر", 1_480m, Session, null, Expiry, [Expiry, Expiry.AddDays(28)], contracts, Now.AddMinutes(-2));

    private sealed class FakeChainMarket : IPracticeMarketReader
    {
        public PracticeChainMarket? Market { get; set; }
        public IReadOnlyDictionary<string, PracticeContractFigures>? Figures { get; set; } = new Dictionary<string, PracticeContractFigures>();
        public bool FiguresHang { get; init; }
        public int Reads { get; private set; }

        public Task<PracticeChainMarket?> GetChainAsync(string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Market);
        }

        public async Task<IReadOnlyDictionary<string, PracticeContractFigures>?> GetChainFiguresAsync(
            string underlyingSymbol, DateOnly expiry, CancellationToken cancellationToken)
        {
            if (FiguresHang) await Task.Delay(Timeout.Infinite, cancellationToken);
            return Figures;
        }

        public Task<PracticeUnderlyings> ListUnderlyingsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PracticeContractQuote?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PracticeContractFigures> GetFiguresAsync(string contractSymbol, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<decimal?> FindUnderlyingPriceAsync(Guid underlyingInstrumentId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<DateOnly>> ListEndOfDayDatesAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DateOnly?> FindNewestSnapshotDateAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PracticeDay> GetDayAsync(DateOnly date, IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, PracticeBook>> GetBooksAsync(
            IReadOnlyCollection<Guid> contractInstrumentIds, DateOnly date, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, PracticeLatestPrice>> ListLatestPricesAsync(
            IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeComputer : IPracticeChainComputer
    {
        private int _calls;
        public TaskCompletionSource? Gate { get; init; }
        public bool FailNext { get; set; }
        public bool NotFound { get; init; }
        public int Calls => Volatile.Read(ref _calls);
        public CancellationToken LastToken { get; private set; }

        public async Task<PracticeChainOutcome> ComputeAsync(PracticeChainKey key, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            LastToken = cancellationToken;
            if (Gate is not null) await Gate.Task;
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("test failure");
            }

            return NotFound
                ? new PracticeChainOutcome(null, PracticeChainFailure.UnknownUnderlying)
                : new PracticeChainOutcome(
                    new PracticeChain(key.Underlying, 1_480m, Session, null, Expiry, [Expiry], [], null, null, true, Now),
                    PracticeChainFailure.None);
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan amount) => _now += amount;
    }
}
