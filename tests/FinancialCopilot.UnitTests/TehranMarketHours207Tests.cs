using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Domain.Financial.MarketCalendar;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.Financial.MarketViews;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 207: TSE notice 181/1405150068 (1405/09/23). Continuous trading ends at 13:00 instead of 12:30 and
/// closing-price trading moves from 12:45–13:00 to 13:15–13:30, from Tuesday 1405/10/08 (2026-12-29). Earlier days keep
/// the old hours.
/// </summary>
public sealed class TehranMarketHours207Tests
{
    private static readonly DateOnly LastOldDay = new(2026, 12, 28);   // Monday 1405/10/07
    private static readonly DateOnly FirstNewDay = new(2026, 12, 29);  // Tuesday 1405/10/08

    private static DateTimeOffset Tehran(DateOnly date, string time) =>
        new(date.ToDateTime(TimeOnly.Parse(time)), TimeSpan.FromHours(3.5));

    [Fact]
    public void TheFirstDayOfTheNewHours_Is1405Dey08()
    {
        Assert.Equal(FirstNewDay, TehranMarketHours.ExtendedFrom);
        Assert.Equal("1405/10/08", MarketAsOfResolver.ToJalali(FirstNewDay));
        Assert.Equal(DayOfWeek.Tuesday, FirstNewDay.DayOfWeek);
    }

    [Fact]
    public void BeforeTheNotice_TheOldHoursStay()
    {
        var hours = TehranMarketHours.On(LastOldDay);
        Assert.Equal(new TradingHours(new(9, 0), new(12, 30), new(12, 45), new(13, 0)), hours);
        Assert.Equal(hours, TehranMarketHours.On(new DateOnly(2016, 3, 20)));
    }

    [Fact]
    public void FromTheNotice_ContinuousTradingEndsAt1300()
    {
        var hours = TehranMarketHours.On(FirstNewDay);
        Assert.Equal(new TradingHours(new(9, 0), new(13, 0), new(13, 15), new(13, 30)), hours);
        Assert.Equal(hours, TehranMarketHours.On(new DateOnly(2027, 6, 1)));
    }

    [Fact]
    public void AMoment_IsReadOnItsTehranDay()
    {
        // 2026-12-28 22:00 UTC is already 1405/10/08 01:30 in Tehran.
        Assert.Equal(new TimeOnly(13, 0), TehranMarketHours.On(DateTimeOffset.Parse("2026-12-28T22:00:00Z")).Close);
        Assert.Equal(new TimeOnly(12, 30), TehranMarketHours.On(DateTimeOffset.Parse("2026-12-28T20:00:00Z")).Close);
    }

    [Theory]
    [InlineData("2026-12-28", "12:30", true)]
    [InlineData("2026-12-28", "12:31", false)]
    [InlineData("2026-12-29", "12:59", true)]
    [InlineData("2026-12-29", "13:00", true)]
    [InlineData("2026-12-29", "13:01", false)]
    [InlineData("2026-12-29", "08:59", false)]
    [InlineData("2026-12-31", "10:00", false)] // Thursday
    public void ContinuousTrading_FollowsTheDay(string date, string time, bool expected) =>
        Assert.Equal(expected, TehranMarketHours.IsContinuousTrading(DateOnly.Parse(date), TimeOnly.Parse(time)));

    [Theory] // Shareholders: the latest closed session.
    [InlineData("2026-12-28T12:30", "2026-12-28")]
    [InlineData("2026-12-29T12:45", "2026-12-28")]  // the new day has not closed yet
    [InlineData("2026-12-29T13:00", "2026-12-29")]
    public void TheLatestClosedSession_UsesTheDaysClose(string local, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TehranTradingSession.LatestClosedAt(DateTimeOffset.Parse(local + "+03:30")));

    [Theory] // Option practice: close and order cut-off (30 minutes before the close).
    [InlineData("2026-12-28", "12:30", "12:00")]
    [InlineData("2026-12-29", "13:00", "12:30")]
    public void ThePractice_FollowsTheDaysClose(string date, string close, string cutOff)
    {
        var day = DateOnly.Parse(date);
        Assert.Equal(TimeOnly.Parse(close), PracticeCalendar.SessionCloseOn(day));
        Assert.Equal(TimeOnly.Parse(cutOff), PracticeCalendar.OrderCutOffOn(day));
    }

    [Fact]
    public void ThePracticeOrderAt1215_IsForTheSameDayOnlyUnderTheNewHours()
    {
        Assert.Equal(new DateOnly(2026, 12, 29), PracticeCalendar.TradingDateOf(LastOldDay, new TimeOnly(12, 15)));
        Assert.Equal(FirstNewDay, PracticeCalendar.TradingDateOf(FirstNewDay, new TimeOnly(12, 15)));
        Assert.Equal(new DateOnly(2026, 12, 30), PracticeCalendar.TradingDateOf(FirstNewDay, new TimeOnly(12, 30)));
    }

    [Fact]
    public void APracticeRowComputedAt1240_IsBeforeTheCloseUnderTheNewHours()
    {
        Assert.True(PracticeCalendar.IsComputedInItsWindow(LastOldDay, LastOldDay, new TimeOnly(12, 40)));
        Assert.False(PracticeCalendar.IsComputedInItsWindow(FirstNewDay, FirstNewDay, new TimeOnly(12, 40)));
        Assert.True(PracticeCalendar.IsComputedInItsWindow(FirstNewDay, FirstNewDay, new TimeOnly(13, 5)));
    }

    [Theory] // Market pulse at 12:45.
    [InlineData("2026-12-28", MarketPulseSessionState.Intermission)]
    [InlineData("2026-12-29", MarketPulseSessionState.Open)]
    public void TheMarketPulse_At1245_FollowsTheDay(string date, MarketPulseSessionState expected) =>
        Assert.Equal(expected, MarketPulseCalculator.ResolveSession(Tehran(DateOnly.Parse(date), "12:45"), 5).State);

    [Theory] // Data tools as-of at 12:45.
    [InlineData("2026-12-28", MarketSessionState.ClosedPendingEod)]
    [InlineData("2026-12-29", MarketSessionState.Open)]
    public void TheDataToolsSession_At1245_FollowsTheDay(string date, MarketSessionState expected)
    {
        var day = DateOnly.Parse(date);
        Assert.Equal(expected, MarketAsOfResolver.SessionState(Tehran(day, "12:45"), day, day.AddDays(-1)));
    }
}
