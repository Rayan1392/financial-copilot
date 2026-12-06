using System.Globalization;

namespace FinancialCopilot.Billing.Services;

/// <summary>
/// The Tehran calendar day (00:00–24:00 Asia/Tehran) that contains an instant. One owner for the day boundary used by
/// the Telegram free daily allowance and the Feature 185 fund fair-use limit.
/// </summary>
public readonly record struct TehranCalendarDay(DateOnly Date, DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    private static readonly Lazy<TimeZoneInfo> Zone = new(FindZone);

    public string DateKey => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static TehranCalendarDay Containing(DateTimeOffset instant)
    {
        var zone = Zone.Value;
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        var date = DateOnly.FromDateTime(local.DateTime);
        return new TehranCalendarDay(
            date,
            ToUtc(date.ToDateTime(TimeOnly.MinValue), zone),
            ToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue), zone));
    }

    private static DateTimeOffset ToUtc(DateTime localMidnight, TimeZoneInfo zone) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localMidnight, DateTimeKind.Unspecified), zone), TimeSpan.Zero);

    private static TimeZoneInfo FindZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        }
    }
}
