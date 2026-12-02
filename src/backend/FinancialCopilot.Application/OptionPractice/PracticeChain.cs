using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.Application.OptionPractice;

// Change 174 broker-style-terminal: the two-sided option chain of the practice page, read-only, on stored data.

/// <summary>
/// Last, closing and yesterday's price of one stored session row of an instrument. Changes are computed inside this one
/// row, so both prices of a change belong to the same session; a missing price is null and never zero.
/// </summary>
public sealed record PracticeSessionPrices(DateOnly Date, decimal? Last, decimal? Closing, decimal? Yesterday)
{
    /// <summary>(last − yesterday) ÷ yesterday, in percent; null without either price.</summary>
    public decimal? LastChangePercent => ChangePercent(Last, Yesterday);

    /// <summary>(closing − yesterday) ÷ yesterday, in percent; null without either price.</summary>
    public decimal? ClosingChangePercent => ChangePercent(Closing, Yesterday);

    internal static decimal? ChangePercent(decimal? price, decimal? yesterday) =>
        price is > 0 && yesterday is > 0 ? Math.Round((price.Value - yesterday.Value) / yesterday.Value * 100m, 2) : null;
}

/// <summary>One listed contract of a chain, as stored.</summary>
/// <param name="Session">The stored session row of the contract's latest quote; null without one.</param>
/// <param name="OpenInterest">Null when none is stored; zero only when the stored figure is zero.</param>
public sealed record PracticeChainContract(
    Guid InstrumentId,
    string Symbol,
    PracticeOptionSide Side,
    decimal Strike,
    int Size,
    PracticeLevel Level,
    PracticeSessionPrices? Session,
    long? OpenInterest)
{
    /// <summary>Figures of Feature 170; <see cref="PracticeContractFigures.None"/> when they are left out.</summary>
    public PracticeContractFigures Figures { get; init; } = PracticeContractFigures.None;
}

/// <summary>Stored market data of one underlying and expiry, before the model figures are added.</summary>
/// <param name="Expiry">The expiry asked for, or the nearest listed one.</param>
/// <param name="Expiries">Every listed unexpired expiry, nearest first.</param>
/// <param name="Contracts">Contracts of <paramref name="Expiry"/>; empty when it is not listed.</param>
/// <param name="UnderlyingSession">The underlying's stored session row of its latest quote.</param>
public sealed record PracticeChainMarket(
    string UnderlyingSymbol,
    decimal? UnderlyingPrice,
    DateOnly? UnderlyingTradingDate,
    PracticeSessionPrices? UnderlyingSession,
    DateOnly Expiry,
    IReadOnlyList<DateOnly> Expiries,
    IReadOnlyList<PracticeChainContract> Contracts,
    DateTimeOffset? OrderBookObservedAt);

/// <summary>One line of the chain: a strike with the call on one side and the put on the other.</summary>
/// <remarks>Two contracts of one side with the same strike (after an adjustment) give two lines of that strike.</remarks>
public sealed record PracticeChainRow(decimal Strike, PracticeChainContract? Call, PracticeChainContract? Put);

/// <param name="UnderlyingChangePercent">
/// From the underlying's stored session row, only when that row is of <paramref name="UnderlyingTradingDate"/>.
/// </param>
/// <param name="AtTheMoneyStrike">The listed strike nearest the underlying's price; null without a price.</param>
/// <param name="FiguresAvailable">
/// False when the model figures failed or were too slow; they are then left out and the chain is still returned. Their
/// basis is the underlying's price of <paramref name="UnderlyingTradingDate"/>.
/// </param>
/// <param name="ComputedAt">When this chain was read; it is shared by every user for a few seconds.</param>
public sealed record PracticeChain(
    string UnderlyingSymbol,
    decimal? UnderlyingPrice,
    DateOnly? UnderlyingTradingDate,
    decimal? UnderlyingChangePercent,
    DateOnly Expiry,
    IReadOnlyList<DateOnly> Expiries,
    IReadOnlyList<PracticeChainRow> Rows,
    decimal? AtTheMoneyStrike,
    DateTimeOffset? OrderBookObservedAt,
    bool FiguresAvailable,
    DateTimeOffset ComputedAt)
{
    public int ContractCount => Rows.Sum(row => (row.Call is null ? 0 : 1) + (row.Put is null ? 0 : 1));
}

public enum PracticeChainFailure
{
    None,

    /// <summary>The symbol is unknown or has no unexpired listed option.</summary>
    UnknownUnderlying,

    /// <summary>The expiry asked for is not listed for the underlying.</summary>
    UnknownExpiry
}

public sealed record PracticeChainOutcome(PracticeChain? Chain, PracticeChainFailure Failure);

/// <summary>Underlyings with an unexpired listed option.</summary>
/// <param name="Suggested">
/// The one with the largest option trade value in the newest end-of-day snapshot (OQ-270); null without one. The page
/// prefers the device's last choice and an open position's underlying, which it already knows.
/// </param>
/// <param name="Names">
/// Change 174 underlying-search-plain-balance-words: the company's name of each listed symbol, by symbol; a symbol without
/// a stored name is left out.
/// </param>
public sealed record PracticeUnderlyings(
    IReadOnlyList<string> Symbols, string? Suggested, IReadOnlyDictionary<string, string> Names);

/// <summary>What one cached chain is: an underlying and an expiry, after Persian normalisation.</summary>
/// <param name="Expiry">Null: the nearest listed expiry.</param>
public readonly record struct PracticeChainKey(string Underlying, DateOnly? Expiry)
{
    public static PracticeChainKey Of(string underlying, DateOnly? expiry) =>
        new(PersianSymbolNormalizer.Normalize(underlying), expiry);
}

public interface IGetPracticeUnderlyingsUseCase
{
    Task<PracticeUnderlyings> ExecuteAsync(CancellationToken cancellationToken);
}

/// <summary>The chain of one underlying and expiry; the same for every user.</summary>
public interface IGetPracticeChainUseCase
{
    /// <exception cref="TimeoutException">The shared computation did not answer within the configured wait.</exception>
    Task<PracticeChainOutcome> ExecuteAsync(string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken);
}

/// <summary>
/// Computes one chain in a unit of work of its own: the computation is shared by every caller of its key, so it must not
/// live in, or end with, the request that happened to start it.
/// </summary>
public interface IPracticeChainComputer
{
    Task<PracticeChainOutcome> ComputeAsync(PracticeChainKey key, CancellationToken cancellationToken);
}

public sealed class GetPracticeUnderlyingsUseCase(IPracticeMarketReader market) : IGetPracticeUnderlyingsUseCase
{
    public Task<PracticeUnderlyings> ExecuteAsync(CancellationToken cancellationToken) =>
        market.ListUnderlyingsAsync(cancellationToken);
}

/// <summary>Builds one chain from the stored market and the model figures, which may be left out but never stop it.</summary>
public sealed class PracticeChainBuilder(IPracticeMarketReader market, OptionPracticeOptions options, TimeProvider timeProvider)
{
    public async Task<PracticeChainOutcome> BuildAsync(PracticeChainKey key, CancellationToken cancellationToken)
    {
        if (key.Underlying.Length == 0) return new PracticeChainOutcome(null, PracticeChainFailure.UnknownUnderlying);
        if (await market.GetChainAsync(key.Underlying, key.Expiry, cancellationToken) is not { } stored)
            return new PracticeChainOutcome(null, PracticeChainFailure.UnknownUnderlying);
        if (!stored.Expiries.Contains(stored.Expiry) || stored.Contracts.Count == 0)
            return new PracticeChainOutcome(null, PracticeChainFailure.UnknownExpiry);

        var figures = await FiguresAsync(stored, cancellationToken);
        var contracts = figures is null
            ? stored.Contracts
            : stored.Contracts
                .Select(contract => figures.TryGetValue(PersianSymbolNormalizer.Normalize(contract.Symbol), out var found)
                    ? contract with { Figures = found }
                    : contract)
                .ToArray();
        var rows = Rows(contracts);
        return new PracticeChainOutcome(
            new PracticeChain(
                stored.UnderlyingSymbol,
                stored.UnderlyingPrice,
                stored.UnderlyingTradingDate,
                stored.UnderlyingSession is { } session && session.Date == stored.UnderlyingTradingDate
                    ? session.LastChangePercent
                    : null,
                stored.Expiry,
                stored.Expiries,
                rows,
                NearestStrike(rows, stored.UnderlyingPrice),
                stored.OrderBookObservedAt,
                figures is not null,
                timeProvider.GetUtcNow()),
            PracticeChainFailure.None);
    }

    /// <summary>Strikes ascending; within a strike, contracts of one size side by side, then by symbol.</summary>
    internal static IReadOnlyList<PracticeChainRow> Rows(IEnumerable<PracticeChainContract> contracts) =>
        contracts
            .GroupBy(contract => contract.Strike)
            .OrderBy(group => group.Key)
            .SelectMany(group =>
            {
                var calls = Side(group, PracticeOptionSide.Call);
                var puts = Side(group, PracticeOptionSide.Put);
                return Enumerable.Range(0, Math.Max(calls.Length, puts.Length))
                    .Select(index => new PracticeChainRow(group.Key, calls.ElementAtOrDefault(index), puts.ElementAtOrDefault(index)));
            })
            .ToArray();

    internal static decimal? NearestStrike(IReadOnlyList<PracticeChainRow> rows, decimal? price) =>
        price is > 0 && rows.Count > 0 ? rows.MinBy(row => Math.Abs(row.Strike - price.Value))!.Strike : null;

    private static PracticeChainContract[] Side(IEnumerable<PracticeChainContract> contracts, PracticeOptionSide side) =>
        contracts.Where(contract => contract.Side == side)
            .OrderByDescending(contract => contract.Size)
            .ThenBy(contract => contract.Symbol, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Null when the figures failed or took longer than allowed; the reader logs a failure.</summary>
    private async Task<IReadOnlyDictionary<string, PracticeContractFigures>?> FiguresAsync(
        PracticeChainMarket stored, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(options.ChainFiguresSeconds));
        try
        {
            return await market.GetChainFiguresAsync(stored.UnderlyingSymbol, stored.Expiry, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}

/// <summary>
/// The chain shared by every user: one computation per key at a time, kept for a few seconds, a bounded number of keys
/// (design D5). Callers of a key being computed wait for that computation; a caller that gives up fails no other caller,
/// and a failed, cancelled or empty computation is not kept.
/// </summary>
public sealed class CachedPracticeChainUseCase(
    IPracticeChainComputer computer, OptionPracticeOptions options, TimeProvider timeProvider) : IGetPracticeChainUseCase
{
    private readonly Lock _gate = new();
    private readonly Dictionary<PracticeChainKey, Entry> _entries = [];
    private int _computations;

    /// <summary>Computations started since the process started; for tests and diagnostics.</summary>
    public int Computations => Volatile.Read(ref _computations);

    public int Count
    {
        get
        {
            lock (_gate) return _entries.Count;
        }
    }

    public async Task<PracticeChainOutcome> ExecuteAsync(
        string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken)
    {
        var key = PracticeChainKey.Of(underlyingSymbol, expiry);
        if (key.Underlying.Length == 0) return new PracticeChainOutcome(null, PracticeChainFailure.UnknownUnderlying);

        Task<PracticeChainOutcome> computation;
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            if (_entries.TryGetValue(key, out var entry) && !IsExpired(entry, now))
                computation = entry.Computation;
            else
            {
                if (entry is not null) _entries.Remove(key);
                computation = Start(key, Room(now));
            }
        }

        return await computation.WaitAsync(TimeSpan.FromSeconds(options.ChainWaitSeconds), timeProvider, cancellationToken);
    }

    /// <summary>Starts the computation; it is shared only when there is room to keep it.</summary>
    private Task<PracticeChainOutcome> Start(PracticeChainKey key, bool keep)
    {
        Interlocked.Increment(ref _computations);
        var entry = new Entry();
        // Run outside the caller: its cancellation and its request scope belong to it alone.
        entry.Computation = Task.Run(() => ComputeAsync(key, entry, keep));
        if (keep) _entries[key] = entry;
        return entry.Computation;
    }

    private async Task<PracticeChainOutcome> ComputeAsync(PracticeChainKey key, Entry entry, bool keep)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(options.ChainWaitSeconds), timeProvider);
        try
        {
            var outcome = await computer.ComputeAsync(key, limit.Token);
            if (keep)
                lock (_gate)
                {
                    if (outcome.Chain is null) Forget(key, entry);
                    else entry.StoredAt = timeProvider.GetUtcNow();
                }

            return outcome;
        }
        catch (Exception exception)
        {
            if (keep)
                lock (_gate) Forget(key, entry);
            if (exception is OperationCanceledException && limit.IsCancellationRequested)
                throw new TimeoutException("The option practice chain took longer than allowed.", exception);
            throw;
        }
    }

    private void Forget(PracticeChainKey key, Entry entry)
    {
        if (_entries.TryGetValue(key, out var current) && ReferenceEquals(current, entry)) _entries.Remove(key);
    }

    /// <summary>Removes expired entries, then the oldest kept one. False when every entry is still being computed.</summary>
    private bool Room(DateTimeOffset now)
    {
        if (_entries.Count < options.ChainCacheEntries) return true;
        foreach (var expired in _entries.Where(item => IsExpired(item.Value, now)).Select(item => item.Key).ToArray())
            _entries.Remove(expired);
        while (_entries.Count >= options.ChainCacheEntries)
        {
            var oldest = _entries.Where(item => item.Value.StoredAt is not null)
                .OrderBy(item => item.Value.StoredAt)
                .Select(item => (PracticeChainKey?)item.Key)
                .FirstOrDefault();
            if (oldest is null) return false;
            _entries.Remove(oldest.Value);
        }

        return true;
    }

    private bool IsExpired(Entry entry, DateTimeOffset now) =>
        entry.StoredAt is { } stored && now - stored >= TimeSpan.FromSeconds(options.ChainCacheSeconds);

    private sealed class Entry
    {
        public Task<PracticeChainOutcome> Computation { get; set; } = null!;

        /// <summary>Null while it is being computed.</summary>
        public DateTimeOffset? StoredAt { get; set; }
    }
}
