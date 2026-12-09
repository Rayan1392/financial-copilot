using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Domain.Financial.Options.Selection;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using FinancialCopilot.Infrastructure.FinancialData.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests.OptionSelection;

/// <summary>
/// Feature 196 group 6: the selection use case over a stored chain (stored data only, every contract of the side and
/// expiries, snapshot saved with owner ids), the snapshot payload round trip (C4 recalculation input) and retention.
/// </summary>
public sealed partial class OptionSelection196UseCaseTests
{
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 9, 5, 0, TimeSpan.Zero);
    private static readonly Guid UnderlyingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly DateOnly Near = TradingDate.AddDays(73); // Bahman (11)
    private static readonly DateOnly Far = TradingDate.AddDays(150); // Ordibehesht (2)

    [Fact]
    public async Task Selection_reads_every_contract_of_the_side_and_saves_an_owned_snapshot()
    {
        var store = new MemoryStore();
        var query = Query(OptionRight.Call, capital: 1_000_000_000m);
        var outcome = await UseCase(store).ExecuteAsync(query, CancellationToken.None);

        Assert.Equal(OptionSelectionFailure.None, outcome.Failure);
        var run = Assert.IsType<OptionSelectionRun>(outcome.Run);
        Assert.All(run.Result.Candidates, candidate => Assert.Equal(OptionRight.Call, candidate.Terms.Right));
        Assert.Equal(4, run.Data.Contracts.Count);
        Assert.Equal(4, run.Result.Candidates.Count);

        var saved = Assert.Single(store.Rows);
        Assert.Equal(run.SnapshotId, saved.Id);
        Assert.Equal(query.TenantId, saved.TenantId);
        Assert.Equal(query.ActorId, saved.ActorId);
        Assert.Equal(Now.AddDays(30), saved.ExpiresAt);
        var stored = Assert.Single(saved.Data.SettlementVersions);
        Assert.True(stored.OwnerConfirmed);
    }

    [Fact]
    public async Task Capital_alone_is_never_spent_as_an_allocation()
    {
        var outcome = await UseCase(new MemoryStore()).ExecuteAsync(Query(OptionRight.Call, capital: 1_000_000_000m), CancellationToken.None);

        var run = outcome.Run!;
        Assert.Null(run.Data.Request.Limits.Allocation);
        Assert.Equal(1_000_000_000m, run.Data.Request.Limits.Capital);
    }

    /// <summary>«سررسید بعدی» (owner 2026-12-09): every expiry stays; only the nearest is marked as the one asked.</summary>
    [Fact]
    public async Task Next_expiry_asked_keeps_every_expiry_and_marks_the_nearest()
    {
        var outcome = await UseCase(new MemoryStore()).ExecuteAsync(Query(OptionRight.Call), CancellationToken.None);
        var query = Query(OptionRight.Call) with { NextExpiryAsked = true };
        var analysis = OptionSelectionPayloadMapper.Map(outcome.Run!, query, outcome.Run!.SnapshotExpiresAt, 3);

        Assert.True(analysis.Expiries.Count > 1);
        var asked = Assert.Single(analysis.Expiries, expiry => expiry.Asked);
        Assert.Equal(analysis.Expiries.Min(expiry => expiry.Expiry), asked.Expiry);
        Assert.Contains(OptionSelectionTextComposer.AskedExpiry, OptionSelectionTextComposer.Compose(analysis));
        Assert.DoesNotContain(OptionSelectionPayloadMapper.Map(outcome.Run!, Query(OptionRight.Call), outcome.Run!.SnapshotExpiresAt, 3).Expiries,
            expiry => expiry.Asked);
    }

    [Fact]
    public async Task Expiry_months_filter_the_contracts()
    {
        var outcome = await UseCase(new MemoryStore()).ExecuteAsync(Query(OptionRight.Call, months: [11]), CancellationToken.None);

        Assert.All(outcome.Run!.Data.Contracts, contract => Assert.Equal(Near, contract.Terms.ExpiryDate));
        Assert.Equal(2, outcome.Run.Data.Contracts.Count);
    }

    [Fact]
    public async Task A_month_with_no_listed_expiry_is_reported_with_the_listed_ones()
    {
        var store = new MemoryStore();
        var outcome = await UseCase(store).ExecuteAsync(Query(OptionRight.Call, months: [9]), CancellationToken.None);

        Assert.Equal(OptionSelectionFailure.NoExpiryInHorizon, outcome.Failure);
        Assert.Equal([Near, Far], outcome.ListedExpiries);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task No_contract_of_the_side_is_a_clear_failure_and_nothing_is_stored()
    {
        var store = new MemoryStore();
        var outcome = await UseCase(store, Snapshot(calls: true, puts: false)).ExecuteAsync(Query(OptionRight.Put), CancellationToken.None);

        Assert.Equal(OptionSelectionFailure.NoOptionContracts, outcome.Failure);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task A_non_positive_money_limit_is_invalid_input()
    {
        var store = new MemoryStore();
        var outcome = await UseCase(store).ExecuteAsync(Query(OptionRight.Call, capital: -5m), CancellationToken.None);

        Assert.Equal(OptionSelectionFailure.InvalidInput, outcome.Failure);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task Acquisition_without_confirmed_settlement_terms_is_never_executable()
    {
        var query = Query(OptionRight.Call, allocation: 500_000_000m) with { Goal = SelectionGoal.AcquireUnderlying, GoalStated = true };
        var outcome = await UseCase(new MemoryStore(), options: NoConfirmedTerms).ExecuteAsync(query, CancellationToken.None);

        var run = outcome.Run!;
        Assert.False(run.Result.AcquisitionExecutable);
        Assert.False(run.Result.Acquisition?.IsVerified ?? false);
    }

    [Fact]
    public async Task The_stored_payload_round_trips_and_reruns_to_the_same_result()
    {
        var outcome = await UseCase(new MemoryStore()).ExecuteAsync(Query(OptionRight.Call, allocation: 300_000_000m), CancellationToken.None);
        var data = outcome.Run!.Data;

        var restored = EfCoreOptionSelectionSnapshotStore.Decompress(EfCoreOptionSelectionSnapshotStore.Compress(data));

        Assert.Equal(Json(data), Json(restored));
        var rerun = ContractSelector.Select(restored.Market, restored.Contracts, restored.Request,
            SettlementTerms.None, new OptionSelectionOptions().ToPolicy());
        Assert.Equal(Json(outcome.Run.Result), Json(rerun));
    }

    [Fact]
    public async Task Retention_deletes_only_expired_snapshots()
    {
        var store = new MemoryStore();
        var owner = Guid.NewGuid();
        var data = (await UseCase(store).ExecuteAsync(Query(OptionRight.Call), CancellationToken.None)).Run!.Data;
        store.Rows.Clear();
        store.Rows.Add(new OptionSelectionSnapshot(Guid.NewGuid(), owner, owner, Now.AddDays(-31), Now.AddDays(-1), data));
        store.Rows.Add(new OptionSelectionSnapshot(Guid.NewGuid(), owner, owner, Now, Now.AddDays(30), data));
        var services = new ServiceCollection().AddSingleton<IOptionSelectionSnapshotStore>(store).BuildServiceProvider();

        var deleted = await new OptionSelectionSnapshotRetentionService(
                services.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now),
                NullLogger<OptionSelectionSnapshotRetentionService>.Instance)
            .RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, deleted);
        Assert.Single(store.Rows);
    }

    [Fact]
    public async Task A_snapshot_is_found_only_by_its_owner()
    {
        var store = new MemoryStore();
        var query = Query(OptionRight.Call);
        var id = (await UseCase(store).ExecuteAsync(query, CancellationToken.None)).Run!.SnapshotId;

        Assert.NotNull(await store.FindAsync(id, query.TenantId, query.ActorId, CancellationToken.None));
        Assert.Null(await store.FindAsync(id, query.TenantId, Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await store.FindAsync(id, Guid.NewGuid(), query.ActorId, CancellationToken.None));
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);

    private static OptionSelectionQuery Query(
        OptionRight right, decimal? capital = null, decimal? allocation = null, IReadOnlyList<int>? months = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "اخابر", right, months ?? [], SelectionGoal.TradeProfit, false,
            capital, allocation, null, null, null, null, null);

    /// <summary>Settlement terms removed: the behavior before (or without) the owner's confirmation.</summary>
    private static OptionSelectionOptions NoConfirmedTerms => new() { SettlementTerms = [] };

    private static OptionSelectionUseCase UseCase(MemoryStore store, OptionMarketSnapshot? snapshot = null, OptionSelectionOptions? options = null) =>
        new(new FakeReader(snapshot ?? Snapshot()), Calculator(), options ?? new OptionSelectionOptions(), store, new FixedTime(Now));

    private static OptionAnalyticsCalculator Calculator(decimal price = 10_000m)
    {
        var states = new FixedStates(new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.Allowed, new DailyPriceBand(price * 0.95m, price * 1.05m))
        });
        return new OptionAnalyticsCalculator(
            new FixedSeries(Closes(91, price)), states, new OptionAnswersOptions(), new FixedRate(new DateOnly(2026, 11, 1), 0.415m));
    }

    private static OptionMarketSnapshot Snapshot(bool calls = true, bool puts = true)
    {
        var contracts = new List<OptionMarketContract>();
        if (calls)
        {
            contracts.Add(Contract("ضخابر1001", OptionSide.Call, 9_000m, Near, (1_400m, 40), (1_450m, 60)));
            contracts.Add(Contract("ضخابر1002", OptionSide.Call, 11_000m, Near, (500m, 50)));
            contracts.Add(Contract("ضخابر2001", OptionSide.Call, 10_000m, Far, (1_100m, 30)));
            contracts.Add(Contract("ضخابر2002", OptionSide.Call, 12_000m, Far, (450m, 80)));
        }

        if (puts)
            contracts.Add(Contract("طخابر1001", OptionSide.Put, 10_000m, Near, (700m, 50)));

        return new OptionMarketSnapshot("اخابر", "IRO1MKBT0001", new OptionUnderlyingQuote(10_000m, TradingDate, ObservedAt),
            [Near, Far], contracts, ObservedAt, ObservedAt, UnderlyingId);
    }

    private static OptionMarketContract Contract(string symbol, OptionSide side, decimal strike, DateOnly expiry, params (decimal Price, long Volume)[] asks)
    {
        var levels = asks.Select((ask, index) =>
        {
            Assert.True(OptionOrderBookLevel.TryCreate(index + 1, ask.Price - 20m, 10, 1, ask.Price, ask.Volume, 1, out var level));
            return level!;
        }).ToList();
        return new OptionMarketContract(symbol, side, strike, expiry, 1_000, 500, asks[0].Price, levels, TradingDate);
    }

    private static decimal[] Closes(int count, decimal price) =>
        Enumerable.Range(0, count).Select(index => Math.Round(price * (decimal)Math.Exp(0.02 * Math.Sin(index * 1.7)), 2)).ToArray();

    private sealed class MemoryStore : IOptionSelectionSnapshotStore
    {
        public List<OptionSelectionSnapshot> Rows { get; } = [];

        public Task SaveAsync(OptionSelectionSnapshot snapshot, CancellationToken cancellationToken)
        {
            Rows.Add(snapshot);
            return Task.CompletedTask;
        }

        public Task<OptionSelectionSnapshot?> FindAsync(Guid snapshotId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.SingleOrDefault(row => row.Id == snapshotId && row.TenantId == tenantId && row.ActorId == actorId));

        public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.RemoveAll(row => row.ExpiresAt < now));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader(OptionMarketSnapshot? snapshot) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult(snapshot);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(snapshot is null ? [] : [snapshot.UnderlyingSymbol]);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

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

    private sealed class FixedStates(IReadOnlyDictionary<Guid, InstrumentStateOnDate> states) : IInstrumentTradingStateReader
    {
        public Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, InstrumentStateOnDate>>(
                states.Where(pair => instrumentIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

        public Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
            Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<DateOnly, DailyPriceBand>>(new Dictionary<DateOnly, DailyPriceBand>());
    }

    private sealed class FixedRate(DateOnly effectiveFrom, decimal rate) : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(RiskFreeRate.FromStored(rate, effectiveFrom, "test", null));
    }
}
