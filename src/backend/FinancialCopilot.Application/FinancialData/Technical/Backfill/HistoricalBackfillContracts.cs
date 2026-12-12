namespace FinancialCopilot.Application.FinancialData.Technical.Backfill;

/// <summary>Lifecycle of one historical backfill run (Feature 199 phase 0, step B2).</summary>
public enum HistoricalBackfillStatus
{
    /// <summary>Requested by an administrator; the worker has not picked it up yet.</summary>
    Queued,

    Running,

    /// <summary>An administrator asked to stop; the worker stops before the next date.</summary>
    CancelRequested,

    Cancelled,

    Completed,

    /// <summary>Stopped by an unexpected error or by the call budget; the cursor shows where to resume.</summary>
    Failed
}

/// <summary>
/// An administrator's backfill request. Dates are market (Tehran) dates; null means the default start (1395/01/01,
/// OQ-476) and the day before the direct feed's first stored day. <see cref="DryRun"/> reads the provider and counts
/// what would be written, writing nothing but the run row. <see cref="FillMissingOhlc"/> also completes open/high/low
/// on direct-feed rows stored without them (rows read before Feature 169's columns were filled); a stored value is
/// never changed, only an empty one filled. <see cref="ReplaceIndexValues"/> (BUG-147) replaces a stored direct-feed
/// index value that differs from the official IndexB2 close; the old value is kept as a discrepancy row.
/// </summary>
public sealed record HistoricalBackfillRequest(
    DateOnly? From = null,
    DateOnly? To = null,
    bool DryRun = true,
    bool FillMissingOhlc = false,
    bool ReplaceIndexValues = false);

/// <summary>Counters and state of a run, as the admin API shows it.</summary>
public sealed record HistoricalBackfillRunView(
    Guid Id,
    HistoricalBackfillStatus Status,
    bool DryRun,
    bool FillMissingOhlc,
    bool ReplaceIndexValues,
    DateOnly From,
    DateOnly To,
    DateOnly? Cursor,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    int Calls,
    int DatesProcessed,
    int TradingDays,
    int Holidays,
    int FailedDates,
    IReadOnlyList<DateOnly> FailedDateList,
    int TradeRowsFetched,
    int TradeRowsInserted,
    int TradeRowsExisting,
    int TradeRowsOhlcFilled,
    int IndexRowsFetched,
    int IndexRowsInserted,
    int IndexRowsExisting,
    int IndexRowsReplaced,
    int OrphanRows,
    int Discrepancies,
    int CurrentDateAttempts,
    DateTimeOffset? RetryAfter,
    string? Error);

/// <summary>A stored value that differs from what the provider returns for the same instrument and day.</summary>
public sealed record HistoricalBackfillDiscrepancyView(
    string Kind,
    long InsCode,
    DateOnly TradingDate,
    string Field,
    string ExistingProvider,
    decimal? StoredValue,
    decimal? ProviderValue);

public enum HistoricalBackfillStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid,
    NotOperational
}

public sealed record HistoricalBackfillStartResult(
    HistoricalBackfillStartOutcome Outcome,
    HistoricalBackfillRunView? Run = null,
    string? Reason = null);

/// <summary>Administrator side of the backfill: one active run at a time, durable across restarts.</summary>
public interface IHistoricalBackfillRuns
{
    Task<HistoricalBackfillStartResult> StartAsync(
        HistoricalBackfillRequest request, string requestedBy, CancellationToken cancellationToken);

    Task<IReadOnlyList<HistoricalBackfillRunView>> ListAsync(int limit, CancellationToken cancellationToken);

    Task<HistoricalBackfillRunView?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<HistoricalBackfillDiscrepancyView>> DiscrepanciesAsync(
        Guid id, int limit, CancellationToken cancellationToken);

    /// <summary>Asks the active run to stop. False when the run does not exist or has already ended.</summary>
    Task<bool> CancelAsync(Guid id, string requestedBy, CancellationToken cancellationToken);
}

/// <summary>What one worker tick did.</summary>
public enum HistoricalBackfillSliceOutcome
{
    /// <summary>No active run.</summary>
    Idle,

    /// <summary>A run is active but waits: a quiet window (market hours, live end-of-day reads) or a retry delay.</summary>
    Waiting,

    /// <summary>Dates were processed and the run has more to do.</summary>
    Progressed,

    /// <summary>The run reached a final state in this slice.</summary>
    Finished
}

/// <summary>Worker side: processes the next slice of dates of the active run.</summary>
public interface IHistoricalBackfillProcessor
{
    Task<HistoricalBackfillSliceOutcome> ProcessNextSliceAsync(CancellationToken cancellationToken);
}
