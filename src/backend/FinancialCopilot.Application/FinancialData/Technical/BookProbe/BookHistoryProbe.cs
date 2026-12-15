using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.Technical.BookProbe;

/// <summary>
/// Feature 199 phase 0 (read-only, before B8): for each instrument and sampled age, reads one day's order-book history
/// and price limits, rebuilds the book at the close and reports size, time span and queue evidence. Every provider
/// call is counted against <see cref="BookHistoryProbeRequest.MaxCalls"/> and paced; a failed call is recorded and
/// the probe moves on. Nothing is stored.
/// </summary>
public sealed class BookHistoryProbe(
    IBookHistorySource source,
    TimeProvider timeProvider,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>فولاد, فملی, شستا: always traded, so an empty day means the provider has no history there.</summary>
    public static readonly IReadOnlyList<long> DefaultInstruments = [46348559193224090, 35425587644337450, 2400322364771558];

    /// <summary>From yesterday to about ten years back (1395 is the backfill start, OQ-476).</summary>
    public static readonly IReadOnlyList<int> DefaultDaysBack = [0, 30, 90, 180, 365, 730, 1095, 1460, 1825, 2555, 3285, 3650];

    /// <summary>Earlier weekdays tried when a sampled day has no book (holiday, halt).</summary>
    public const int MaxHolidayAttempts = 4;

    public const int MaxCallsLimit = 2000;
    public const int MaxInstruments = 20;

    private static readonly PersianCalendar Jalali = new();
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public static string? Validate(BookHistoryProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxCalls is < 1 or > MaxCallsLimit)
            return $"MaxCalls must be 1 to {MaxCallsLimit}.";
        if (request.DelayBetweenCallsMs is < 100 or > 10_000)
            return "DelayBetweenCallsMs must be 100 to 10000.";
        if (request.InstrumentCodes is { } codes && (codes.Count is 0 or > MaxInstruments || codes.Any(code => code <= 0)))
            return $"InstrumentCodes must hold 1 to {MaxInstruments} positive codes.";
        if (request.DaysBack is { } days && (days.Count is 0 or > 40 || days.Any(day => day is < 0 or > 6000)))
            return "DaysBack must hold 1 to 40 values from 0 to 6000.";
        return null;
    }

    public async Task<BookHistoryProbeReport> RunAsync(
        BookHistoryProbeRequest request,
        Action<BookHistoryProbeReport>? progress,
        CancellationToken cancellationToken)
    {
        if (Validate(request) is { } invalid)
            throw new ArgumentException(invalid, nameof(request));

        var started = timeProvider.GetUtcNow();
        var yesterday = DateOnly.FromDateTime(started.ToOffset(TehranOffset).DateTime).AddDays(-1);
        var instruments = request.InstrumentCodes ?? DefaultInstruments;
        var ages = (request.DaysBack ?? DefaultDaysBack).Distinct().Order().ToArray();
        var samples = new List<BookSampleResult>();
        var calls = 0;
        var limitReached = false;
        var cancelled = false;

        async Task<bool> PaceAsync()
        {
            if (calls >= request.MaxCalls)
            {
                limitReached = true;
                return false;
            }

            if (calls > 0)
                await _delay(TimeSpan.FromMilliseconds(request.DelayBetweenCallsMs), cancellationToken);
            calls++;
            return true;
        }

        try
        {
            foreach (var age in ages)
            {
                foreach (var instrument in instruments)
                {
                    var requested = PreviousWeekday(yesterday.AddDays(-age));
                    var candidate = requested;
                    BookDayFetch? book = null;
                    DateOnly? found = null;
                    for (var attempt = 0; attempt <= MaxHolidayAttempts; attempt++)
                    {
                        if (!await PaceAsync())
                            break;
                        book = await source.GetBestLimitsAsync(instrument, candidate, cancellationToken);
                        if (book.Rows is { Count: > 0 })
                        {
                            found = candidate;
                            break;
                        }

                        if (book.Error is not null)
                            break;
                        candidate = PreviousWeekday(candidate.AddDays(-1));
                    }

                    if (limitReached && book is null)
                        break;

                    var thresholdDate = found ?? requested;
                    ThresholdFetch? threshold = await PaceAsync()
                        ? await source.GetStaticThresholdAsync(instrument, thresholdDate, cancellationToken)
                        : null;
                    samples.Add(Sample(instrument, age, requested, found, book, threshold, thresholdDate));
                    progress?.Invoke(Report(started, null, request, calls, limitReached, false, ages, samples));
                    if (limitReached)
                        break;
                }

                if (limitReached)
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
        }

        var report = Report(started, timeProvider.GetUtcNow(), request, calls, limitReached, cancelled, ages, samples);
        progress?.Invoke(report);
        return report;
    }

    internal static BookSampleResult Sample(
        long instrument,
        int age,
        DateOnly requested,
        DateOnly? found,
        BookDayFetch? book,
        ThresholdFetch? threshold,
        DateOnly thresholdDate)
    {
        var rows = book?.Rows ?? [];
        var (upper, lower) = threshold?.Rows is { } limits ? OrderBookReplay.LimitsOn(limits, thresholdDate) : (null, null);
        CloseBookSummary? close = null;
        var sessionClose = OrderBookReplay.SessionCloseOn(found ?? requested);
        if (found is not null && OrderBookReplay.BookAt(rows, sessionClose) is { } atClose)
            close = OrderBookReplay.Summarise(atClose.Time, atClose.Levels, upper, lower);

        return new BookSampleResult(
            instrument,
            age,
            requested,
            found,
            found is { } day ? ToJalali(day) : null,
            rows.Count,
            OrderBookReplay.CountSnapshots(rows),
            rows.Count > 0 ? rows.Min(row => row.Time) : null,
            rows.Count > 0 ? rows.Max(row => row.Time) : null,
            rows.Count(row => row.Time > sessionClose),
            book?.Bytes ?? 0,
            book?.ElapsedMs ?? 0,
            upper,
            lower,
            upper is not null,
            close,
            book?.Error,
            threshold is null ? "not read (call limit)" : threshold.Error);
    }

    private static BookHistoryProbeReport Report(
        DateTimeOffset started,
        DateTimeOffset? finished,
        BookHistoryProbeRequest request,
        int calls,
        bool limitReached,
        bool cancelled,
        IReadOnlyList<int> ages,
        IReadOnlyList<BookSampleResult> samples)
    {
        var summaries = ages
            .Select(age => samples.Where(sample => sample.DaysBack == age).ToArray())
            .Where(group => group.Length > 0)
            .Select(group =>
            {
                var withBook = group.Where(sample => sample.Date is not null).ToArray();
                return new BookAgeSummary(
                    group[0].DaysBack,
                    group.Length,
                    withBook.Length,
                    group.Count(sample => sample.ThresholdForDay),
                    group.Count(sample => sample.Close?.Queue is not null),
                    withBook.Length == 0 ? 0 : (long)withBook.Average(sample => sample.Bytes),
                    withBook.Length == 0 ? 0 : (long)withBook.Average(sample => sample.ElapsedMs));
            })
            .ToArray();

        return new BookHistoryProbeReport(
            started,
            finished,
            request,
            calls,
            limitReached,
            cancelled,
            samples.Where(sample => sample.Date is not null).Select(sample => sample.Date).Min(),
            samples.Where(sample => sample.ThresholdForDay).Select(sample => (DateOnly?)(sample.Date ?? sample.RequestedDate)).Min(),
            summaries,
            samples.ToArray());
    }

    public static DateOnly PreviousWeekday(DateOnly date)
    {
        while (date.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
            date = date.AddDays(-1);
        return date;
    }

    public static string ToJalali(DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Jalali.GetYear(value):0000}/{Jalali.GetMonth(value):00}/{Jalali.GetDayOfMonth(value):00}");
    }
}
