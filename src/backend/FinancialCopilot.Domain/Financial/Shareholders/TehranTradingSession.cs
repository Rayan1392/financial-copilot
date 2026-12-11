namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): the Tehran exchanges trade Saturday to Wednesday and close
/// at 12:30 Tehran; Thursday and Friday are closed. Official holidays are not known (no calendar, as OQ-217), so a holiday
/// from Saturday to Wednesday still counts as a session here.
/// </summary>
public static class TehranTradingSession
{
    public static readonly TimeOnly Close = new(12, 30);

    public static bool IsTradingDay(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    /// <summary>The latest trading day whose session had closed at <paramref name="moment"/> (Tehran calendar).</summary>
    public static DateOnly LatestClosedAt(DateTimeOffset moment)
    {
        var local = moment.ToOffset(ShareholderAttemptSchedule.TehranOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        if (IsTradingDay(date) && TimeOnly.FromDateTime(local.DateTime) >= Close) return date;
        do date = date.AddDays(-1);
        while (!IsTradingDay(date));
        return date;
    }
}
