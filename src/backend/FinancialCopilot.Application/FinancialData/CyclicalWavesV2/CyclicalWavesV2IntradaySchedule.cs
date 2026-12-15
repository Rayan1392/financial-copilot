using System.Globalization;
using FinancialCopilot.Domain.Financial.MarketCalendar;

namespace FinancialCopilot.Application.FinancialData.CyclicalWavesV2;

/// <summary>
/// The market-hours slots of the gauge and equilibrium sync: window start plus a whole number of intervals,
/// up to and including the window end, on the trading days of the Iranian week (Saturday to Wednesday).
/// Times are Tehran local time, a fixed UTC+03:30 (Iran has no daylight saving time). Public holidays are
/// not known here; a run on a closed day finds unchanged data. Feature 207: an empty window end follows the close of
/// each day in <see cref="TehranMarketHours"/> (12:30 until 1405/10/07, 13:00 from 1405/10/08); a set end overrides it.
/// </summary>
public sealed class CyclicalWavesV2IntradaySchedule
{
    public const int MinimumIntervalMinutes = 5;
    public const int MaximumIntervalMinutes = 240;
    public static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly TimeSpan _windowStart;
    private readonly TimeSpan? _windowEnd;

    private CyclicalWavesV2IntradaySchedule(TimeSpan windowStart, TimeSpan? windowEnd, TimeSpan interval)
    {
        _windowStart = windowStart;
        _windowEnd = windowEnd;
        Interval = interval;
    }

    public TimeSpan Interval { get; }

    /// <summary>The earliest close any day can have; a start must be before it when the end follows the market.</summary>
    private static readonly TimeOnly EarliestClose = TehranMarketHours.On(DateOnly.MinValue).Close;

    /// <summary>The window end of <paramref name="date"/>: the configured end, else that day's market close.</summary>
    private TimeSpan WindowEndOn(DateTime date) =>
        _windowEnd ?? TehranMarketHours.On(DateOnly.FromDateTime(date)).Close.ToTimeSpan();

    public static bool IsValid(string? windowStartTehran, string? windowEndTehran, int intervalMinutes) =>
        TryCreate(windowStartTehran, windowEndTehran, intervalMinutes, out _);

    public static CyclicalWavesV2IntradaySchedule Create(string windowStartTehran, string windowEndTehran, int intervalMinutes) =>
        TryCreate(windowStartTehran, windowEndTehran, intervalMinutes, out var schedule)
            ? schedule!
            : throw new FormatException(
                "The market-hours window needs an HH:mm start, an HH:mm end after it or an empty end (the market close), " +
                $"and an interval of {MinimumIntervalMinutes} to {MaximumIntervalMinutes} minutes.");

    public static bool TryCreate(
        string? windowStartTehran,
        string? windowEndTehran,
        int intervalMinutes,
        out CyclicalWavesV2IntradaySchedule? schedule)
    {
        schedule = null;
        TimeOnly? end = null;
        if (!string.IsNullOrWhiteSpace(windowEndTehran))
        {
            if (!TimeOnly.TryParseExact(windowEndTehran, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return false;
            end = parsed;
        }

        if (!TimeOnly.TryParseExact(windowStartTehran, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            start >= (end ?? EarliestClose) ||
            intervalMinutes is < MinimumIntervalMinutes or > MaximumIntervalMinutes)
        {
            return false;
        }

        schedule = new CyclicalWavesV2IntradaySchedule(start.ToTimeSpan(), end?.ToTimeSpan(), TimeSpan.FromMinutes(intervalMinutes));
        return true;
    }

    /// <summary>The first slot strictly after <paramref name="afterUtc"/>, in UTC.</summary>
    public DateTimeOffset GetNextOccurrence(DateTimeOffset afterUtc)
    {
        var localDate = afterUtc.ToOffset(TehranOffset).Date;
        // Eight days always contain a trading day whose first slot is after the given time.
        for (var dayOffset = 0; dayOffset <= 7; dayOffset++)
        {
            var date = localDate.AddDays(dayOffset);
            if (!IsTradingDay(date.DayOfWeek))
            {
                continue;
            }

            var windowEnd = WindowEndOn(date);
            for (var slot = _windowStart; slot <= windowEnd; slot += Interval)
            {
                var candidate = new DateTimeOffset(date + slot, TehranOffset);
                if (candidate > afterUtc)
                {
                    return candidate.ToUniversalTime();
                }
            }
        }

        throw new InvalidOperationException("The market-hours schedule has no occurrence in the next eight days.");
    }

    public static bool IsTradingDay(DayOfWeek day) =>
        day is DayOfWeek.Saturday or DayOfWeek.Sunday or DayOfWeek.Monday or DayOfWeek.Tuesday or DayOfWeek.Wednesday;
}
