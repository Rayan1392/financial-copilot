namespace FinancialCopilot.Domain.OptionPractice;

public enum PracticeLedgerKind
{
    Start,
    Buy,
    Sell,
    Fee,
    ExercisePaid,
    ExerciseReceived,
    ExerciseFee,
    TransferTax,
    Refund,
    Reset
}

/// <summary>One change of the cash, written once and never changed.</summary>
public sealed record PracticeLedgerEntry(
    int Sequence,
    int Cycle,
    DateOnly Date,
    PracticeLedgerKind Kind,
    Rial Amount,
    Rial BalanceAfter,
    Guid? ReferenceId,
    DateTimeOffset CreatedAt);

public enum PracticeEventKind
{
    Opened,
    Added,
    Sold,
    TermsChanged,
    ExerciseRequested,
    ExerciseWithdrawn,
    Exercised,
    Lapsed,
    LapsedInsufficientCash,
    ClosedWithoutData,
    Reset
}

public sealed record PracticeTerms(decimal Strike, int Size, DateOnly Expiry);

/// <param name="Amount">What the event changed in the cash; null when it changed nothing.</param>
/// <param name="Cost">The cost it added or removed.</param>
public sealed record PracticeEventDetails(
    int? Quantity = null,
    Rial? Cost = null,
    Rial? Amount = null,
    decimal? UnderlyingPrice = null,
    PracticeTerms? Before = null,
    PracticeTerms? After = null);

/// <summary>One event of a position's life, written once and never changed.</summary>
public sealed record PracticePositionEvent(
    Guid Id, Guid PositionId, DateOnly Date, PracticeEventKind Kind, DateTimeOffset CreatedAt, PracticeEventDetails Details);

/// <param name="PositionsNotCurrent">Positions whose value uses an earlier date's price, or has none yet.</param>
public sealed record PracticeDailyRecord(DateOnly Date, int Cycle, Rial Cash, Rial PositionsValue, int PositionsNotCurrent);
