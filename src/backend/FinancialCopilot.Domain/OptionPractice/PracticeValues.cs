namespace FinancialCopilot.Domain.OptionPractice;

/// <summary>A whole, possibly negative, amount of virtual rial.</summary>
public readonly record struct Rial
{
    public Rial(decimal amount)
    {
        if (amount != decimal.Truncate(amount))
            throw new ArgumentException("A rial amount is a whole number.", nameof(amount));
        Amount = amount;
    }

    public decimal Amount { get; }

    public static Rial Zero => new(0m);

    /// <summary>Rounds up: what is paid (premium, fees, reserves) is never smaller than the exact figure.</summary>
    public static Rial Ceiling(decimal amount) => new(decimal.Ceiling(amount));

    /// <summary>Rounds down: what is received or held is never larger than the exact figure.</summary>
    public static Rial Floor(decimal amount) => new(decimal.Floor(amount));

    public static Rial operator +(Rial left, Rial right) => new(left.Amount + right.Amount);
    public static Rial operator -(Rial left, Rial right) => new(left.Amount - right.Amount);
    public static Rial operator -(Rial value) => new(-value.Amount);
    public static bool operator <(Rial left, Rial right) => left.Amount < right.Amount;
    public static bool operator >(Rial left, Rial right) => left.Amount > right.Amount;
}

public enum PracticeOptionSide
{
    Call,
    Put
}

/// <summary>The listed contract an order or position refers to, with its terms at that moment.</summary>
public sealed record PracticeContract
{
    /// <param name="underlyingInstrumentId">Identity of the underlying, for its price at expiry.</param>
    /// <param name="underlyingIsFund">A fund unit pays no transfer tax when it is delivered.</param>
    public PracticeContract(
        Guid instrumentId,
        string symbol,
        Guid underlyingInstrumentId,
        string underlyingSymbol,
        bool underlyingIsFund,
        PracticeOptionSide side,
        decimal strike,
        int size,
        DateOnly expiry)
    {
        if (instrumentId == Guid.Empty) throw new ArgumentException("A contract has an identity.", nameof(instrumentId));
        if (underlyingInstrumentId == Guid.Empty)
            throw new ArgumentException("An underlying has an identity.", nameof(underlyingInstrumentId));
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(underlyingSymbol);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(strike);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        InstrumentId = instrumentId;
        Symbol = symbol;
        UnderlyingInstrumentId = underlyingInstrumentId;
        UnderlyingSymbol = underlyingSymbol;
        UnderlyingIsFund = underlyingIsFund;
        Side = side;
        Strike = strike;
        Size = size;
        Expiry = expiry;
    }

    public Guid InstrumentId { get; }
    public string Symbol { get; }
    public Guid UnderlyingInstrumentId { get; }
    public string UnderlyingSymbol { get; }
    public bool UnderlyingIsFund { get; }
    public PracticeOptionSide Side { get; }
    public decimal Strike { get; }
    public int Size { get; }
    public DateOnly Expiry { get; }

    public bool HasTerms(decimal strike, int size, DateOnly expiry) => Strike == strike && Size == size && Expiry == expiry;

    public PracticeContract WithTerms(decimal strike, int size, DateOnly expiry) =>
        new(InstrumentId, Symbol, UnderlyingInstrumentId, UnderlyingSymbol, UnderlyingIsFund, Side, strike, size, expiry);
}

/// <summary>A moment with its Tehran date and time, given by the caller: no rule of the practice reads a clock.</summary>
public readonly record struct PracticeMoment(DateTimeOffset Instant, DateOnly Date, TimeOnly Time)
{
    /// <summary>True at or after <paramref name="time"/> of <paramref name="date"/>.</summary>
    public bool IsAtOrAfter(DateOnly date, TimeOnly time) => Date > date || (Date == date && Time >= time);
}

/// <summary>Both sides of level 1.</summary>
public sealed record PracticeLevel(decimal? Bid, long? BidDepth, decimal? Ask, long? AskDepth);

/// <summary>What the market data of one contract says about one trading date, after the close.</summary>
/// <param name="Price">The market price of the date's basis; null when there was none. Never a model value.</param>
/// <param name="Usable">The row is an end-of-day row computed in its window (see <see cref="PracticeCalendar"/>).</param>
public sealed record PracticeDayQuote(
    Guid ContractInstrumentId,
    DateOnly TradingDate,
    decimal Strike,
    int Size,
    DateOnly Expiry,
    decimal? Price,
    PracticeLevel Level,
    bool Halted,
    bool Usable);

/// <summary>Everything the end-of-day step of one trading date needs.</summary>
/// <param name="Quotes">By contract; a contract without a row is absent.</param>
/// <param name="UnderlyingPrices">By underlying instrument, from usable rows of the date only.</param>
public sealed record PracticeDay(
    DateOnly Date,
    IReadOnlyDictionary<Guid, PracticeDayQuote> Quotes,
    IReadOnlyDictionary<Guid, decimal> UnderlyingPrices);

/// <summary>A contract's stored level 1 right after a successful order-book sync, with what shows that it is today's.</summary>
/// <param name="ObservedAt">When the stored level last changed; the sync leaves an unchanged level alone.</param>
/// <param name="ProviderTime">The provider's time of the level's last change; it carries no date.</param>
/// <param name="UnderlyingQuotedOn">Trading date of the underlying's latest quote.</param>
public sealed record PracticeBook(
    Guid ContractInstrumentId,
    decimal Strike,
    int Size,
    DateOnly Expiry,
    PracticeLevel Level,
    PracticeMoment ObservedAt,
    TimeOnly ProviderTime,
    DateOnly? UnderlyingQuotedOn,
    bool Halted)
{
    /// <summary>The first provider time that belongs to a session: the pre-opening starts at 08:45.</summary>
    public static readonly TimeOnly FirstProviderTime = new(8, 45);

    /// <summary>
    /// The guard of design D3 against a book of an earlier day: the underlying has a quote dated today, the level changed
    /// today, and its provider time lies between the pre-opening and the sync's start.
    /// </summary>
    public bool IsCurrent(PracticeMoment syncStart) =>
        UnderlyingQuotedOn == syncStart.Date &&
        ObservedAt.Date == syncStart.Date &&
        ProviderTime >= FirstProviderTime &&
        ProviderTime <= syncStart.Time;
}

/// <summary>Fee rates of the practice: the rates of Feature 168, as fractions.</summary>
/// <param name="TransferTax">Paid on a delivered share; none for a fund unit.</param>
public sealed record PracticeFees(decimal Trade, decimal Exercise, decimal TransferTax)
{
    public decimal TransferTaxOf(PracticeContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.UnderlyingIsFund ? 0m : TransferTax;
    }
}
