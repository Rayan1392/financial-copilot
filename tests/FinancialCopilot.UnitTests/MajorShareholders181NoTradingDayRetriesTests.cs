using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using static FinancialCopilot.UnitTests.MajorShareholders181UseCaseTests;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 181 «no-trading-day-retries» (BUG-144): once the stored lists follow the latest closed session, the scheduled
/// moments of Thursday and Friday do nothing. Production 1405/09/19 (Thursday 2026-12-10): a «دادهٔ تازه‌ای نبود» row
/// every 30 minutes with Wednesday's (09/18) lists already stored.
/// </summary>
public sealed class MajorShareholders181NoTradingDayRetriesTests
{
    private static readonly DateOnly Tuesday = new(2026, 12, 8);
    private static readonly DateOnly Wednesday = new(2026, 12, 9);
    private static readonly DateOnly Saturday = new(2026, 12, 12);

    private static readonly ShareholderPublication AfterWednesday = new(Saturday, Wednesday);
    private static readonly ShareholderPublication AfterTuesday = new(Wednesday, Tuesday);

    private static DateTimeOffset Tehran(string local) => DateTimeOffset.Parse(local + "+03:30");

    private static ShareholderSyncSettings Settings()
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var slots));
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultVerifySlots, out var verify));
        return new ShareholderSyncSettings(true, true, slots.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(30)),
            [1], TimeSpan.Zero, 20);
    }

    private static async Task<InMemoryRuns> Stored(
        DateTimeOffset now, ShareholderPublication publication, bool verified = false, DateTimeOffset? slot = null)
    {
        var runs = new InMemoryRuns(new MutableClock(now));
        await runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null,
            slot ?? Tehran("2026-12-09T22:00"), "schedule", ShareholderSyncStatus.Completed, publication), null,
            ShareholderSyncSettings.Lease, default);
        if (verified)
            await runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Verify, ShareholderSyncScope.AllSymbols, null,
                Tehran("2026-12-10T08:00"), "schedule", ShareholderSyncStatus.Completed, publication), null,
                ShareholderSyncSettings.Lease, default);
        // As on production: the runs leave the never-published shares waiting, so the «schedule-retry» stop (a completed run
        // of the slot with nothing waiting) does not end the follow-ups; only this change's rule does.
        for (var index = 0; index < runs.Rows.Count; index++)
            runs.Rows[index] = runs.Rows[index] with
            {
                Counts = ShareholderRunCounts.None with { Waiting = 4 }, CompletedAt = runs.Rows[index].Slot!.Value.AddMinutes(10)
            };
        return runs;
    }

    [Theory]
    [InlineData("2026-12-10T10:00", "2026-12-09")]   // Thursday → Wednesday
    [InlineData("2026-12-11T20:00", "2026-12-09")]   // Friday → Wednesday
    [InlineData("2026-12-12T12:29", "2026-12-09")]   // Saturday before the close → Wednesday
    [InlineData("2026-12-12T12:30", "2026-12-12")]   // Saturday at the close → Saturday
    [InlineData("2026-12-13T08:00", "2026-12-12")]   // Sunday morning → Saturday
    [InlineData("2026-12-09T22:00", "2026-12-09")]   // Wednesday evening → Wednesday
    public void LatestClosedSession_SkipsThursdayAndFriday(string local, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TehranTradingSession.LatestClosedAt(Tehran(local)));

    [Theory]
    [InlineData("2026-12-10T00:00:10")]   // Thursday 00:00 slot
    [InlineData("2026-12-10T18:00:10")]   // a follow-up, as in the owner's screenshot
    [InlineData("2026-12-10T20:00:10")]   // Thursday 20:00 slot
    [InlineData("2026-12-11T20:00:10")]   // Friday 20:00 slot
    [InlineData("2026-12-11T23:30:10")]   // Friday follow-up
    public async Task WednesdayStored_ThursdayAndFridayMoments_AreNotPending(string local)
    {
        var now = Tehran(local);
        var runs = await Stored(now, AfterWednesday, verified: true);

        Assert.Null(await Settings().PendingAttemptAsync(runs, now, default));
    }

    [Theory]
    [InlineData("2026-12-10T00:00:10")]
    [InlineData("2026-12-10T18:00:10")]
    [InlineData("2026-12-11T20:00:10")]
    public async Task WednesdayNotStored_ThursdayAndFridayMoments_StillCheck(string local)
    {
        var now = Tehran(local);
        var runs = await Stored(now, AfterTuesday, slot: Tehran("2026-12-08T19:00"));

        Assert.NotNull(await Settings().PendingAttemptAsync(runs, now, default));
    }

    [Fact]
    public async Task ThursdayVerify_RunsOnce_ThenOneWaitingReRead_ThenNothing()
    {
        var verifyMoment = Tehran("2026-12-10T08:00:10");
        var before = await Stored(verifyMoment, AfterWednesday);
        Assert.Equal(Tehran("2026-12-10T08:00"), (await Settings().PendingAttemptAsync(before, verifyMoment, default))!.Moment);

        // The verify run read the shares and left 4 waiting: the next follow-up may re-read those (BUG-138 chain).
        var halfPast = Tehran("2026-12-10T08:30:10");
        var verified = await Stored(halfPast, AfterWednesday, verified: true);
        var verifyRun = verified.Rows.FindIndex(run => run.Trigger == ShareholderSyncTrigger.Verify);
        verified.Rows[verifyRun] = verified.Rows[verifyRun] with { Counts = new ShareholderRunCounts(10, 10, 3, 3, 0, 0, 0, 0) { Waiting = 4 } };
        Assert.NotNull(await Settings().PendingAttemptAsync(verified, halfPast, default));

        // That re-read resolved nothing: the rest of Thursday is quiet.
        await verified.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null,
            Tehran("2026-12-10T08:30"), "schedule", ShareholderSyncStatus.Completed, AfterWednesday), null,
            ShareholderSyncSettings.Lease, default);
        verified.Rows[^1] = verified.Rows[^1] with
        {
            Counts = ShareholderRunCounts.None with { Waiting = 4 }, CompletedAt = Tehran("2026-12-10T08:31")
        };
        foreach (var local in new[] { "2026-12-10T09:00:10", "2026-12-10T18:00:10", "2026-12-10T20:00:10", "2026-12-11T20:00:10" })
            Assert.Null(await Settings().PendingAttemptAsync(verified, Tehran(local), default));
    }

    [Fact]
    public async Task SaturdayEvening_IsPending_WithWednesdayStored()
    {
        var now = Tehran("2026-12-12T19:00:10");
        var runs = await Stored(now, AfterWednesday, verified: true);

        Assert.Equal(Tehran("2026-12-12T19:00"), (await Settings().PendingAttemptAsync(runs, now, default))!.Moment);
    }

    [Fact]
    public async Task NextAttempt_OnThursdayWithWednesdayStoredAndVerified_IsSaturdayEvening()
    {
        var now = Tehran("2026-12-10T09:10");
        var runs = await Stored(now, AfterWednesday, verified: true);

        Assert.Equal(Tehran("2026-12-12T19:00"), await Settings().NextAttemptAsync(runs, now, default));
    }

    [Fact]
    public async Task NextAttempt_OnThursdayWithWednesdayMissing_IsTheNextFollowUp()
    {
        var now = Tehran("2026-12-10T09:10");
        var runs = await Stored(now, AfterTuesday, slot: Tehran("2026-12-08T19:00"));

        Assert.Equal(Tehran("2026-12-10T09:30"), await Settings().NextAttemptAsync(runs, now, default));
    }
}
