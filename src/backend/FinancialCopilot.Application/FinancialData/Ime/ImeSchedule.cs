namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>A scheduled read that is due now.</summary>
public sealed record ImeScheduledRead(ImeImportKind Kind, ImeDateRange Range);

/// <summary>
/// When the IME reads run (Feature 205 Slice A): Saturday to Wednesday, an afternoon read of today and a morning read
/// of the three days before today (so Saturday's morning read covers Wednesday to Friday). A slot that succeeded today
/// does not run again; a failed slot is retried after <paramref name="retryAfter"/>, at most <paramref name="maxAttempts"/> times a day.
/// </summary>
public static class ImeSchedule
{
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static readonly TimeSpan StaleRunningAfter = TimeSpan.FromMinutes(30);

    public static DateOnly TehranDate(DateTimeOffset instant) => DateOnly.FromDateTime(instant.ToOffset(TehranOffset).DateTime);

    public static TimeOnly TehranTime(DateTimeOffset instant) => TimeOnly.FromDateTime(instant.ToOffset(TehranOffset).DateTime);

    /// <summary>Thursday and Friday have no IME session.</summary>
    public static bool IsTradingWeekday(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    public static ImeDateRange RangeOf(ImeImportKind kind, DateOnly tehranToday) => kind switch
    {
        ImeImportKind.ScheduledAfternoon => new ImeDateRange(tehranToday, tehranToday),
        ImeImportKind.ScheduledMorning => new ImeDateRange(tehranToday.AddDays(-3), tehranToday.AddDays(-1)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only scheduled kinds have a fixed range.")
    };

    /// <summary>Whether a slot is due, given the attempts already made today (status and start time).</summary>
    public static bool IsDue(
        DateTimeOffset now,
        TimeOnly slotTime,
        IReadOnlyList<(ImeImportStatus Status, DateTimeOffset StartedAt)> attemptsToday,
        TimeSpan retryAfter,
        int maxAttempts)
    {
        ArgumentNullException.ThrowIfNull(attemptsToday);
        var today = TehranDate(now);
        if (!IsTradingWeekday(today) || TehranTime(now) < slotTime)
            return false;
        // A request left Running by a crash stops blocking the slot after StaleRunningAfter.
        if (attemptsToday.Any(attempt => attempt.Status == ImeImportStatus.Succeeded ||
                                         attempt.Status == ImeImportStatus.Running && now - attempt.StartedAt < StaleRunningAfter))
            return false;
        if (attemptsToday.Count >= maxAttempts)
            return false;
        return attemptsToday.Count == 0 || now - attemptsToday.Max(attempt => attempt.StartedAt) >= retryAfter;
    }
}
