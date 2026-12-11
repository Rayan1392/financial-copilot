using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using static FinancialCopilot.UnitTests.MajorShareholders181UseCaseTests;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 181 «partial-publication» (BUG-126): TSETMC writes a session's dated lists row by row, so a list read right after
/// the new date shows can be a part of the session's list. Uses the real rows of شگل for sessions 1405/09/14–16.
/// </summary>
public sealed class MajorShareholders181PartialPublicationTests
{
    private const long Shegol = 44153164692325703;

    // Tehran = UTC+03:30. 2026-12-06 is a Sunday.
    private static readonly DateTimeOffset SundayEvening = DateTimeOffset.Parse("2026-12-06T15:30:20Z");   // 19:00:20
    private static readonly DateTimeOffset MondayMorning = DateTimeOffset.Parse("2026-12-07T04:30:20Z");   // 08:00:20

    private static readonly DateOnly Session0905 = new(2026, 12, 5);
    private static readonly DateOnly Session0906 = new(2026, 12, 6);
    private static readonly DateOnly Session0907 = new(2026, 12, 7);

    private static readonly ShareholderSourceRow Behshahr = new("شركت مديريت صنعت شوينده توسعه صنايع بهشهر-س خ -", 4_263_400_000, 69.328m);
    private static readonly ShareholderSourceRow Group = new("شركت سرمايه گذاري گروه صنايع بهشهرايران -سهامي", 67_772_620, 1.102m);

    private static ShareholderSourceRow Person(decimal shares, decimal percent) => new("شخص حقيقي", shares, percent);

    // TSETMC: list after session 1405/09/14 (dEven 20261206), 09/15 (20261207) and 09/16 (20261208).
    private static readonly ShareholderSourceRow[] After0905 = [Behshahr, Person(138_832_442, 2.257m), Group];
    private static readonly ShareholderSourceRow[] After0906 = [Behshahr, Person(139_078_436, 2.261m), Group];
    private static readonly ShareholderSourceRow[] After0906Part = [Behshahr, Person(139_078_436, 2.261m)];   // what was stored
    private static readonly ShareholderSourceRow[] After0907 = [Behshahr, Group, Person(139_189_547, 2.263m)];

    [Fact]
    public void Settle_WaitsTheSettleTimeFromTheFirstSighting_ZeroReadsAtOnce()
    {
        var seen = SundayEvening;
        Assert.False(ShareholderPublicationSettle.IsSettled(null, seen, TimeSpan.FromMinutes(60)));
        Assert.False(ShareholderPublicationSettle.IsSettled(seen, seen.AddMinutes(59), TimeSpan.FromMinutes(60)));
        Assert.True(ShareholderPublicationSettle.IsSettled(seen, seen.AddMinutes(60), TimeSpan.FromMinutes(60)));
        Assert.True(ShareholderPublicationSettle.IsSettled(null, seen, TimeSpan.Zero));
    }

    [Fact]
    public void VerifySlots_AreSlots_AndOnlyThemAreVerifyMoments()
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var slots));
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultVerifySlots, out var verify));
        var schedule = slots.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(30));

        Assert.Equal(slots.Slots.Count + 4, schedule.Slots.Count);              // Thursday 08:00 was a slot already
        Assert.True(schedule.IsVerifySlot(MondayMorning.AddSeconds(-20)));
        Assert.False(schedule.IsVerifySlot(SundayEvening.AddSeconds(-20)));
        Assert.Equal(MondayMorning.AddSeconds(-20), schedule.DueAttempt(MondayMorning, TimeSpan.FromHours(6))!.Slot);
    }

    [Fact]
    public void DatedRead_NoListForAShareWithStoredHolders_IsWaiting_WithoutStoredHolders_IsEmpty()
    {
        var empty = ShareholderList.From([]);
        var stored = new StoredShareholdingSnapshot(Session0905, "x", 3);
        var none = new StoredShareholdingSnapshot(Session0905, "y", 0);

        Assert.Equal(ShareholderReadOutcome.Waiting, ShareholdingStorageRule.Decide(empty, Session0906, stored, null, datedRead: true).Outcome);
        Assert.Equal(ShareholderReadOutcome.Empty, ShareholdingStorageRule.Decide(empty, Session0906, null, null, datedRead: true).Outcome);
        Assert.Equal(ShareholderReadOutcome.Empty, ShareholdingStorageRule.Decide(empty, Session0906, none, null, datedRead: true).Outcome);
        Assert.Equal(ShareholderReadOutcome.Empty, ShareholdingStorageRule.Decide(empty, Session0906, stored, null).Outcome);
    }

    [Fact]
    public async Task ScheduledMoment_NewDateFirstSeen_SettlesAnHour_ThenRuns()
    {
        var test = new Setup(SundayEvening);
        test.Source.PublishedUpTo = Session0907;                                // the list after session 09/15 shows at 19:00

        var first = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = SundayEvening.AddMinutes(30);
        var second = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = SundayEvening.AddMinutes(60);
        var third = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal(
            (ShareholderCycleOutcome.Settling, ShareholderCycleOutcome.Settling, ShareholderCycleOutcome.Ran),
            (first.Outcome, second.Outcome, third.Outcome));
        Assert.Equal(ShareholderSyncStatus.Completed, third.Run!.Status);
        Assert.Equal(2, test.Runs.Rows.Count(run => run.Status == ShareholderSyncStatus.Settling));
        Assert.All(test.Snapshots.Rows, row => Assert.Equal(Session0906, row.ObservedOn));
    }

    [Fact]
    public async Task MorningReRead_ReplacesAPartListOfTheEvening_Once_AndTheNextSessionShowsNoEntry()
    {
        var test = new Setup(SundayEvening);
        test.Store(Session0905, After0905);
        test.Source.PublishedUpTo = Session0907;
        test.Source.Lists[Shegol] = After0906Part;                              // TSETMC still writing at the evening run
        test.Clock.Now = SundayEvening.AddHours(1);
        test.Runs.Rows.Add(Settling(SundayEvening, Session0907));
        var evening = await test.Cycle.RunDueSlotAsync("test", default);

        test.Source.Lists[Shegol] = After0906;                                  // written in full by the morning
        test.Clock.Now = MondayMorning;
        var morning = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = MondayMorning.AddMinutes(30);
        var followUp = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal(ShareholderCycleOutcome.Ran, evening.Outcome);
        Assert.Equal((ShareholderCycleOutcome.Ran, ShareholderSyncTrigger.Verify), (morning.Outcome, morning.Run!.Run.Trigger));
        Assert.Equal((1, 0), (morning.Run.Counts.Changed, morning.Run.Counts.Unchanged));
        Assert.Equal(ShareholderCycleOutcome.Idle, followUp.Outcome);         // one verify per published date
        var day = Assert.Single(test.Snapshots.Rows, row => row.ObservedOn == Session0906);
        Assert.Equal(3, day.List.Holdings.Count);
        Assert.Equal(Session0906, day.ConfirmedThrough);

        // Session 09/16 against the repaired 09/15: «گروه صنایع بهشهر» did not enter (owner's report).
        var changes = ShareholdingComparison.Compare(day.List.Holdings, ShareholderList.From(After0907).Holdings);
        Assert.DoesNotContain(changes, change => change.Kind is HolderChangeKind.Entered or HolderChangeKind.Left);
        Assert.Equal(HolderChangeKind.Increased, Assert.Single(changes, change => change.Name == "شخص حقیقی").Kind);
    }

    /// <summary>
    /// BUG-126 follow-up (production 2026-12-08): the morning after a session TSETMC, asked with today's date, answers only
    /// with that session's list, so the check found no session. The verify run then had no session, left 4 shares waiting,
    /// and every 30-minute follow-up read all 3,722 shares until the evening. The check now asks again with the day before
    /// to learn the session, and a follow-up reads only the waiting shares.
    /// </summary>
    [Fact]
    public async Task MorningReRead_TheDayAfter_FindsTheSession_AndItsFollowUpsReadOnlyTheWaitingShares()
    {
        var test = new Setup(MondayMorning);
        test.Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), 777, "قدیمی", "نماد متوقف", "IRO1QDMI0001"));
        test.Store(Session0906, After0906);
        test.Snapshots.Rows.Add(new StoredRow(777, Session0905, ShareholderList.From(After0905), MondayMorning, Session0905, Session0905));
        test.Source.PublishedUpTo = Session0907;
        test.Source.NewestOnlyFromItsDate = true;
        test.Source.Lists[Shegol] = After0906;
        test.Source.NoLists.Add(777);                                           // stored holders, no list: waits
        test.Runs.Rows.Add(Completed(SundayEvening.AddHours(1), Session0907));

        var morning = await test.Cycle.RunDueSlotAsync("test", default);
        var readsAfterMorning = test.Source.DatedReads.Count;
        test.Clock.Now = MondayMorning.AddMinutes(30);
        var followUp = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal(ShareholderSyncTrigger.Verify, morning.Run!.Run.Trigger);
        Assert.Equal(new ShareholderPublication(Session0907, Session0906), morning.Run.Run.Publication);
        Assert.Contains(Session0906, test.Source.AskedDates);                   // asked again with the day before
        Assert.Equal((1, 1), (morning.Run.Counts.Unchanged, morning.Run.Counts.Waiting));
        Assert.Equal(ShareholderCycleOutcome.Ran, followUp.Outcome);
        Assert.Equal(1, followUp.Run!.Counts.Planned);                          // only the waiting share, not all
        Assert.Equal(readsAfterMorning + 1, test.Source.DatedReads.Count);
        Assert.DoesNotContain(test.Snapshots.Rows, row => row.ObservedOn == Session0907);
    }

    /// <summary>
    /// BUG-138 (production 2026-12-09): 4 shares never published and 160 had no list at all, so every 30-minute follow-up
    /// read the same 164 shares until midnight. A follow-up now skips shares with no stored list, and the chain stops after
    /// a follow-up that resolved no share.
    /// </summary>
    [Fact]
    public async Task FollowUps_SkipSharesWithNoList_AndStopAfterOneThatResolvesNothing()
    {
        var test = MorningWithWaitingShares(777);
        test.Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), 888, "تازه", "بی‌فهرست", "IRO1TAZE0001"));
        test.Source.NoLists.Add(888);                                           // no list on TSETMC, nothing stored: Empty

        var morning = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = MondayMorning.AddMinutes(30);
        var first = await test.Cycle.RunDueSlotAsync("test", default);
        var readsAfterFirst = test.Source.DatedReads.Count;
        test.Clock.Now = MondayMorning.AddMinutes(60);
        var second = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal((1, 1), (morning.Run!.Counts.Waiting, morning.Run.Counts.Empty));
        Assert.Equal(ShareholderCycleOutcome.Ran, first.Outcome);
        Assert.Equal((1, 1, 0), (first.Run!.Counts.Planned, first.Run.Counts.Waiting, first.Run.Counts.Empty));
        // BUG-144: with the session stored and the chain idle, the moment is not even recorded.
        Assert.Equal(ShareholderCycleOutcome.Idle, second.Outcome);
        Assert.Equal(readsAfterFirst, test.Source.DatedReads.Count);
    }

    [Fact]
    public async Task FollowUps_GoOnWhileTheyResolveShares()
    {
        var test = MorningWithWaitingShares(777, 778);

        await test.Cycle.RunDueSlotAsync("test", default);
        test.Source.NoLists.Remove(777);
        test.Source.Lists[777] = After0906;                                    // 777 publishes before the first follow-up
        test.Clock.Now = MondayMorning.AddMinutes(30);
        var first = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = MondayMorning.AddMinutes(60);
        var second = await test.Cycle.RunDueSlotAsync("test", default);
        test.Clock.Now = MondayMorning.AddMinutes(90);
        var third = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal((2, 1, 1), (first.Run!.Counts.Planned, first.Run.Counts.Changed, first.Run.Counts.Waiting));
        Assert.Equal((ShareholderCycleOutcome.Ran, 1), (second.Outcome, second.Run!.Counts.Planned));
        Assert.Equal(ShareholderCycleOutcome.Idle, third.Outcome);           // BUG-144: idle chain, session stored
    }

    private static Setup MorningWithWaitingShares(params long[] waiting)
    {
        var test = new Setup(MondayMorning);
        test.Store(Session0906, After0906);
        foreach (var code in waiting)
        {
            test.Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), code, $"S{code}", "نماد منتظر", $"IRO1W{code}0001"));
            test.Snapshots.Rows.Add(new StoredRow(code, Session0905, ShareholderList.From(After0905), MondayMorning, Session0905, Session0905));
            test.Source.NoLists.Add(code);                                      // stored holders, no list: waits
        }
        test.Source.PublishedUpTo = Session0907;
        test.Source.NewestOnlyFromItsDate = true;
        test.Source.Lists[Shegol] = After0906;
        test.Runs.Rows.Add(Completed(SundayEvening.AddHours(1), Session0907));
        return test;
    }

    [Fact]
    public async Task WaitingOnlyRun_WithoutASession_ReadsNothing()
    {
        var test = new Setup(MondayMorning);
        var run = await test.Runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols,
            null, MondayMorning, "schedule", ShareholderSyncStatus.Running, new ShareholderPublication(Session0907, null)),
            "test", ShareholderSyncSettings.Lease, default);

        var result = await test.Sync.RunAllAsync(run!, default, onlyWaiting: true);

        Assert.Equal((ShareholderSyncStatus.Completed, 0), (result.Status, result.Counts.Processed));
        Assert.Empty(test.Source.DatedReads);
    }

    [Fact]
    public async Task MorningReRead_OfAnEqualList_ConfirmsIt_AndWritesNothing()
    {
        var test = new Setup(MondayMorning);
        test.Store(Session0906, After0906);
        test.Source.PublishedUpTo = Session0907;
        test.Source.Lists[Shegol] = After0906;
        test.Runs.Rows.Add(Completed(SundayEvening.AddHours(1), Session0907));

        var morning = await test.Cycle.RunDueSlotAsync("test", default);

        Assert.Equal((ShareholderSyncTrigger.Verify, 0, 1), (morning.Run!.Run.Trigger, morning.Run.Counts.Changed, morning.Run.Counts.Unchanged));
        Assert.Empty(test.Snapshots.Writes);
        Assert.Equal(Session0906, Assert.Single(test.Snapshots.Rows).ConfirmedThrough);
    }

    [Fact]
    public async Task ScheduledRun_NoDatedListForAShareWithStoredHolders_IsWaiting()
    {
        var test = new Setup(SundayEvening);
        test.Store(Session0905, After0905);
        test.Source.PublishedUpTo = Session0907;
        test.Source.NoLists.Add(Shegol);

        var result = await test.RunAllAsync(Session0906);

        Assert.Equal((1, 0), (result.Counts.Waiting, result.Counts.Empty));
        Assert.Single(test.Snapshots.Rows);
    }

    [Fact]
    public async Task Repair_DryRun_ReportsTheReplaceOfThePartList_AndWritesNothing()
    {
        var test = RepairSetup();
        var run = await test.Runs.QueueRepairAsync("User:admin",
            ShareholderRepairRequest.Create([Session0906, Session0907], true, [Shegol]).Request!, default);

        var result = await test.Cycle.RunQueuedAsync("test", default);

        Assert.Equal(ShareholderSyncStatus.Completed, result.Run!.Status);
        Assert.Empty(test.Snapshots.Writes);
        var results = test.Runs.Rows.Single(row => row.Id == run!.Id).RepairResults!;
        Assert.Equal((Session0906, 1, 0), (results[0].Session, results[0].Replaced, results[0].Unchanged));
        Assert.Equal((Session0907, 0, 1), (results[1].Session, results[1].Replaced, results[1].Unchanged));
        var check = Assert.Single(results[0].Checks);
        Assert.Equal(("شگل", "ReplaceDay", 3), (check.Symbol, check.Action, check.Holders.Count));
        Assert.Null(test.Runs.Rows.Single(row => row.Id == run!.Id).Publication);   // stands for no new session
    }

    [Fact]
    public async Task Repair_ReplacesThePartList_InSessionOrder_AndConfirmsTheNextSession()
    {
        var test = RepairSetup();
        await test.Runs.QueueRepairAsync("User:admin",
            ShareholderRepairRequest.Create([Session0906, Session0907], false, []).Request!, default);

        await test.Cycle.RunQueuedAsync("test", default);

        var day = Assert.Single(test.Snapshots.Rows, row => row.ObservedOn == Session0906);
        Assert.Equal(3, day.List.Holdings.Count);
        Assert.Equal(Session0907, test.Snapshots.Rows.Single(row => row.ObservedOn == Session0907).ConfirmedThrough);
        var changes = ShareholdingComparison.Compare(day.List.Holdings,
            test.Snapshots.Rows.Single(row => row.ObservedOn == Session0907).List.Holdings);
        Assert.DoesNotContain(changes, change => change.Kind == HolderChangeKind.Entered);
    }

    [Theory]
    [InlineData("2026-12-06,2026-12-05", false)]
    [InlineData("2026-12-05,2026-12-05", false)]
    [InlineData("", false)]
    [InlineData("2026-12-01,2026-12-02,2026-12-03,2026-12-04,2026-12-05,2026-12-06", false)]
    [InlineData("2026-12-05,2026-12-06,2026-12-07", true)]
    public void RepairRequest_NeedsOneToFiveSessionsOldestFirst(string sessions, bool valid)
    {
        var days = sessions.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(DateOnly.Parse).ToArray();
        Assert.Equal(valid, ShareholderRepairRequest.Create(days, true, null).Request is not null);
    }

    [Fact]
    public void TextAnswer_ShowsThreeDecimals_WhenTwoWouldHideTheChange()
    {
        Assert.Equal("۲٫۲۶۱٪ ← ۲٫۲۶۳٪", MajorShareholdersTextComposer.PercentMove(2.261m, 2.263m));
        Assert.Equal("۱٫۲۵٪ ← ۱٫۳۴٪", MajorShareholdersTextComposer.PercentMove(1.25m, 1.342m));
    }

    private static PartialSetup RepairSetup()
    {
        var test = new PartialSetup(MondayMorning);
        test.Store(Session0905, After0905);
        test.Store(Session0906, After0906Part, Session0906);
        test.Store(Session0907, After0907, Session0907);
        test.Dated[(Shegol, Session0906)] = After0906;
        test.Dated[(Shegol, Session0907)] = After0907;
        return test;
    }

    private static ShareholderSyncRun Settling(DateTimeOffset at, DateOnly publishedFor) =>
        new(Guid.NewGuid(), ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null, at, "schedule",
            ShareholderSyncStatus.Settling, new ShareholderPublication(publishedFor, publishedFor.AddDays(-1)), ShareholderRunCounts.None,
            at, at, at, null);

    private static ShareholderSyncRun Completed(DateTimeOffset at, DateOnly publishedFor) =>
        Settling(at, publishedFor) with { Status = ShareholderSyncStatus.Completed, Slot = at.AddHours(-1) };

    private sealed class Setup : PartialSetup
    {
        public Setup(DateTimeOffset now) : base(now)
        {
        }
    }

    /// <summary>One share (شگل), the default and verify moments with 30-minute follow-ups, a 60-minute settle time.</summary>
    private class PartialSetup
    {
        public PartialSetup(DateTimeOffset now)
        {
            Clock = new MutableClock(now);
            Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var slots));
            Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultVerifySlots, out var verify));
            var settings = new ShareholderSyncSettings(true, true, slots.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(30)),
                [Shegol], TimeSpan.Zero, 20);
            Catalog.Shares.Clear();
            Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), Shegol, "شگل", "گلتاش", "IRO1GTSH0001"));
            Runs = new InMemoryRuns(Clock);
            var datedSource = new RepairDatedSource(Source, Dated);
            Sync = new MajorShareholdersSyncUseCase(Source, datedSource, Catalog, Snapshots, Runs, settings, Clock);
            Cycle = new ShareholderWorkerCycle(Sync, Source, Runs, settings, Clock);
        }

        public MutableClock Clock { get; }
        public FakeSource Source { get; } = new();
        public FakeCatalog Catalog { get; } = new();
        public InMemorySnapshots Snapshots { get; } = new();
        public InMemoryRuns Runs { get; }
        public MajorShareholdersSyncUseCase Sync { get; }
        public ShareholderWorkerCycle Cycle { get; }

        /// <summary>Lists a repair reads: the list published after each session.</summary>
        public Dictionary<(long, DateOnly), ShareholderSourceRow[]> Dated { get; } = new();

        public void Store(DateOnly day, ShareholderSourceRow[] rows, DateOnly? confirmed = null) =>
            Snapshots.Rows.Add(new StoredRow(Shegol, day, ShareholderList.From(rows), Clock.Now, confirmed ?? day, day));

        public async Task<ShareholderRunResult> RunAllAsync(DateOnly session)
        {
            var run = await Runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.AllSymbols,
                null, null, "User:admin", ShareholderSyncStatus.Running, new ShareholderPublication(session.AddDays(1), session)),
                "test", ShareholderSyncSettings.Lease, default);
            return await Sync.RunAllAsync(run!, default);
        }
    }

    /// <summary>
    /// The daily run's dated reads go to <see cref="FakeSource"/>; a read whose session has a repair list answers like
    /// TSETMC: the list of the asked session and the one published after it.
    /// </summary>
    private sealed class RepairDatedSource(FakeSource daily, Dictionary<(long, DateOnly), ShareholderSourceRow[]> dated)
        : IShareholderDatedListSource
    {
        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            dated.TryGetValue((instrumentCode, date), out var rows)
                ? Task.FromResult(ShareholderDatedListsResult.Ok(
                    [new DatedShareholderRows(date, [new ShareholderSourceRow("قدیمی", 1, 1m)]), new DatedShareholderRows(date.AddDays(1), rows)]))
                : daily.GetDatedListsAsync(instrumentCode, date, cancellationToken);
    }
}
