using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using static FinancialCopilot.UnitTests.MajorShareholders181UseCaseTests;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 181 «lists-from-1900» (BUG-148): a session's lists are never published before 19:00 Tehran, so once the morning
/// re-read has the previous session, the follow-ups do not check again before the evening moment. Production 1405/09/22
/// (Sunday 2026-12-13): «دادهٔ تازه‌ای نبود» rows at 12:30, 13:00, 13:30, 14:00 after the 08:00 re-read stored Saturday.
/// </summary>
public sealed class MajorShareholders181ListsFrom1900Tests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 9);
    private static readonly DateOnly Saturday = new(2026, 12, 12);
    private static readonly DateOnly Sunday = new(2026, 12, 13);

    private static readonly ShareholderPublication AfterSaturday = new(Sunday, Saturday);
    private static readonly ShareholderPublication AfterWednesday = new(Saturday, Wednesday);

    private static DateTimeOffset Tehran(string local) => DateTimeOffset.Parse(local + "+03:30");

    private static ShareholderSyncSettings Settings()
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var slots));
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultVerifySlots, out var verify));
        return new ShareholderSyncSettings(true, true, slots.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(30)),
            [1], TimeSpan.Zero, 20);
    }

    /// <summary>
    /// Saturday 19:00 stored <paramref name="publication"/>; with <paramref name="verified"/> Sunday 08:00 re-read it and
    /// the 08:30 follow-up re-read the waiting shares and resolved none. Every run leaves 4 shares waiting, as on production.
    /// </summary>
    private static async Task<InMemoryRuns> Stored(DateTimeOffset now, ShareholderPublication publication, bool verified)
    {
        var runs = new InMemoryRuns(new MutableClock(now));
        async Task Add(ShareholderSyncTrigger trigger, string slot) =>
            await runs.AddAsync(new NewShareholderSyncRun(trigger, ShareholderSyncScope.AllSymbols, null, Tehran(slot),
                "schedule", ShareholderSyncStatus.Completed, publication), null, ShareholderSyncSettings.Lease, default);
        await Add(ShareholderSyncTrigger.Scheduled, "2026-12-12T19:00");
        if (verified)
        {
            await Add(ShareholderSyncTrigger.Verify, "2026-12-13T08:00");
            await Add(ShareholderSyncTrigger.Scheduled, "2026-12-13T08:30");
        }

        for (var index = 0; index < runs.Rows.Count; index++)
            runs.Rows[index] = runs.Rows[index] with
            {
                Counts = ShareholderRunCounts.None with { Waiting = 4 }, CompletedAt = runs.Rows[index].Slot!.Value.AddMinutes(10)
            };
        return runs;
    }

    [Theory]
    [InlineData("2026-12-13T12:30", "2026-12-12")]   // Sunday at the close → still Saturday
    [InlineData("2026-12-13T18:59", "2026-12-12")]   // Sunday just before 19:00 → Saturday
    [InlineData("2026-12-13T19:00", "2026-12-13")]   // Sunday 19:00 → Sunday
    [InlineData("2026-12-12T10:00", "2026-12-09")]   // Saturday morning → Wednesday
    [InlineData("2026-12-10T20:00", "2026-12-09")]   // Thursday → Wednesday
    [InlineData("2026-12-09T22:00", "2026-12-09")]   // Wednesday evening → Wednesday
    public void LatestPublishableSession_StartsAt1900(string local, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TehranTradingSession.LatestPublishableAt(Tehran(local)));

    [Theory]
    [InlineData("2026-12-13T12:30:10")]
    [InlineData("2026-12-13T13:00:10")]
    [InlineData("2026-12-13T14:00:10")]
    [InlineData("2026-12-13T18:30:10")]
    public async Task SaturdayStoredAndReRead_SundayAfternoonFollowUps_AreNotPending(string local)
    {
        var now = Tehran(local);
        var runs = await Stored(now, AfterSaturday, verified: true);

        Assert.Null(await Settings().PendingAttemptAsync(runs, now, default));
    }

    [Fact]
    public async Task SundayEvening_IsPending()
    {
        var now = Tehran("2026-12-13T19:00:10");
        var runs = await Stored(now, AfterSaturday, verified: true);

        Assert.Equal(Tehran("2026-12-13T19:00"), (await Settings().PendingAttemptAsync(runs, now, default))!.Moment);
    }

    [Fact]
    public async Task NextAttempt_AfterTheMorningReRead_IsTheEveningMoment()
    {
        var now = Tehran("2026-12-13T09:10");
        var runs = await Stored(now, AfterSaturday, verified: true);

        Assert.Equal(Tehran("2026-12-13T19:00"), await Settings().NextAttemptAsync(runs, now, default));
    }

    [Theory]
    [InlineData("2026-12-13T10:00:10")]
    [InlineData("2026-12-13T14:00:10")]
    public async Task SaturdayMissing_SundayFollowUps_StillCheck(string local)
    {
        var now = Tehran(local);
        var runs = await Stored(now, AfterWednesday, verified: false);

        Assert.NotNull(await Settings().PendingAttemptAsync(runs, now, default));
    }
}
