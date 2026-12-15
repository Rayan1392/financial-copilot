namespace FinancialCopilot.Domain.Financial.MarketCalendar;

/// <summary>The hours of one trading day, Tehran wall-clock time.</summary>
/// <param name="Open">Start of continuous trading.</param>
/// <param name="Close">End of continuous trading.</param>
/// <param name="ClosingPriceStart">Start of trading at the closing price (markets 1 and 2).</param>
/// <param name="ClosingPriceEnd">End of trading at the closing price; nothing trades after it.</param>
public sealed record TradingHours(TimeOnly Open, TimeOnly Close, TimeOnly ClosingPriceStart, TimeOnly ClosingPriceEnd);

/// <summary>
/// Feature 207: the one owner of the Tehran exchanges' trading hours. Saturday to Wednesday are trading days; official
/// holidays are not known (no calendar, as OQ-217). The hours depend on the day: TSE notice 181/1405150068 of 1405/09/23
/// extends continuous trading to 13:00 and moves closing-price trading to 13:15–13:30 from Tuesday 1405/10/08. Earlier
/// days keep 12:30, so replays and checks of old days stay right. A later change is one more row in
/// <see cref="Schedule"/>. Pure: the caller gives the Tehran date; nothing here reads a clock.
/// </summary>
public static class TehranMarketHours
{
    /// <summary>Iran Standard Time, fixed (no daylight saving since 2022).</summary>
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    /// <summary>First day of the 13:00 close: Tuesday 1405/10/08.</summary>
    public static readonly DateOnly ExtendedFrom = new(2026, 12, 29);

    private static readonly TradingHours Until1405Dey07 = new(new(9, 0), new(12, 30), new(12, 45), new(13, 0));
    private static readonly TradingHours From1405Dey08 = new(new(9, 0), new(13, 0), new(13, 15), new(13, 30));

    /// <summary>Hours by first day, newest first.</summary>
    private static readonly (DateOnly From, TradingHours Hours)[] Schedule =
    [
        (ExtendedFrom, From1405Dey08),
        (DateOnly.MinValue, Until1405Dey07),
    ];

    /// <summary>The hours of <paramref name="tehranDate"/>, whether or not it is a trading day.</summary>
    public static TradingHours On(DateOnly tehranDate)
    {
        foreach (var (from, hours) in Schedule)
            if (tehranDate >= from) return hours;
        return Until1405Dey07;
    }

    /// <summary>The hours of the Tehran day of <paramref name="moment"/>.</summary>
    public static TradingHours On(DateTimeOffset moment) => On(TehranDate(moment));

    public static bool IsTradingDay(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    public static DateOnly TehranDate(DateTimeOffset moment) => DateOnly.FromDateTime(moment.ToOffset(TehranOffset).DateTime);

    public static TimeOnly TehranTime(DateTimeOffset moment) => TimeOnly.FromDateTime(moment.ToOffset(TehranOffset).DateTime);

    /// <summary>A trading day, from the open to the close, both included.</summary>
    public static bool IsContinuousTrading(DateOnly date, TimeOnly time)
    {
        if (!IsTradingDay(date)) return false;
        var hours = On(date);
        return time >= hours.Open && time <= hours.Close;
    }
}
