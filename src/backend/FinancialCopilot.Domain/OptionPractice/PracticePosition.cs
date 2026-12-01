namespace FinancialCopilot.Domain.OptionPractice;

public enum PracticeClosing
{
    Sold,
    Exercised,
    Lapsed,
    LapsedInsufficientCash,
    ClosedWithoutData,
    Reset
}

/// <summary>What has happened to a position so far. A closed position has no contracts and no cost left.</summary>
/// <param name="LastPrice">The last market price known; never a model value.</param>
/// <param name="LastPriceDate">Older than the processed date when that date had no market price.</param>
/// <param name="DatesAwaitingPrice">Processed dates since the expiry on which the underlying had no price.</param>
public sealed record PracticePositionState(
    PracticeContract Contract,
    int Quantity,
    Rial Cost,
    DateOnly LastBuyDate,
    int BoughtOnLastBuyDate,
    decimal? LastPrice = null,
    DateOnly? LastPriceDate = null,
    DateTimeOffset? ExerciseRequestedAt = null,
    int DatesAwaitingPrice = 0,
    DateOnly? ClosedOn = null,
    PracticeClosing? Closing = null);

/// <summary>Contracts held, with the total rial paid for them (fees included). Changed only through its account.</summary>
public sealed class PracticePosition(Guid id, int cycle, DateOnly openedOn, PracticePositionState state)
{
    /// <summary>Dates with data an expired position waits for the underlying's price before it is closed at its cost.</summary>
    public const int MaximumDatesAwaitingPrice = 10;

    public Guid Id { get; } = id;
    public int Cycle { get; } = cycle;
    public DateOnly OpenedOn { get; } = openedOn;
    public PracticePositionState State { get; private set; } = state;

    public PracticeContract Contract => State.Contract;
    public int Quantity => State.Quantity;
    public Rial Cost => State.Cost;
    public decimal? LastPrice => State.LastPrice;
    public DateOnly? LastPriceDate => State.LastPriceDate;
    public bool IsOpen => State.ClosedOn is null;
    public bool ExerciseRequested => State.ExerciseRequestedAt is not null;

    /// <summary>Value at the last market price, rounded down; null before the first one.</summary>
    public Rial? Value => LastPrice is { } price ? Rial.Floor(price * Contract.Size * Quantity) : null;

    /// <summary>Contracts of earlier purchase dates; what was bought on a trading date is sellable from the next one.</summary>
    internal int HeldBefore(DateOnly tradingDate) =>
        State.LastBuyDate >= tradingDate ? Math.Max(0, Quantity - State.BoughtOnLastBuyDate) : Quantity;

    internal void Add(DateOnly date, int quantity, Rial cost) => State = State with
    {
        Quantity = Quantity + quantity,
        Cost = Cost + cost,
        BoughtOnLastBuyDate = date > State.LastBuyDate ? quantity
            : date == State.LastBuyDate ? State.BoughtOnLastBuyDate + quantity
            : State.BoughtOnLastBuyDate,
        LastBuyDate = date > State.LastBuyDate ? date : State.LastBuyDate
    };

    /// <summary>Takes the cost proportionally, rounded down; the last contract takes the rest, so no rial is lost.</summary>
    internal Rial Remove(int quantity)
    {
        if (quantity < 1 || quantity > Quantity) throw new InvalidOperationException("A sale cannot exceed the position.");
        var cost = quantity == Quantity ? Cost : Rial.Floor(Cost.Amount * quantity / Quantity);
        State = State with { Quantity = Quantity - quantity, Cost = Cost - cost };
        return cost;
    }

    /// <summary>The cost stays; the last price follows the size, so the position's value does not jump.</summary>
    internal void ChangeTerms(decimal strike, int size, DateOnly expiry) => State = State with
    {
        Contract = Contract.WithTerms(strike, size, expiry),
        LastPrice = LastPrice is { } price ? Math.Round(price * Contract.Size / size, 4) : null
    };

    internal void Mark(DateOnly date, decimal price) => State = State with { LastPrice = price, LastPriceDate = date };

    internal void RequestExercise(DateTimeOffset? at) => State = State with { ExerciseRequestedAt = at };

    /// <summary>One more date after the expiry without a price of the underlying; true while the position may still wait.</summary>
    internal bool AwaitAnotherDate()
    {
        State = State with { DatesAwaitingPrice = State.DatesAwaitingPrice + 1 };
        return State.DatesAwaitingPrice < MaximumDatesAwaitingPrice;
    }

    internal void Close(DateOnly date, PracticeClosing closing) => State = State with
    {
        Quantity = 0, Cost = Rial.Zero, ClosedOn = date, Closing = closing
    };
}
