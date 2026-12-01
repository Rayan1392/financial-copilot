namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;

/// <summary>
/// Today's trade figures of one instrument. Field names of the provider's page script in comments.
/// </summary>
public sealed record MarketWatchPriceRow(
    long InsCode,
    TimeOnly Time,        // heven (HHmmss): time of the instrument's last event
    decimal First,        // pf
    decimal Closing,      // pc
    decimal Last,         // pl
    long TradeCount,      // tno
    decimal Volume,       // tvol
    decimal Value,        // tval
    decimal Min,          // pmin
    decimal Max)          // pmax
{
    public bool TradedToday => TradeCount > 0;

    /// <summary>The provider's cursor form of <see cref="Time"/>.</summary>
    public int TimeAsNumber => Time.Hour * 10000 + Time.Minute * 100 + Time.Second;
}

/// <summary>The 26-field row of a full read: master data, band and today's figures.</summary>
public sealed record MarketWatchInstrumentRow(
    long InsCode,
    string Isin,            // iid
    string Symbol,          // l18
    string Name,            // l30
    decimal Yesterday,      // py
    int Flow,               // flow
    decimal? UpperLimit,    // tmax
    decimal? LowerLimit,    // tmin
    decimal? Quantity,      // z: issued shares or units; the contract size for options and futures
    int TypeCode,           // yval
    MarketWatchPriceRow Price)
{
    /// <summary>Type codes of option and futures contracts, where <see cref="Quantity"/> is a contract size.</summary>
    private static readonly HashSet<int> DerivativeTypeCodes = [304, 311, 312, 320, 321];

    /// <summary>ISIN prefixes of listed options: calls and puts of the two exchanges.</summary>
    private static readonly string[] OptionIsinPrefixes = ["IRO9", "IROF", "IROA", "IROB"];

    public bool IsDerivativeContract =>
        DerivativeTypeCodes.Contains(TypeCode) ||
        OptionIsinPrefixes.Any(prefix => Isin.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One order-book level. Zero price or volume means no order on that side.</summary>
public sealed record MarketWatchBookLevel(
    long InsCode,
    int Level,            // 1..5
    int AskOrderCount,    // zo
    int BidOrderCount,    // zd
    decimal BidPrice,     // pd
    decimal AskPrice,     // po
    long BidVolume,       // qd
    long AskVolume);      // qo

/// <summary>A parsed answer of MarketWatchInit or MarketWatchPlus.</summary>
public sealed record MarketWatchAnswer(
    IReadOnlyList<MarketWatchInstrumentRow> Instruments,
    IReadOnlyList<MarketWatchPriceRow> PriceChanges,
    IReadOnlyList<MarketWatchBookLevel> Levels,
    long RefId,
    int RowsSkipped)
{
    public int RowsRead => Instruments.Count + PriceChanges.Count + Levels.Count;
}

/// <summary>Either an answer or the reason the whole answer was refused.</summary>
public sealed record MarketWatchParseResult(MarketWatchAnswer? Answer, string? Refusal)
{
    public static MarketWatchParseResult Refuse(string reason) => new(null, reason);
}

/// <summary>The one-instrument answer: the only place the provider states a date.</summary>
public sealed record MarketWatchInstrumentDate(long InsCode, DateOnly Date, TimeOnly Time);
