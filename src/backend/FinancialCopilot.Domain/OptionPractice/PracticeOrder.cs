namespace FinancialCopilot.Domain.OptionPractice;

public enum PracticeOrderAction
{
    Buy,
    Sell
}

public enum PracticeOrderStatus
{
    Pending,
    Filled,
    Unfilled,
    Cancelled
}

public enum PracticeOrderOutcome
{
    None,
    Filled,
    NoSeller,
    NoBuyer,
    BeyondLimit,
    DepthTooSmall,
    Halted,
    NoData,
    ContractChanged,
    Expired,
    Cancelled,
    Reset
}

/// <summary>What an order says when it is placed; it never changes afterwards.</summary>
/// <param name="Reserve">Cash set aside for a buy; zero for a sell, which reserves its contracts.</param>
public sealed record PracticeOrderTerms(
    Guid Id,
    int Cycle,
    PracticeContract Contract,
    PracticeOrderAction Action,
    int Quantity,
    decimal LimitPrice,
    Rial Reserve,
    string? Reason,
    string IdempotencyKey,
    DateTimeOffset CreatedAt,
    DateOnly TradingDate);

/// <summary>What has happened to an order so far.</summary>
public sealed record PracticeOrderState(
    PracticeOrderStatus Status = PracticeOrderStatus.Pending,
    PracticeOrderOutcome Outcome = PracticeOrderOutcome.None,
    DateTimeOffset? SessionCheckedAt = null,
    PracticeOrderOutcome SessionOutcome = PracticeOrderOutcome.None,
    int DatesWithoutRow = 0,
    DateTimeOffset? DecidedAt = null,
    DateOnly? DecidedOn = null,
    decimal? FillPrice = null,
    Rial? Fee = null);

/// <summary>A limit order for a listed contract. Changed only through its account.</summary>
public sealed class PracticeOrder(PracticeOrderTerms terms, PracticeOrderState? state = null)
{
    /// <summary>Dates with data an order waits for a usable row of its contract before it ends without one.</summary>
    public const int MaximumDatesWithoutRow = 5;

    public PracticeOrderTerms Terms { get; } = terms;
    public PracticeOrderState State { get; private set; } = state ?? new PracticeOrderState();

    public Guid Id => Terms.Id;
    public PracticeContract Contract => Terms.Contract;
    public PracticeOrderAction Action => Terms.Action;
    public int Quantity => Terms.Quantity;
    public decimal LimitPrice => Terms.LimitPrice;
    public Rial Reserve => Terms.Reserve;
    public DateOnly TradingDate => Terms.TradingDate;
    public PracticeOrderStatus Status => State.Status;
    public PracticeOrderOutcome Outcome => State.Outcome;
    public bool IsPending => State.Status == PracticeOrderStatus.Pending;

    /// <summary>The same key with the same content is the same request; with another content it is refused.</summary>
    public bool HasContent(PracticeOrderAction action, Guid contractInstrumentId, int quantity, decimal limitPrice, string? reason) =>
        Action == action && Contract.InstrumentId == contractInstrumentId && Quantity == quantity &&
        LimitPrice == limitPrice && Terms.Reason == reason;

    internal void Fill(PracticeMoment now, DateOnly date, decimal price, Rial fee) =>
        Decide(PracticeOrderStatus.Filled, PracticeOrderOutcome.Filled, now, date, price, fee);

    internal void End(PracticeMoment now, DateOnly date, PracticeOrderOutcome reason) =>
        Decide(PracticeOrderStatus.Unfilled, reason, now, date);

    internal void Cancel(PracticeMoment now, PracticeOrderOutcome reason) =>
        Decide(PracticeOrderStatus.Cancelled, reason, now, now.Date);

    /// <summary>The one check in the session. It records what was seen; the check after the close may still fill.</summary>
    internal void SessionChecked(PracticeMoment now, PracticeOrderOutcome outcome) =>
        State = State with { SessionCheckedAt = now.Instant, SessionOutcome = outcome };

    /// <summary>One more date with data passed without a usable row; true while the order may still wait.</summary>
    internal bool WaitAnotherDate()
    {
        State = State with { DatesWithoutRow = State.DatesWithoutRow + 1 };
        return State.DatesWithoutRow < MaximumDatesWithoutRow;
    }

    private void Decide(
        PracticeOrderStatus status, PracticeOrderOutcome outcome, PracticeMoment now, DateOnly date, decimal? price = null, Rial? fee = null)
    {
        if (!IsPending) throw new InvalidOperationException("A decided order never changes.");
        State = State with
        {
            Status = status, Outcome = outcome, DecidedAt = now.Instant, DecidedOn = date, FillPrice = price, Fee = fee
        };
    }
}

/// <summary>The fill rule of design D3, the same for both checks. No partial fill and no invented price.</summary>
public static class PracticeFillPolicy
{
    /// <returns>
    /// The outcome after the close; <see cref="PracticeOrderOutcome.None"/> when the date has no usable row for the
    /// contract and the order waits.
    /// </returns>
    public static PracticeOrderOutcome JudgeAfterClose(PracticeOrder order, DateOnly date, PracticeDayQuote? quote)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (IsTooLate(order, date)) return PracticeOrderOutcome.Expired;
        if (quote is not { Usable: true } || quote.TradingDate != date) return PracticeOrderOutcome.None;
        return order.Contract.HasTerms(quote.Strike, quote.Size, quote.Expiry)
            ? Judge(order, quote.Level, quote.Halted)
            : PracticeOrderOutcome.ContractChanged;
    }

    /// <returns>
    /// The outcome in the session; <see cref="PracticeOrderOutcome.None"/> when this sync may not judge the order: it did
    /// not start after the order, the order's date has not come, or the stored level cannot be shown to be today's.
    /// </returns>
    public static PracticeOrderOutcome JudgeInSession(PracticeOrder order, PracticeMoment syncStart, PracticeBook? book)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.State.SessionCheckedAt is not null || order.Terms.CreatedAt >= syncStart.Instant ||
            order.TradingDate > syncStart.Date || IsTooLate(order, syncStart.Date) ||
            !PracticeCalendar.IsInSession(syncStart) || book is null || !book.IsCurrent(syncStart))
            return PracticeOrderOutcome.None;
        return order.Contract.HasTerms(book.Strike, book.Size, book.Expiry)
            ? Judge(order, book.Level, book.Halted)
            : PracticeOrderOutcome.ContractChanged;
    }

    /// <summary>A purchase on the expiry date could never be sold again; a sale is possible on it.</summary>
    private static bool IsTooLate(PracticeOrder order, DateOnly date) => order.Action == PracticeOrderAction.Buy
        ? date >= order.Contract.Expiry
        : date > order.Contract.Expiry;

    private static PracticeOrderOutcome Judge(PracticeOrder order, PracticeLevel level, bool halted)
    {
        if (halted) return PracticeOrderOutcome.Halted;
        var buy = order.Action == PracticeOrderAction.Buy;
        var (price, depth) = buy ? (level.Ask, level.AskDepth) : (level.Bid, level.BidDepth);
        if (price is not > 0m || depth is not > 0) return buy ? PracticeOrderOutcome.NoSeller : PracticeOrderOutcome.NoBuyer;
        if (buy ? price > order.LimitPrice : price < order.LimitPrice) return PracticeOrderOutcome.BeyondLimit;
        return depth < order.Quantity ? PracticeOrderOutcome.DepthTooSmall : PracticeOrderOutcome.Filled;
    }
}
