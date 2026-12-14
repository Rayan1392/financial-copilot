using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>IME writes market dates as Shamsi <c>yyyy/MM/dd</c>, even in fields named "Gregorian".</summary>
public static class ImeShamsiDate
{
    private static readonly PersianCalendar Persian = new();

    public static bool TryParse(string? value, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Trim().Split('/');
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day))
            return false;
        if (year is < 1300 or > 1500 || month is < 1 or > 12 || day < 1 || day > Persian.GetDaysInMonth(year, month))
            return false;

        date = DateOnly.FromDateTime(Persian.ToDateTime(year, month, day, 0, 0, 0, 0));
        return true;
    }

    public static string Format(DateOnly date)
    {
        var time = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Persian.GetYear(time):0000}/{Persian.GetMonth(time):00}/{Persian.GetDayOfMonth(time):00}");
    }

    /// <summary>Shamsi year and month as <c>yyyyMM</c> (e.g. 140508).</summary>
    public static int YearMonthOf(DateOnly date)
    {
        var time = date.ToDateTime(TimeOnly.MinValue);
        return Persian.GetYear(time) * 100 + Persian.GetMonth(time);
    }

    /// <summary>First and last Gregorian day of a Shamsi <c>yyyyMM</c> month.</summary>
    public static ImeDateRange MonthRange(int yearMonth)
    {
        var (year, month) = Split(yearMonth);
        var first = DateOnly.FromDateTime(Persian.ToDateTime(year, month, 1, 0, 0, 0, 0));
        return new ImeDateRange(first, first.AddDays(Persian.GetDaysInMonth(year, month) - 1));
    }

    public static int PreviousMonth(int yearMonth)
    {
        var (year, month) = Split(yearMonth);
        return month == 1 ? (year - 1) * 100 + 12 : year * 100 + month - 1;
    }

    public static bool IsValidYearMonth(int yearMonth) =>
        yearMonth / 100 is >= 1300 and <= 1500 && yearMonth % 100 is >= 1 and <= 12;

    private static (int Year, int Month) Split(int yearMonth)
    {
        if (!IsValidYearMonth(yearMonth)) throw new ArgumentOutOfRangeException(nameof(yearMonth), yearMonth, "Expected a Shamsi yyyyMM month.");
        return (yearMonth / 100, yearMonth % 100);
    }
}
