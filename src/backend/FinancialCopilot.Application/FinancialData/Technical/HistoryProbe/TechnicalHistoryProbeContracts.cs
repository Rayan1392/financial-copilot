namespace FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;

/// <summary>
/// Feature 199 phase 0, step A1–A2: a read-only probe of how far back the provider serves daily trades
/// (with open/high/low) and index values, and whether a base-volume column is published. It writes nothing;
/// its report is what the owner uses to fix the backfill depth (OQ-476).
/// </summary>
public interface ITechnicalHistorySource
{
    /// <summary>Daily trades of one market flow on one date, summarised (no rows are kept).</summary>
    Task<DailyTradeSample> GetDailyTradeSampleAsync(DateOnly date, byte flow, CancellationToken cancellationToken);

    /// <summary>Daily index values on one date, summarised.</summary>
    Task<DailyIndexSample> GetDailyIndexSampleAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>Column names of one provider response (for example <c>Instrument</c> of flow 1).</summary>
    Task<IReadOnlyList<string>> GetResponseColumnsAsync(string method, byte flow, CancellationToken cancellationToken);
}

/// <param name="Rows">Rows returned.</param>
/// <param name="Instruments">Distinct instrument codes.</param>
/// <param name="RowsWithOhlc">Rows whose first, minimum and maximum prices are all positive.</param>
/// <param name="RowsWithClose">Rows with a positive closing price.</param>
/// <param name="RowsWithLast">Rows with a positive last-trade price.</param>
public sealed record DailyTradeSample(int Rows, int Instruments, int RowsWithOhlc, int RowsWithClose, int RowsWithLast);

/// <param name="Rows">Index rows returned.</param>
/// <param name="RowsWithHighLow">Rows with both a high and a low value.</param>
public sealed record DailyIndexSample(int Rows, int RowsWithHighLow);

/// <param name="Earliest">Oldest date to sample; defaults to <see cref="TechnicalHistoryProbe.DefaultEarliest"/>.</param>
/// <param name="Latest">Newest date to sample; defaults to yesterday (Tehran).</param>
/// <param name="SamplesPerYear">Sample dates per Jalali year (1–12), evenly spaced through the year.</param>
/// <param name="Flows">Market flows for daily trades; defaults to 0–7 as the live feed reads them.</param>
/// <param name="MaxCalls">Hard limit on provider calls in one run.</param>
/// <param name="DelayBetweenCallsMs">Pause between provider calls.</param>
public sealed record TechnicalHistoryProbeRequest(
    DateOnly? Earliest = null,
    DateOnly? Latest = null,
    int SamplesPerYear = 4,
    IReadOnlyList<byte>? Flows = null,
    int MaxCalls = 600,
    int DelayBetweenCallsMs = 500,
    bool IncludeIndices = true,
    bool IncludeColumnCheck = true);

public sealed record FlowSampleResult(byte Flow, DailyTradeSample? Sample, string? Error);

/// <param name="RequestedDate">The planned sample date.</param>
/// <param name="TradingDate">The first date on or after it (up to a few weekdays) where the probe flow had rows; null when none.</param>
public sealed record ProbeDateResult(
    DateOnly RequestedDate,
    DateOnly? TradingDate,
    string? JalaliDate,
    IReadOnlyList<FlowSampleResult> Flows,
    DailyIndexSample? Indices,
    string? IndexError);

/// <summary>One flow in one Jalali year, summed over that year's sample dates.</summary>
public sealed record YearFlowSummary(
    int JalaliYear,
    byte Flow,
    int SampleDates,
    int DatesWithRows,
    int Rows,
    int RowsWithOhlc,
    decimal? OhlcCompletenessPercent,
    int Errors);

public sealed record YearIndexSummary(int JalaliYear, int SampleDates, int DatesWithRows, int Rows, int RowsWithHighLow);

/// <param name="Method">Provider method, e.g. Instrument.</param>
/// <param name="VolumeColumns">Columns whose name mentions volume ("Vol", case-insensitive): candidates for base volume.</param>
public sealed record ResponseColumnsResult(string Method, byte Flow, IReadOnlyList<string> Columns, IReadOnlyList<string> VolumeColumns, string? Error);

public sealed record TechnicalHistoryProbeReport(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    TechnicalHistoryProbeRequest Request,
    int CallsMade,
    bool StoppedAtCallLimit,
    bool Cancelled,
    DateOnly? EarliestDateWithTrades,
    DateOnly? EarliestDateWithOhlc,
    DateOnly? EarliestDateWithIndices,
    IReadOnlyList<YearFlowSummary> Years,
    IReadOnlyList<YearIndexSummary> IndexYears,
    IReadOnlyList<ProbeDateResult> Dates,
    IReadOnlyList<ResponseColumnsResult> Columns);

public enum TechnicalHistoryProbeStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid,
    NotOperational
}

public sealed record TechnicalHistoryProbeStatus(bool Running, TechnicalHistoryProbeReport? Report, string? Error);

/// <summary>Runs one probe at a time in the background; the admin endpoint starts, reads and cancels it.</summary>
public interface ITechnicalHistoryProbeRunner
{
    TechnicalHistoryProbeStatus Status { get; }

    (TechnicalHistoryProbeStartOutcome Outcome, string? Reason) Start(TechnicalHistoryProbeRequest request, string actor);

    bool Cancel();
}
