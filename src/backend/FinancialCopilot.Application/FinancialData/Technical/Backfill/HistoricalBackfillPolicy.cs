using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.Technical.Backfill;

/// <summary>Daily values of one instrument as stored or as the provider returns them; null means unknown.</summary>
public sealed record DailyTradeValues(
    decimal? Close,
    decimal? Last,
    decimal? Yesterday,
    decimal? First,
    decimal? Min,
    decimal? Max,
    decimal? Volume);

/// <summary>A market-time window (Tehran) in which the backfill does not call the provider.</summary>
public sealed record QuietWindow(TimeOnly Start, TimeOnly End)
{
    public bool Contains(TimeOnly time) => time >= Start && time < End;
}

/// <summary>
/// Pure rules of the historical backfill (Feature 199 phase 0, B2): date range, trading-day walk, quiet windows and
/// the comparison that turns a differing stored value into a discrepancy instead of an overwrite.
/// </summary>
public static class HistoricalBackfillPolicy
{
    /// <summary>1395/01/01, the start the owner chose from the probe report (OQ-476, 2026-12-11).</summary>
    public static readonly DateOnly DefaultFrom = new(2016, 3, 20);

    /// <summary>Earliest date accepted at all; the probe found nothing worth asking for before 1387.</summary>
    public static readonly DateOnly EarliestAllowed = new(2008, 3, 20);

    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    /// <summary>Market (Tehran) date of an instant. Iran has had no daylight saving since 2022.</summary>
    public static DateOnly TehranDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(instant.ToOffset(TehranOffset).DateTime);

    public static TimeOnly TehranTime(DateTimeOffset instant) =>
        TimeOnly.FromDateTime(instant.ToOffset(TehranOffset).DateTime);

    /// <summary>Thursday and Friday: no session.</summary>
    public static bool IsWeekend(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday;

    /// <summary>
    /// Resolves and validates the range. The default end is the day before the direct feed's first stored day (so the
    /// backfill fills only what the feed never read), or yesterday when the feed has stored nothing. The end may not
    /// be today or later: today's rows belong to the live feed.
    /// </summary>
    public static (DateOnly From, DateOnly To, string? Error) ResolveRange(
        HistoricalBackfillRequest request,
        DateOnly? firstDirectFeedDate,
        DateOnly tehranToday)
    {
        ArgumentNullException.ThrowIfNull(request);
        var from = request.From ?? DefaultFrom;
        var to = request.To ?? (firstDirectFeedDate is { } first ? first.AddDays(-1) : tehranToday.AddDays(-1));
        if (from < EarliestAllowed)
            return (from, to, $"From must not be before {EarliestAllowed:yyyy-MM-dd}.");
        if (to >= tehranToday)
            return (from, to, "To must be before today (Tehran); today's rows belong to the live feed.");
        if (from > to)
            return (from, to, "From must not be after To.");
        return (from, to, null);
    }

    /// <summary>The next weekday to read after <paramref name="cursor"/> (or from <paramref name="from"/> when nothing was read).</summary>
    public static DateOnly NextDate(DateOnly? cursor, DateOnly from)
    {
        var date = cursor?.AddDays(1) ?? from;
        while (IsWeekend(date))
            date = date.AddDays(1);
        return date;
    }

    /// <summary>Parses windows written as "HH:mm-HH:mm" (Tehran). Throws on a malformed or empty window.</summary>
    public static IReadOnlyList<QuietWindow> ParseQuietWindows(IEnumerable<string> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        var parsed = new List<QuietWindow>();
        foreach (var text in windows)
        {
            var parts = text.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 ||
                !TimeOnly.TryParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
                !TimeOnly.TryParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ||
                end <= start)
                throw new FormatException($"Quiet window '{text}' must be HH:mm-HH:mm with the end after the start.");
            parsed.Add(new QuietWindow(start, end));
        }

        return parsed;
    }

    /// <summary>True on a trading weekday (Saturday to Wednesday) inside one of the windows.</summary>
    public static bool IsQuiet(DateTimeOffset utcNow, IReadOnlyList<QuietWindow> windows)
    {
        if (IsWeekend(TehranDate(utcNow)))
            return false;
        var time = TehranTime(utcNow);
        return windows.Any(window => window.Contains(time));
    }

    /// <summary>
    /// Fields whose stored and provider values are both known and differ. A value missing on one side (for example
    /// open/high/low on rows stored before Feature 169) is not a discrepancy.
    /// </summary>
    public static IReadOnlyList<(string Field, decimal Stored, decimal Provider)> Compare(
        DailyTradeValues stored,
        DailyTradeValues provider)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(provider);
        var differences = new List<(string, decimal, decimal)>();
        Add(nameof(DailyTradeValues.Close), stored.Close, provider.Close);
        Add(nameof(DailyTradeValues.Last), stored.Last, provider.Last);
        Add(nameof(DailyTradeValues.Yesterday), stored.Yesterday, provider.Yesterday);
        Add(nameof(DailyTradeValues.First), stored.First, provider.First);
        Add(nameof(DailyTradeValues.Min), stored.Min, provider.Min);
        Add(nameof(DailyTradeValues.Max), stored.Max, provider.Max);
        Add(nameof(DailyTradeValues.Volume), stored.Volume, provider.Volume);
        return differences;

        void Add(string field, decimal? a, decimal? b)
        {
            if (a is { } left && b is { } right && left != right)
                differences.Add((field, left, right));
        }
    }
}
