using FinancialCopilot.Domain.Financial.MarketCalendar;

namespace FinancialCopilot.Domain.OptionPractice;

/// <summary>
/// Trading days of the practice (Feature 174, OQ-245): Saturday to Wednesday, from 09:00 to the close of
/// <see cref="TehranMarketHours"/> (Feature 207: 12:30 until 1405/10/07, 13:00 from 1405/10/08) Tehran time. Holidays are
/// not stored, so a holiday is a session day without data and an order waits for the next date with data. All times are
/// Tehran wall-clock times given by the caller; nothing here reads a clock.
/// </summary>
public static class PracticeCalendar
{
    public static readonly TimeOnly SessionOpen = new(9, 0);

    /// <summary>How long before the close the order cut-off is (12:00 for a 12:30 close, 12:30 for a 13:00 close).</summary>
    public static readonly TimeSpan OrderCutOffBeforeClose = TimeSpan.FromMinutes(30);

    public static TimeOnly SessionCloseOn(DateOnly date) => TehranMarketHours.On(date).Close;

    /// <summary>
    /// An order created at or after this time of <paramref name="date"/> belongs to the next session day; from this time
    /// of a date on, what will be judged on that date can no longer be withdrawn.
    /// </summary>
    public static TimeOnly OrderCutOffOn(DateOnly date) => SessionCloseOn(date).Add(-OrderCutOffBeforeClose);

    /// <summary>A buy is refused when the underlying has no quote in this many session days.</summary>
    public const int MaximumSessionsWithoutQuote = 5;

    public static bool IsSessionDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    public static DateOnly NextSessionDay(DateOnly date)
    {
        do date = date.AddDays(1);
        while (!IsSessionDay(date));
        return date;
    }

    /// <summary>The date on which an order created at this moment is judged for the first time.</summary>
    public static DateOnly TradingDateOf(DateOnly date, TimeOnly time) =>
        IsSessionDay(date) && time < OrderCutOffOn(date) ? date : NextSessionDay(date);

    public static DateOnly TradingDateOf(PracticeMoment moment) => TradingDateOf(moment.Date, moment.Time);

    public static bool IsInSession(PracticeMoment moment) =>
        IsSessionDay(moment.Date) && moment.Time >= SessionOpen && moment.Time <= SessionCloseOn(moment.Date);

    /// <summary>True when at most five session days have passed since the last quote, <paramref name="date"/> included.</summary>
    public static bool IsRecentlyQuoted(DateOnly? quotedOn, DateOnly date)
    {
        if (quotedOn is not { } quoted) return false;
        var sessions = 0;
        for (var day = date; day > quoted; day = day.AddDays(-1))
            if (IsSessionDay(day) && ++sessions > MaximumSessionsWithoutQuote)
                return false;
        return true;
    }

    /// <summary>
    /// A row of <paramref name="tradingDate"/> may be used only when it was computed after that day's close and before
    /// the next session opened; computed later it may hold the next session's book (BUG-073).
    /// </summary>
    public static bool IsComputedInItsWindow(DateOnly tradingDate, DateOnly computedDate, TimeOnly computedTime)
    {
        var computed = computedDate.ToDateTime(computedTime);
        return computed >= tradingDate.ToDateTime(SessionCloseOn(tradingDate)) &&
               computed < NextSessionDay(tradingDate).ToDateTime(SessionOpen);
    }

    /// <summary>
    /// True when a session day from <paramref name="first"/> on is past its cut-off and its end-of-day step can still
    /// come: its night is not over, or its data is stored. Withdrawing then would be withdrawing after seeing the close.
    /// </summary>
    /// <param name="first">The first date not processed yet.</param>
    /// <param name="datesWithData">Dates with usable end-of-day data from <paramref name="first"/> on.</param>
    public static bool IsAwaitingJudgement(DateOnly first, PracticeMoment now, IReadOnlyCollection<DateOnly> datesWithData)
    {
        ArgumentNullException.ThrowIfNull(datesWithData);
        if (datesWithData.Any(date => date >= first && now.IsAtOrAfter(date, OrderCutOffOn(date)))) return true;
        var latest = now.Date;
        while (!IsSessionDay(latest) || !now.IsAtOrAfter(latest, OrderCutOffOn(latest))) latest = latest.AddDays(-1);
        return latest >= first && !now.IsAtOrAfter(NextSessionDay(latest), SessionOpen);
    }
}
