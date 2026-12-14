using FinancialCopilot.Domain.Financial.MarketCalendar;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): the Tehran exchanges trade Saturday to Wednesday;
/// Thursday and Friday are closed. Official holidays are not known (no calendar, as OQ-217), so a holiday from Saturday
/// to Wednesday still counts as a session here. The close of a day comes from <see cref="TehranMarketHours"/>
/// (Feature 207: 12:30 until 1405/10/07, 13:00 from 1405/10/08).
/// </summary>
public static class TehranTradingSession
{
    /// <summary>
    /// Change «lists-from-1900» (BUG-148, owner 2026-12-13): TSETMC never publishes a session's major-shareholder lists
    /// before 19:00 Tehran of its day.
    /// </summary>
    public static readonly TimeOnly ListsPublishedFrom = new(19, 0);

    public static bool IsTradingDay(DateOnly date) => TehranMarketHours.IsTradingDay(date);

    /// <summary>The close of continuous trading on <paramref name="date"/>.</summary>
    public static TimeOnly CloseOn(DateOnly date) => TehranMarketHours.On(date).Close;

    /// <summary>The latest trading day whose session had closed at <paramref name="moment"/> (Tehran calendar).</summary>
    public static DateOnly LatestClosedAt(DateTimeOffset moment) => LatestTradingDayFrom(moment, CloseOn);

    /// <summary>
    /// Change «lists-from-1900» (BUG-148): the latest trading day whose lists can be published at <paramref name="moment"/>,
    /// that is whose <see cref="ListsPublishedFrom"/> time has passed (Tehran calendar).
    /// </summary>
    public static DateOnly LatestPublishableAt(DateTimeOffset moment) => LatestTradingDayFrom(moment, _ => ListsPublishedFrom);

    private static DateOnly LatestTradingDayFrom(DateTimeOffset moment, Func<DateOnly, TimeOnly> from)
    {
        var local = moment.ToOffset(ShareholderAttemptSchedule.TehranOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        if (IsTradingDay(date) && TimeOnly.FromDateTime(local.DateTime) >= from(date)) return date;
        do date = date.AddDays(-1);
        while (!IsTradingDay(date));
        return date;
    }
}
