using System.Globalization;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Feature 181: the weekly moments (Tehran) at which the scheduled run checks for new shareholder lists. Owner, Gate A
/// 2026-12-03: Saturday to Tuesday at 19:00; Wednesday's lists come out later, so Wednesday 22:00 and, while nothing new
/// is published, Thursday 00:00, Thursday 08:00, Thursday 20:00 and Friday 20:00. A moment that finds nothing new costs
/// one dated read per probe instrument, so the later moments of a week are cheap once the run has happened.
/// Iran keeps UTC+03:30 all year.
/// </summary>
public sealed class ShareholderAttemptSchedule
{
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static readonly IReadOnlyList<string> DefaultSlots =
    [
        "Saturday 19:00", "Sunday 19:00", "Monday 19:00", "Tuesday 19:00",
        "Wednesday 22:00", "Thursday 00:00", "Thursday 08:00", "Thursday 20:00", "Friday 20:00"
    ];

    private readonly (DayOfWeek Day, TimeOnly Time)[] _slots;

    private ShareholderAttemptSchedule((DayOfWeek Day, TimeOnly Time)[] slots) => _slots = slots;

    public IReadOnlyList<(DayOfWeek Day, TimeOnly Time)> Slots => _slots;

    /// <summary>Each slot is «Day HH:mm» with an English day name. False for an empty list or any invalid entry.</summary>
    public static bool TryParse(IEnumerable<string>? slots, out ShareholderAttemptSchedule schedule)
    {
        schedule = new ShareholderAttemptSchedule([]);
        var parsed = new List<(DayOfWeek, TimeOnly)>();
        foreach (var slot in slots ?? [])
        {
            var parts = (slot ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 ||
                !Enum.TryParse<DayOfWeek>(parts[0], ignoreCase: false, out var day) ||
                !Enum.IsDefined(day) || int.TryParse(parts[0], out _) ||
                !TimeOnly.TryParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                return false;
            parsed.Add((day, time));
        }

        if (parsed.Count == 0) return false;
        schedule = new ShareholderAttemptSchedule([.. parsed.Distinct()]);
        return true;
    }

    /// <summary>
    /// The latest slot moment at or before <paramref name="now"/> and later than <paramref name="now"/> minus
    /// <paramref name="window"/>; null when none. A slot missed while the worker was down runs once inside the window.
    /// </summary>
    public DateTimeOffset? DueSlot(DateTimeOffset now, TimeSpan window)
    {
        DateTimeOffset? latest = null;
        foreach (var slot in _slots)
        {
            var moment = LatestAtOrBefore(slot, now);
            if (moment > now - window && (latest is null || moment > latest)) latest = moment;
        }

        return latest;
    }

    /// <summary>The first slot moment after <paramref name="now"/>.</summary>
    public DateTimeOffset NextSlot(DateTimeOffset now) =>
        _slots.Select(slot => LatestAtOrBefore(slot, now).AddDays(7)).Min();

    private static DateTimeOffset LatestAtOrBefore((DayOfWeek Day, TimeOnly Time) slot, DateTimeOffset now)
    {
        var local = now.ToOffset(TehranOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        var back = ((int)date.DayOfWeek - (int)slot.Day + 7) % 7;
        var moment = new DateTimeOffset(date.AddDays(-back).ToDateTime(slot.Time), TehranOffset);
        return moment > now ? moment.AddDays(-7) : moment;
    }
}
