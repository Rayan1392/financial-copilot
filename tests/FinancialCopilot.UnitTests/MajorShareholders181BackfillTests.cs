using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 181 «history-backfill», domain: the walk over the provider's dated service visits every list date once
/// (answers recorded on 2026-12-03), steps a week at a time before the first list, and stops at the newest list or the
/// end of the period; a list is dated with the list date before it, the first list is not stored, equal neighbours are
/// stored once, and a stored snapshot that repeats the newest backfilled list is marked for removal.
/// </summary>
public sealed class MajorShareholders181BackfillDomainTests
{
    private static readonly DateOnly Nov28 = new(2026, 11, 28);
    private static readonly DateOnly Dec3 = new(2026, 12, 3);

    [Fact]
    public void Walk_OverTheRecordedAnswers_SeesEveryListDateOnce()
    {
        var walk = new ShareholderHistoryWalk(Nov28, Dec3);
        var asked = new List<DateOnly>();
        while (walk.NextRequest is { } date)
        {
            asked.Add(date);
            walk.Accept(Recorded($"foolad-dated-{date:yyyyMMdd}.json"));
        }

        // Saturday and Sunday, Monday and Tuesday come two by two; Wednesday's answer holds the list dated next Saturday.
        Assert.Equal([Nov28, new(2026, 11, 30), new(2026, 12, 2)], asked);
        Assert.Equal(
            [Nov28, new(2026, 11, 29), new(2026, 11, 30), new(2026, 12, 1), new(2026, 12, 2), new(2026, 12, 5)],
            walk.Lists.Select(list => list.ProviderDate));
        Assert.Equal(ShareholderHistoryWalkState.Complete, walk.State);
        Assert.All(walk.Lists, list => Assert.Equal(12, list.Rows.Count));

        var plan = ShareholdingHistoryRule.Reduce(walk.Lists, Dec3, null);
        Assert.Equal(Nov28, plan.Insert[0].ObservedOn);
        Assert.Equal(new DateOnly(2026, 11, 29), plan.Insert[0].ProviderDate);
        Assert.Equal(12, plan.Insert[0].List.Holdings.Count);
        Assert.Equal(0, plan.RefusedLists);
    }

    [Fact]
    public void Walk_ADayWithoutASession_AnswersWithTheListsAroundIt()
    {
        var walk = new ShareholderHistoryWalk(Dec3, new DateOnly(2026, 12, 4));
        walk.Accept(Recorded("foolad-dated-20261203.json"));

        Assert.Equal([new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 5)], walk.Lists.Select(list => list.ProviderDate));
        Assert.Equal(ShareholderHistoryWalkState.Complete, walk.State);
    }

    [Fact]
    public void Walk_EndsAtTheNewestList()
    {
        var walk = new ShareholderHistoryWalk(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 20));
        walk.Accept(Recorded("foolad-dated-20261205.json"));
        Assert.Equal(new DateOnly(2026, 12, 6), walk.NextRequest);

        // The day after the newest list brings the same list again (recorded for 20261206 on 2026-12-03).
        walk.Accept(Recorded("foolad-dated-20261205.json"));

        Assert.Equal(ShareholderHistoryWalkState.Complete, walk.State);
        Assert.Null(walk.NextRequest);
        Assert.Single(walk.Lists);
        Assert.Empty(ShareholdingHistoryRule.Reduce(walk.Lists, new DateOnly(2026, 12, 20), null).Insert);
    }

    [Fact]
    public void Walk_BeforeTheFirstList_StepsAWeek_AndEndsEmptyAtTheEndOfThePeriod()
    {
        var from = new DateOnly(2007, 3, 15);
        var walk = new ShareholderHistoryWalk(from, from.AddDays(20));
        var asked = new List<DateOnly>();
        while (walk.NextRequest is { } date)
        {
            asked.Add(date);
            walk.Accept(Recorded("foolad-dated-20070315.json"));
        }

        Assert.Equal([from, from.AddDays(7), from.AddDays(14)], asked);
        Assert.Equal(ShareholderHistoryWalkState.Empty, walk.State);
    }

    [Fact]
    public void Walk_AfterEmptyAnswers_TakesTheFirstListsItMeets()
    {
        var walk = new ShareholderHistoryWalk(new DateOnly(2026, 11, 1), Dec3);
        walk.Accept([]);
        Assert.Equal(new DateOnly(2026, 11, 8), walk.NextRequest);
        walk.Accept([Dated(new(2026, 11, 7), 100), Dated(new(2026, 11, 8), 100)]);

        Assert.Equal(new DateOnly(2026, 11, 9), walk.NextRequest);
        Assert.Equal(2, walk.Lists.Count);
    }

    [Fact]
    public void Walk_AnswersThatRepeatOlderDates_AreNotTakenTwice()
    {
        var walk = new ShareholderHistoryWalk(Nov28, Dec3);
        walk.Accept([Dated(Nov28, 100), Dated(new(2026, 11, 29), 100)]);
        walk.Accept([Dated(new(2026, 11, 29), 100), Dated(new(2026, 11, 30), 110)]);

        Assert.Equal([Nov28, new(2026, 11, 29), new(2026, 11, 30)], walk.Lists.Select(list => list.ProviderDate));
        Assert.Equal(new DateOnly(2026, 12, 1), walk.NextRequest);
    }

    [Fact]
    public void Walk_ThatDoesNotAdvance_StopsAtItsBudget()
    {
        var from = new DateOnly(2026, 11, 1);
        var until = from.AddDays(3);
        var walk = new ShareholderHistoryWalk(from, until);
        var requests = 0;
        // A provider that always claims one more list a day later than asked, never reaching the end of the period.
        while (walk.NextRequest is not null && requests < 100)
        {
            requests++;
            walk.Accept([Dated(from.AddDays(-400 + requests), 100)]);
        }

        Assert.Equal(ShareholderHistoryWalkState.BudgetUsed, walk.State);
        Assert.Equal(3 + ShareholderHistoryWalk.ExtraRequests, requests);
    }

    [Fact]
    public void Walk_NeedsAPeriod() =>
        Assert.Throws<ArgumentException>(() => new ShareholderHistoryWalk(Dec3, Dec3));

    [Fact]
    public void Rule_DatesAListWithTheListDateBeforeIt_AndStoresEqualNeighboursOnce()
    {
        var plan = ShareholdingHistoryRule.Reduce(
        [
            Dated(new(2026, 11, 25), 100),   // first list: no known predecessor, not stored
            Dated(new(2026, 11, 28), 100),   // after Wednesday's trades
            Dated(new(2026, 11, 29), 100),   // unchanged
            Dated(new(2026, 11, 30), 130),   // changed on Sunday
            Dated(new(2026, 12, 1), 130)
        ], Dec3, null);

        Assert.Equal(
            [(new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 28)), (new DateOnly(2026, 11, 29), new DateOnly(2026, 11, 30))],
            plan.Insert.Select(snapshot => (snapshot.ObservedOn, snapshot.ProviderDate)));
        Assert.Equal(130m, plan.Insert[1].List.Holdings[0].Shares);
        Assert.False(plan.RemoveOldestStored);
    }

    [Fact]
    public void Rule_StoresOnlyListsThatFollowADayBeforeTheEnd()
    {
        var until = new DateOnly(2026, 11, 30);
        var plan = ShareholdingHistoryRule.Reduce(
            [Dated(Nov28, 100), Dated(new(2026, 11, 29), 110), Dated(until, 120), Dated(new(2026, 12, 1), 130)], until, null);

        // The list dated 1 December follows 30 November, the day the stored history starts.
        Assert.Equal([Nov28, new DateOnly(2026, 11, 29)], plan.Insert.Select(snapshot => snapshot.ObservedOn));
    }

    [Fact]
    public void Rule_ARefusedList_IsSkipped_ButStillDatesTheListAfterIt()
    {
        var over = new DatedShareholderRows(new(2026, 11, 29), [new("الف", 100, 70m), new("ب", 100, 40m)]);
        var noValidRow = new DatedShareholderRows(new(2026, 11, 30), [new(" ", 100, 5m), new("ج", 0, 5m)]);
        var plan = ShareholdingHistoryRule.Reduce([Dated(Nov28, 100), over, noValidRow, Dated(new(2026, 12, 1), 100)], Dec3, null);

        var stored = Assert.Single(plan.Insert);
        Assert.Equal(new DateOnly(2026, 11, 30), stored.ObservedOn);
        Assert.Equal(2, plan.RefusedLists);
        Assert.Equal(2, plan.DroppedRows);
    }

    [Theory]
    [InlineData(130, true)]
    [InlineData(140, false)]
    public void Rule_TheOldestStoredSnapshot_IsRedundantOnlyWhenItRepeatsTheNewestBackfilledList(int storedShares, bool removed)
    {
        var stored = new StoredShareholdingSnapshot(Dec3, ShareholderList.From(Dated(Dec3, storedShares).Rows).Fingerprint, 2);
        var plan = ShareholdingHistoryRule.Reduce([Dated(Nov28, 100), Dated(new(2026, 11, 29), 130)], Dec3, stored);

        Assert.Single(plan.Insert);
        Assert.Equal(removed, plan.RemoveOldestStored);
    }

    [Fact]
    public void Rule_NothingToStore_RemovesNothing()
    {
        var stored = new StoredShareholdingSnapshot(Dec3, ShareholderList.From(Dated(Dec3, 100).Rows).Fingerprint, 2);
        var plan = ShareholdingHistoryRule.Reduce([Dated(Nov28, 100)], Dec3, stored);

        Assert.Empty(plan.Insert);
        Assert.False(plan.RemoveOldestStored);
    }

    internal static DatedShareholderRows Dated(DateOnly date, decimal firstHolderShares) =>
        new(date, [new("سرمايه گذاري صدرتامين", firstHolderShares, 6m), new("صندوق بازنشستگي", 50, 3m)]);

    /// <summary>A recorded answer of the dated service, grouped by <c>dEven</c> as the adapter does.</summary>
    private static IReadOnlyList<DatedShareholderRows> Recorded(string name)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature181", name), Encoding.UTF8);
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("shareShareholder").EnumerateArray()
            .GroupBy(row => row.GetProperty("dEven").GetInt32())
            .OrderBy(group => group.Key)
            .Select(group => new DatedShareholderRows(
                DateOnly.ParseExact(group.Key.ToString(), "yyyyMMdd"),
                group.Select(row => new ShareholderSourceRow(
                    row.GetProperty("shareHolderName").GetString(),
                    row.GetProperty("numberOfShares").GetDecimal(),
                    row.GetProperty("perOfShares").GetDecimal())).ToArray()))
            .ToArray();
    }
}

/// <summary>
/// Change 181 «history-backfill», use case: an instrument's earlier lists are stored whole or not at all, before its
/// oldest snapshot; the run saves its cursor, steps aside for daily work, goes back to the queue when the worker stops,
/// is aborted after failures in a row with those instruments left to be read again, and never overwrites a stop.
/// </summary>
public sealed class MajorShareholders181BackfillUseCaseTests
{
    // Thursday 2026-12-03, 10:00 Tehran.
    private static readonly DateTimeOffset ThursdayMorning = DateTimeOffset.Parse("2026-12-03T06:30:00Z");
    private static readonly DateOnly Thursday = new(2026, 12, 3);
    private static readonly DateOnly Nov24 = new(2026, 11, 24);

    /// <summary>List dates of the provider: the sessions from Saturday 21 November, and the list dated next Saturday.</summary>
    private static readonly DateOnly[] ListDates =
    [
        new(2026, 11, 21), new(2026, 11, 22), new(2026, 11, 23), new(2026, 11, 24), new(2026, 11, 25),
        new(2026, 11, 28), new(2026, 11, 29), new(2026, 11, 30), new(2026, 12, 1), new(2026, 12, 2), new(2026, 12, 5)
    ];

    [Fact]
    public async Task AShareWithoutSnapshots_GetsEachChangedList_OnTheSessionItFollows()
    {
        var setup = new Setup(ThursdayMorning);
        // Shares of the first holder by list date: a change in Wednesday 25's trades and in Monday 30's.
        setup.Source.Add(setup.First, ListDates, date => date <= new DateOnly(2026, 11, 25) ? 100 : date <= new DateOnly(2026, 11, 30) ? 120 : 150);
        var run = await setup.StartAsync(Nov24, setup.First.InstrumentCode);

        var result = await setup.Backfill.RunAsync(run, default);

        Assert.Equal(ShareholderBackfillEnd.Completed, result.End);
        // One request for two consecutive sessions; the last one reaches the list dated after today.
        Assert.Equal(
            [Nov24, new(2026, 11, 26), new(2026, 11, 29), new(2026, 12, 1), Thursday],
            setup.Source.Asked.Select(item => item.Date));
        Assert.Equal(
        [
            (Nov24, new DateOnly(2026, 11, 25), 100m),                         // first storable list
            (new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 28), 120m),    // after Wednesday's trades, dated Saturday
            (new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1), 150m)      // after Monday's trades
        ], setup.History.Of(setup.First).Select(row => (row.ObservedOn, row.ProviderDate!.Value, row.List.Holdings[0].Shares)));
        Assert.All(setup.History.Rows, row => Assert.Equal(run.Id, row.RunId));

        var stored = setup.Backfills.Single;
        Assert.Equal(ShareholderSyncStatus.Completed, stored.Run.Status);
        Assert.Equal(new ShareholderRunCounts(1, 1, 1, 0, 0, 0, 0, 0), stored.Run.Counts);
        Assert.Equal(3, stored.SnapshotsStored);
        Assert.Equal(setup.First.InstrumentCode, stored.LastInstrumentCode);
    }

    [Theory]
    [InlineData(150, 1)]   // the daily snapshot repeats the newest backfilled list: it goes, the earlier date stays
    [InlineData(170, 2)]   // it differs: both stay
    public async Task AShareWithADailySnapshot_IsFilledBeforeIt_AndJoinedToIt(int dailyShares, int snapshotsFromDecember)
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, date => date <= new DateOnly(2026, 12, 1) ? 100 : 150);
        // The daily read of Wednesday 2 December stored the list of that evening.
        setup.History.AddDaily(setup.First, new DateOnly(2026, 12, 2), dailyShares);
        var run = await setup.StartAsync(Nov24, setup.First.InstrumentCode);

        await setup.Backfill.RunAsync(run, default);

        // The walk ends at the list dated 2 December: lists that follow that day or later are the daily read's.
        Assert.Equal(new DateOnly(2026, 12, 1), setup.Source.Asked[^1].Date);
        var rows = setup.History.Of(setup.First);
        Assert.Equal(Nov24, rows[0].ObservedOn);
        Assert.Equal(snapshotsFromDecember, rows.Count(row => row.ObservedOn >= new DateOnly(2026, 12, 1)));
        Assert.Equal(150m, rows.Single(row => row.ObservedOn == new DateOnly(2026, 12, 1)).List.Holdings[0].Shares);
        // Neighbours always differ.
        Assert.All(rows.Zip(rows.Skip(1)), pair => Assert.NotEqual(pair.First.List.Fingerprint, pair.Second.List.Fingerprint));
    }

    [Fact]
    public async Task AShareThatAlreadyReachesBack_CostsNoRequest_AndASecondRunStoresNothing()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        await setup.Backfill.RunAsync(await setup.StartAsync(Nov24), default);
        var requests = setup.Source.Asked.Count;
        var rows = setup.History.Rows.Count;

        var again = await setup.Backfill.RunAsync(await setup.StartAsync(Nov24), default);

        Assert.Equal(requests, setup.Source.Asked.Count);
        Assert.Equal(rows, setup.History.Rows.Count);
        Assert.Equal(new ShareholderRunCounts(2, 2, 0, 2, 0, 0, 0, 0), again.Progress.Counts);
    }

    [Fact]
    public async Task AShareWithoutAListInThePeriod_IsCountedEmpty()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        var result = await setup.Backfill.RunAsync(await setup.StartAsync(Nov24), default);

        Assert.Equal(1, result.Progress.Counts.Empty);
        Assert.Equal(1, result.Progress.Counts.Changed);
        Assert.Empty(setup.History.Of(setup.First));
    }

    [Fact]
    public async Task AFailingShare_StoresNothingOfIt_AndTheRunGoesOn()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        // The first share fails on its third request, after two answers were read.
        setup.Source.FailAt[setup.First.InstrumentCode] = 3;

        var result = await setup.Backfill.RunAsync(await setup.StartAsync(Nov24), default);

        Assert.Equal(ShareholderBackfillEnd.Completed, result.End);
        Assert.Empty(setup.History.Of(setup.First));
        Assert.NotEmpty(setup.History.Of(setup.Second));
        Assert.Equal(1, result.Progress.Counts.Failed);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(setup.First.Symbol, failure.Symbol);
        Assert.Contains("status 403", setup.Backfills.Single.Run.LastError);
    }

    [Fact]
    public async Task FailuresInARow_AbortTheRun_AndLeaveThoseSharesToBeReadAgain()
    {
        var setup = new Setup(ThursdayMorning, maxConsecutiveFailures: 2);
        var third = setup.AddShare(setup.Second.InstrumentCode + 1, "سوم");
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.FailAt[setup.Second.InstrumentCode] = 1;
        setup.Source.FailAt[third.InstrumentCode] = 1;

        var result = await setup.Backfill.RunAsync(await setup.StartAsync(Nov24), default);

        Assert.Equal(ShareholderBackfillEnd.Aborted, result.End);
        var stored = setup.Backfills.Single;
        Assert.Equal(ShareholderSyncStatus.Aborted, stored.Run.Status);
        // The cursor and the counts are those before the failed shares.
        Assert.Equal(setup.First.InstrumentCode, stored.LastInstrumentCode);
        Assert.Equal(new ShareholderRunCounts(3, 1, 1, 0, 0, 0, 0, 0), stored.Run.Counts);
        Assert.StartsWith("Stopped after 2 failed instruments in a row.", stored.Run.LastError);

        // «ادامه»: the provider answers again.
        setup.Source.FailAt.Clear();
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        setup.Source.Add(third, ListDates, _ => 100);
        Assert.True(await setup.Backfills.ResumeAsync(stored.Id, default));
        var resumed = await setup.Backfill.RunAsync((await setup.Backfills.ClaimQueuedAsync("test", ShareholderSyncSettings.Lease, default))!, default);

        Assert.Equal(ShareholderBackfillEnd.Completed, resumed.End);
        Assert.Equal(new ShareholderRunCounts(3, 3, 3, 0, 0, 0, 0, 0), setup.Backfills.Single.Run.Counts);
    }

    [Fact]
    public async Task ARunContinuesAfterItsCursor()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        var run = await setup.StartAsync(Nov24);
        run = run with { LastInstrumentCode = setup.First.InstrumentCode, Run = run.Run with { Counts = new(2, 1, 1, 0, 0, 0, 0, 0) }, SnapshotsStored = 4 };

        var result = await setup.Backfill.RunAsync(run, default);

        Assert.All(setup.Source.Asked, item => Assert.Equal(setup.Second.InstrumentCode, item.Code));
        Assert.Equal(new ShareholderRunCounts(2, 2, 2, 0, 0, 0, 0, 0), result.Progress.Counts);
        Assert.Equal(5, result.Progress.SnapshotsStored);
    }

    [Fact]
    public async Task ADueScheduledMoment_PausesTheRun_AndKeepsItsProgress()
    {
        // Thursday 08:00 Tehran is a scheduled moment; at 10:00 it is still due until the worker records it.
        var setup = new Setup(ThursdayMorning, scheduleEnabled: true);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        var run = (await setup.Backfills.QueueAsync(Nov24, null, "User:admin", default))!;

        // The cycle does not even claim it.
        Assert.Null(await setup.Cycle.RunAsync("test", default));
        Assert.Equal(ShareholderSyncStatus.Queued, setup.Backfills.Single.Run.Status);

        // A run that is already reading steps aside before its next share.
        var claimed = (await setup.Backfills.ClaimQueuedAsync("test", ShareholderSyncSettings.Lease, default))!;
        var result = await setup.Backfill.RunAsync(claimed, default);

        Assert.Equal(ShareholderBackfillEnd.Paused, result.End);
        Assert.Empty(setup.Source.Asked);
        Assert.Equal(ShareholderSyncStatus.Queued, setup.Backfills.Single.Run.Status);

        // The moment is recorded (as the daily step does): the backfill goes on.
        await setup.Runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null,
            DateTimeOffset.Parse("2026-12-03T04:30:00Z"), "schedule", ShareholderSyncStatus.NoNewData, null), null, ShareholderSyncSettings.Lease, default);
        var ended = await setup.Cycle.RunAsync("test", default);

        Assert.Equal(ShareholderBackfillEnd.Completed, ended!.End);
        Assert.Equal(run.Id, ended.Run.Id);
    }

    [Fact]
    public async Task AQueuedAllSymbolsRun_PausesTheRunBeforeTheNextShare()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        var run = await setup.StartAsync(Nov24);
        // The admin asks for a run of all symbols while the first share is being read.
        setup.Source.OnRequest = async (code, _) =>
        {
            if (code == setup.First.InstrumentCode && setup.Runs.Rows.Count == 0)
                await setup.Runs.QueueAllSymbolsAsync("User:admin", default);
        };

        var result = await setup.Backfill.RunAsync(run, default);

        Assert.Equal(ShareholderBackfillEnd.Paused, result.End);
        Assert.NotEmpty(setup.History.Of(setup.First));
        Assert.Empty(setup.History.Of(setup.Second));
        var stored = setup.Backfills.Single;
        Assert.Equal(ShareholderSyncStatus.Queued, stored.Run.Status);
        Assert.Equal(setup.First.InstrumentCode, stored.LastInstrumentCode);
        Assert.Equal(0, stored.Attempts);
    }

    [Fact]
    public async Task AStopByTheAdmin_EndsTheRunAtItsNextSave_AndIsNotOverwritten()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        var run = await setup.StartAsync(Nov24);
        setup.Source.OnRequest = async (_, _) => await setup.Backfills.StopAsync(run.Id, "User:admin", default);

        var result = await setup.Backfill.RunAsync(run, default);

        Assert.Equal(ShareholderBackfillEnd.Stopped, result.End);
        var stored = setup.Backfills.Single;
        Assert.Equal(ShareholderSyncStatus.Aborted, stored.Run.Status);
        Assert.Equal("Stopped by User:admin.", stored.Run.LastError);
        Assert.Empty(setup.History.Of(setup.Second));
    }

    [Fact]
    public async Task AWorkerShutdown_PutsTheRunBackInTheQueue()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        setup.Source.Add(setup.Second, ListDates, _ => 100);
        var run = await setup.StartAsync(Nov24);
        using var stopping = new CancellationTokenSource();
        setup.Source.OnRequest = (code, _) =>
        {
            if (code == setup.Second.InstrumentCode) stopping.Cancel();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setup.Backfill.RunAsync(run, stopping.Token));

        var stored = setup.Backfills.Single;
        Assert.Equal(ShareholderSyncStatus.Queued, stored.Run.Status);
        Assert.Equal(setup.First.InstrumentCode, stored.LastInstrumentCode);
        Assert.Empty(setup.History.Of(setup.Second));
    }

    [Fact]
    public async Task ALongRead_RenewsTheLeaseOnTheWay()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.Add(setup.First, ListDates, _ => 100);
        var run = await setup.StartAsync(new DateOnly(2026, 11, 21), setup.First.InstrumentCode);
        // Each request takes 40 seconds: the second answer is past the renewal time.
        setup.Source.OnRequest = (_, _) =>
        {
            setup.Clock.Now += TimeSpan.FromSeconds(40);
            return Task.CompletedTask;
        };

        await setup.Backfill.RunAsync(run, default);

        Assert.True(setup.Backfills.ProgressSaves > 2, $"saves: {setup.Backfills.ProgressSaves}");
    }

    [Fact]
    public async Task OneSymbol_ThatFails_EndsTheRunAsFailed()
    {
        var setup = new Setup(ThursdayMorning);
        setup.Source.FailAt[setup.First.InstrumentCode] = 1;

        var result = await setup.Backfill.RunAsync(await setup.StartAsync(Nov24, setup.First.InstrumentCode), default);

        Assert.Equal(ShareholderBackfillEnd.Failed, result.End);
        Assert.Equal(ShareholderSyncStatus.Failed, setup.Backfills.Single.Run.Status);
    }

    [Fact]
    public async Task Start_ChecksTheSwitchTheDepthAndTheSymbol_AndAllowsOneBackfillAtATime()
    {
        var off = new Setup(ThursdayMorning, enabled: false);
        Assert.Equal(StartBackfillOutcome.SwitchedOff, (await off.Queries.StartAsync(45, null, "User:admin", default)).Outcome);

        var setup = new Setup(ThursdayMorning);
        Assert.Equal(StartBackfillOutcome.DaysOutOfRange, (await setup.Queries.StartAsync(0, null, "User:admin", default)).Outcome);
        Assert.Equal(StartBackfillOutcome.DaysOutOfRange, (await setup.Queries.StartAsync(401, null, "User:admin", default)).Outcome);
        Assert.Equal(StartBackfillOutcome.NotAnOrdinaryShare, (await setup.Queries.StartAsync(45, 123, "User:admin", default)).Outcome);

        var (outcome, run) = await setup.Queries.StartAsync(45, null, "User:admin", default);
        Assert.Equal(StartBackfillOutcome.Queued, outcome);
        Assert.Equal(Thursday.AddDays(-45), run!.From);
        Assert.Equal(ShareholderSyncScope.Backfill, run.Run.Scope);

        var (second, active) = await setup.Queries.StartAsync(90, null, "User:admin", default);
        Assert.Equal(StartBackfillOutcome.AlreadyActive, second);
        Assert.Equal(run.Id, active!.Id);
    }

    [Fact]
    public async Task StopAndResume_FollowTheStatusOfTheRun()
    {
        var setup = new Setup(ThursdayMorning);
        var (_, run) = await setup.Queries.StartAsync(45, null, "User:admin", default);
        Assert.Equal(StopBackfillOutcome.NotFound, (await setup.Queries.StopAsync(Guid.NewGuid(), "User:admin", default)).Outcome);
        Assert.Equal(ResumeBackfillOutcome.NotResumable, (await setup.Queries.ResumeAsync(run!.Id, default)).Outcome);

        var (stopped, afterStop) = await setup.Queries.StopAsync(run.Id, "User:admin", default);
        Assert.Equal(StopBackfillOutcome.Stopped, stopped);
        Assert.Equal(ShareholderSyncStatus.Aborted, afterStop!.Run.Status);
        Assert.Equal(StopBackfillOutcome.AlreadyFinished, (await setup.Queries.StopAsync(run.Id, "User:admin", default)).Outcome);

        var (resumed, afterResume) = await setup.Queries.ResumeAsync(run.Id, default);
        Assert.Equal(ResumeBackfillOutcome.Queued, resumed);
        Assert.Equal(ShareholderSyncStatus.Queued, afterResume!.Run.Status);
        Assert.Equal(ResumeBackfillOutcome.NotFound, (await setup.Queries.ResumeAsync(Guid.NewGuid(), default)).Outcome);
    }

    [Fact]
    public async Task Status_ShowsTheShareCountForTheEstimate_ThenTheRun()
    {
        var setup = new Setup(ThursdayMorning);
        var idle = await setup.Queries.GetStatusAsync(default);
        Assert.Null(idle.Run);
        Assert.Equal(2, idle.OrdinaryShares);
        Assert.Equal(400, idle.MaxDays);

        var (_, run) = await setup.Queries.StartAsync(45, null, "User:admin", default);
        Assert.Equal(run!.Id, (await setup.Queries.GetStatusAsync(default)).Run!.Id);
    }

    private sealed class Setup
    {
        public Setup(DateTimeOffset now, bool enabled = true, bool scheduleEnabled = false, int maxConsecutiveFailures = 20)
        {
            Clock = new MajorShareholders181UseCaseTests.MutableClock(now);
            Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
            var settings = new ShareholderSyncSettings(enabled, scheduleEnabled, schedule, [1], TimeSpan.Zero, maxConsecutiveFailures);
            Runs = new MajorShareholders181UseCaseTests.InMemoryRuns(Clock);
            Backfills = new InMemoryBackfills(Clock);
            Backfill = new MajorShareholdersBackfillUseCase(Source, Catalog, History, Backfills, Runs, settings, Clock);
            Cycle = new ShareholderBackfillCycle(Backfill, Backfills, settings);
            Queries = new ShareholderBackfillQueries(Catalog, Backfills, settings, Clock);
            var ordered = Catalog.Shares.OrderBy(share => share.InstrumentCode).ToArray();
            (First, Second) = (ordered[0], ordered[1]);
        }

        public MajorShareholders181UseCaseTests.MutableClock Clock { get; }
        public FakeDatedSource Source { get; } = new();
        public MajorShareholders181UseCaseTests.FakeCatalog Catalog { get; } = new();
        public InMemoryHistory History { get; } = new();
        public MajorShareholders181UseCaseTests.InMemoryRuns Runs { get; }
        public InMemoryBackfills Backfills { get; }
        public MajorShareholdersBackfillUseCase Backfill { get; }
        public ShareholderBackfillCycle Cycle { get; }
        public ShareholderBackfillQueries Queries { get; }

        /// <summary>The two shares of the catalog in instrument-code order, the order a backfill reads them in.</summary>
        public ShareholderInstrument First { get; }
        public ShareholderInstrument Second { get; }

        public ShareholderInstrument AddShare(long code, string symbol)
        {
            var share = new ShareholderInstrument(Guid.NewGuid(), code, symbol, symbol, "IRO1TEST0001");
            Catalog.Shares.Add(share);
            return share;
        }

        /// <summary>A queued backfill, claimed as the worker would.</summary>
        public async Task<ShareholderBackfillRun> StartAsync(DateOnly from, long? instrumentCode = null)
        {
            Assert.NotNull(await Backfills.QueueAsync(from, instrumentCode, "User:admin", default));
            return (await Backfills.ClaimQueuedAsync("test", ShareholderSyncSettings.Lease, default))!;
        }
    }

    /// <summary>The dated service: the list dated on or before the asked date and the next one.</summary>
    private sealed class FakeDatedSource : IShareholderDatedListSource
    {
        private readonly Dictionary<long, SortedDictionary<DateOnly, ShareholderSourceRow[]>> _lists = [];
        private readonly Dictionary<long, int> _requests = [];

        /// <summary>The request of an instrument (1 = first) that fails.</summary>
        public Dictionary<long, int> FailAt { get; } = [];

        public List<(long Code, DateOnly Date)> Asked { get; } = [];
        public Func<long, DateOnly, Task>? OnRequest { get; set; }

        public void Add(ShareholderInstrument instrument, IEnumerable<DateOnly> dates, Func<DateOnly, decimal> firstHolderShares) =>
            _lists[instrument.InstrumentCode] = new SortedDictionary<DateOnly, ShareholderSourceRow[]>(
                dates.ToDictionary(date => date, date => MajorShareholders181BackfillDomainTests.Dated(date, firstHolderShares(date)).Rows.ToArray()));

        public async Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            if (OnRequest is not null) await OnRequest(instrumentCode, date);
            cancellationToken.ThrowIfCancellationRequested();
            Asked.Add((instrumentCode, date));
            var request = _requests[instrumentCode] = _requests.GetValueOrDefault(instrumentCode) + 1;
            if (FailAt.TryGetValue(instrumentCode, out var failing) && request >= failing)
                return ShareholderDatedListsResult.Failed("status 403");
            if (!_lists.TryGetValue(instrumentCode, out var lists)) return ShareholderDatedListsResult.Ok([]);

            var answer = new List<DatedShareholderRows>();
            if (lists.Keys.Where(day => day <= date).Cast<DateOnly?>().LastOrDefault() is { } before)
                answer.Add(new DatedShareholderRows(before, lists[before]));
            if (lists.Keys.Where(day => day > date).Cast<DateOnly?>().FirstOrDefault() is { } after)
                answer.Add(new DatedShareholderRows(after, lists[after]));
            return ShareholderDatedListsResult.Ok(answer);
        }
    }

    private sealed record HistoryRow(long Code, DateOnly ObservedOn, DateOnly? ProviderDate, ShareholderList List, Guid RunId);

    private sealed class InMemoryHistory : IShareholdingHistoryStore
    {
        public List<HistoryRow> Rows { get; } = [];

        public IReadOnlyList<HistoryRow> Of(ShareholderInstrument instrument) =>
            Rows.Where(row => row.Code == instrument.InstrumentCode).OrderBy(row => row.ObservedOn).ToArray();

        public void AddDaily(ShareholderInstrument instrument, DateOnly day, decimal firstHolderShares) =>
            Rows.Add(new HistoryRow(instrument.InstrumentCode, day, null,
                ShareholderList.From(MajorShareholders181BackfillDomainTests.Dated(day, firstHolderShares).Rows), Guid.NewGuid()));

        public Task<StoredShareholdingSnapshot?> GetOldestAsync(long instrumentCode, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Where(row => row.Code == instrumentCode).OrderBy(row => row.ObservedOn)
                .Select(row => new StoredShareholdingSnapshot(row.ObservedOn, row.List.Fingerprint, row.List.Holdings.Count))
                .FirstOrDefault());

        public Task ApplyHistoryAsync(ShareholdingHistoryWrite write, CancellationToken cancellationToken)
        {
            var code = write.Instrument.InstrumentCode;
            if (write.Snapshots.Any(snapshot => Rows.Any(row => row.Code == code && row.ObservedOn == snapshot.ObservedOn)))
                throw new ShareholdingWriteConflictException("duplicate");
            if (write.RemoveStoredDay is { } day) Rows.RemoveAll(row => row.Code == code && row.ObservedOn == day);
            Rows.AddRange(write.Snapshots.Select(snapshot =>
                new HistoryRow(code, snapshot.ObservedOn, snapshot.ProviderDate, snapshot.List, write.SyncRunId)));
            return Task.CompletedTask;
        }
    }

    /// <summary>Keeps the database rules: one active backfill, and status changes only from the expected status.</summary>
    private sealed class InMemoryBackfills(TimeProvider clock) : IShareholderBackfillRunStore
    {
        public List<ShareholderBackfillRun> Rows { get; } = [];
        public int ProgressSaves { get; private set; }

        /// <summary>The backfill asked for last.</summary>
        public ShareholderBackfillRun Single => Rows[^1];

        public Task<ShareholderBackfillRun?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Run.IsActive));

        public Task<ShareholderBackfillRun?> GetLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.LastOrDefault());

        public Task<ShareholderBackfillRun?> FindAsync(Guid runId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Id == runId));

        public Task<ShareholderBackfillRun?> QueueAsync(DateOnly from, long? instrumentCode, string requestedBy, CancellationToken cancellationToken)
        {
            if (Rows.Any(run => run.Run.IsActive)) return Task.FromResult<ShareholderBackfillRun?>(null);
            var run = new ShareholderBackfillRun(
                new ShareholderSyncRun(Guid.NewGuid(), ShareholderSyncTrigger.Manual, ShareholderSyncScope.Backfill, instrumentCode, null,
                    requestedBy, ShareholderSyncStatus.Queued, null, ShareholderRunCounts.None, clock.GetUtcNow(), null, null, null),
                from, null, 0, 0);
            Rows.Add(run);
            return Task.FromResult<ShareholderBackfillRun?>(run);
        }

        public Task<ShareholderBackfillRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken)
        {
            var queued = Rows.FirstOrDefault(run => run.Run.Status == ShareholderSyncStatus.Queued);
            if (queued is null) return Task.FromResult<ShareholderBackfillRun?>(null);
            return Task.FromResult<ShareholderBackfillRun?>(Update(queued.Id, ShareholderSyncStatus.Queued, run => run with
            {
                Run = run.Run with { Status = ShareholderSyncStatus.Running, StartedAt = run.Run.StartedAt ?? clock.GetUtcNow() }
            }));
        }

        public Task<bool> SaveProgressAsync(Guid runId, ShareholderBackfillProgress progress, TimeSpan lease, CancellationToken cancellationToken)
        {
            ProgressSaves++;
            return Task.FromResult(Update(runId, ShareholderSyncStatus.Running, run => With(run, progress)) is not null);
        }

        public Task RequeueAsync(Guid runId, ShareholderBackfillProgress progress, CancellationToken cancellationToken)
        {
            Update(runId, ShareholderSyncStatus.Running, run => With(run, progress) with
            {
                Run = With(run, progress).Run with { Status = ShareholderSyncStatus.Queued }
            });
            return Task.CompletedTask;
        }

        public Task<bool> CompleteAsync(Guid runId, ShareholderSyncStatus status, ShareholderBackfillProgress progress, CancellationToken cancellationToken) =>
            Task.FromResult(Update(runId, ShareholderSyncStatus.Running, run => With(run, progress) with
            {
                Run = With(run, progress).Run with { Status = status, CompletedAt = clock.GetUtcNow() }
            }) is not null);

        public Task<bool> StopAsync(Guid runId, string stoppedBy, CancellationToken cancellationToken)
        {
            var run = Rows.FirstOrDefault(item => item.Id == runId && item.Run.IsActive);
            if (run is null) return Task.FromResult(false);
            Rows[Rows.IndexOf(run)] = run with
            {
                Run = run.Run with { Status = ShareholderSyncStatus.Aborted, CompletedAt = clock.GetUtcNow(), LastError = $"Stopped by {stoppedBy}." }
            };
            return Task.FromResult(true);
        }

        public Task<bool> ResumeAsync(Guid runId, CancellationToken cancellationToken)
        {
            var run = Rows.FirstOrDefault(item => item.Id == runId &&
                item.Run.Status is ShareholderSyncStatus.Aborted or ShareholderSyncStatus.Abandoned);
            if (run is null || Rows.Any(item => item.Run.IsActive)) return Task.FromResult(false);
            Rows[Rows.IndexOf(run)] = run with
            {
                Attempts = 0,
                Run = run.Run with { Status = ShareholderSyncStatus.Queued, CompletedAt = null, LastError = null }
            };
            return Task.FromResult(true);
        }

        private static ShareholderBackfillRun With(ShareholderBackfillRun run, ShareholderBackfillProgress progress) => run with
        {
            LastInstrumentCode = progress.LastInstrumentCode,
            SnapshotsStored = progress.SnapshotsStored,
            Run = run.Run with { Counts = progress.Counts, LastError = progress.LastError }
        };

        private ShareholderBackfillRun? Update(Guid id, ShareholderSyncStatus expected, Func<ShareholderBackfillRun, ShareholderBackfillRun> change)
        {
            var index = Rows.FindIndex(run => run.Id == id && run.Run.Status == expected);
            if (index < 0) return null;
            return Rows[index] = change(Rows[index]);
        }
    }
}
