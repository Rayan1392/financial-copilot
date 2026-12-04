using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

/// <summary>
/// Change 179 «codal-fetch-schedule»: the automatic daily run. Off unless <see cref="Enabled"/>; days are Jalali days of the
/// month and the hour is Tehran time.
/// </summary>
public sealed record CodalScheduleSettings(bool Enabled, int FirstDay, int LastDay, int HourTehran)
{
    public static readonly CodalScheduleSettings Off = new(false, 5, 25, 10);

    public bool HasValidWindow => FirstDay is >= 1 and <= 29 && LastDay >= FirstDay && LastDay <= 29 && HourTehran is >= 0 and <= 23;
}

/// <summary>
/// Change 179 «codal-fetch-schedule»: when the worker queues the automatic run. Due once per Tehran day, on Jalali days
/// <see cref="CodalScheduleSettings.FirstDay"/>..<see cref="CodalScheduleSettings.LastDay"/>, from
/// <see cref="CodalScheduleSettings.HourTehran"/> on. A run already queued or running (a manual one) delays it to a later
/// cycle of the same day; a failed scheduled run is not retried before the next day.
/// </summary>
public static class CodalFetchSchedule
{
    /// <summary>The requester recorded on automatic runs (manual runs carry the admin's actor id).</summary>
    public const string Requester = "schedule";

    /// <summary>The automatic run reads the letters published since the start of the previous Jalali month.</summary>
    public const int MonthsBack = 1;

    private static readonly TimeSpan TehranOffset = TimeSpan.FromMinutes(210);
    private static readonly PersianCalendar Calendar = new();

    public static bool IsDue(CodalScheduleSettings schedule, DateTimeOffset now, DateTimeOffset? lastScheduledRunCreatedAt)
    {
        if (!schedule.Enabled) return false;
        var tehran = now.ToOffset(TehranOffset);
        var day = Calendar.GetDayOfMonth(tehran.DateTime);
        if (day < schedule.FirstDay || day > schedule.LastDay || tehran.Hour < schedule.HourTehran) return false;
        return lastScheduledRunCreatedAt is not { } last || last.ToOffset(TehranOffset).Date != tehran.Date;
    }
}
