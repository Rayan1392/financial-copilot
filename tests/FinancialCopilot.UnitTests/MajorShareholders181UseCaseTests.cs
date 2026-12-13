using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 181: a run stores one whole snapshot per changed day and nothing otherwise; a failing instrument does not stop
/// it, a row of failures does; a single symbol is read at once; and a scheduled moment starts a run only when TSETMC has
/// published a newer list — the owner's Wednesday chain (22:00, then Thursday 00:00, 08:00, 20:00, Friday 20:00).
/// </summary>
public sealed class MajorShareholders181UseCaseTests
{
    // Tehran = UTC+03:30.
    private static readonly DateTimeOffset TuesdayEvening = DateTimeOffset.Parse("2026-12-01T15:30:20Z");   // 19:00:20
    private static readonly DateTimeOffset WednesdayNight = DateTimeOffset.Parse("2026-12-02T18:30:20Z");   // 22:00:20
    private static readonly DateTimeOffset ThursdayMidnight = DateTimeOffset.Parse("2026-12-02T20:30:20Z"); // 00:00:20
    private static readonly DateTimeOffset ThursdayMorning = DateTimeOffset.Parse("2026-12-03T04:30:20Z");  // 08:00:20
    private static readonly DateTimeOffset ThursdayEvening = DateTimeOffset.Parse("2026-12-03T16:30:20Z");  // 20:00:20
    private static readonly DateTimeOffset FridayEvening = DateTimeOffset.Parse("2026-12-04T16:30:20Z");    // 20:00:20

    private const long Foolad = 46348559193224090;
    private const long Shepna = 7745894403636165;
    private const long Option = 999;

    [Fact]
    public async Task FirstRun_StoresEveryShare_SecondRunTheSameDay_StoresNothing()
    {
        var test = new Setup(TuesdayEvening);
        var first = await test.RunAllAsync();
        var second = await test.RunAllAsync();

        Assert.Equal((ShareholderSyncStatus.Completed, 2, 2, 0), (first.Status, first.Counts.Planned, first.Counts.Changed, first.Counts.Unchanged));
        Assert.Equal((0, 2), (second.Counts.Changed, second.Counts.Unchanged));
        Assert.Equal(2, test.Snapshots.Rows.Count);
        Assert.DoesNotContain(test.Source.LatestReads, code => code == Option);
        Assert.Equal(new DateOnly(2026, 12, 1), test.Snapshots.Rows[0].ObservedOn);
    }

    [Fact]
    public async Task NextDay_UnchangedListIsNotStored_AChangedListIsStoredWhole()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync();
        test.Clock.Now = WednesdayNight;
        test.Source.Lists[Shepna] = [new("سرمايه گذاري صدرتامين", 600, 6m), new("صندوق بازنشستگي", 300, 3m), new("تازه وارد", 150, 1.5m)];

        var result = await test.RunAllAsync();

        Assert.Equal((1, 1), (result.Counts.Changed, result.Counts.Unchanged));
        var wednesday = Assert.Single(test.Snapshots.Rows, row => row.ObservedOn == new DateOnly(2026, 12, 2));
        Assert.Equal(Shepna, wednesday.InstrumentCode);
        Assert.Equal(3, wednesday.List.Holdings.Count);       // the unchanged holders are in it too
    }

    [Fact]
    public async Task SameDay_ADifferentReadReplacesTheDay_ABackToYesterdayReadRemovesIt()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync();
        test.Clock.Now = WednesdayNight;
        var tuesdayList = test.Source.Lists[Foolad];
        test.Source.Lists[Foolad] = [new("سازمان توسعه", 900, 9m)];
        await test.RunAllAsync();
        test.Source.Lists[Foolad] = [new("سازمان توسعه", 950, 9.5m)];
        await test.RunAllAsync();
        Assert.Equal(950m, test.Snapshots.Rows.Single(row => row.InstrumentCode == Foolad && row.ObservedOn.Day == 2).List.Holdings[0].Shares);

        test.Source.Lists[Foolad] = tuesdayList;
        var back = await test.RunAllAsync();

        Assert.Equal(1, back.Counts.Changed);
        Assert.Single(test.Snapshots.Rows, row => row.InstrumentCode == Foolad);
    }

    [Fact]
    public async Task EmptyList_KeepsTheStoredSnapshot()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync();
        test.Clock.Now = WednesdayNight;
        test.Source.Lists[Foolad] = [];

        var result = await test.RunAllAsync();

        Assert.Equal((1, 0, 1), (result.Counts.Empty, result.Counts.Changed, result.Counts.Unchanged));
        Assert.Single(test.Snapshots.Rows, row => row.InstrumentCode == Foolad);
    }

    [Fact]
    public async Task AFailingInstrument_DoesNotStopTheRun()
    {
        var test = new Setup(TuesdayEvening);
        test.Source.Failing.Add(Foolad);

        var result = await test.RunAllAsync();

        Assert.Equal((ShareholderSyncStatus.Completed, 1, 1), (result.Status, result.Counts.Failed, result.Counts.Changed));
        Assert.Equal(Foolad, Assert.Single(result.Failures).InstrumentCode);
        Assert.Contains("status 403", test.Runs.Rows.Single().LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailuresInARow_AbortTheRun_AndKeepWhatWasStored()
    {
        var test = new Setup(TuesdayEvening, maxConsecutiveFailures: 3);
        for (var code = 1L; code <= 5; code++)
        {
            test.Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), code, $"ی{code}", $"نماد {code}", $"IRO1ZZZ{code}0001"));
            test.Source.Failing.Add(code);
        }

        var result = await test.RunAllAsync();

        Assert.Equal(ShareholderSyncStatus.Aborted, result.Status);
        Assert.Equal(3, result.Counts.Failed);
        Assert.Equal(2, result.Counts.Changed);         // فولاد and شپنا come first in symbol order
        Assert.Equal(2, test.Snapshots.Rows.Count);
        Assert.StartsWith("Stopped after 3 failed instruments in a row.", test.Runs.Rows.Single().LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoShareInTheCatalog_FailsTheRun()
    {
        var test = new Setup(TuesdayEvening);
        test.Catalog.Shares.Clear();
        var result = await test.RunAllAsync();
        Assert.Equal(ShareholderSyncStatus.Failed, result.Status);
        Assert.Empty(test.Source.LatestReads);
    }

    [Fact]
    public async Task OneSymbol_IsReadNow_AndShowsTheChangesAgainstTheDayBefore()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync();
        test.Clock.Now = WednesdayNight;
        test.Source.Lists[Shepna] = [new("سرمایه گذاری صدرتامین", 700, 7m), new("تازه وارد", 150, 1.5m)];

        var result = await test.Sync.RunOneAsync(Shepna, "User:admin", default);

        Assert.Equal((SingleSymbolSyncOutcome.Done, ShareholderReadOutcome.Changed), (result.Outcome, result.Read));
        Assert.Equal([Shepna], test.Source.LatestReads.Skip(2));
        Assert.Equal(new DateOnly(2026, 12, 1), result.View!.PreviousObservedOn);
        Assert.Equal(
            [HolderChangeKind.Increased, HolderChangeKind.Entered, HolderChangeKind.Left],
            result.View.Changes.Select(change => change.Kind).ToArray());
        var run = test.Runs.Rows.Last();
        Assert.Equal(("SingleSymbol", "Completed", "User:admin"), (run.Scope.ToString(), run.Status.ToString(), run.RequestedBy));
    }

    [Fact]
    public async Task OneSymbol_RefusesAnythingButAnOrdinaryShare_AndAnythingWhenSwitchedOff()
    {
        var test = new Setup(TuesdayEvening);
        Assert.Equal(SingleSymbolSyncOutcome.NotAnOrdinaryShare, (await test.Sync.RunOneAsync(Option, "User:admin", default)).Outcome);
        var off = new Setup(TuesdayEvening, enabled: false);
        Assert.Equal(SingleSymbolSyncOutcome.SwitchedOff, (await off.Sync.RunOneAsync(Foolad, "User:admin", default)).Outcome);
        Assert.Empty(test.Source.LatestReads.Concat(off.Source.LatestReads));
    }

    [Fact]
    public async Task ScheduledMoment_RunsOnlyWhenANewerListIsPublished_AndOncePerMoment()
    {
        var test = new Setup(TuesdayEvening);
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 2);      // Tuesday's trades → list dated Wednesday

        var first = await test.Cycle.RunDueSlotAsync("worker", default);
        var again = await test.Cycle.RunDueSlotAsync("worker", default);

        Assert.Equal(ShareholderCycleOutcome.Ran, first.Outcome);
        Assert.Equal(new ShareholderPublication(new(2026, 12, 2), new(2026, 12, 1)), first.Publication);
        Assert.Equal(ShareholderCycleOutcome.Idle, again.Outcome);
        var run = test.Runs.Rows.Single();
        Assert.Equal((ShareholderSyncTrigger.Scheduled, ShareholderSyncStatus.Completed), (run.Trigger, run.Status));
        Assert.Equal(new DateOnly(2026, 12, 2), run.Publication!.PublishedFor);
    }

    [Fact]
    public async Task WednesdayChain_TriesUntilTheListIsOut_ThenOnlyChecks()
    {
        var test = new Setup(TuesdayEvening);
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 2);
        await test.Cycle.RunDueSlotAsync("worker", default);                 // Tuesday 19:00: run

        var outcomes = new List<ShareholderCycleOutcome>();
        foreach (var (now, publishedUpTo) in new[]
                 {
                     (WednesdayNight, new DateOnly(2026, 12, 2)),     // Wednesday's lists not out yet
                     (ThursdayMidnight, new DateOnly(2026, 12, 2)),
                     (ThursdayMorning, new DateOnly(2026, 12, 5)),     // out: dated Saturday
                     (ThursdayEvening, new DateOnly(2026, 12, 5)),
                     (FridayEvening, new DateOnly(2026, 12, 5))
                 })
        {
            test.Clock.Now = now;
            test.Source.PublishedUpTo = publishedUpTo;
            outcomes.Add((await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
        }

        // Change «no-trading-day-retries» (BUG-144): once Wednesday's lists are stored, Thursday evening and Friday do nothing.
        Assert.Equal(
            [ShareholderCycleOutcome.NoNewData, ShareholderCycleOutcome.NoNewData, ShareholderCycleOutcome.Ran,
             ShareholderCycleOutcome.Idle, ShareholderCycleOutcome.Idle],
            outcomes);
        Assert.Equal(4, test.Runs.Rows.Count);
        Assert.Equal(2, test.Runs.Rows.Count(run => run.Status == ShareholderSyncStatus.Completed));
        Assert.Equal(4, test.Source.LatestReads.Count);    // two shares, two runs
    }

    [Fact]
    public async Task FollowUps_RetryEveryHalfHourUntilTheListIsOut_ThenStopUntilTheNextSlot()
    {
        // Saturday 2026-12-05 19:00 Tehran (owner's case): Wednesday's list (dated Saturday) is stored, Saturday's is late.
        var test = new Setup(DateTimeOffset.Parse("2026-12-05T15:30:00Z"), followUpMinutes: 30);
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Completed, new ShareholderPublication(new(2026, 12, 5), new(2026, 12, 2))));
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 5);

        var outcomes = new List<(string Tehran, ShareholderCycleOutcome Outcome)>();
        for (var now = DateTimeOffset.Parse("2026-12-05T15:30:00Z"); now <= DateTimeOffset.Parse("2026-12-05T20:40:00Z"); now += TimeSpan.FromMinutes(5))
        {
            test.Clock.Now = now;
            if (now >= DateTimeOffset.Parse("2026-12-05T17:15:00Z"))   // out at 20:45 Tehran, dated Sunday
                test.Source.PublishedUpTo = new DateOnly(2026, 12, 6);
            var result = await test.Cycle.RunDueSlotAsync("worker", default);
            if (result.Outcome != ShareholderCycleOutcome.Idle)
                outcomes.Add((now.ToOffset(ShareholderAttemptSchedule.TehranOffset).ToString("HH:mm"), result.Outcome));
        }

        Assert.Equal(
            [("19:00", ShareholderCycleOutcome.NoNewData), ("19:30", ShareholderCycleOutcome.NoNewData),
             ("20:00", ShareholderCycleOutcome.NoNewData), ("20:30", ShareholderCycleOutcome.NoNewData),
             ("21:00", ShareholderCycleOutcome.Ran)],
            outcomes);
        Assert.Equal(new DateOnly(2026, 12, 6), (await test.Runs.GetLastCompletedPublicationAsync(default))!.PublishedFor);
        // 21:30 … 23:30 were skipped without asking TSETMC; the admin page shows Sunday 19:00 next.
        Assert.Equal(5, test.Source.DateReads.Count / 2);
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T15:30:00Z"), (await test.Queries.GetStatusAsync(default)).NextAttempt);
    }

    [Fact]
    public async Task FollowUps_ContinueAfterAFailedRun_AndEndAtMidnight()
    {
        var test = new Setup(DateTimeOffset.Parse("2026-12-05T19:30:00Z"), followUpMinutes: 30);   // Saturday 23:00
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Completed, new ShareholderPublication(new(2026, 12, 5), new(2026, 12, 2))));
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Failed, null) with { Slot = DateTimeOffset.Parse("2026-12-05T15:30:00Z") });   // the 19:00 run failed
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 5);

        Assert.Equal(ShareholderCycleOutcome.NoNewData, (await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
        Assert.Equal(DateTimeOffset.Parse("2026-12-05T20:00:00Z"), (await test.Queries.GetStatusAsync(default)).NextAttempt);

        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T20:00:00Z");   // 23:30, the last follow-up
        Assert.Equal(ShareholderCycleOutcome.NoNewData, (await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T15:30:00Z"), (await test.Queries.GetStatusAsync(default)).NextAttempt);

        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T20:31:00Z");   // Sunday 00:01: nothing until Sunday 19:00
        Assert.Equal(ShareholderCycleOutcome.Idle, (await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
    }

    [Fact]
    public async Task ScheduledMoment_NoProbeAnswers_IsRecordedAsCheckFailed()
    {
        var test = new Setup(TuesdayEvening);
        test.Source.DatesFail = true;
        var result = await test.Cycle.RunDueSlotAsync("worker", default);
        Assert.Equal(ShareholderCycleOutcome.CheckFailed, result.Outcome);
        Assert.Equal(ShareholderSyncStatus.CheckFailed, test.Runs.Rows.Single().Status);
        Assert.Contains("status 500", result.Error, StringComparison.Ordinal);
        Assert.Empty(test.Source.LatestReads);
    }

    [Fact]
    public async Task ScheduledMoment_WaitsWhileAnotherRunIsActive()
    {
        var test = new Setup(TuesdayEvening);
        await test.Runs.QueueAllSymbolsAsync("User:admin", default);
        var result = await test.Cycle.RunDueSlotAsync("worker", default);
        Assert.Equal(ShareholderCycleOutcome.Deferred, result.Outcome);
        Assert.Empty(test.Source.DateReads);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task SwitchedOff_NoScheduledRequest(bool enabled, bool scheduleEnabled)
    {
        var test = new Setup(TuesdayEvening, enabled, scheduleEnabled);
        Assert.Equal(ShareholderCycleOutcome.Idle, (await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
        Assert.Empty(test.Source.DateReads);
        Assert.Empty(test.Runs.Rows);
    }

    [Fact]
    public async Task QueuedManualRun_IsRunByTheWorker_WithoutACheck_ButRecordsThePublication()
    {
        var test = new Setup(TuesdayEvening);
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 2);
        var (outcome, queued) = await test.Queries.QueueAllSymbolsAsync("User:admin", default);
        var (secondOutcome, active) = await test.Queries.QueueAllSymbolsAsync("User:other", default);

        var result = await test.Cycle.RunQueuedAsync("worker", default);

        Assert.Equal((QueueAllSymbolsOutcome.Queued, QueueAllSymbolsOutcome.AlreadyActive), (outcome, secondOutcome));
        Assert.Equal(queued!.Id, active!.Id);
        Assert.Equal(ShareholderCycleOutcome.Ran, result.Outcome);
        var run = test.Runs.Rows.Single();
        Assert.Equal((ShareholderSyncStatus.Completed, 2), (run.Status, run.Counts.Changed));
        Assert.Equal(new DateOnly(2026, 12, 2), run.Publication!.PublishedFor);
        Assert.Equal(2, test.Source.DateReads.Count);     // the probes' dated lists, read once
        Assert.Equal(ShareholderCycleOutcome.Idle, (await test.Cycle.RunQueuedAsync("worker", default)).Outcome);
    }

    // ---- Change «latest-session-date» (BUG-102): the confirmed session (AC-01, AC-02) ----

    [Fact]
    public async Task EveryWrite_CarriesTheRunsSession_AndAnUnchangedReadConfirmsTheMatchedSnapshot()
    {
        var test = new Setup(TuesdayEvening);
        var tuesday = new DateOnly(2026, 12, 1);
        var wednesday = new DateOnly(2026, 12, 2);
        await test.RunAllAsync(session: tuesday);
        Assert.All(test.Snapshots.Writes, write => Assert.Equal(tuesday, write.Session));
        Assert.All(test.Snapshots.Rows, row => Assert.Equal(tuesday, row.ConfirmedThrough));

        // Wednesday: شپنا changes (a new snapshot with the session), فولاد is read the same (confirmed, no new row).
        test.Clock.Now = WednesdayNight;
        test.Source.Lists[Shepna] = [new("سرمايه گذاري صدرتامين", 650, 6.5m), new("صندوق بازنشستگي", 300, 3m)];
        var result = await test.RunAllAsync(session: wednesday);

        Assert.Equal((1, 1), (result.Counts.Changed, result.Counts.Unchanged));
        Assert.Equal((Foolad, tuesday, wednesday), Assert.Single(test.Snapshots.Confirmations));
        Assert.Equal(wednesday, test.Snapshots.Rows.Single(row => row.InstrumentCode == Foolad).ConfirmedThrough);
        Assert.Equal(wednesday, test.Snapshots.Rows.Single(row => row.InstrumentCode == Shepna && row.ObservedOn == wednesday).ConfirmedThrough);
        Assert.Equal(tuesday, test.Snapshots.Rows.Single(row => row.InstrumentCode == Shepna && row.ObservedOn == tuesday).ConfirmedThrough);

        // The same day again: the matched snapshot is the same-day one.
        await test.RunAllAsync(session: wednesday);
        Assert.Contains((Shepna, wednesday, wednesday), test.Snapshots.Confirmations);
    }

    [Fact]
    public async Task AReadWithoutASession_AnEmptyAFailedOrARefusedRead_ConfirmNothing()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync(session: new DateOnly(2026, 12, 1));
        test.Clock.Now = WednesdayNight;

        await test.RunAllAsync();                                           // no publication check: no session
        var single = await test.Sync.RunOneAsync(Foolad, "User:admin", default);
        test.Source.Lists[Foolad] = [];
        test.Source.Lists[Shepna] = [new("بیش", 600, 60m), new("بیشتر", 600, 60m)];
        var emptyAndRefused = await test.RunAllAsync(session: new DateOnly(2026, 12, 2));
        test.Source.Failing.Add(Foolad);
        test.Source.Failing.Add(Shepna);
        var failed = await test.RunAllAsync(session: new DateOnly(2026, 12, 2));

        Assert.Equal(ShareholderReadOutcome.Unchanged, single.Read);
        // Change «partial-publication» (BUG-126): no dated list for a share with stored holders waits instead of Empty.
        Assert.Equal((0, 1, 1), (emptyAndRefused.Counts.Empty, emptyAndRefused.Counts.Waiting, emptyAndRefused.Counts.Refused));
        Assert.Equal(2, failed.Counts.Failed);
        Assert.Empty(test.Snapshots.Confirmations);
        Assert.All(test.Snapshots.Rows, row => Assert.Equal(new DateOnly(2026, 12, 1), row.ConfirmedThrough));
    }

    [Fact]
    public async Task ASingleSymbolRead_StoresAChangeWithoutASession_AndABackToYesterdayReadConfirmsTheEarlierSnapshot()
    {
        var test = new Setup(TuesdayEvening);
        var tuesday = new DateOnly(2026, 12, 1);
        var wednesday = new DateOnly(2026, 12, 2);
        await test.RunAllAsync(session: tuesday);
        test.Clock.Now = WednesdayNight;
        var tuesdayList = test.Source.Lists[Foolad];
        test.Source.Lists[Foolad] = [new("سازمان توسعه", 900, 9m)];

        await test.Sync.RunOneAsync(Foolad, "User:admin", default);
        Assert.Null(test.Snapshots.Writes[^1].Session);
        Assert.Null(test.Snapshots.Rows.Single(row => row.InstrumentCode == Foolad && row.ObservedOn == wednesday).ConfirmedThrough);

        test.Source.Lists[Foolad] = tuesdayList;
        await test.RunAllAsync(session: wednesday);

        var removal = Assert.Single(test.Snapshots.Writes, write => write.Action == ShareholdingSnapshotAction.RemoveDay);
        Assert.Equal((Foolad, (DateOnly?)wednesday), (removal.Instrument.InstrumentCode, removal.Session));
        Assert.Equal(wednesday, Assert.Single(test.Snapshots.Rows, row => row.InstrumentCode == Foolad).ConfirmedThrough);
    }

    [Fact]
    public async Task AFailedConfirmation_IsStillAnUnchangedRead()
    {
        var test = new Setup(TuesdayEvening);
        await test.RunAllAsync(session: new DateOnly(2026, 12, 1));
        test.Clock.Now = WednesdayNight;
        test.Snapshots.ConfirmFails = true;

        var result = await test.RunAllAsync(session: new DateOnly(2026, 12, 2));

        Assert.Equal((ShareholderSyncStatus.Completed, 2, 0), (result.Status, result.Counts.Unchanged, result.Counts.Failed));
        Assert.Equal(2, test.Snapshots.Confirmations.Count);
    }

    [Fact]
    public async Task TheAdminView_OfAListTheLatestSessionLeftUnchanged_ShowsNoChange_AndDatesItByThatSession()
    {
        var test = new Setup(TuesdayEvening);
        var tuesday = new DateOnly(2026, 12, 1);
        var wednesday = new DateOnly(2026, 12, 2);
        var thursday = new DateOnly(2026, 12, 3);
        await test.RunAllAsync(session: tuesday);
        test.Clock.Now = WednesdayNight;
        test.Source.Lists[Foolad] = [new("سازمان توسعه ونوسازي معادن", 323_334_093_547, 16.709m), new("شركت توسعه سرمايه رفاه", 213_548_440_651, 11.035m)];
        await test.RunAllAsync(session: wednesday);

        var changed = await test.Queries.GetInstrumentAsync(Foolad, default);
        Assert.True(changed!.ChangedOnLatestSession);
        Assert.Equal(ShareholdingDay.Session(wednesday), changed.AsOf);
        Assert.Contains(changed.Changes, change => change.Kind == HolderChangeKind.Increased);

        test.Clock.Now = ThursdayEvening;
        await test.RunAllAsync(session: thursday);
        var unchanged = await test.Queries.GetInstrumentAsync(Foolad, default);

        Assert.False(unchanged!.ChangedOnLatestSession);
        Assert.Equal((ShareholdingDay.Session(thursday), ShareholdingDay.Session(wednesday), (DateOnly?)tuesday),
            (unchanged.AsOf, unchanged.ListSince, unchanged.PreviousObservedOn));
        Assert.All(unchanged.Changes, change => Assert.Equal(HolderChangeKind.Unchanged, change.Kind));
    }

    [Fact]
    public async Task Status_ShowsTheNextMomentAndTheLastPublication()
    {
        var test = new Setup(DateTimeOffset.Parse("2026-12-02T16:30:00Z"));   // Wednesday 20:00
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Completed, new ShareholderPublication(new(2026, 12, 2), new(2026, 12, 1))));

        var status = await test.Queries.GetStatusAsync(default);

        Assert.Equal(DateTimeOffset.Parse("2026-12-02T18:30:00Z"), status.NextAttempt);
        Assert.Equal(new DateOnly(2026, 12, 1), status.LastPublication!.AfterSession);
        Assert.Equal("Wednesday 22:00", status.ScheduleTehran[4]);
    }

    // ---- Change «dated-daily-read» (خزامیا, 1405/09/14): the dated list, Waiting, waiting-only follow-ups ----

    [Fact]
    public async Task ARunWithAPublication_ReadsTheDatedList_AndAShareWhoseListIsNotOutYetWaits()
    {
        // خزامیا: the latest service still had the previous session's list; the dated one has not published it yet.
        var test = new Setup(WednesdayNight);
        test.Source.NotOutYet.Add(Foolad);

        var result = await test.RunAllAsync(session: new DateOnly(2026, 12, 2));

        Assert.Equal((ShareholderSyncStatus.Completed, 1, 1, 0), (result.Status, result.Counts.Changed, result.Counts.Waiting, result.Counts.Failed));
        Assert.All(test.Source.DatedReads, read => Assert.Equal(new DateOnly(2026, 12, 3), read.Date));
        Assert.DoesNotContain(test.Snapshots.Rows, row => row.InstrumentCode == Foolad);
        Assert.DoesNotContain(test.Snapshots.Confirmations, confirmation => confirmation.InstrumentCode == Foolad);
    }

    [Fact]
    public async Task ARunWithAPublication_StoresUnderTheSessionItFollows_HoweverLateItIsRead()
    {
        // Wednesday's trades read on Friday evening (owner, 2026-12-05): stored as Wednesday, not Friday.
        var test = new Setup(FridayEvening);
        var wednesday = new DateOnly(2026, 12, 2);

        await test.RunAllAsync(session: wednesday);

        Assert.All(test.Snapshots.Rows, row => Assert.Equal((wednesday, (DateOnly?)wednesday), (row.ObservedOn, row.ConfirmedThrough)));
    }

    [Fact]
    public async Task ADatedAnswerWithNoListAtAll_IsAnEmptyRead_NotWaiting()
    {
        var test = new Setup(WednesdayNight);
        test.Source.NoLists.Add(Shepna);

        var result = await test.RunAllAsync(session: new DateOnly(2026, 12, 2));

        Assert.Equal((1, 1, 0), (result.Counts.Changed, result.Counts.Empty, result.Counts.Waiting));
    }

    [Fact]
    public async Task FollowUps_ReReadOnlyTheWaitingShares_UntilOneResolvesNothing()
    {
        // Saturday 19:00 Tehran: Saturday's list is out for شپنا but not yet for فولاد.
        var test = new Setup(DateTimeOffset.Parse("2026-12-05T15:30:00Z"), followUpMinutes: 30);
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Completed, new ShareholderPublication(new(2026, 12, 5), new(2026, 12, 2))));
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 6);
        test.Source.NotOutYet.Add(Foolad);
        // BUG-138: a follow-up reads only shares with a stored list; فولاد has Wednesday's.
        test.Snapshots.Rows.Add(new StoredRow(Foolad, new(2026, 12, 2), ShareholderList.From(test.Source.Lists[Shepna]),
            DateTimeOffset.Parse("2026-12-02T15:40:00Z"), new DateOnly(2026, 12, 2)));

        var first = await test.Cycle.RunDueSlotAsync("worker", default);
        Assert.Equal((ShareholderCycleOutcome.Ran, 1, 1), (first.Outcome, first.Run!.Counts.Changed, first.Run.Counts.Waiting));

        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T16:00:00Z");   // 19:30: فولاد still waiting
        test.Source.DatedReads.Clear();
        var second = await test.Cycle.RunDueSlotAsync("worker", default);
        Assert.Equal((ShareholderCycleOutcome.Ran, 1, 1), (second.Outcome, second.Run!.Counts.Planned, second.Run.Counts.Waiting));
        Assert.Equal(Foolad, Assert.Single(test.Source.DatedReads).InstrumentCode);

        // 20:00: the 19:30 follow-up resolved nothing, so the chain stops; the next morning's re-read picks فولاد up.
        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T16:30:00Z");
        test.Source.NotOutYet.Clear();
        test.Source.DatedReads.Clear();
        var third = await test.Cycle.RunDueSlotAsync("worker", default);
        Assert.Equal(ShareholderCycleOutcome.Idle, third.Outcome);           // BUG-144: Saturday's session stored, chain idle
        Assert.Empty(test.Source.DatedReads);
    }

    [Fact]
    public async Task AHaltedShare_StopsTheFollowUps_AfterOneThatResolvesNothing()
    {
        var test = new Setup(DateTimeOffset.Parse("2026-12-05T19:30:00Z"), followUpMinutes: 30);   // Saturday 23:00
        var publication = new ShareholderPublication(new(2026, 12, 6), new(2026, 12, 5));
        test.Runs.Rows.Add(Run(ShareholderSyncStatus.Completed, publication) with
        {
            Slot = DateTimeOffset.Parse("2026-12-05T15:30:00Z"),
            Counts = ShareholderRunCounts.None with { Planned = 2, Changed = 1 } with { Waiting = 1 },
            CompletedAt = DateTimeOffset.Parse("2026-12-05T15:40:00Z")
        });
        test.Source.PublishedUpTo = new DateOnly(2026, 12, 6);
        test.Source.NotOutYet.Add(Foolad);
        test.Snapshots.Rows.Add(new StoredRow(Shepna, new(2026, 12, 5), ShareholderList.From(test.Source.Lists[Shepna]),
            DateTimeOffset.Parse("2026-12-05T15:40:00Z"), new DateOnly(2026, 12, 5)));
        test.Snapshots.Rows.Add(new StoredRow(Foolad, new(2026, 12, 2), ShareholderList.From(test.Source.Lists[Shepna]),
            DateTimeOffset.Parse("2026-12-02T15:40:00Z"), new DateOnly(2026, 12, 2)));

        var at2300 = await test.Cycle.RunDueSlotAsync("worker", default);
        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T20:00:00Z");   // 23:30, the last follow-up
        var at2330 = await test.Cycle.RunDueSlotAsync("worker", default);
        test.Clock.Now = DateTimeOffset.Parse("2026-12-05T20:31:00Z");   // Sunday 00:01

        Assert.Equal(1, at2300.Run!.Counts.Waiting);
        Assert.Equal(ShareholderCycleOutcome.Idle, at2330.Outcome);   // BUG-138: 23:00 resolved nothing; BUG-144: no row
        Assert.Equal(ShareholderCycleOutcome.Idle, (await test.Cycle.RunDueSlotAsync("worker", default)).Outcome);
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T15:30:00Z"), (await test.Queries.GetStatusAsync(default)).NextAttempt);
    }

    private static ShareholderSyncRun Run(ShareholderSyncStatus status, ShareholderPublication? publication) => new(
        Guid.NewGuid(), ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null, null, "schedule", status,
        publication, ShareholderRunCounts.None, DateTimeOffset.Parse("2026-12-01T15:30:00Z"), null, null, null);

    private sealed class Setup
    {
        public Setup(DateTimeOffset now, bool enabled = true, bool scheduleEnabled = true, int maxConsecutiveFailures = 20,
            int followUpMinutes = 0)
        {
            Clock = new MutableClock(now);
            Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
            schedule = schedule.WithFollowUps(TimeSpan.FromMinutes(followUpMinutes));
            // These tests predate change «partial-publication»: a newly published list is read at once.
            var settings = new ShareholderSyncSettings(enabled, scheduleEnabled, schedule, [Foolad, Shepna], TimeSpan.Zero,
                maxConsecutiveFailures) { PublicationSettle = TimeSpan.Zero };
            Runs = new InMemoryRuns(Clock);
            Sync = new MajorShareholdersSyncUseCase(Source, Source, Catalog, Snapshots, Runs, settings, Clock);
            Cycle = new ShareholderWorkerCycle(Sync, Source, Runs, settings, Clock);
            Queries = new ShareholdersQueries(Catalog, Snapshots, Runs, settings, Clock);
        }

        public MutableClock Clock { get; }
        public FakeSource Source { get; } = new();
        public FakeCatalog Catalog { get; } = new();
        public InMemorySnapshots Snapshots { get; } = new();
        public InMemoryRuns Runs { get; }
        public MajorShareholdersSyncUseCase Sync { get; }
        public ShareholderWorkerCycle Cycle { get; }
        public ShareholdersQueries Queries { get; }

        /// <param name="session">The session the run's publication check found; null for a run without one.</param>
        public async Task<ShareholderRunResult> RunAllAsync(DateOnly? session = null)
        {
            var publication = session is { } after ? new ShareholderPublication(after.AddDays(1), after) : null;
            var run = await Runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.AllSymbols,
                null, null, "User:admin", ShareholderSyncStatus.Running, publication), "test", ShareholderSyncSettings.Lease, default);
            var result = await Sync.RunAllAsync(run!, default);
            return result;
        }
    }

    internal sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed class FakeSource : IMajorShareholdersSource, IShareholderDatedListSource
    {
        /// <summary>Change «dated-daily-read»: shares whose list of the asked date is not out yet (older list only).</summary>
        public HashSet<long> NotOutYet { get; } = [];

        /// <summary>Shares the dated service answers with no list at all (no major shareholder).</summary>
        public HashSet<long> NoLists { get; } = [];

        /// <summary>Dated reads land in <see cref="LatestReads"/> too: both are the run's one read per share.</summary>
        public List<(long InstrumentCode, DateOnly Date)> DatedReads { get; } = [];

        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            LatestReads.Add(instrumentCode);
            DatedReads.Add((instrumentCode, date));
            if (Failing.Contains(instrumentCode)) return Task.FromResult(ShareholderDatedListsResult.Failed("status 403"));
            if (NoLists.Contains(instrumentCode)) return Task.FromResult(ShareholderDatedListsResult.Ok([]));
            var rows = Lists.GetValueOrDefault(instrumentCode, [new("دیگری", 100, 5m)]);
            var listDate = NotOutYet.Contains(instrumentCode) ? date.AddDays(-1) : date;
            return Task.FromResult(ShareholderDatedListsResult.Ok([new DatedShareholderRows(listDate, rows)]));
        }

        public Dictionary<long, ShareholderSourceRow[]> Lists { get; } = new()
        {
            [Foolad] = [new("سازمان توسعه ونوسازي معادن", 323_334_093_547, 16.709m), new("شركت توسعه سرمايه رفاه", 203_548_440_651, 10.519m)],
            [Shepna] = [new("سرمايه گذاري صدرتامين", 600, 6m), new("صندوق بازنشستگي", 300, 3m)]
        };

        public HashSet<long> Failing { get; } = [];
        public bool DatesFail { get; set; }
        public DateOnly PublishedUpTo { get; set; } = new(2026, 12, 2);
        public List<long> LatestReads { get; } = [];
        public List<long> DateReads { get; } = [];
        public List<DateOnly> AskedDates { get; } = [];

        /// <summary>The real answer the morning after a session: asked with today, only the newest list's date.</summary>
        public bool NewestOnlyFromItsDate { get; set; }

        public Task<ShareholderSourceResult> GetLatestAsync(long instrumentCode, CancellationToken cancellationToken)
        {
            LatestReads.Add(instrumentCode);
            return Task.FromResult(Failing.Contains(instrumentCode)
                ? ShareholderSourceResult.Failed("status 403")
                : ShareholderSourceResult.Ok(Lists.GetValueOrDefault(instrumentCode, [new("دیگری", 100, 5m)])));
        }

        public Task<ShareholderDatesResult> GetListDatesAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            DateReads.Add(instrumentCode);
            AskedDates.Add(date);
            // BUG-126 follow-up: asked with the newest list's own date (or later), TSETMC answers with that list only.
            if (!DatesFail && NewestOnlyFromItsDate && date >= PublishedUpTo)
                return Task.FromResult(ShareholderDatesResult.Ok([PublishedUpTo]));
            // The session on or before the newest published list, and that list (dated with the next session).
            return Task.FromResult(DatesFail
                ? ShareholderDatesResult.Failed("status 500")
                : ShareholderDatesResult.Ok([PublishedUpTo.AddDays(PublishedUpTo.DayOfWeek == DayOfWeek.Saturday ? -3 : -1), PublishedUpTo]));
        }
    }

    internal sealed class FakeCatalog : IShareholderInstrumentCatalog
    {
        public List<ShareholderInstrument> Shares { get; } =
        [
            new(Guid.NewGuid(), Shepna, "شپنا", "پالایش نفت اصفهان", "IRO1PNES0000"),
            new(Guid.NewGuid(), Foolad, "فولاد", "فولاد مبارکه اصفهان", "IRO1FOLD0009")
        ];

        public Task<IReadOnlyList<ShareholderInstrument>> ListOrdinarySharesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderInstrument>>(Shares.OrderBy(share => share.Symbol, StringComparer.Ordinal).ToArray());

        public Task<ShareholderInstrument?> FindOrdinaryShareAsync(long instrumentCode, CancellationToken cancellationToken) =>
            Task.FromResult(Shares.FirstOrDefault(share => share.InstrumentCode == instrumentCode));

        public Task<IReadOnlyList<ShareholderInstrument>> SearchOrdinarySharesAsync(string query, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderInstrument>>(Shares.Where(share => share.Symbol.Contains(query)).Take(limit).ToArray());
    }

    internal sealed record StoredRow(
        long InstrumentCode, DateOnly ObservedOn, ShareholderList List, DateTimeOffset FetchedAt, DateOnly? ConfirmedThrough = null,
        DateOnly? RunSession = null);

    /// <summary>Keeps the confirmed session as the PostgreSQL store does: set on insert, moved forward only.</summary>
    internal sealed class InMemorySnapshots : IShareholdingSnapshotStore
    {
        public List<StoredRow> Rows { get; } = [];
        public List<ShareholdingWrite> Writes { get; } = [];
        public List<(long InstrumentCode, DateOnly ObservedOn, DateOnly Session)> Confirmations { get; } = [];
        public bool ConfirmFails { get; set; }

        public Task<IReadOnlySet<long>> ListHeldThroughAsync(DateOnly session, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(Rows
                .Where(row => row.ConfirmedThrough is { } through && through >= session)
                .Select(row => row.InstrumentCode)
                .ToHashSet());

        public Task<IReadOnlySet<long>> ListListedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(Rows.Select(row => row.InstrumentCode).ToHashSet());

        public Task ConfirmAsync(long instrumentCode, DateOnly observedOn, DateOnly session, CancellationToken cancellationToken)
        {
            Confirmations.Add((instrumentCode, observedOn, session));
            if (ConfirmFails) return Task.CompletedTask; // the store logs and swallows a failed write
            Forward(row => row.InstrumentCode == instrumentCode && row.ObservedOn == observedOn, session);
            return Task.CompletedTask;
        }

        private void Forward(Func<StoredRow, bool> which, DateOnly session)
        {
            var index = Rows.FindIndex(row => which(row));
            if (index >= 0)
                Rows[index] = Rows[index] with { ConfirmedThrough = ShareholdingConfirmation.Next(Rows[index].ConfirmedThrough, session) };
        }

        public List<(long InstrumentCode, DateOnly ObservedOn)> Rewrites { get; } = [];

        public Task<bool> RewriteIndividualsAsync(long instrumentCode, DateOnly observedOn, ShareholderList list, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.InstrumentCode == instrumentCode && row.ObservedOn == observedOn &&
                                              row.List.Fingerprint == list.LegacyFingerprint);
            if (!list.HasSeveralIndividuals || index < 0) return Task.FromResult(false);
            Rows[index] = Rows[index] with { List = list };
            Rewrites.Add((instrumentCode, observedOn));
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<StoredIndividualSnapshot>> ListIndividualSnapshotsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredIndividualSnapshot>>(Rows
                .Where(row => row.List.Holdings.Any(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)))
                .OrderBy(row => row.InstrumentCode).ThenBy(row => row.ObservedOn)
                .Select(row => new StoredIndividualSnapshot(row.InstrumentCode, row.ObservedOn, null, row.List.Fingerprint))
                .ToArray());

        public Task<ShareholdingBaseline> GetBaselineAsync(long instrumentCode, DateOnly day, CancellationToken cancellationToken)
        {
            var mine = Rows.Where(row => row.InstrumentCode == instrumentCode).ToArray();
            var earlier = mine.Where(row => row.ObservedOn < day).MaxBy(row => row.ObservedOn);
            var same = mine.SingleOrDefault(row => row.ObservedOn == day);
            return Task.FromResult(new ShareholdingBaseline(Summary(earlier), Summary(same)));
        }

        public Task ApplyAsync(ShareholdingWrite write, CancellationToken cancellationToken)
        {
            Writes.Add(write);
            if (write.Action is ShareholdingSnapshotAction.ReplaceDay or ShareholdingSnapshotAction.RemoveDay)
                Rows.RemoveAll(row => row.InstrumentCode == write.Instrument.InstrumentCode && row.ObservedOn == write.ObservedOn);
            if (write.Action is ShareholdingSnapshotAction.Insert or ShareholdingSnapshotAction.ReplaceDay)
            {
                if (Rows.Any(row => row.InstrumentCode == write.Instrument.InstrumentCode && row.ObservedOn == write.ObservedOn))
                    throw new ShareholdingWriteConflictException("duplicate");
                Rows.Add(new StoredRow(write.Instrument.InstrumentCode, write.ObservedOn, write.List, write.FetchedAt, write.Session, write.Session));
            }
            else if (write.Action == ShareholdingSnapshotAction.RemoveDay && write.Session is { } session)
            {
                var earlier = Rows.Where(row => row.InstrumentCode == write.Instrument.InstrumentCode && row.ObservedOn < write.ObservedOn)
                    .MaxBy(row => row.ObservedOn);
                if (earlier is not null) Forward(row => row == earlier, session);
            }

            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<StoredShareholdingList> Latest, IReadOnlyList<DateOnly> Dates)> GetHistoryAsync(
            long instrumentCode, int maximumDates, CancellationToken cancellationToken)
        {
            var mine = Rows.Where(row => row.InstrumentCode == instrumentCode).OrderByDescending(row => row.ObservedOn).ToArray();
            IReadOnlyList<StoredShareholdingList> latest = mine.Take(2)
                .Select(row => new StoredShareholdingList(row.ObservedOn, row.FetchedAt, row.List.Holdings, null, row.RunSession, row.ConfirmedThrough)).ToArray();
            IReadOnlyList<DateOnly> dates = mine.Take(maximumDates).Select(row => row.ObservedOn).ToArray();
            return Task.FromResult((latest, dates));
        }

        private static StoredShareholdingSnapshot? Summary(StoredRow? row) =>
            row is null ? null : new StoredShareholdingSnapshot(row.ObservedOn, row.List.Fingerprint, row.List.Holdings.Count);
    }

    /// <summary>Keeps the two database rules: one active all-symbols run and one row per scheduled moment.</summary>
    internal sealed class InMemoryRuns(TimeProvider clock) : IShareholderSyncRunStore
    {
        public List<ShareholderSyncRun> Rows { get; } = [];

        public Task<ShareholderSyncRun?> GetActiveAllSymbolsRunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Scope == ShareholderSyncScope.AllSymbols && run.IsActive));

        public async Task<ShareholderSyncRun?> QueueAllSymbolsAsync(string requestedBy, CancellationToken cancellationToken) =>
            await AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.AllSymbols, null, null,
                requestedBy, ShareholderSyncStatus.Queued, null), null, ShareholderSyncSettings.Lease, cancellationToken);

        public Task<ShareholderSyncRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(run => run.Status == ShareholderSyncStatus.Queued);
            if (index < 0) return Task.FromResult<ShareholderSyncRun?>(null);
            Rows[index] = Rows[index] with { Status = ShareholderSyncStatus.Running, StartedAt = clock.GetUtcNow() };
            return Task.FromResult<ShareholderSyncRun?>(Rows[index]);
        }

        public Task<ShareholderSyncRun?> AddAsync(NewShareholderSyncRun run, string? owner, TimeSpan lease, CancellationToken cancellationToken)
        {
            var active = run.Scope == ShareholderSyncScope.AllSymbols &&
                         run.Status is ShareholderSyncStatus.Queued or ShareholderSyncStatus.Running &&
                         Rows.Any(row => row.Scope == ShareholderSyncScope.AllSymbols && row.IsActive);
            if (active || (run.Slot is { } slot && Rows.Any(row => row.Slot == slot)))
                return Task.FromResult<ShareholderSyncRun?>(null);
            var row = new ShareholderSyncRun(Guid.NewGuid(), run.Trigger, run.Scope, run.InstrumentCode, run.Slot, run.RequestedBy,
                run.Status, run.Publication, ShareholderRunCounts.None, clock.GetUtcNow(), clock.GetUtcNow(), null, run.LastError);
            Rows.Add(row);
            return Task.FromResult<ShareholderSyncRun?>(row);
        }

        public Task<bool> IsSlotRecordedAsync(DateTimeOffset slot, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Any(row => row.Slot == slot));

        public Task<bool> HasCompletedScheduledRunSinceAsync(DateTimeOffset slot, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Any(row => row.Trigger is ShareholderSyncTrigger.Scheduled or ShareholderSyncTrigger.Verify &&
                                            row.Scope == ShareholderSyncScope.AllSymbols &&
                                            row.Status == ShareholderSyncStatus.Completed && row.Slot >= slot &&
                                            row.Counts.Waiting == 0));

        public Task<ShareholderSyncRun?> GetLastCompletedAllSymbolsRunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows
                .Where(run => run.Scope == ShareholderSyncScope.AllSymbols && run.Status == ShareholderSyncStatus.Completed &&
                              run.Publication is not null)
                .OrderByDescending(run => run.Publication!.PublishedFor)
                .ThenByDescending(run => run.CompletedAt)
                .FirstOrDefault());

        public Task ReportProgressAsync(Guid runId, ShareholderRunCounts counts, string? lastError, TimeSpan lease, CancellationToken cancellationToken)
        {
            Update(runId, run => run with { Counts = counts, LastError = lastError });
            return Task.CompletedTask;
        }

        public Task CompleteAsync(Guid runId, ShareholderSyncStatus status, ShareholderRunCounts counts, ShareholderPublication? publication,
            string? lastError, CancellationToken cancellationToken)
        {
            Update(runId, run => run with
            {
                Status = status, Counts = counts, Publication = publication, LastError = lastError, CompletedAt = clock.GetUtcNow()
            });
            return Task.CompletedTask;
        }

        public Task<int> AbandonExpiredAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<ShareholderPublication?> GetLastCompletedPublicationAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows
                .Where(run => run.Scope == ShareholderSyncScope.AllSymbols && run.Status == ShareholderSyncStatus.Completed && run.Publication is not null)
                .Select(run => run.Publication)
                .MaxBy(publication => publication!.PublishedFor));

        public Task<IReadOnlyList<ShareholderSyncRun>> ListRecentAsync(int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderSyncRun>>(Rows.AsEnumerable().Reverse().Take(count).ToArray());

        public Task<DateTimeOffset?> GetFirstSightingAsync(DateOnly publishedFor, CancellationToken cancellationToken) =>
            Task.FromResult(Rows
                .Where(run => run.Status == ShareholderSyncStatus.Settling && run.Publication?.PublishedFor == publishedFor)
                .Select(run => (DateTimeOffset?)run.RequestedAt)
                .Min());

        public Task<bool> HasCompletedVerifyRunAsync(DateOnly publishedFor, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Any(run => run.Trigger == ShareholderSyncTrigger.Verify && run.Status == ShareholderSyncStatus.Completed &&
                                            run.Publication?.PublishedFor == publishedFor));

        public async Task<ShareholderSyncRun?> QueueRepairAsync(
            string requestedBy, ShareholderRepairRequest request, CancellationToken cancellationToken)
        {
            var run = await AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Repair, ShareholderSyncScope.AllSymbols, null, null,
                requestedBy, ShareholderSyncStatus.Queued, null), null, ShareholderSyncSettings.Lease, cancellationToken);
            if (run is null) return null;
            Update(run.Id, row => row with { Repair = request });
            return Rows.Single(row => row.Id == run.Id);
        }

        public Task RecordRepairResultsAsync(
            Guid runId, IReadOnlyList<ShareholderRepairSessionResult> results, CancellationToken cancellationToken)
        {
            Update(runId, run => run with { RepairResults = results.ToArray() });
            return Task.CompletedTask;
        }

        private void Update(Guid id, Func<ShareholderSyncRun, ShareholderSyncRun> change)
        {
            var index = Rows.FindIndex(run => run.Id == id);
            Rows[index] = change(Rows[index]);
        }
    }
}
