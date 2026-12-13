namespace FinancialCopilot.Application.FinancialData.Technical.BookProbe;

/// <summary>
/// Feature 199 phase 0 (before B8): a read-only probe of TSETMC's per-day order-book history
/// (<c>BestLimits/{insCode}/{yyyyMMdd}</c>) and daily price limits (<c>MarketData/GetStaticThreshold/{insCode}/{yyyyMMdd}</c>).
/// It answers how far back both are served, how large a day is, and whether the close-of-session book shows a
/// buy/sell queue («صف») against that day's limits. Nothing is stored; the owner decides B8 from the report.
/// </summary>
public interface IBookHistorySource
{
    /// <summary>All order-book events of one instrument on one day, as served (delta rows, carry-forward by level).</summary>
    Task<BookDayFetch> GetBestLimitsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Price-limit records of one instrument served for one day (that day and usually the one before).</summary>
    Task<ThresholdFetch> GetStaticThresholdAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>One order-book event row: level <see cref="Level"/> (1–5) changed at <see cref="Time"/> (HHmmss).</summary>
public sealed record BookEventRow(
    long RefId,
    int Time,
    int Level,
    long BidVolume,
    int BidOrders,
    decimal BidPrice,
    decimal AskPrice,
    int AskOrders,
    long AskVolume);

public sealed record ThresholdRow(int Date, int Time, decimal Upper, decimal Lower);

/// <param name="Rows">Null when the call failed (<see cref="Error"/> says why).</param>
public sealed record BookDayFetch(IReadOnlyList<BookEventRow>? Rows, long Bytes, long ElapsedMs, string? Error);

public sealed record ThresholdFetch(IReadOnlyList<ThresholdRow>? Rows, long Bytes, long ElapsedMs, string? Error);

/// <param name="InstrumentCodes">TSETMC instrument codes; default فولاد, فملی, شستا.</param>
/// <param name="DaysBack">Calendar days before yesterday (Tehran) to sample; a weekend or holiday moves to an earlier weekday.</param>
/// <param name="MaxCalls">Hard limit on provider calls.</param>
/// <param name="DelayBetweenCallsMs">Pause between provider calls.</param>
public sealed record BookHistoryProbeRequest(
    IReadOnlyList<long>? InstrumentCodes = null,
    IReadOnlyList<int>? DaysBack = null,
    int MaxCalls = 400,
    int DelayBetweenCallsMs = 400);

/// <summary>The rebuilt five-level book at the session close and the queue it shows.</summary>
/// <param name="BookTime">Time (HHmmss) of the last event at or before the close.</param>
/// <param name="Queue">«BuyQueue», «SellQueue» or null.</param>
public sealed record CloseBookSummary(
    int BookTime,
    decimal? BestBid,
    long BestBidVolume,
    decimal? BestAsk,
    long BestAskVolume,
    string? Queue,
    long QueueVolume);

public sealed record BookSampleResult(
    long InstrumentCode,
    int DaysBack,
    DateOnly RequestedDate,
    DateOnly? Date,
    string? JalaliDate,
    int Events,
    int Snapshots,
    int? FirstTime,
    int? LastTime,
    int EventsAfterClose,
    long Bytes,
    long ElapsedMs,
    decimal? Upper,
    decimal? Lower,
    bool ThresholdForDay,
    CloseBookSummary? Close,
    string? BookError,
    string? ThresholdError);

/// <summary>Per sampled age: how many instruments had a book and a same-day limit.</summary>
public sealed record BookAgeSummary(int DaysBack, int Samples, int WithBook, int WithThreshold, int Queues, long AverageBytes, long AverageMs);

public sealed record BookHistoryProbeReport(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    BookHistoryProbeRequest Request,
    int CallsMade,
    bool StoppedAtCallLimit,
    bool Cancelled,
    DateOnly? EarliestDateWithBook,
    DateOnly? EarliestDateWithThreshold,
    IReadOnlyList<BookAgeSummary> Ages,
    IReadOnlyList<BookSampleResult> Samples);

public enum BookHistoryProbeStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid
}

public sealed record BookHistoryProbeStatus(bool Running, BookHistoryProbeReport? Report, string? Error);

/// <summary>Runs one book probe at a time in the background; the admin endpoint starts, reads and cancels it.</summary>
public interface IBookHistoryProbeRunner
{
    BookHistoryProbeStatus Status { get; }

    (BookHistoryProbeStartOutcome Outcome, string? Reason) Start(BookHistoryProbeRequest request, string actor);

    bool Cancel();
}
