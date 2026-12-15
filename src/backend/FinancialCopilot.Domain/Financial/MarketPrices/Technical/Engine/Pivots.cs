namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

public enum PivotKind
{
    Classic,
    Fibonacci,
    Camarilla,
    Woodie,
    DeMark
}

public enum PivotPeriod
{
    Daily,
    Weekly,
    Monthly
}

/// <summary>One kind's levels for the period after <see cref="BasedOnFrom"/>..<see cref="BasedOnTo"/>. DeMark has only P, R1 and S1.</summary>
public sealed record PivotLevels(
    PivotKind Kind,
    PivotPeriod Period,
    DateOnly BasedOnFrom,
    DateOnly BasedOnTo,
    double Pivot,
    double R1,
    double S1,
    double? R2,
    double? S2,
    double? R3,
    double? S3);

/// <summary>
/// Feature 199 phase 1 A5 (design §5.4): pivot levels («سطوح محاسباتی») from the previous complete period's open, high,
/// low and close, with the formulas of TradingView's "Pivot Points Standard". Woodie uses the current period's open.
/// Months are Shamsi (Solar Hijri) months, as the Tehran market reports them; weeks are Saturday–Friday.
/// </summary>
public static class Pivots
{
    public static IReadOnlyList<PivotLevels> Evaluate(TechnicalSeries daily, PivotPeriod period)
    {
        ArgumentNullException.ThrowIfNull(daily);
        if (daily.Timeframe != TechnicalTimeframe.Daily)
            throw new ArgumentException("Pivots are computed from a daily series.", nameof(daily));
        if (daily.Count < 1)
            return [];

        var periods = Enumerable.Range(0, daily.Count).GroupBy(i => Key(daily.Dates[i], period)).OrderBy(group => group.Key).ToList();

        // Levels are for the next session, week or month (owner 2026-12-15). A daily series ends on a closed session, so
        // the daily levels come from that session; a week ends with its Wednesday session (TSE week Sat–Wed), so after it
        // the weekly levels come from that week. A month is taken as running until a session of the next month arrives,
        // so the monthly levels come from the month before the newest one.
        var lastDay = daily.Dates[^1].DayOfWeek;
        var newestClosed = period switch
        {
            PivotPeriod.Daily => true,
            PivotPeriod.Weekly => lastDay is DayOfWeek.Wednesday or DayOfWeek.Thursday or DayOfWeek.Friday,
            _ => false
        };
        if (!newestClosed && periods.Count < 2)
            return [];

        var previous = (newestClosed ? periods[^1] : periods[^2]).OrderBy(i => i).ToList();
        var open = daily.Open[previous[0]];
        var high = previous.Max(i => daily.High[i]);
        var low = previous.Min(i => daily.Low[i]);
        var close = daily.Close[previous[^1]];
        // Woodie weights the next period's open; before it opens, the based-on close stands in for it.
        var currentOpen = newestClosed ? close : daily.Open[periods[^1].Min()];
        var from = daily.Dates[previous[0]];
        var to = daily.Dates[previous[^1]];
        return Enum.GetValues<PivotKind>().Select(kind => Levels(kind, period, from, to, open, high, low, close, currentOpen)).ToList();
    }

    public static PivotLevels Levels(PivotKind kind, PivotPeriod period, DateOnly from, DateOnly to, double open, double high, double low, double close, double currentOpen)
    {
        var range = high - low;
        switch (kind)
        {
            case PivotKind.Classic:
            {
                var p = (high + low + close) / 3;
                return new(kind, period, from, to, p, 2 * p - low, 2 * p - high, p + range, p - range, p + 2 * range, p - 2 * range);
            }
            case PivotKind.Fibonacci:
            {
                var p = (high + low + close) / 3;
                return new(kind, period, from, to, p, p + 0.382 * range, p - 0.382 * range, p + 0.618 * range, p - 0.618 * range, p + range, p - range);
            }
            case PivotKind.Camarilla:
            {
                var p = (high + low + close) / 3;
                return new(kind, period, from, to, p, close + 1.1 * range / 12, close - 1.1 * range / 12, close + 1.1 * range / 6,
                    close - 1.1 * range / 6, close + 1.1 * range / 4, close - 1.1 * range / 4);
            }
            case PivotKind.Woodie:
            {
                var p = (high + low + 2 * currentOpen) / 4;
                return new(kind, period, from, to, p, 2 * p - low, 2 * p - high, p + range, p - range, high + 2 * (p - low), low - 2 * (high - p));
            }
            case PivotKind.DeMark:
            {
                var x = close < open ? high + 2 * low + close : close > open ? 2 * high + low + close : high + low + 2 * close;
                return new(kind, period, from, to, x / 4, x / 2 - low, x / 2 - high, null, null, null, null);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    private static readonly System.Globalization.PersianCalendar Shamsi = new();

    private static int Key(DateOnly date, PivotPeriod period) => period switch
    {
        PivotPeriod.Daily => date.DayNumber,
        PivotPeriod.Weekly => TechnicalRatingVotes.WeekStart(date).DayNumber,
        PivotPeriod.Monthly => Shamsi.GetYear(date.ToDateTime(TimeOnly.MinValue)) * 100 + Shamsi.GetMonth(date.ToDateTime(TimeOnly.MinValue)),
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null)
    };
}
