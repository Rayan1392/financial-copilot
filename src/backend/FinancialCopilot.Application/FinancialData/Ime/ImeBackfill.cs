using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

public enum ImeBackfillRunStatus
{
    Running,
    CancelRequested,
    Cancelled,
    Completed,
    Failed
}

public enum ImeBackfillMonthStatus
{
    Pending,
    Done,
    Failed
}

/// <summary>State of one Shamsi month of one market in the backfill (kept across runs: a Done month is never read again).</summary>
public sealed record ImeBackfillMonthView(
    ImeMarket Market,
    int YearMonth,
    ImeBackfillMonthStatus Status,
    int Attempts,
    int RowsReceived,
    int RowsInserted,
    DateTimeOffset? FinishedAt,
    string? Error);

public sealed record ImeBackfillRunView(
    Guid Id,
    ImeMarket Market,
    ImeBackfillRunStatus Status,
    int FromYearMonth,
    int ToYearMonth,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? FinishedAt,
    int MonthsDone,
    int MonthsFailed,
    int MonthsRemaining,
    int RowsInserted,
    DateTimeOffset? RetryAfter,
    string? Error);

public enum ImeBackfillStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid
}

public sealed record ImeBackfillStartResult(ImeBackfillStartOutcome Outcome, ImeBackfillRunView? Run = null, string? Error = null);

/// <summary>Persistence of backfill runs and month states.</summary>
public interface IImeBackfillStore
{
    Task<ImeBackfillRunView?> ActiveRunAsync(CancellationToken cancellationToken);

    Task<ImeBackfillRunView> CreateRunAsync(ImeMarket market, int fromYearMonth, int toYearMonth, string requestedBy, DateTimeOffset at, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImeBackfillRunView>> ListRunsAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImeBackfillMonthView>> MonthsAsync(ImeMarket market, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken);

    Task<bool> RequestCancelAsync(Guid runId, CancellationToken cancellationToken);

    Task RecordMonthAsync(Guid runId, ImeMarket market, int yearMonth, ImeImportResult result, DateTimeOffset at, CancellationToken cancellationToken);

    Task FinishRunAsync(Guid runId, ImeBackfillRunStatus status, string? error, DateTimeOffset at, CancellationToken cancellationToken);

    Task SetRetryAfterAsync(Guid runId, DateTimeOffset? retryAfter, CancellationToken cancellationToken);
}

/// <summary>Settings of the backfill walk, bound by the outer layer.</summary>
public sealed record ImeBackfillSettings(
    int EarliestYearMonth,
    int MaxAttemptsPerMonth,
    TimeSpan RetryAfter,
    IReadOnlyList<(TimeOnly Start, TimeOnly End)> QuietWindowsTehran);

public enum ImeBackfillStep
{
    Idle,
    Waiting,
    Progressed,
    Finished
}

/// <summary>
/// The monthly backfill (Feature 205 FR-4): an administrator starts one run; the worker reads one Shamsi month per
/// step, newest first, down to <see cref="ImeBackfillSettings.EarliestYearMonth"/> (1400/01 by OQ-524). A run reads
/// one market (physical or export); month states are kept per market. Done months are skipped (resume), a failed month is retried later up to the attempt limit, and a cancel stops before the next
/// month. No IME call is made in a quiet window (the trading session).
/// </summary>
public sealed class ImeBackfillService(
    IImeBackfillStore store,
    ImportImeTradesUseCase importer,
    ImeBackfillSettings settings,
    TimeProvider timeProvider)
{
    /// <summary>Starts a run from <paramref name="fromYearMonth"/> (default: last month) down to the earliest month.</summary>
    public Task<ImeBackfillStartResult> StartAsync(int? fromYearMonth, string requestedBy, CancellationToken cancellationToken) =>
        StartAsync(ImeMarket.Physical, fromYearMonth, requestedBy, cancellationToken);

    /// <summary>Starts a run of one market; only one run (of any market) is active at a time.</summary>
    public async Task<ImeBackfillStartResult> StartAsync(
        ImeMarket market, int? fromYearMonth, string requestedBy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var lastFullMonth = ImeShamsiDate.PreviousMonth(ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(now)));
        var from = fromYearMonth ?? lastFullMonth;
        if (!ImeShamsiDate.IsValidYearMonth(from))
            return new ImeBackfillStartResult(ImeBackfillStartOutcome.Invalid, null, "fromYearMonth must be a Shamsi yyyyMM month, e.g. 140508.");
        if (from > lastFullMonth)
            return new ImeBackfillStartResult(ImeBackfillStartOutcome.Invalid, null, "The current month is read by the daily schedule; start from last month or earlier.");
        if (from < settings.EarliestYearMonth)
            return new ImeBackfillStartResult(ImeBackfillStartOutcome.Invalid, null, $"The backfill goes back to {settings.EarliestYearMonth} only.");

        if (await store.ActiveRunAsync(cancellationToken) is { } active)
            return new ImeBackfillStartResult(ImeBackfillStartOutcome.AlreadyRunning, active);

        var run = await store.CreateRunAsync(market, from, settings.EarliestYearMonth, requestedBy, now, cancellationToken);
        return new ImeBackfillStartResult(ImeBackfillStartOutcome.Started, run);
    }

    /// <summary>Processes at most one month of the active run.</summary>
    public async Task<ImeBackfillStep> StepAsync(CancellationToken cancellationToken)
    {
        var run = await store.ActiveRunAsync(cancellationToken);
        if (run is null) return ImeBackfillStep.Idle;

        var now = timeProvider.GetUtcNow();
        if (run.Status == ImeBackfillRunStatus.CancelRequested)
        {
            await store.FinishRunAsync(run.Id, ImeBackfillRunStatus.Cancelled, null, now, cancellationToken);
            return ImeBackfillStep.Finished;
        }

        if (InQuietWindow(now) || run.RetryAfter is { } retryAfter && retryAfter > now)
            return ImeBackfillStep.Waiting;

        var months = await store.MonthsAsync(run.Market, run.FromYearMonth, run.ToYearMonth, cancellationToken);
        var byMonth = months.ToDictionary(month => month.YearMonth);
        int? next = null;
        var exhausted = 0;
        for (var month = run.FromYearMonth; month >= run.ToYearMonth; month = ImeShamsiDate.PreviousMonth(month))
        {
            if (byMonth.TryGetValue(month, out var state))
            {
                if (state.Status == ImeBackfillMonthStatus.Done) continue;
                if (state.Attempts >= settings.MaxAttemptsPerMonth)
                {
                    exhausted++;
                    continue;
                }
            }

            next = month;
            break;
        }

        if (next is null)
        {
            var status = exhausted == 0 ? ImeBackfillRunStatus.Completed : ImeBackfillRunStatus.Failed;
            await store.FinishRunAsync(run.Id, status, exhausted == 0 ? null : $"{exhausted} month(s) failed after every attempt.", now, cancellationToken);
            return ImeBackfillStep.Finished;
        }

        var result = await importer.ExecuteAsync(run.Market, ImeShamsiDate.MonthRange(next.Value), ImeImportKind.Backfill, run.RequestedBy, cancellationToken);
        var finishedAt = timeProvider.GetUtcNow();
        await store.RecordMonthAsync(run.Id, run.Market, next.Value, result, finishedAt, cancellationToken);
        await store.SetRetryAfterAsync(run.Id, result.Status == ImeImportStatus.Succeeded ? null : finishedAt + settings.RetryAfter, cancellationToken);
        return ImeBackfillStep.Progressed;
    }

    private bool InQuietWindow(DateTimeOffset now)
    {
        if (!ImeSchedule.IsTradingWeekday(ImeSchedule.TehranDate(now))) return false;
        var time = ImeSchedule.TehranTime(now);
        return settings.QuietWindowsTehran.Any(window => time >= window.Start && time < window.End);
    }
}
