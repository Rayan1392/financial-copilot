namespace FinancialCopilot.Domain.OptionPractice;

public enum PracticeRejection
{
    None,
    QuantityOutOfRange,
    PriceOutOfRange,
    ReasonTooLong,
    ContractExpired,
    ExpiresOnTradingDate,
    UnderlyingNotQuoted,
    TooManyOrders,
    OrderAlreadyPending,
    InsufficientCash,
    NoOpenPosition,
    NotSellable,
    OrderNotFound,
    OrderDecided,
    AwaitingJudgement,
    ExerciseClosed,
    LossNotAccepted,
    ResetTooSoon
}

public sealed record PracticeOrderResult(PracticeOrder? Order, PracticeRejection Rejection);

/// <param name="Estimate">What exercising would change in the cash at the price given; null without a price.</param>
public sealed record PracticeExerciseResult(PracticePosition? Position, PracticeRejection Rejection, Rial? Estimate = null);

/// <summary>
/// A user's practice with virtual money (Feature 174): cash, pending orders and open positions, changed only here.
/// Reserved cash is always the sum of the pending orders' reserves and never more than the cash; contracts reserved by
/// pending sells are never more than the position's contracts.
/// </summary>
public sealed class PracticeAccount
{
    public const int MaximumPendingOrders = 20;
    public const int MaximumOpenPositions = 20;
    public const int MaximumQuantity = 1_000;
    public const int MaximumReasonLength = 500;
    public const decimal MaximumLimitPrice = 10_000_000m;
    public const int DaysBetweenResets = 30;

    private readonly List<PracticeOrder> _orders;
    private readonly List<PracticePosition> _positions;
    private readonly List<PracticeLedgerEntry> _newLedgerEntries = [];
    private readonly List<PracticeDailyRecord> _newDailyRecords = [];
    private readonly List<PracticePositionEvent> _newEvents = [];

    /// <param name="orders">The pending orders.</param>
    /// <param name="positions">The open positions.</param>
    public PracticeAccount(
        Guid id,
        Guid tenantId,
        Guid actorId,
        int cycle,
        Rial cash,
        DateTimeOffset startedAt,
        DateTimeOffset? lastResetAt,
        int ledgerSequence,
        DateOnly? lastProcessedDate,
        IEnumerable<PracticeOrder> orders,
        IEnumerable<PracticePosition> positions)
    {
        Id = id;
        TenantId = tenantId;
        ActorId = actorId;
        Cycle = cycle;
        Cash = cash;
        StartedAt = startedAt;
        LastResetAt = lastResetAt;
        LedgerSequence = ledgerSequence;
        LastProcessedDate = lastProcessedDate;
        _orders = [.. orders];
        _positions = [.. positions];
    }

    public Guid Id { get; }
    public Guid TenantId { get; }
    public Guid ActorId { get; }
    public int Cycle { get; private set; }
    public Rial Cash { get; private set; }
    public DateTimeOffset StartedAt { get; }
    public DateTimeOffset? LastResetAt { get; private set; }
    public DateOnly? LastProcessedDate { get; private set; }
    public int LedgerSequence { get; private set; }

    /// <summary>The pending orders, and those decided since the account was loaded.</summary>
    public IReadOnlyList<PracticeOrder> Orders => _orders;

    /// <summary>The open positions, and those closed since the account was loaded.</summary>
    public IReadOnlyList<PracticePosition> Positions => _positions;

    public IReadOnlyList<PracticeLedgerEntry> NewLedgerEntries => _newLedgerEntries;
    public IReadOnlyList<PracticeDailyRecord> NewDailyRecords => _newDailyRecords;
    public IReadOnlyList<PracticePositionEvent> NewEvents => _newEvents;

    public IEnumerable<PracticeOrder> PendingOrders => _orders.Where(order => order.IsPending);
    public IEnumerable<PracticePosition> OpenPositions => _positions.Where(position => position.IsOpen);
    public Rial Reserved => PendingOrders.Aggregate(Rial.Zero, (sum, order) => sum + order.Reserve);
    public Rial FreeCash => Cash - Reserved;

    /// <summary>The first moment a reset is allowed again; null when it is allowed now.</summary>
    public DateTimeOffset? NextResetAt => LastResetAt?.AddDays(DaysBetweenResets);

    /// <summary>The first date this account has anything to process; null when it has nothing open.</summary>
    public DateOnly? EarliestDateToProcess
    {
        get
        {
            var dates = PendingOrders.Select(order => order.TradingDate)
                .Concat(OpenPositions.Select(position => position.OpenedOn))
                .ToArray();
            return dates.Length == 0 ? null : FirstUnprocessedFrom(dates.Min());
        }
    }

    public static PracticeAccount Start(Guid id, Guid tenantId, Guid actorId, Rial balance, PracticeMoment now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(balance.Amount);
        var account = new PracticeAccount(id, tenantId, actorId, 1, Rial.Zero, now.Instant, null, 0, null, [], []);
        account.Post(now, now.Date, PracticeLedgerKind.Start, balance, null);
        return account;
    }

    // ── What the user does ───────────────────────────────────────────────────

    /// <param name="underlyingQuotedOn">Trading date of the underlying's latest quote.</param>
    public PracticeOrderResult PlaceBuy(
        PracticeContract contract,
        int quantity,
        decimal limitPrice,
        string? reason,
        string idempotencyKey,
        DateOnly? underlyingQuotedOn,
        PracticeFees fees,
        PracticeMoment now)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(fees);

        var tradingDate = PracticeCalendar.TradingDateOf(now);
        var rejection = InputRejection(quantity, limitPrice, reason);
        if (rejection == PracticeRejection.None)
            rejection = BuyRejection(contract, underlyingQuotedOn, now, tradingDate);
        if (rejection != PracticeRejection.None) return new PracticeOrderResult(null, rejection);

        var premium = limitPrice * contract.Size * quantity;
        var reserve = Rial.Ceiling(premium + premium * fees.Trade);
        return reserve > FreeCash
            ? new PracticeOrderResult(null, PracticeRejection.InsufficientCash)
            : Place(contract, PracticeOrderAction.Buy, quantity, limitPrice, reserve, reason, idempotencyKey, now, tradingDate);
    }

    public PracticeOrderResult PlaceSell(
        Guid contractInstrumentId, int quantity, decimal limitPrice, string? reason, string idempotencyKey, PracticeMoment now)
    {
        var tradingDate = PracticeCalendar.TradingDateOf(now);
        var rejection = InputRejection(quantity, limitPrice, reason);
        if (rejection != PracticeRejection.None) return new PracticeOrderResult(null, rejection);

        if (OpenPosition(contractInstrumentId) is not { } position)
            return new PracticeOrderResult(null, PracticeRejection.NoOpenPosition);
        rejection =
            position.Contract.Expiry < tradingDate ? PracticeRejection.ContractExpired
            : HasPending(contractInstrumentId, PracticeOrderAction.Sell) ? PracticeRejection.OrderAlreadyPending
            : PendingOrders.Count() >= MaximumPendingOrders ? PracticeRejection.TooManyOrders
            : quantity > SellableQuantity(position, tradingDate) ? PracticeRejection.NotSellable
            : PracticeRejection.None;
        return rejection != PracticeRejection.None
            ? new PracticeOrderResult(null, rejection)
            : Place(position.Contract, PracticeOrderAction.Sell, quantity, limitPrice, Rial.Zero, reason, idempotencyKey, now, tradingDate);
    }

    /// <summary>Contracts that an order of <paramref name="tradingDate"/> may still offer.</summary>
    public int SellableQuantity(PracticePosition position, DateOnly tradingDate)
    {
        ArgumentNullException.ThrowIfNull(position);
        return Math.Max(0, position.HeldBefore(tradingDate) - ReservedQuantity(position));
    }

    /// <summary>Contracts promised to pending sells.</summary>
    public int ReservedQuantity(PracticePosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return PendingOrders
            .Where(order => order.Action == PracticeOrderAction.Sell && order.Contract.InstrumentId == position.Contract.InstrumentId)
            .Sum(order => order.Quantity);
    }

    /// <summary>Cancels a pending order and releases what it reserved. Refused once its close may be known.</summary>
    /// <param name="datesWithData">Dates with end-of-day data the account has not processed.</param>
    public PracticeOrderResult Cancel(Guid orderId, PracticeMoment now, IReadOnlyCollection<DateOnly> datesWithData)
    {
        if (_orders.FirstOrDefault(order => order.Id == orderId) is not { } order)
            return new PracticeOrderResult(null, PracticeRejection.OrderNotFound);
        if (!order.IsPending)
            return new PracticeOrderResult(
                order, order.Status == PracticeOrderStatus.Cancelled ? PracticeRejection.None : PracticeRejection.OrderDecided);
        if (IsAwaitingJudgement(order, now, datesWithData))
            return new PracticeOrderResult(order, PracticeRejection.AwaitingJudgement);
        order.Cancel(now, PracticeOrderOutcome.Cancelled);
        return new PracticeOrderResult(order, PracticeRejection.None);
    }

    public bool IsAwaitingJudgement(PracticeOrder order, PracticeMoment now, IReadOnlyCollection<DateOnly> datesWithData)
    {
        ArgumentNullException.ThrowIfNull(order);
        return PracticeCalendar.IsAwaitingJudgement(FirstUnprocessedFrom(order.TradingDate), now, datesWithData);
    }

    /// <summary>
    /// Files the request to exercise at expiry. Without <paramref name="acceptLoss"/> it is refused unless exercising at
    /// <paramref name="underlyingPrice"/> would bring money; an unknown price cannot show that.
    /// </summary>
    public PracticeExerciseResult RequestExercise(
        Guid positionId, decimal? underlyingPrice, bool acceptLoss, PracticeFees fees, PracticeMoment now)
    {
        if (OpenPositions.FirstOrDefault(item => item.Id == positionId) is not { } position)
            return new PracticeExerciseResult(null, PracticeRejection.NoOpenPosition);
        Rial? estimate = underlyingPrice is { } price
            ? PracticeSettlement.Of(position.Contract, position.Quantity, price, fees).Net
            : null;
        if (position.ExerciseRequested) return new PracticeExerciseResult(position, PracticeRejection.None, estimate);
        if (IsExerciseClosed(position, now)) return new PracticeExerciseResult(position, PracticeRejection.ExerciseClosed, estimate);
        if (!acceptLoss && !(estimate > Rial.Zero))
            return new PracticeExerciseResult(position, PracticeRejection.LossNotAccepted, estimate);

        position.RequestExercise(now.Instant);
        Record(position, now, now.Date, PracticeEventKind.ExerciseRequested,
            new PracticeEventDetails(position.Quantity, UnderlyingPrice: underlyingPrice));
        return new PracticeExerciseResult(position, PracticeRejection.None, estimate);
    }

    public PracticeExerciseResult WithdrawExercise(Guid positionId, PracticeMoment now)
    {
        if (OpenPositions.FirstOrDefault(item => item.Id == positionId) is not { } position)
            return new PracticeExerciseResult(null, PracticeRejection.NoOpenPosition);
        if (!position.ExerciseRequested) return new PracticeExerciseResult(position, PracticeRejection.None);
        if (IsExerciseClosed(position, now)) return new PracticeExerciseResult(position, PracticeRejection.ExerciseClosed);

        position.RequestExercise(null);
        Record(position, now, now.Date, PracticeEventKind.ExerciseWithdrawn, new PracticeEventDetails(position.Quantity));
        return new PracticeExerciseResult(position, PracticeRejection.None);
    }

    /// <summary>The request is fixed from the cut-off of the expiry date on.</summary>
    public static bool IsExerciseClosed(PracticePosition position, PracticeMoment now)
    {
        ArgumentNullException.ThrowIfNull(position);
        return now.IsAtOrAfter(position.Contract.Expiry, PracticeCalendar.OrderCutOffOn(position.Contract.Expiry));
    }

    /// <summary>Closes the cycle without valuing anything and starts the next one with the full balance.</summary>
    /// <param name="expectedCycle">The cycle the user saw; a repeated request finds a later one and changes nothing.</param>
    public PracticeRejection Reset(
        int expectedCycle, Rial balance, PracticeMoment now, IReadOnlyCollection<DateOnly> datesWithData)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(balance.Amount);
        if (Cycle != expectedCycle) return PracticeRejection.None;
        if (NextResetAt is { } next && now.Instant < next) return PracticeRejection.ResetTooSoon;
        if (PendingOrders.Any(order => IsAwaitingJudgement(order, now, datesWithData))) return PracticeRejection.AwaitingJudgement;

        foreach (var order in PendingOrders.ToArray()) order.Cancel(now, PracticeOrderOutcome.Reset);
        foreach (var position in OpenPositions.ToArray())
            Close(position, now, now.Date, PracticeClosing.Reset, PracticeEventKind.Reset, null, null);
        Post(now, now.Date, PracticeLedgerKind.Reset, -Cash, null);
        Cycle++;
        LastResetAt = now.Instant;
        Post(now, now.Date, PracticeLedgerKind.Start, balance, null);
        return PracticeRejection.None;
    }

    // ── What the market data decides ─────────────────────────────────────────

    /// <summary>
    /// Judges pending orders against the books of one sync. An order is judged once in its life here; it is filled or
    /// keeps what was seen and waits for the close.
    /// </summary>
    /// <returns>The orders judged.</returns>
    public IReadOnlyList<PracticeOrder> ProcessSession(
        IReadOnlyDictionary<Guid, PracticeBook> books, PracticeMoment syncStart, PracticeMoment now, PracticeFees fees)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(fees);
        if (LastProcessedDate >= syncStart.Date) return [];

        var judged = new List<PracticeOrder>();
        foreach (var order in InOrder(PendingOrders))
        {
            // A position still on the old terms is brought up to date by the end-of-day step first.
            if (OpenPosition(order.Contract.InstrumentId) is { } position &&
                !position.Contract.HasTerms(order.Contract.Strike, order.Contract.Size, order.Contract.Expiry))
                continue;

            var book = books.GetValueOrDefault(order.Contract.InstrumentId);
            var outcome = PracticeFillPolicy.JudgeInSession(order, syncStart, book);
            if (outcome == PracticeOrderOutcome.None) continue;
            order.SessionChecked(now, outcome);
            judged.Add(order);
            if (outcome == PracticeOrderOutcome.Filled) Fill(order, now, syncStart.Date, book!.Level, fees);
        }

        return judged;
    }

    /// <summary>
    /// The end-of-day step of one date: term changes, fills, expiries, valuation, daily record. False, and nothing
    /// changes, when the date was already processed or the account has nothing open for it.
    /// </summary>
    public bool ProcessEndOfDay(PracticeDay day, PracticeFees fees, PracticeMoment now)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(fees);
        if (EarliestDateToProcess is not { } earliest || day.Date < earliest) return false;

        foreach (var position in OpenOn(day.Date)) ApplyTerms(position, UsableQuote(day, position.Contract.InstrumentId), day.Date, now);
        foreach (var order in InOrder(PendingOrders.Where(order => order.TradingDate <= day.Date)))
            JudgeAfterClose(order, UsableQuote(day, order.Contract.InstrumentId), day.Date, fees, now);
        foreach (var position in OpenOn(day.Date).Where(position => position.Contract.Expiry <= day.Date))
            Expire(position, day, fees, now);

        var value = Rial.Zero;
        var notCurrent = 0;
        foreach (var position in OpenOn(day.Date))
        {
            if (UsableQuote(day, position.Contract.InstrumentId) is { Price: > 0m } quote &&
                position.Contract.HasTerms(quote.Strike, quote.Size, quote.Expiry))
                position.Mark(day.Date, quote.Price.Value);
            if (position.LastPriceDate != day.Date) notCurrent++;
            value += position.Value ?? Rial.Zero;
        }

        LastProcessedDate = day.Date;
        _newDailyRecords.Add(new PracticeDailyRecord(day.Date, Cycle, Cash, value, notCurrent));
        return true;
    }

    private void ApplyTerms(PracticePosition position, PracticeDayQuote? quote, DateOnly date, PracticeMoment now)
    {
        if (quote is null || position.Contract.HasTerms(quote.Strike, quote.Size, quote.Expiry)) return;
        var before = new PracticeTerms(position.Contract.Strike, position.Contract.Size, position.Contract.Expiry);
        position.ChangeTerms(quote.Strike, quote.Size, quote.Expiry);
        Record(position, now, date, PracticeEventKind.TermsChanged, new PracticeEventDetails(
            position.Quantity, position.Cost, Before: before, After: new PracticeTerms(quote.Strike, quote.Size, quote.Expiry)));
    }

    private void JudgeAfterClose(PracticeOrder order, PracticeDayQuote? quote, DateOnly date, PracticeFees fees, PracticeMoment now)
    {
        switch (PracticeFillPolicy.JudgeAfterClose(order, date, quote))
        {
            case PracticeOrderOutcome.Filled:
                Fill(order, now, date, quote!.Level, fees);
                break;
            case PracticeOrderOutcome.None:
                if (!order.WaitAnotherDate()) order.End(now, date, PracticeOrderOutcome.NoData);
                break;
            case var reason:
                order.End(now, date, reason);
                break;
        }
    }

    private void Fill(PracticeOrder order, PracticeMoment now, DateOnly date, PracticeLevel level, PracticeFees fees)
    {
        if (order.Action == PracticeOrderAction.Buy) FillBuy(order, now, date, level.Ask!.Value, fees);
        else FillSell(order, now, date, level.Bid!.Value, fees);
    }

    private void FillBuy(PracticeOrder order, PracticeMoment now, DateOnly date, decimal price, PracticeFees fees)
    {
        var premium = price * order.Contract.Size * order.Quantity;
        var paid = Rial.Ceiling(premium);
        var fee = Rial.Ceiling(premium * fees.Trade);
        order.Fill(now, date, price, fee);
        Post(now, date, PracticeLedgerKind.Buy, -paid, order.Id);
        Post(now, date, PracticeLedgerKind.Fee, -fee, order.Id);

        var details = new PracticeEventDetails(order.Quantity, paid + fee, -(paid + fee));
        if (OpenPosition(order.Contract.InstrumentId) is { } position)
        {
            position.Add(date, order.Quantity, paid + fee);
            Record(position, now, date, PracticeEventKind.Added, details);
            return;
        }

        position = new PracticePosition(
            Guid.CreateVersion7(now.Instant), Cycle, date,
            new PracticePositionState(order.Contract, order.Quantity, paid + fee, date, order.Quantity));
        _positions.Add(position);
        Record(position, now, date, PracticeEventKind.Opened, details);
    }

    private void FillSell(PracticeOrder order, PracticeMoment now, DateOnly date, decimal price, PracticeFees fees)
    {
        var position = OpenPosition(order.Contract.InstrumentId)
            ?? throw new InvalidOperationException("A pending sell always has its position.");
        var proceeds = price * order.Contract.Size * order.Quantity;
        var received = Rial.Floor(proceeds);
        var fee = Rial.Ceiling(proceeds * fees.Trade);
        order.Fill(now, date, price, fee);
        Post(now, date, PracticeLedgerKind.Sell, received, order.Id);
        Post(now, date, PracticeLedgerKind.Fee, -fee, order.Id);
        var cost = position.Remove(order.Quantity);
        Record(position, now, date, PracticeEventKind.Sold, new PracticeEventDetails(order.Quantity, cost, received - fee));
        if (position.Quantity == 0) position.Close(date, PracticeClosing.Sold);
    }

    private void Expire(PracticePosition position, PracticeDay day, PracticeFees fees, PracticeMoment now)
    {
        if (!day.UnderlyingPrices.TryGetValue(position.Contract.UnderlyingInstrumentId, out var price) || price <= 0m)
        {
            if (position.AwaitAnotherDate()) return;
            var refund = position.Cost;
            Post(now, day.Date, PracticeLedgerKind.Refund, refund, position.Id);
            Close(position, now, day.Date, PracticeClosing.ClosedWithoutData, PracticeEventKind.ClosedWithoutData, refund, null);
            return;
        }

        if (!position.ExerciseRequested)
        {
            Close(position, now, day.Date, PracticeClosing.Lapsed, PracticeEventKind.Lapsed, null, price);
            return;
        }

        var settlement = PracticeSettlement.Of(position.Contract, position.Quantity, price, fees);
        if (settlement.RequiredCash > FreeCash)
        {
            Close(position, now, day.Date, PracticeClosing.LapsedInsufficientCash, PracticeEventKind.LapsedInsufficientCash, null, price);
            return;
        }

        // Paid first and received afterwards; a call's fee is part of what the free cash covered, a put's comes after.
        Post(now, day.Date, PracticeLedgerKind.ExercisePaid, -settlement.Pays, position.Id);
        Post(now, day.Date, PracticeLedgerKind.ExerciseReceived, settlement.Receives, position.Id);
        Post(now, day.Date, PracticeLedgerKind.ExerciseFee, -settlement.Fee, position.Id);
        Post(now, day.Date, PracticeLedgerKind.TransferTax, -settlement.Tax, position.Id);
        Close(position, now, day.Date, PracticeClosing.Exercised, PracticeEventKind.Exercised, settlement.Net, price);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static PracticeRejection InputRejection(int quantity, decimal limitPrice, string? reason) =>
        quantity is < 1 or > MaximumQuantity ? PracticeRejection.QuantityOutOfRange
        : limitPrice is < 1m or > MaximumLimitPrice || limitPrice != decimal.Truncate(limitPrice) ? PracticeRejection.PriceOutOfRange
        : reason is { Length: > MaximumReasonLength } ? PracticeRejection.ReasonTooLong
        : PracticeRejection.None;

    private PracticeRejection BuyRejection(
        PracticeContract contract, DateOnly? underlyingQuotedOn, PracticeMoment now, DateOnly tradingDate)
    {
        if (contract.Expiry < tradingDate) return PracticeRejection.ContractExpired;
        if (contract.Expiry == tradingDate) return PracticeRejection.ExpiresOnTradingDate;
        if (!PracticeCalendar.IsRecentlyQuoted(underlyingQuotedOn, now.Date)) return PracticeRejection.UnderlyingNotQuoted;
        if (HasPending(contract.InstrumentId, PracticeOrderAction.Buy)) return PracticeRejection.OrderAlreadyPending;

        // Every pending buy may open a position, so it counts towards the position bound too.
        var positionsIfAllFill = PendingOrders.Where(order => order.Action == PracticeOrderAction.Buy)
            .Select(order => order.Contract.InstrumentId)
            .Concat(OpenPositions.Select(position => position.Contract.InstrumentId))
            .Append(contract.InstrumentId)
            .Distinct()
            .Count();
        return PendingOrders.Count() >= MaximumPendingOrders || positionsIfAllFill > MaximumOpenPositions
            ? PracticeRejection.TooManyOrders
            : PracticeRejection.None;
    }

    private PracticeOrderResult Place(
        PracticeContract contract, PracticeOrderAction action, int quantity, decimal limitPrice, Rial reserve,
        string? reason, string idempotencyKey, PracticeMoment now, DateOnly tradingDate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var order = new PracticeOrder(new PracticeOrderTerms(
            Guid.CreateVersion7(now.Instant), Cycle, contract, action, quantity, limitPrice, reserve, reason, idempotencyKey,
            now.Instant, tradingDate));
        _orders.Add(order);
        return new PracticeOrderResult(order, PracticeRejection.None);
    }

    private static PracticeOrder[] InOrder(IEnumerable<PracticeOrder> orders) =>
        [.. orders.OrderBy(order => order.Terms.CreatedAt).ThenBy(order => order.Id)];

    private PracticePosition[] OpenOn(DateOnly date) =>
    [
        .. OpenPositions.Where(position => position.OpenedOn <= date)
            .OrderBy(position => position.Contract.Expiry)
            .ThenBy(position => position.OpenedOn)
            .ThenBy(position => position.Id)
    ];

    private static PracticeDayQuote? UsableQuote(PracticeDay day, Guid contractInstrumentId) =>
        day.Quotes.GetValueOrDefault(contractInstrumentId) is { Usable: true } quote && quote.TradingDate == day.Date ? quote : null;

    private PracticePosition? OpenPosition(Guid contractInstrumentId) =>
        OpenPositions.FirstOrDefault(position => position.Contract.InstrumentId == contractInstrumentId);

    private bool HasPending(Guid contractInstrumentId, PracticeOrderAction action) =>
        PendingOrders.Any(order => order.Action == action && order.Contract.InstrumentId == contractInstrumentId);

    private DateOnly FirstUnprocessedFrom(DateOnly date) =>
        LastProcessedDate is { } last && last >= date ? last.AddDays(1) : date;

    private void Close(
        PracticePosition position, PracticeMoment now, DateOnly date, PracticeClosing closing, PracticeEventKind kind,
        Rial? amount, decimal? underlyingPrice)
    {
        Record(position, now, date, kind, new PracticeEventDetails(position.Quantity, position.Cost, amount, underlyingPrice));
        position.Close(date, closing);
        foreach (var order in PendingOrders.Where(order =>
                     order.Action == PracticeOrderAction.Sell &&
                     order.Contract.InstrumentId == position.Contract.InstrumentId).ToArray())
            order.End(now, date, PracticeOrderOutcome.Expired);
    }

    private void Record(
        PracticePosition position, PracticeMoment now, DateOnly date, PracticeEventKind kind, PracticeEventDetails details) =>
        _newEvents.Add(new PracticePositionEvent(
            Guid.CreateVersion7(now.Instant), position.Id, date, kind, now.Instant, details));

    private void Post(PracticeMoment now, DateOnly date, PracticeLedgerKind kind, Rial amount, Guid? reference)
    {
        if (amount == Rial.Zero) return;
        var balance = Cash + amount;
        if (balance < Rial.Zero) throw new InvalidOperationException("Practice cash can never be negative.");
        Cash = balance;
        _newLedgerEntries.Add(
            new PracticeLedgerEntry(++LedgerSequence, Cycle, date, kind, amount, balance, reference, now.Instant));
    }
}
