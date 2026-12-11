using System.Globalization;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Feature 181: the weekly moments (Tehran) at which the scheduled run checks for new shareholder lists. Owner, Gate A
/// 2026-12-03: Saturday to Tuesday at 19:00; Wednesday's lists come out later, so Wednesday 22:00 and, while nothing new
/// is published, Thursday 00:00, Thursday 08:00, Thursday 20:00 and Friday 20:00. A moment that finds nothing new costs
/// one dated read per probe instrument, so the later moments of a week are cheap once the run has happened.
/// Iran keeps UTC+03:30 all year.
/// Change «schedule-retry» (owner, 2026-12-05): with a follow-up interval, a moment that finds nothing new is tried again
/// every interval until 24:00 Tehran of its day; the caller skips the follow-ups once a run of that moment completed.
/// Change «partial-publication» (BUG-126, owner 2026-12-08): verify moments (default Sunday to Thursday 08:00) are slots
/// too; at one of them the session the last run stored is read once more, after TSETMC has finished writing it.
/// Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): the caller skips any moment once the stored lists follow the
/// latest closed session, so the Thursday and Friday moments only act while Wednesday's lists are missing.
/// </summary>
public sealed class ShareholderAttemptSchedule
{
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public static readonly IReadOnlyList<string> DefaultSlots =
    [
        "Saturday 19:00", "Sunday 19:00", "Monday 19:00", "Tuesday 19:00",
        "Wednesday 22:00", "Thursday 00:00", "Thursday 08:00", "Thursday 20:00", "Friday 20:00"
    ];

    /// <summary>Change «partial-publication»: the morning re-read, before the market opens.</summary>
    public static readonly IReadOnlyList<string> DefaultVerifySlots =
        ["Sunday 08:00", "Monday 08:00", "Tuesday 08:00", "Wednesday 08:00", "Thursday 08:00"];

    /// <summary>Change «schedule-retry»: the owner's interval between follow-ups of a moment.</summary>
    public static readonly TimeSpan DefaultFollowUpInterval = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan MinimumFollowUpInterval = TimeSpan.FromMinutes(5);

    private readonly (DayOfWeek Day, TimeOnly Time)[] _slots;
    private readonly (DayOfWeek Day, TimeOnly Time)[] _verifySlots;

    private ShareholderAttemptSchedule(
        (DayOfWeek Day, TimeOnly Time)[] slots, TimeSpan followUpInterval, (DayOfWeek Day, TimeOnly Time)[]? verifySlots = null)
    {
        _slots = slots;
        FollowUpInterval = followUpInterval;
        _verifySlots = verifySlots ?? [];
    }

    public IReadOnlyList<(DayOfWeek Day, TimeOnly Time)> Slots => _slots;

    /// <summary>Zero: no follow-ups, each moment is tried once.</summary>
    public TimeSpan FollowUpInterval { get; }

    /// <summary>
    /// The same moments, each followed by a try every <paramref name="interval"/> until 24:00 Tehran of its day.
    /// Zero turns follow-ups off; otherwise at least <see cref="MinimumFollowUpInterval"/> and at most a day.
    /// </summary>
    public ShareholderAttemptSchedule WithFollowUps(TimeSpan interval)
    {
        if (interval != TimeSpan.Zero && (interval < MinimumFollowUpInterval || interval > TimeSpan.FromDays(1)))
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "A follow-up interval is zero or 5 minutes to a day.");
        return new ShareholderAttemptSchedule(_slots, interval, _verifySlots);
    }

    /// <summary>
    /// Change «partial-publication»: the same moments plus the moments of <paramref name="verify"/>, which become the
    /// verify moments (<see cref="IsVerifySlot"/>). A moment in both lists is one slot.
    /// </summary>
    public ShareholderAttemptSchedule WithVerifySlots(ShareholderAttemptSchedule verify) =>
        new([.. _slots.Concat(verify._slots).Distinct()], FollowUpInterval, [.. verify._slots]);

    public IReadOnlyList<(DayOfWeek Day, TimeOnly Time)> VerifySlots => _verifySlots;

    /// <summary>Change «partial-publication»: the slot moment is one of the verify moments (Tehran day and time).</summary>
    public bool IsVerifySlot(DateTimeOffset slot)
    {
        var local = slot.ToOffset(TehranOffset);
        var time = TimeOnly.FromDateTime(local.DateTime);
        return _verifySlots.Any(item => item.Day == local.DayOfWeek && item.Time == time);
    }

    /// <summary>Each slot is «Day HH:mm» with an English day name. False for an empty list or any invalid entry.</summary>
    public static bool TryParse(IEnumerable<string>? slots, out ShareholderAttemptSchedule schedule)
    {
        schedule = new ShareholderAttemptSchedule([], TimeSpan.Zero);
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
        schedule = new ShareholderAttemptSchedule([.. parsed.Distinct()], TimeSpan.Zero);
        return true;
    }

    /// <summary>
    /// The latest slot moment at or before <paramref name="now"/> and later than <paramref name="now"/> minus
    /// <paramref name="window"/>; null when none. A slot missed while the worker was down runs once inside the window.
    /// </summary>
    public DateTimeOffset? DueSlot(DateTimeOffset now, TimeSpan window) => DueAttempt(now, window)?.Moment;

    /// <summary>
    /// The latest moment, slot or follow-up, at or before <paramref name="now"/> and later than <paramref name="now"/> minus
    /// <paramref name="window"/>; null when none. Follow-ups are due only before the end of their slot's Tehran day, so a
    /// worker that was down past midnight catches up the slot itself, not its last follow-up.
    /// </summary>
    public ShareholderAttempt? DueAttempt(DateTimeOffset now, TimeSpan window)
    {
        ShareholderAttempt? latest = null;
        foreach (var slot in _slots)
        {
            var slotMoment = LatestAtOrBefore(slot, now);
            var moment = slotMoment;
            if (FollowUpInterval > TimeSpan.Zero && now < EndOfTehranDay(slotMoment))
                moment = slotMoment + FollowUpInterval * FollowUpsSince(slotMoment, now);
            // BUG-144: when a slot and another slot's follow-up fall on the same moment (Thursday 08:00 and the 08:00
            // follow-up of Thursday 00:00), the moment is the slot's own, so a verify slot is seen as one.
            if (moment > now - window &&
                (latest is null || moment > latest.Moment || (moment == latest.Moment && moment == slotMoment)))
                latest = new ShareholderAttempt(moment, slotMoment);
        }

        return latest;
    }

    /// <summary>The first slot moment after <paramref name="now"/>.</summary>
    public DateTimeOffset NextSlot(DateTimeOffset now) =>
        _slots.Select(slot => LatestAtOrBefore(slot, now).AddDays(7)).Min();

    /// <summary>
    /// The first follow-up after <paramref name="now"/> of a slot whose day has not ended, with that slot; null when
    /// follow-ups are off or none is left today.
    /// </summary>
    public ShareholderAttempt? NextFollowUp(DateTimeOffset now)
    {
        if (FollowUpInterval <= TimeSpan.Zero) return null;
        ShareholderAttempt? first = null;
        foreach (var slot in _slots)
        {
            var slotMoment = LatestAtOrBefore(slot, now);
            var moment = slotMoment + FollowUpInterval * (FollowUpsSince(slotMoment, now) + 1);
            if (moment < EndOfTehranDay(slotMoment) && (first is null || moment < first.Moment))
                first = new ShareholderAttempt(moment, slotMoment);
        }

        return first;
    }

    private long FollowUpsSince(DateTimeOffset slotMoment, DateTimeOffset now) =>
        (now - slotMoment).Ticks / FollowUpInterval.Ticks;

    private static DateTimeOffset EndOfTehranDay(DateTimeOffset moment)
    {
        var local = moment.ToOffset(TehranOffset);
        return new DateTimeOffset(DateOnly.FromDateTime(local.DateTime).AddDays(1).ToDateTime(TimeOnly.MinValue), TehranOffset);
    }

    private static DateTimeOffset LatestAtOrBefore((DayOfWeek Day, TimeOnly Time) slot, DateTimeOffset now)
    {
        var local = now.ToOffset(TehranOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        var back = ((int)date.DayOfWeek - (int)slot.Day + 7) % 7;
        var moment = new DateTimeOffset(date.AddDays(-back).ToDateTime(slot.Time), TehranOffset);
        return moment > now ? moment.AddDays(-7) : moment;
    }
}

/// <summary>Change «schedule-retry»: a moment to try and the configured slot it belongs to (the same for the slot itself).</summary>
public sealed record ShareholderAttempt(DateTimeOffset Moment, DateTimeOffset Slot)
{
    public bool IsFollowUp => Moment != Slot;
}
