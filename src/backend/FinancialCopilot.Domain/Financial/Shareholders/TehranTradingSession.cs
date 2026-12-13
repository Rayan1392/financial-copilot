namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): the Tehran exchanges trade Saturday to Wednesday and close
/// at 12:30 Tehran; Thursday and Friday are closed. Official holidays are not known (no calendar, as OQ-217), so a holiday
/// from Saturday to Wednesday still counts as a session here.
/// </summary>
public static class TehranTradingSession
{
    public static readonly TimeOnly Close = new(12, 30);

    /// <summary>
    /// Change «lists-from-1900» (BUG-148, owner 2026-12-13): TSETMC never publishes a session's major-shareholder lists
    /// before 19:00 Tehran of its day.
    /// </summary>
    public static readonly TimeOnly ListsPublishedFrom = new(19, 0);

    public static bool IsTradingDay(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    /// <summary>The latest trading day whose session had closed at <paramref name="moment"/> (Tehran calendar).</summary>
    public static DateOnly LatestClosedAt(DateTimeOffset moment) => LatestTradingDayFrom(moment, Close);

    /// <summary>
    /// Change «lists-from-1900» (BUG-148): the latest trading day whose lists can be published at <paramref name="moment"/>,
    /// that is whose <see cref="ListsPublishedFrom"/> time has passed (Tehran calendar).
    /// </summary>
    public static DateOnly LatestPublishableAt(DateTimeOffset moment) => LatestTradingDayFrom(moment, ListsPublishedFrom);

    private static DateOnly LatestTradingDayFrom(DateTimeOffset moment, TimeOnly from)
    {
        var local = moment.ToOffset(ShareholderAttemptSchedule.TehranOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        if (IsTradingDay(date) && TimeOnly.FromDateTime(local.DateTime) >= from) return date;
        do date = date.AddDays(-1);
        while (!IsTradingDay(date));
        return date;
    }
}
