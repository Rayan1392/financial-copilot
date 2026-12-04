using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 181 «history-backfill» against a migrated PostgreSQL database: the migration applies on Feature 181's tables
/// with rows in them and reverts; the snapshots of earlier days and the removal of the redundant stored one are one
/// write; one backfill is active at a time next to the daily runs; a backfill whose worker vanished is queued again
/// until the attempt limit; a stop is not overwritten; and a whole backfill runs on the real stores.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MajorShareholders181BackfillPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // Thursday 2026-12-03, 10:00 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T06:30:00Z");
    private static readonly DateOnly Dec2 = new(2026, 12, 2);
    private const string Feature181Migration = "20261203101505_Feature181MajorShareholders";

    [SkippableFact]
    public async Task Migration_AppliesOnFeature181Rows_AndReverts()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Feature181Migration);
        Assert.Equal(0, await NewColumnsAsync(db));
        var runId = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "MajorShareholderSyncRuns"
                ("Id", "Trigger", "Scope", "RequestedBy", "Status", "Planned", "Processed", "Changed", "Unchanged", "Empty", "Failed",
                 "Refused", "RowsDropped", "RequestedAt")
            VALUES ({runId}, 'Manual', 'AllSymbols', 'User:admin', 'Completed', 2, 2, 2, 0, 0, 0, 0, 0, {Now})
            """);

        await migrator.MigrateAsync();

        Assert.Equal(5, await NewColumnsAsync(db));
        var row = await db.MajorShareholderSyncRuns.AsNoTracking().SingleAsync(run => run.Id == runId);
        Assert.Equal((0, 0, (DateOnly?)null, (long?)null), (row.Attempts, row.SnapshotsStored, row.BackfillFrom, row.LastInstrumentCode));
        Assert.Equal(1, await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM pg_indexes WHERE indexname = 'IX_MajorShareholderSyncRuns_ActiveBackfill'").SingleAsync());

        await migrator.MigrateAsync(Feature181Migration);
        Assert.Equal(0, await NewColumnsAsync(db));
        await migrator.MigrateAsync();
    }

    [SkippableFact]
    public async Task History_IsWrittenWithTheJunctionRemoval_AsOneWrite()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var instrument = Instrument(AddInstrument(db, 1, "فولاد", "IRO1FOLD0009"), 1);
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        var runId = Guid.NewGuid();
        // The daily read of Wednesday 2 December.
        await store.ApplyAsync(new ShareholdingWrite(instrument, Dec2, ShareholdingSnapshotAction.Insert, List(150), Now, Guid.NewGuid(), null), default);
        Assert.Equal(Dec2, (await store.GetOldestAsync(1, default))!.ObservedOn);

        await store.ApplyHistoryAsync(new ShareholdingHistoryWrite(instrument,
        [
            new BackfilledSnapshot(new(2026, 11, 24), new(2026, 11, 25), List(100)),
            new BackfilledSnapshot(new(2026, 12, 1), Dec2, List(150))
        ], Dec2, Now, runId), default);

        var rows = await db.MajorShareholderSnapshots.AsNoTracking().OrderBy(row => row.ObservedOn).ToListAsync();
        Assert.Equal(
            [(new DateOnly(2026, 11, 24), (DateOnly?)new DateOnly(2026, 11, 25)), (new DateOnly(2026, 12, 1), (DateOnly?)Dec2)],
            rows.Select(row => (row.ObservedOn, row.ProviderDate)));
        Assert.All(rows, row => Assert.Equal(runId, row.SyncRunId));
        Assert.Equal(4, await db.MajorShareholderHoldings.CountAsync());          // the removed day's holders went with it
        var oldest = await store.GetOldestAsync(1, default);
        Assert.Equal((new DateOnly(2026, 11, 24), List(100).Fingerprint, 2), (oldest!.ObservedOn, oldest.Fingerprint, oldest.HolderCount));
        Assert.Null(await store.GetOldestAsync(2, default));

        // A write that meets a stored day is refused whole: its other snapshot is not stored either.
        await Assert.ThrowsAsync<ShareholdingWriteConflictException>(() => store.ApplyHistoryAsync(new ShareholdingHistoryWrite(instrument,
        [
            new BackfilledSnapshot(new(2026, 11, 20), new(2026, 11, 21), List(90)),
            new BackfilledSnapshot(new(2026, 11, 24), new(2026, 11, 25), List(95))
        ], null, Now, Guid.NewGuid()), default));
        Assert.Equal(2, await db.MajorShareholderSnapshots.CountAsync());

        // The history view of the admin page reads backfilled snapshots like any other.
        var (latest, dates) = await store.GetHistoryAsync(1, 10, default);
        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 24)], dates);
        Assert.Equal(150m, latest[0].Holdings[0].Shares);

        // A stored day is removed only while it still repeats the newest backfilled list (here it holds another list).
        await store.ApplyHistoryAsync(new ShareholdingHistoryWrite(instrument,
            [new BackfilledSnapshot(new(2026, 11, 19), new(2026, 11, 20), List(80))], new DateOnly(2026, 11, 24), Now, Guid.NewGuid()), default);
        Assert.Equal(3, await db.MajorShareholderSnapshots.CountAsync());
    }

    [SkippableFact]
    public async Task TheRemovedStoredSnapshot_HandsItsConfirmedSession_ToTheNewestBackfilledOne()
    {
        // Change 181 «latest-session-date» (BUG-102, AC-03).
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var foolad = Instrument(AddInstrument(db, 1, "فولاد", "IRO1FOLD0009"), 1);
        var shepna = Instrument(AddInstrument(db, 2, "شپنا", "IRO1PNES0001"), 2);
        var dailyRun = new MajorShareholderSyncRunRow
        {
            Id = Guid.NewGuid(), Trigger = nameof(ShareholderSyncTrigger.Scheduled), Scope = nameof(ShareholderSyncScope.AllSymbols),
            RequestedBy = "schedule", Status = nameof(ShareholderSyncStatus.Completed), RequestedAt = Now,
            PublishedFor = new DateOnly(2026, 12, 5), AfterSession = Dec2
        };
        db.MajorShareholderSyncRuns.Add(dailyRun);
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        // فولاد: read on 2 December by hand (no session), then confirmed after 3 December. شپنا: stored by the daily run, never confirmed.
        await store.ApplyAsync(new ShareholdingWrite(foolad, Dec2, ShareholdingSnapshotAction.Insert, List(150), Now, Guid.NewGuid(), null), default);
        await store.ConfirmAsync(1, Dec2, new DateOnly(2026, 12, 3), default);
        await store.ApplyAsync(new ShareholdingWrite(shepna, Dec2, ShareholdingSnapshotAction.Insert, List(150), Now, dailyRun.Id, null), default);

        foreach (var instrument in new[] { foolad, shepna })
            await store.ApplyHistoryAsync(new ShareholdingHistoryWrite(instrument,
            [
                new BackfilledSnapshot(new(2026, 11, 24), new(2026, 11, 25), List(100)),
                new BackfilledSnapshot(new(2026, 12, 1), Dec2, List(150))
            ], Dec2, Now, Guid.NewGuid()), default);

        var rows = await db.MajorShareholderSnapshots.AsNoTracking()
            .OrderBy(row => row.InstrumentCode).ThenBy(row => row.ObservedOn)
            .Select(row => new { row.InstrumentCode, row.ObservedOn, row.ConfirmedThrough })
            .ToListAsync();
        Assert.Equal(
        [
            (1L, new DateOnly(2026, 11, 24), (DateOnly?)null), (1L, new DateOnly(2026, 12, 1), (DateOnly?)new DateOnly(2026, 12, 3)),
            (2L, new DateOnly(2026, 11, 24), (DateOnly?)null), (2L, new DateOnly(2026, 12, 1), (DateOnly?)Dec2)
        ], rows.Select(row => (row.InstrumentCode, row.ObservedOn, row.ConfirmedThrough)));

        // The admin page then dates فولاد's list by the confirmed session, from the session it follows.
        var (latest, _) = await store.GetHistoryAsync(1, 10, default);
        Assert.Equal((ShareholdingDay.Session(new DateOnly(2026, 12, 1)), ShareholdingDay.Session(new DateOnly(2026, 12, 3)), false),
            (latest[0].Dates.ListSince, latest[0].Dates.AsOf, latest[0].Dates.ChangedOnLatestSession));
    }

    [SkippableFact]
    public async Task Backfills_OneActive_NextToTheDailyRuns_AndAStopIsNotOverwritten()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var clock = new MutableClock(Now);
        var backfills = new EfCoreShareholderBackfillRunStore(db, clock);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var from = new DateOnly(2026, 10, 19);

        var queued = await backfills.QueueAsync(from, null, "User:admin", default);
        var second = await backfills.QueueAsync(from, 1, "User:other", default);
        clock.Now = Now.AddSeconds(1);
        var allSymbols = await runs.QueueAllSymbolsAsync("User:admin", default);
        // The daily store claims its own run, although the backfill was queued first.
        var claimedDaily = await runs.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default);
        var noMoreDaily = await runs.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default);
        var claimed = await backfills.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default);

        Assert.NotNull(queued);
        Assert.Null(second);
        Assert.Equal((ShareholderSyncScope.Backfill, ShareholderSyncStatus.Queued, from), (queued!.Run.Scope, queued.Run.Status, queued.From));
        Assert.Equal(allSymbols!.Id, claimedDaily!.Id);
        Assert.Null(noMoreDaily);
        Assert.Equal((queued.Id, ShareholderSyncStatus.Running), (claimed!.Id, claimed.Run.Status));
        Assert.Equal(queued.Id, (await backfills.GetActiveAsync(default))!.Id);
        Assert.Null(await backfills.FindAsync(allSymbols.Id, default));           // not a backfill
        Assert.Null(await runs.GetLastCompletedPublicationAsync(default));

        var progress = new ShareholderBackfillProgress(new ShareholderRunCounts(700, 3, 2, 1, 0, 0, 1, 4), 46348559193224090, 9, null);
        Assert.True(await backfills.SaveProgressAsync(queued.Id, progress, ShareholderSyncSettings.Lease, default));
        var saved = (await backfills.FindAsync(queued.Id, default))!;
        Assert.Equal((progress.Counts, progress.LastInstrumentCode, 9), (saved.Run.Counts, saved.LastInstrumentCode, saved.SnapshotsStored));

        // A pause keeps the progress and does not count as an attempt; the run keeps its first start.
        await backfills.RequeueAsync(queued.Id, progress with { SnapshotsStored = 12 }, default);
        var paused = (await backfills.FindAsync(queued.Id, default))!;
        Assert.Equal((ShareholderSyncStatus.Queued, 12, 0), (paused.Run.Status, paused.SnapshotsStored, paused.Attempts));
        clock.Now = Now.AddMinutes(3);
        var again = (await backfills.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default))!;
        Assert.Equal(claimed.Run.StartedAt, again.Run.StartedAt);

        // The admin stops it: the worker's next save and its end do not bring it back.
        Assert.True(await backfills.StopAsync(queued.Id, "User:admin", default));
        Assert.False(await backfills.SaveProgressAsync(queued.Id, progress, ShareholderSyncSettings.Lease, default));
        Assert.False(await backfills.CompleteAsync(queued.Id, ShareholderSyncStatus.Completed, progress, default));
        Assert.False(await backfills.StopAsync(queued.Id, "User:admin", default));
        var stopped = (await backfills.FindAsync(queued.Id, default))!;
        Assert.Equal((ShareholderSyncStatus.Aborted, "Stopped by User:admin."), (stopped.Run.Status, stopped.Run.LastError));
        Assert.Null(await backfills.GetActiveAsync(default));
        Assert.Equal(queued.Id, (await backfills.GetLatestAsync(default))!.Id);

        // «ادامه» is refused while another backfill is active, and works after it ended.
        var other = (await backfills.QueueAsync(from, 1, "User:admin", default))!;
        Assert.False(await backfills.ResumeAsync(queued.Id, default));
        Assert.True(await backfills.StopAsync(other.Id, "User:admin", default));
        Assert.True(await backfills.ResumeAsync(queued.Id, default));
        var resumed = (await backfills.FindAsync(queued.Id, default))!;
        Assert.Equal((ShareholderSyncStatus.Queued, 12, (string?)null), (resumed.Run.Status, resumed.SnapshotsStored, resumed.Run.LastError));
        Assert.False(await backfills.ResumeAsync(queued.Id, default));            // already queued
    }

    [SkippableFact]
    public async Task ABackfillWhoseWorkerVanished_IsQueuedAgain_UntilTheAttemptLimit()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var clock = new MutableClock(Now);
        var backfills = new EfCoreShareholderBackfillRunStore(db, clock);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var queued = (await backfills.QueueAsync(new DateOnly(2026, 10, 19), null, "User:admin", default))!;

        for (var attempt = 1; attempt < ShareholderBackfillRules.MaxAttempts; attempt++)
        {
            Assert.NotNull(await backfills.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default));
            clock.Now += TimeSpan.FromMinutes(4);
            Assert.Equal(0, await runs.AbandonExpiredAsync(default));             // the lease still holds
            Assert.Equal(ShareholderSyncStatus.Running, (await backfills.FindAsync(queued.Id, default))!.Run.Status);
            clock.Now += TimeSpan.FromMinutes(2);
            Assert.Equal(0, await runs.AbandonExpiredAsync(default));             // queued again, not abandoned
            var requeued = (await backfills.FindAsync(queued.Id, default))!;
            Assert.Equal((ShareholderSyncStatus.Queued, attempt), (requeued.Run.Status, requeued.Attempts));
        }

        Assert.NotNull(await backfills.ClaimQueuedAsync("worker", ShareholderSyncSettings.Lease, default));
        clock.Now += TimeSpan.FromMinutes(6);
        Assert.Equal(1, await runs.AbandonExpiredAsync(default));
        var abandoned = (await backfills.FindAsync(queued.Id, default))!;
        Assert.Equal(ShareholderSyncStatus.Abandoned, abandoned.Run.Status);

        // «ادامه» starts the count again.
        Assert.True(await backfills.ResumeAsync(queued.Id, default));
        Assert.Equal(0, (await backfills.FindAsync(queued.Id, default))!.Attempts);
    }

    [SkippableFact]
    public async Task FullBackfill_WithTheRealStores_JoinsTheDailySnapshot()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var foolad = Instrument(AddInstrument(db, 46348559193224090, "فولاد", "IRO1FOLD0009"), 46348559193224090);
        AddInstrument(db, 7745894403636165, "شپنا", "IRO1PNES0000");
        await db.SaveChangesAsync();
        var clock = new MutableClock(Now);
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        var settings = new ShareholderSyncSettings(true, false, schedule, [46348559193224090], TimeSpan.Zero, 20);
        var catalog = new EfCoreShareholderInstrumentCatalog(db);
        var snapshots = new EfCoreShareholdingSnapshotStore(db);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var backfills = new EfCoreShareholderBackfillRunStore(db, clock);
        var backfill = new MajorShareholdersBackfillUseCase(new Source(), catalog, snapshots, backfills, runs, settings, clock);
        var cycle = new ShareholderBackfillCycle(backfill, backfills, settings);
        var queries = new ShareholderBackfillQueries(catalog, backfills, settings, clock);
        // فولاد has the daily snapshot of Wednesday evening; شپنا has none.
        await snapshots.ApplyAsync(new ShareholdingWrite(foolad, Dec2, ShareholdingSnapshotAction.Insert, List(150), Now, Guid.NewGuid(), null), default);

        var (outcome, queued) = await queries.StartAsync(9, null, "User:admin", default);
        var ended = await cycle.RunAsync("worker", default);
        var nothingQueued = await cycle.RunAsync("worker", default);

        Assert.Equal(StartBackfillOutcome.Queued, outcome);
        Assert.Equal(new DateOnly(2026, 11, 24), queued!.From);
        Assert.Equal(ShareholderBackfillEnd.Completed, ended!.End);
        Assert.Null(nothingQueued);
        var run = (await queries.GetStatusAsync(default)).Run!;
        Assert.Equal(ShareholderSyncStatus.Completed, run.Run.Status);
        Assert.Equal(new ShareholderRunCounts(2, 2, 2, 0, 0, 0, 0, 0), run.Run.Counts);
        Assert.Equal(46348559193224090, run.LastInstrumentCode);                  // the larger code is read last

        // فولاد: 24 November (100), then the change of 1 December (150); the daily snapshot repeated it and is gone.
        var fooladRows = await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.InstrumentCode == 46348559193224090).OrderBy(row => row.ObservedOn).ToListAsync();
        Assert.Equal([new DateOnly(2026, 11, 24), new DateOnly(2026, 12, 1)], fooladRows.Select(row => row.ObservedOn));
        Assert.All(fooladRows, row => Assert.NotNull(row.ProviderDate));
        // شپنا: no stored snapshot, so the lists up to the newest one, which follows Wednesday's trades.
        var shepnaRows = await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.InstrumentCode == 7745894403636165).OrderBy(row => row.ObservedOn).ToListAsync();
        Assert.Equal([new DateOnly(2026, 11, 24), new DateOnly(2026, 12, 1)], shepnaRows.Select(row => row.ObservedOn));
        Assert.Equal(4, run.SnapshotsStored);
        Assert.Equal(8, await db.MajorShareholderHoldings.CountAsync());

        // The same depth again: every share already reaches back, no request.
        var source = new Source();
        var again = new MajorShareholdersBackfillUseCase(source, catalog, snapshots, backfills, runs, settings, clock);
        await queries.StartAsync(9, null, "User:admin", default);
        var second = await new ShareholderBackfillCycle(again, backfills, settings).RunAsync("worker", default);
        Assert.Equal((2, 0), (second!.Progress.Counts.Unchanged, source.Requests));
    }

    private static Task<int> NewColumnsAsync(FinancialIngestionDbContext db) =>
        db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns WHERE " +
            "(table_name = 'MajorShareholderSyncRuns' AND column_name IN ('BackfillFrom', 'LastInstrumentCode', 'Attempts', 'SnapshotsStored')) OR " +
            "(table_name = 'MajorShareholderSnapshots' AND column_name = 'ProviderDate')").SingleAsync();

    private static ShareholderList List(decimal firstHolderShares) =>
        ShareholderList.From([new("سرمايه گذاري صدرتامين", firstHolderShares, 6m), new("صندوق بازنشستگي", 50, 3m)]);

    private static ShareholderInstrument Instrument(Guid id, long code) => new(id, code, "فولاد", "فولاد مبارکه", "IRO1FOLD0009");

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, Name = symbol, InstrumentIsin = isin, IsActive = true, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    /// <summary>
    /// The dated service for both shares: lists dated on the sessions from 24 November, and the one dated Saturday
    /// 5 December; the first holder has 100 shares up to the list dated 1 December and 150 from the list dated 2 December.
    /// </summary>
    private sealed class Source : IShareholderDatedListSource
    {
        private static readonly DateOnly[] Dates =
        [
            new(2026, 11, 24), new(2026, 11, 25), new(2026, 11, 28), new(2026, 11, 29), new(2026, 11, 30),
            new(2026, 12, 1), new(2026, 12, 2), new(2026, 12, 5)
        ];

        public int Requests { get; private set; }

        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            Requests++;
            var answer = new List<DatedShareholderRows>();
            if (Dates.Where(day => day <= date).Cast<DateOnly?>().LastOrDefault() is { } before) answer.Add(Rows(before));
            if (Dates.Where(day => day > date).Cast<DateOnly?>().FirstOrDefault() is { } after) answer.Add(Rows(after));
            return Task.FromResult(ShareholderDatedListsResult.Ok(answer));
        }

        private static DatedShareholderRows Rows(DateOnly date) => new(date,
        [
            new ShareholderSourceRow("سرمايه گذاري صدرتامين", date <= new DateOnly(2026, 12, 1) ? 100 : 150, 6m),
            new ShareholderSourceRow("صندوق بازنشستگي", 50, 3m)
        ]);
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
