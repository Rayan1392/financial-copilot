using System.Globalization;
using FinancialCopilot.Domain.Financial.MarketCalendar;

namespace FinancialCopilot.Application.DataTools;

/// <summary>State of the Tehran session at the time of the call (design §5.4).</summary>
public enum MarketSessionState
{
    /// <summary>A trading weekday before 09:00 Tehran time.</summary>
    PreOpen,

    /// <summary>09:00 to the close (12:30, from 1405/10/08 13:00; Feature 207) Tehran time on a trading weekday.</summary>
    Open,

    /// <summary>After the session; today's end-of-day bars are not stored yet.</summary>
    ClosedPendingEod,

    /// <summary>After the session; today's bars are stored.</summary>
    ClosedFinal,

    /// <summary>Thursday, Friday or a day the calendar knows as a holiday.</summary>
    NonTradingDay
}

/// <summary>The trading day an answer is about, with the reason it was chosen. Always shown to the caller.</summary>
public sealed record MarketAsOf(
    DateOnly TradingDate,
    string TradingDateJalali,
    MarketSessionState SessionState,
    string Reason,
    string ReasonFa,
    bool TradingDateFinal)
{
    public string SessionStateCode => SessionState switch
    {
        MarketSessionState.PreOpen => "pre_open",
        MarketSessionState.Open => "open",
        MarketSessionState.ClosedPendingEod => "closed_pending_eod",
        MarketSessionState.ClosedFinal => "closed_final",
        _ => "non_trading_day"
    };
}

/// <summary>
/// Chooses the as-of trading day. "Today" is never assumed: without a requested date the latest market day with
/// stored end-of-day bars is used, and the reason says why (the iran-bourse-mcp weakness, design §2).
/// </summary>
public sealed class MarketAsOfResolver(IMarketDataReader reader, TimeProvider timeProvider)
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly PersianCalendar Persian = new();

    public async Task<(MarketAsOf? AsOf, DataToolError? Error)> ResolveAsync(
        string? requested,
        CancellationToken cancellationToken)
    {
        var tehranNow = timeProvider.GetUtcNow().ToOffset(TehranOffset);
        var today = DateOnly.FromDateTime(tehranNow.DateTime);
        var latest = (await reader.GetTradingDaysAsync(today, 1, cancellationToken)).FirstOrDefault();
        if (latest == default)
            return (null, new DataToolError("no_data", "No stored trading day was found."));

        var session = SessionState(tehranNow, today, latest);
        if (string.IsNullOrWhiteSpace(requested))
        {
            var (defaultReason, defaultReasonFa) = DefaultReason(session, latest, today);
            return (new MarketAsOf(latest, ToJalali(latest), session, defaultReason, defaultReasonFa,
                IsFinal(latest, today, session)), null);
        }

        if (!TryParseDate(requested, out var date))
            return (null, new DataToolError("bad_date",
                $"'{requested}' is not a date. Use yyyy-MM-dd (2026-12-09) or Jalali yyyy/MM/dd (1405/09/18)."));
        if (date > today)
            return (null, new DataToolError("future_date", $"{requested} is in the future."));

        var chosen = (await reader.GetTradingDaysAsync(date, 1, cancellationToken)).FirstOrDefault();
        if (chosen == default)
            return (null, new DataToolError("no_data", $"No stored trading day on or before {requested}."));
        var exact = chosen == date;
        var reasonEn = exact
            ? $"As requested: {ToJalali(chosen)} ({chosen:yyyy-MM-dd})."
            : $"{requested} is not a stored trading day; using the previous trading day {ToJalali(chosen)} ({chosen:yyyy-MM-dd}).";
        var reasonFa = exact
            ? $"طبق درخواست: {ToJalali(chosen)}."
            : $"{requested} روز معاملاتی ثبت‌شده نیست؛ روز معاملاتی قبل از آن، {ToJalali(chosen)}، مبنا است.";
        return (new MarketAsOf(chosen, ToJalali(chosen), session, reasonEn, reasonFa, IsFinal(chosen, today, session)), null);
    }

    /// <summary>A past trading day is final; today is final only once its end-of-day bars are stored after the close.</summary>
    internal static bool IsFinal(DateOnly tradingDate, DateOnly today, MarketSessionState session) =>
        tradingDate < today || session == MarketSessionState.ClosedFinal;

    public static string ToJalali(DateOnly date)
    {
        var dateTime = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Persian.GetYear(dateTime):0000}/{Persian.GetMonth(dateTime):00}/{Persian.GetDayOfMonth(dateTime):00}");
    }

    public static bool TryParseDate(string text, out DateOnly date)
    {
        var normalized = Domain.Financial.MarketFilters.FilterExpressionParser.NormalizeDigits(text.Trim()).Replace('-', '/');
        var parts = normalized.Split('/');
        date = default;
        if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day))
            return false;
        try
        {
            if (year >= 1300 && year < 1600)
            {
                date = DateOnly.FromDateTime(Persian.ToDateTime(year, month, day, 0, 0, 0, 0));
                return true;
            }

            if (year >= 1900 && year < 2200)
            {
                date = new DateOnly(year, month, day);
                return true;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        return false;
    }

    internal static MarketSessionState SessionState(DateTimeOffset tehranNow, DateOnly today, DateOnly latestStored)
    {
        if (tehranNow.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
            return MarketSessionState.NonTradingDay;
        var time = TimeOnly.FromDateTime(tehranNow.DateTime);
        var hours = TehranMarketHours.On(today);
        if (time < hours.Open)
            return MarketSessionState.PreOpen;
        if (time < hours.Close)
            return MarketSessionState.Open;
        return latestStored == today ? MarketSessionState.ClosedFinal : MarketSessionState.ClosedPendingEod;
    }

    private static (string Reason, string ReasonFa) DefaultReason(MarketSessionState session, DateOnly latest, DateOnly today)
    {
        var jalali = ToJalali(latest);
        return session switch
        {
            MarketSessionState.PreOpen => (
                $"The market has not opened yet today; using the last trading day with stored end-of-day data, {jalali} ({latest:yyyy-MM-dd}).",
                $"بازار امروز هنوز باز نشده است؛ آخرین روز معاملاتی با دادهٔ پایان روز، {jalali}، مبنا است."),
            MarketSessionState.Open => (
                $"The market is open now; end-of-day data is not final, so the last completed trading day {jalali} ({latest:yyyy-MM-dd}) is used.",
                $"بازار الان باز است و دادهٔ پایانی امروز قطعی نیست؛ آخرین روز معاملاتی کامل، {jalali}، مبنا است."),
            MarketSessionState.ClosedPendingEod => (
                $"Today's session has ended but its end-of-day data is not stored yet; using {jalali} ({latest:yyyy-MM-dd}).",
                $"معاملات امروز تمام شده ولی دادهٔ پایانی امروز هنوز ثبت نشده است؛ {jalali} مبنا است."),
            MarketSessionState.ClosedFinal => (
                $"Today's end-of-day data is stored; as-of is today, {jalali} ({latest:yyyy-MM-dd}).",
                $"دادهٔ پایانی امروز ثبت شده است؛ مبنا امروز، {jalali}، است."),
            _ => latest == today
                ? ($"As-of {jalali} ({latest:yyyy-MM-dd}).", $"مبنا {jalali} است.")
                : ($"Today is not a trading day; using the last trading day {jalali} ({latest:yyyy-MM-dd}).",
                    $"امروز روز معاملاتی نیست؛ آخرین روز معاملاتی، {jalali}، مبنا است.")
        };
    }
}
