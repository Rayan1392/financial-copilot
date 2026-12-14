using FinancialCopilot.Application.FinancialData.Technical.Coverage;

namespace FinancialCopilot.UnitTests;

public sealed class CalendarClosures199Tests
{
    [Fact]
    public void Finds_runs_of_five_or_more_holiday_weekdays_and_counts_missing_weekdays()
    {
        // 2026-02-21 (Saturday) .. 2026-03-31: trading until 02-24, closed 02-25 .. 03-24, trading again from 03-25;
        // 03-28 has no row at all. Thursdays and Fridays are never read.
        var days = new Dictionary<DateOnly, bool>();
        for (var day = new DateOnly(2026, 2, 21); day <= new DateOnly(2026, 3, 31); day = day.AddDays(1))
        {
            if (!CalendarClosures.IsMarketWeekday(day) || day == new DateOnly(2026, 3, 28))
                continue;
            days[day] = day < new DateOnly(2026, 2, 25) || day > new DateOnly(2026, 3, 24);
        }

        days[new DateOnly(2026, 3, 30)] = false; // a single holiday is not a long closure

        var (closures, missing) = CalendarClosures.Find(days);

        var closure = Assert.Single(closures);
        Assert.Equal((new DateOnly(2026, 2, 25), new DateOnly(2026, 3, 24)), (closure.From, closure.To));
        Assert.Equal(20, closure.Weekdays);
        Assert.Equal(1, missing);
    }
}
