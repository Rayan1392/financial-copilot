using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;

/// <summary>
/// Feature 199 phase 0, step A (read-only): samples the provider's daily trades and index values back in time and
/// reports, per Jalali year and market flow, whether rows exist and how many carry open/high/low prices, plus the
/// column names of the instrument responses (base-volume check). Nothing is stored. Every provider call is counted
/// against <see cref="TechnicalHistoryProbeRequest.MaxCalls"/>, paced, and a failed call is recorded and skipped.
/// </summary>
public sealed class TechnicalHistoryProbe(
    ITechnicalHistorySource source,
    TimeProvider timeProvider,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>1395/01/01: about ten years back, so the report shows where history really ends.</summary>
    public static readonly DateOnly DefaultEarliest = new(2016, 3, 20);

    public static readonly IReadOnlyList<byte> DefaultFlows = [0, 1, 2, 3, 4, 5, 6, 7];

    /// <summary>Weekdays tried after a planned date that turned out to be a holiday.</summary>
    public const int MaxHolidayAttempts = 5;

    public const int MaxCallsLimit = 3000;

    /// <summary>Responses whose columns are listed (base-volume check, design §4.8).</summary>
    public static readonly IReadOnlyList<(string Method, byte Flow)> ColumnChecks =
        [("Instrument", 1), ("Instrument", 2), ("InstrumentsState", 1), ("StaticThresholds", 1)];

    private static readonly PersianCalendar Jalali = new();
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <summary>Returns null when the request is valid, otherwise the reason.</summary>
    public static string? Validate(TechnicalHistoryProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SamplesPerYear is < 1 or > 12)
            return "SamplesPerYear must be 1 to 12.";
        if (request.MaxCalls is < 1 or > MaxCallsLimit)
            return $"MaxCalls must be 1 to {MaxCallsLimit}.";
        if (request.DelayBetweenCallsMs is < 0 or > 10_000)
            return "DelayBetweenCallsMs must be 0 to 10000.";
        if (request.Earliest is { } earliest && request.Latest is { } latest && earliest > latest)
            return "Earliest must not be after Latest.";
        if (request.Flows is { } flows && (flows.Count == 0 || flows.Any(flow => flow > 7) || flows.Distinct().Count() != flows.Count))
            return "Flows must be distinct values from 0 to 7.";
        return null;
    }

    /// <summary>
    /// Planned sample dates, oldest first: <paramref name="samplesPerYear"/> dates per Jalali year, on day 15 of evenly
    /// spaced months (day 20 in Farvardin, after the Nowruz holidays), inside [earliest, latest].
    /// </summary>
    public static IReadOnlyList<DateOnly> PlanDates(DateOnly earliest, DateOnly latest, int samplesPerYear)
    {
        var dates = new List<DateOnly>();
        var firstYear = Jalali.GetYear(earliest.ToDateTime(TimeOnly.MinValue));
        var lastYear = Jalali.GetYear(latest.ToDateTime(TimeOnly.MinValue));
        for (var year = firstYear; year <= lastYear; year++)
        {
            for (var i = 0; i < samplesPerYear; i++)
            {
                var month = 1 + i * 12 / samplesPerYear;
                var day = month == 1 ? 20 : 15;
                var date = DateOnly.FromDateTime(Jalali.ToDateTime(year, month, day, 0, 0, 0, 0));
                if (date >= earliest && date <= latest)
                    dates.Add(date);
            }
        }

        return dates;
    }

    public static bool IsWeekend(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday;

    public static string ToJalali(DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);
        return $"{Jalali.GetYear(value):0000}/{Jalali.GetMonth(value):00}/{Jalali.GetDayOfMonth(value):00}";
    }

    public static int JalaliYear(DateOnly date) => Jalali.GetYear(date.ToDateTime(TimeOnly.MinValue));

    public async Task<TechnicalHistoryProbeReport> RunAsync(
        TechnicalHistoryProbeRequest request,
        Action<TechnicalHistoryProbeReport>? onProgress,
        CancellationToken cancellationToken)
    {
        if (Validate(request) is { } invalid)
            throw new ArgumentException(invalid, nameof(request));

        var startedAt = timeProvider.GetUtcNow();
        var tehranToday = DateOnly.FromDateTime(startedAt.ToOffset(TehranOffset).DateTime);
        var latest = request.Latest ?? tehranToday.AddDays(-1);
        var earliest = request.Earliest ?? DefaultEarliest;
        var flows = request.Flows ?? DefaultFlows;
        // Flow 1 (TSE) trades on every trading day, so it tells a holiday from a trading day with one call.
        var probeFlow = flows.Contains((byte)1) ? (byte)1 : flows[0];

        var budget = new CallBudget(request.MaxCalls);
        var dates = new List<ProbeDateResult>();
        var columns = new List<ResponseColumnsResult>();
        var cancelled = false;

        TechnicalHistoryProbeReport Snapshot(DateTimeOffset? finishedAt) =>
            BuildReport(startedAt, finishedAt, request, budget, cancelled, dates, columns);

        try
        {
            foreach (var planned in PlanDates(earliest, latest, request.SamplesPerYear))
            {
                if (!budget.CanCall()) break;
                dates.Add(await SampleDateAsync(planned, tehranToday.AddDays(-1), flows, probeFlow, request, budget, cancellationToken));
                onProgress?.Invoke(Snapshot(null));
            }

            if (request.IncludeColumnCheck)
            {
                foreach (var (method, flow) in ColumnChecks)
                {
                    if (!budget.CanCall()) break;
                    columns.Add(await ColumnsAsync(method, flow, request, budget, cancellationToken));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
        }

        var report = Snapshot(timeProvider.GetUtcNow());
        onProgress?.Invoke(report);
        return report;
    }

    private async Task<ProbeDateResult> SampleDateAsync(
        DateOnly planned,
        DateOnly lastWalkDay,
        IReadOnlyList<byte> flows,
        byte probeFlow,
        TechnicalHistoryProbeRequest request,
        CallBudget budget,
        CancellationToken cancellationToken)
    {
        FlowSampleResult? probeResult = null;
        DateOnly? tradingDate = null;
        var attempts = 0;
        for (var day = planned; day <= lastWalkDay && attempts < MaxHolidayAttempts && budget.CanCall(); day = day.AddDays(1))
        {
            if (IsWeekend(day)) continue;
            attempts++;
            probeResult = await TradeSampleAsync(day, probeFlow, request, budget, cancellationToken);
            if (probeResult.Sample is { Rows: > 0 })
            {
                tradingDate = day;
                break;
            }
        }

        var results = new List<FlowSampleResult>();
        if (probeResult is not null)
            results.Add(probeResult);
        if (tradingDate is not { } date)
            return new ProbeDateResult(planned, null, null, results, null, null);

        foreach (var flow in flows.Where(flow => flow != probeFlow))
        {
            if (!budget.CanCall()) break;
            results.Add(await TradeSampleAsync(date, flow, request, budget, cancellationToken));
        }

        DailyIndexSample? indices = null;
        string? indexError = null;
        if (request.IncludeIndices && budget.CanCall())
        {
            try
            {
                await BeforeCallAsync(request, budget, cancellationToken);
                indices = await source.GetDailyIndexSampleAsync(date, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                indexError = Describe(ex);
            }
        }

        return new ProbeDateResult(planned, date, ToJalali(date), results.OrderBy(result => result.Flow).ToArray(), indices, indexError);
    }

    private async Task<FlowSampleResult> TradeSampleAsync(
        DateOnly date,
        byte flow,
        TechnicalHistoryProbeRequest request,
        CallBudget budget,
        CancellationToken cancellationToken)
    {
        try
        {
            await BeforeCallAsync(request, budget, cancellationToken);
            return new FlowSampleResult(flow, await source.GetDailyTradeSampleAsync(date, flow, cancellationToken), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new FlowSampleResult(flow, null, Describe(ex));
        }
    }

    private async Task<ResponseColumnsResult> ColumnsAsync(
        string method,
        byte flow,
        TechnicalHistoryProbeRequest request,
        CallBudget budget,
        CancellationToken cancellationToken)
    {
        try
        {
            await BeforeCallAsync(request, budget, cancellationToken);
            var names = await source.GetResponseColumnsAsync(method, flow, cancellationToken);
            var volume = names.Where(name => name.Contains("Vol", StringComparison.OrdinalIgnoreCase)).ToArray();
            return new ResponseColumnsResult(method, flow, names, volume, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new ResponseColumnsResult(method, flow, [], [], Describe(ex));
        }
    }

    private async Task BeforeCallAsync(TechnicalHistoryProbeRequest request, CallBudget budget, CancellationToken cancellationToken)
    {
        if (budget.Calls > 0 && request.DelayBetweenCallsMs > 0)
            await _delay(TimeSpan.FromMilliseconds(request.DelayBetweenCallsMs), cancellationToken);
        budget.Take();
    }

    private static string Describe(Exception ex) => $"{ex.GetType().Name}: {ex.Message}";

    internal static TechnicalHistoryProbeReport BuildReport(
        DateTimeOffset startedAt,
        DateTimeOffset? finishedAt,
        TechnicalHistoryProbeRequest request,
        CallBudget budget,
        bool cancelled,
        IReadOnlyList<ProbeDateResult> dates,
        IReadOnlyList<ResponseColumnsResult> columns)
    {
        var traded = dates.Where(date => date.TradingDate is not null).ToArray();
        DateOnly? earliestTrades = traded.Select(date => date.TradingDate).Min();
        DateOnly? earliestOhlc = traded
            .Where(date => date.Flows.Any(flow => flow.Sample is { RowsWithOhlc: > 0 }))
            .Select(date => date.TradingDate)
            .Min();
        DateOnly? earliestIndices = traded
            .Where(date => date.Indices is { Rows: > 0 })
            .Select(date => date.TradingDate)
            .Min();

        var years = dates
            .SelectMany(date => date.Flows.Select(flow => (Year: JalaliYear(date.TradingDate ?? date.RequestedDate), Flow: flow)))
            .GroupBy(item => (item.Year, item.Flow.Flow))
            .OrderBy(group => group.Key.Year).ThenBy(group => group.Key.Flow)
            .Select(group =>
            {
                var samples = group.Select(item => item.Flow).ToArray();
                var rows = samples.Sum(flow => flow.Sample?.Rows ?? 0);
                var ohlc = samples.Sum(flow => flow.Sample?.RowsWithOhlc ?? 0);
                return new YearFlowSummary(
                    group.Key.Year,
                    group.Key.Flow,
                    samples.Length,
                    samples.Count(flow => flow.Sample is { Rows: > 0 }),
                    rows,
                    ohlc,
                    rows == 0 ? null : Math.Round(100m * ohlc / rows, 1),
                    samples.Count(flow => flow.Error is not null));
            })
            .ToArray();

        var indexYears = traded
            .Where(date => date.Indices is not null || date.IndexError is not null)
            .GroupBy(date => JalaliYear(date.TradingDate!.Value))
            .OrderBy(group => group.Key)
            .Select(group => new YearIndexSummary(
                group.Key,
                group.Count(),
                group.Count(date => date.Indices is { Rows: > 0 }),
                group.Sum(date => date.Indices?.Rows ?? 0),
                group.Sum(date => date.Indices?.RowsWithHighLow ?? 0)))
            .ToArray();

        return new TechnicalHistoryProbeReport(
            startedAt,
            finishedAt,
            request,
            budget.Calls,
            budget.LimitReached,
            cancelled,
            earliestTrades,
            earliestOhlc,
            earliestIndices,
            years,
            indexYears,
            dates.ToArray(),
            columns.ToArray());
    }

    internal sealed class CallBudget(int maxCalls)
    {
        public int Calls { get; private set; }

        /// <summary>True once a call was skipped because the limit was used up.</summary>
        public bool LimitReached { get; private set; }

        public bool CanCall()
        {
            if (Calls < maxCalls) return true;
            LimitReached = true;
            return false;
        }

        public void Take() => Calls++;
    }
}
