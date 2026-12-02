using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.Application.OptionPractice;

/// <summary>Settings of the option practice (Feature 174). Every switch is off by default.</summary>
public sealed class OptionPracticeOptions
{
    public const string SectionName = "OptionPractice";

    /// <summary>The page and its API.</summary>
    public bool Enabled { get; init; }

    /// <summary>The run after the daily option snapshot, in the worker.</summary>
    public bool EndOfDayEnabled { get; init; }

    /// <summary>The check after an order-book sync, in the worker.</summary>
    public bool SessionFillEnabled { get; init; }

    /// <summary>Without the end-of-day run nothing would value, expire or close what the session check opens.</summary>
    public bool ChecksSession => EndOfDayEnabled && SessionFillEnabled;

    /// <summary>Virtual rial of a new account (OQ-247).</summary>
    public decimal StartingBalance { get; init; } = 1_000_000_000m;

    // Change 174 broker-style-terminal: the shared option chain of the page.

    /// <summary>How long one computed chain is shared by every user.</summary>
    public int ChainCacheSeconds { get; init; } = 15;

    /// <summary>Chains kept at once (one per underlying and expiry).</summary>
    public int ChainCacheEntries { get; init; } = 100;

    /// <summary>The longest a caller waits for a chain, and the longest one computation may run.</summary>
    public int ChainWaitSeconds { get; init; } = 10;

    /// <summary>The model figures are left out of a chain when they take longer than this.</summary>
    public int ChainFiguresSeconds { get; init; } = 5;

    public bool IsValid() =>
        StartingBalance is >= 1_000_000m and <= 100_000_000_000m && StartingBalance == decimal.Truncate(StartingBalance) &&
        ChainCacheSeconds is >= 1 and <= 300 &&
        ChainCacheEntries is >= 1 and <= 1_000 &&
        ChainWaitSeconds is >= 1 and <= 60 &&
        ChainFiguresSeconds >= 1 && ChainFiguresSeconds < ChainWaitSeconds;
}

/// <summary>Tehran wall-clock time of an instant. Iran has had no daylight saving time since 2022.</summary>
public static class PracticeClock
{
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static PracticeMoment MomentOf(DateTimeOffset instant)
    {
        var local = instant.ToOffset(TehranOffset).DateTime;
        return new PracticeMoment(instant, DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
    }

    public static PracticeMoment Now(this TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return MomentOf(timeProvider.GetUtcNow());
    }
}

// ── Ports ────────────────────────────────────────────────────────────────────

/// <summary>Another write changed the account first; the caller loads it again.</summary>
public sealed class PracticeConcurrencyException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Position in a history list: the last item seen. Lists are newest first.</summary>
public readonly record struct PracticeCursor(DateTimeOffset At, Guid Id);

/// <summary>An event with the contract its position has now.</summary>
public sealed record PracticeEventItem(PracticePositionEvent Event, PracticeContract Contract);

/// <summary>The practice accounts; one account is one aggregate and one transaction.</summary>
public interface IPracticeAccountRepository
{
    /// <summary>The account of an actor with its pending orders and open positions.</summary>
    Task<PracticeAccount?> FindAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    Task<PracticeAccount?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <exception cref="PracticeConcurrencyException">
    /// The actor already has an account, it changed meanwhile, or it was erased.
    /// </exception>
    Task SaveAsync(PracticeAccount account, CancellationToken cancellationToken);

    /// <summary>Removes every row of the actor's account. False when there is none.</summary>
    Task<bool> EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// <summary>The order placed with this key, whatever became of it.</summary>
    Task<PracticeOrder?> FindOrderAsync(Guid accountId, string idempotencyKey, CancellationToken cancellationToken);

    Task<PracticeOrder?> FindOrderAsync(Guid accountId, Guid orderId, CancellationToken cancellationToken);

    // History, newest first; every list is limited to the account.

    Task<IReadOnlyList<PracticeOrder>> ListDecidedOrdersAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken);

    /// <summary>Filled orders only, in the order and with the cursor of <see cref="ListDecidedOrdersAsync"/>.</summary>
    Task<IReadOnlyList<PracticeOrder>> ListFilledOrdersAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<PracticeEventItem>> ListEventsAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken);

    /// <param name="before">The ledger sequence of the last item seen.</param>
    Task<IReadOnlyList<PracticeLedgerEntry>> ListLedgerAsync(
        Guid accountId, int? before, int take, CancellationToken cancellationToken);

    /// <param name="before">The date of the last item seen.</param>
    Task<IReadOnlyList<PracticeDailyRecord>> ListDailyRecordsAsync(
        Guid accountId, DateOnly? before, int take, CancellationToken cancellationToken);

    // Runs.

    /// <summary>
    /// Accounts with a pending order or an open position that have not processed <paramref name="date"/>, by identity
    /// after <paramref name="after"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListToProcessAsync(DateOnly date, Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>Contracts with a pending order that a sync started at <paramref name="syncStart"/> may judge.</summary>
    Task<IReadOnlyList<Guid>> ListContractsToCheckAsync(PracticeMoment syncStart, CancellationToken cancellationToken);

    /// <summary>The accounts of such orders of these contracts, oldest order first, at most <paramref name="take"/> orders.</summary>
    Task<IReadOnlyList<Guid>> ListAccountsToCheckAsync(
        PracticeMoment syncStart, IReadOnlyCollection<Guid> contractInstrumentIds, int take, CancellationToken cancellationToken);

    /// <summary>Contracts of every pending order and open position.</summary>
    Task<IReadOnlyList<Guid>> ListContractsInUseAsync(CancellationToken cancellationToken);
}

/// <summary>A listed contract as the order form shows it.</summary>
public sealed record PracticeContractQuote(
    PracticeContract Contract,
    PracticeLevel Level,
    DateTimeOffset? OrderBookObservedAt,
    decimal? UnderlyingPrice,
    DateOnly? UnderlyingTradingDate);

/// <summary>Figures of Feature 170 for one contract; a missing figure is null and never zero.</summary>
public sealed record PracticeContractFigures(decimal? TheoreticalValue, decimal? ImpliedVolatility, decimal? Delta)
{
    public static readonly PracticeContractFigures None = new(null, null, null);
}

/// <summary>
/// Change 174 broker-style-terminal (OQ-267): the newest stored trade price of a contract and its session. Shown beside the
/// end-of-day value as an estimate; it never enters a balance, a total or a record.
/// </summary>
public sealed record PracticeLatestPrice(decimal Price, DateOnly TradingDate);

/// <summary>Stored market data in the terms of the practice. Never calls a provider.</summary>
public interface IPracticeMarketReader
{
    /// <summary>The unexpired listed contract of this symbol; null when there is none.</summary>
    Task<PracticeContractQuote?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken);

    /// <summary>Figures shown beside an order. A failure to compute them leaves them out; it never stops the order form.</summary>
    Task<PracticeContractFigures> GetFiguresAsync(string contractSymbol, CancellationToken cancellationToken);

    /// <summary>Latest stored price of an underlying; null without one.</summary>
    Task<decimal?> FindUnderlyingPriceAsync(Guid underlyingInstrumentId, CancellationToken cancellationToken);

    /// <summary>
    /// Dates from <paramref name="from"/> to <paramref name="through"/> with end-of-day rows computed after their close,
    /// oldest first. A snapshot run by hand during the session does not make its date ready.
    /// </summary>
    Task<IReadOnlyList<DateOnly>> ListEndOfDayDatesAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken);

    /// <summary>Newest trading date of the stored snapshots, ready or not.</summary>
    Task<DateOnly?> FindNewestSnapshotDateAsync(CancellationToken cancellationToken);

    /// <summary>The date's rows of these contracts, and the prices of their underlyings.</summary>
    Task<PracticeDay> GetDayAsync(
        DateOnly date, IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken);

    /// <summary>The stored books of these contracts; one without a stored level 1 is absent.</summary>
    Task<IReadOnlyDictionary<Guid, PracticeBook>> GetBooksAsync(
        IReadOnlyCollection<Guid> contractInstrumentIds, DateOnly date, CancellationToken cancellationToken);

    // Change 174 broker-style-terminal.

    /// <summary>Underlyings with an unexpired listed option, and the one with the largest option trade value.</summary>
    Task<PracticeUnderlyings> ListUnderlyingsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Contracts of one expiry (the nearest when <paramref name="expiry"/> is null) with their stored books and session
    /// prices; null when the underlying is unknown or has no unexpired listed option.
    /// </summary>
    Task<PracticeChainMarket?> GetChainAsync(string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken);

    /// <summary>
    /// The figures of the quote (Feature 170) for every contract of the expiry, by normalised symbol; null when they could
    /// not be computed. Cancellation is passed on.
    /// </summary>
    Task<IReadOnlyDictionary<string, PracticeContractFigures>?> GetChainFiguresAsync(
        string underlyingSymbol, DateOnly expiry, CancellationToken cancellationToken);

    /// <summary>
    /// The newest stored trade price of each of these contracts, in one query; a contract without a positive price is absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PracticeLatestPrice>> ListLatestPricesAsync(
        IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken);
}

public enum PracticeRunKind
{
    EndOfDay,
    Session
}

/// <summary>Counts of one run; never anything about a single account.</summary>
/// <param name="Date">The newest date processed, or the session's date.</param>
public sealed record PracticeRun(
    PracticeRunKind Kind,
    DateOnly? Date,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    int AccountsProcessed,
    int AccountsSkipped,
    int AccountsFailed,
    int OrdersFilled,
    int OrdersUnfilled,
    int Expiries,
    bool TimedOut);

/// <param name="Accounts">Started accounts; with <paramref name="AccountsInUse"/> having a pending order or an open position.</param>
public sealed record PracticeCounts(int Accounts, int AccountsInUse, int PendingOrders, int OpenPositions, int FilledOrders, int UnfilledOrders);

/// <summary>What the runs did, and the bounded cleanup of old rows.</summary>
public interface IPracticeRunLog
{
    Task AddAsync(PracticeRun run, CancellationToken cancellationToken);

    Task<IReadOnlyList<PracticeRun>> ListAsync(int take, CancellationToken cancellationToken);

    /// <summary>The newest date of a completed end-of-day run.</summary>
    Task<DateOnly?> FindNewestProcessedDateAsync(CancellationToken cancellationToken);

    Task<PracticeCounts> CountAsync(CancellationToken cancellationToken);

    /// <summary>Deletes rows past their retention, at most <paramref name="maximumRows"/> per table.</summary>
    Task<int> CleanUpAsync(DateOnly today, int maximumRows, CancellationToken cancellationToken);
}

// ── What a user does ─────────────────────────────────────────────────────────

/// <param name="Today">The Tehran date the view was made on.</param>
/// <param name="OrderTradingDate">The date an order placed now is judged on.</param>
/// <param name="Records">The newest daily records of this cycle, newest first.</param>
/// <param name="AwaitingJudgement">Pending orders that can no longer be cancelled.</param>
public sealed record PracticeAccountView(
    PracticeAccount Account,
    DateOnly Today,
    DateOnly OrderTradingDate,
    IReadOnlyList<PracticeOrder> DecidedOrders,
    IReadOnlyList<PracticeDailyRecord> Records,
    IReadOnlySet<Guid> AwaitingJudgement,
    IReadOnlySet<Guid> ExerciseClosed,
    bool ResetAllowed,
    bool SessionFillEnabled,
    bool EndOfDayEnabled)
{
    /// <summary>Latest trade prices of the open positions' contracts by instrument (OQ-267); a missing one is absent.</summary>
    public IReadOnlyDictionary<Guid, PracticeLatestPrice> LatestPrices { get; init; } = new Dictionary<Guid, PracticeLatestPrice>();

    /// <summary>The trade fee rate, so the estimate with the latest price can take off the fee a sale would pay (OQ-267).</summary>
    public decimal TradeFeeRate { get; init; }
}

/// <param name="TradingDate">The date an order placed now is judged on.</param>
/// <param name="BreakEvenAtZero">Break-even at expiry is this plus <paramref name="BreakEvenPerRial"/> × premium.</param>
/// <param name="UnderlyingRecentlyQuoted">False: a buy would be refused.</param>
public sealed record PracticeQuoteView(
    PracticeContractQuote Quote,
    DateOnly TradingDate,
    PracticeFees Fees,
    decimal BreakEvenAtZero,
    decimal BreakEvenPerRial,
    bool UnderlyingRecentlyQuoted,
    PracticeContractFigures Figures);

public sealed record PlacePracticeOrderCommand(
    Guid TenantId,
    Guid ActorId,
    PracticeOrderAction Action,
    string ContractSymbol,
    int Quantity,
    decimal LimitPrice,
    string? Reason,
    string IdempotencyKey);

public enum PracticeFailure
{
    None,
    NotStarted,
    UnknownContract,
    IdempotencyKeyReused,

    /// <summary>The account's rule that refused it is in the outcome.</summary>
    Rejected
}

/// <param name="Replayed">The same request had been accepted before; nothing changed now.</param>
public sealed record PracticeOrderOutcomeView(
    PracticeOrder? Order, PracticeFailure Failure, PracticeRejection Rejection = PracticeRejection.None, bool Replayed = false);

public sealed record PracticeExerciseOutcome(
    PracticePosition? Position, PracticeFailure Failure, PracticeRejection Rejection = PracticeRejection.None, Rial? Estimate = null);

public sealed record PracticeResetOutcome(
    PracticeAccountView? View, PracticeFailure Failure, PracticeRejection Rejection = PracticeRejection.None);

public enum PracticeHistoryKind
{
    Orders,
    Events,
    Ledger,
    Records,

    /// <summary>Change 174 broker-style-terminal: filled orders only; the page is in <c>Orders</c>.</summary>
    Trades
}

/// <summary>One page of one list; only the list of <paramref name="Kind"/> is filled.</summary>
/// <param name="Next">Opaque; null on the last page.</param>
public sealed record PracticeHistoryPage(
    PracticeHistoryKind Kind,
    IReadOnlyList<PracticeOrder> Orders,
    IReadOnlyList<PracticeEventItem> Events,
    IReadOnlyList<PracticeLedgerEntry> Ledger,
    IReadOnlyList<PracticeDailyRecord> Records,
    string? Next);

/// <summary>What a user does in the practice. Every call acts on the actor's own account only.</summary>
public interface IOptionPracticeUseCases
{
    Task<PracticeAccountView?> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// <summary>Starting again returns the same account.</summary>
    Task<PracticeAccountView> StartAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    Task<PracticeQuoteView?> QuoteAsync(string contractSymbol, CancellationToken cancellationToken);

    Task<PracticeOrderOutcomeView> PlaceAsync(PlacePracticeOrderCommand command, CancellationToken cancellationToken);

    Task<PracticeOrderOutcomeView> CancelAsync(Guid tenantId, Guid actorId, Guid orderId, CancellationToken cancellationToken);

    Task<PracticeExerciseOutcome> RequestExerciseAsync(
        Guid tenantId, Guid actorId, Guid positionId, bool acceptLoss, CancellationToken cancellationToken);

    Task<PracticeExerciseOutcome> WithdrawExerciseAsync(
        Guid tenantId, Guid actorId, Guid positionId, CancellationToken cancellationToken);

    /// <summary>Null without an account, or when <paramref name="cursor"/> was not made by this method.</summary>
    Task<PracticeHistoryPage?> HistoryAsync(
        Guid tenantId, Guid actorId, PracticeHistoryKind kind, string? cursor, int take, CancellationToken cancellationToken);

    Task<PracticeResetOutcome> ResetAsync(Guid tenantId, Guid actorId, int expectedCycle, CancellationToken cancellationToken);

    /// <summary>Removes everything the actor has here. Erasing nothing is a success.</summary>
    Task EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// ── Runs ─────────────────────────────────────────────────────────────────────

/// <param name="Error">The kind of failure only; a message could carry data.</param>
public sealed record PracticeAccountFailure(Guid AccountId, string Error);

/// <param name="Date">The newest date with data; null when there was nothing to process.</param>
/// <param name="NewestSnapshotDate">Newer than <paramref name="Date"/> when the practice lags behind the snapshots.</param>
/// <param name="TimedOut">The time limit ended the run; the next run continues.</param>
public sealed record PracticeEndOfDayResult(
    DateOnly? Date,
    DateOnly? NewestSnapshotDate,
    int AccountsProcessed,
    int AccountsFailed,
    IReadOnlyDictionary<PracticeOrderOutcome, int> Orders,
    int Expiries,
    int RowsCleaned,
    bool TimedOut,
    TimeSpan Duration)
{
    public int OrdersFilled => Orders.GetValueOrDefault(PracticeOrderOutcome.Filled);
    public int OrdersUnfilled => Orders.Where(item => item.Key != PracticeOrderOutcome.Filled).Sum(item => item.Value);
    public bool IsBehind => NewestSnapshotDate is { } newest && (Date is null || Date < newest);

    /// <summary>The first failures, for the log (bounded).</summary>
    public IReadOnlyList<PracticeAccountFailure> Failures { get; init; } = [];
}

public interface IRunPracticeEndOfDayUseCase
{
    /// <summary>Processes every account through <paramref name="date"/>. A rerun changes nothing.</summary>
    Task<PracticeEndOfDayResult> ExecuteAsync(DateOnly date, CancellationToken cancellationToken);
}

/// <param name="AccountsSkipped">Accounts with an earlier date still to process.</param>
public sealed record PracticeSessionCheckResult(
    int ContractsChecked,
    int AccountsProcessed,
    int AccountsSkipped,
    int AccountsFailed,
    IReadOnlyDictionary<PracticeOrderOutcome, int> Orders,
    bool TimedOut,
    TimeSpan Duration)
{
    public int OrdersFilled => Orders.GetValueOrDefault(PracticeOrderOutcome.Filled);
    public int OrdersUnfilled => Orders.Where(item => item.Key != PracticeOrderOutcome.Filled).Sum(item => item.Value);
    public bool IsEmpty => Orders.Count == 0 && AccountsFailed == 0 && !TimedOut;

    public IReadOnlyList<PracticeAccountFailure> Failures { get; init; } = [];
}

public interface IRunPracticeSessionCheckUseCase
{
    /// <param name="syncStartedAt">
    /// When the order-book sync that has just succeeded started. Its books are newer than any order created before.
    /// </param>
    Task<PracticeSessionCheckResult> ExecuteAsync(DateTimeOffset syncStartedAt, CancellationToken cancellationToken);
}

/// <param name="ProcessedThrough">The newest date of a completed end-of-day run.</param>
/// <param name="IsBehind">A newer snapshot exists than the newest date processed.</param>
public sealed record PracticeAdminSummary(
    PracticeCounts Counts,
    DateOnly? ProcessedThrough,
    DateOnly? NewestSnapshotDate,
    bool IsBehind,
    OptionPracticeOptions Options,
    IReadOnlyList<PracticeRun> Runs);

public interface IGetPracticeAdminSummaryUseCase
{
    Task<PracticeAdminSummary> ExecuteAsync(CancellationToken cancellationToken);
}
