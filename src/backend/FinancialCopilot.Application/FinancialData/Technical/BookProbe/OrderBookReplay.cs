using FinancialCopilot.Domain.Financial.MarketCalendar;

namespace FinancialCopilot.Application.FinancialData.Technical.BookProbe;

/// <summary>
/// Pure rules for TSETMC's per-day order-book feed. Each event lists only the levels that changed; the other levels
/// keep their last value, so the book at a moment is rebuilt by replaying events in <see cref="BookEventRow.RefId"/>
/// order. A queue («صف خرید» / «صف فروش») is the best bid at or above the day's upper limit with no tradable ask (or the
/// mirror at the lower limit); asks above the upper limit (bids below the lower one) cannot trade that day and are ignored.
/// </summary>
public static class OrderBookReplay
{
    /// <summary>
    /// Continuous trading of shares ends at the day's close (12:30 Tehran until 1405/10/07, 13:00 from 1405/10/08,
    /// Feature 207) as HHmmss; later events are orders for the next session.
    /// </summary>
    public static int SessionCloseOn(DateOnly date)
    {
        var close = TehranMarketHours.On(date).Close;
        return close.Hour * 10_000 + close.Minute * 100 + close.Second;
    }

    public const string BuyQueue = "BuyQueue";
    public const string SellQueue = "SellQueue";

    /// <summary>Number of distinct events (snapshots) in the feed.</summary>
    public static int CountSnapshots(IReadOnlyList<BookEventRow> rows) => rows.Select(row => row.RefId).Distinct().Count();

    /// <summary>
    /// The five levels after the last event at or before <paramref name="close"/> (HHmmss), with that event's time; null
    /// when no event happened by then.
    /// </summary>
    public static (int Time, IReadOnlyList<BookEventRow> Levels)? BookAt(IReadOnlyList<BookEventRow> rows, int close)
    {
        var state = new SortedDictionary<int, BookEventRow>();
        int? time = null;
        foreach (var group in rows.Where(row => row.Time <= close).GroupBy(row => row.RefId).OrderBy(group => group.Key))
        {
            foreach (var row in group)
                state[row.Level] = row;
            time = group.First().Time;
        }

        return time is null ? null : (time.Value, state.Values.ToArray());
    }

    /// <summary>The price limits in force on <paramref name="date"/> (latest record of that day), or nulls when none is served.</summary>
    public static (decimal? Upper, decimal? Lower) LimitsOn(IReadOnlyList<ThresholdRow> rows, DateOnly date)
    {
        var day = date.Year * 10_000 + date.Month * 100 + date.Day;
        var record = rows.Where(row => row.Date == day && row.Upper > 0 && row.Lower > 0).MaxBy(row => row.Time);
        return record is null ? (null, null) : (record.Upper, record.Lower);
    }

    public static CloseBookSummary Summarise(int time, IReadOnlyList<BookEventRow> levels, decimal? upper, decimal? lower)
    {
        var bids = levels.Where(level => level.BidVolume > 0 && level.BidPrice > 0).OrderByDescending(level => level.BidPrice).ToArray();
        var asks = levels.Where(level => level.AskVolume > 0 && level.AskPrice > 0).OrderBy(level => level.AskPrice).ToArray();
        var bestBid = bids.FirstOrDefault();
        var bestAsk = asks.FirstOrDefault();

        string? queue = null;
        long queueVolume = 0;
        if (upper is { } up && bestBid is not null && bestBid.BidPrice >= up && asks.All(ask => ask.AskPrice > up))
        {
            queue = BuyQueue;
            queueVolume = bids.Where(bid => bid.BidPrice >= up).Sum(bid => bid.BidVolume);
        }
        else if (lower is { } low && bestAsk is not null && bestAsk.AskPrice <= low && bids.All(bid => bid.BidPrice < low))
        {
            queue = SellQueue;
            queueVolume = asks.Where(ask => ask.AskPrice <= low).Sum(ask => ask.AskVolume);
        }

        return new CloseBookSummary(
            time, bestBid?.BidPrice, bestBid?.BidVolume ?? 0, bestAsk?.AskPrice, bestAsk?.AskVolume ?? 0, queue, queueVolume);
    }
}
