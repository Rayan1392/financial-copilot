using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 181 against a migrated PostgreSQL database: the migration applies and reverts; the catalog lists active
/// ordinary shares only; snapshots are stored whole, replaced and removed per day, one per instrument and day; the run
/// store keeps one active all-symbols run and one row per scheduled moment, and gives up an expired lease.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MajorShareholders181PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // Tuesday 2026-12-01, 19:00 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T15:30:00Z");
    private static readonly DateOnly Tuesday = new(2026, 12, 1);
    private const string MigrationBefore = "20261201145622_Feature177MarketWatch";

    [SkippableFact]
    public async Task Catalog_ListsActiveOrdinarySharesOnly()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        AddInstrument(db, 1, "فولاد", "IRO1FOLD0009");
        AddInstrument(db, 2, "اپال", "IRO3PALZ0001");
        AddInstrument(db, 3, "نارپ", "IRO7NARP0001");
        AddInstrument(db, 4, "ضهرم9024", "IRO9AHRM0G51");
        AddInstrument(db, 5, "صندوق", "IRT1TRMF0001");
        AddInstrument(db, 6, "قدیمی", "IRO1OLDD0001", active: false);
        await db.SaveChangesAsync();

        var catalog = new EfCoreShareholderInstrumentCatalog(db);
        var shares = await catalog.ListOrdinarySharesAsync(default);

        Assert.Equal(["اپال", "فولاد", "نارپ"], shares.Select(share => share.Symbol).ToArray());
        Assert.NotNull(await catalog.FindOrdinaryShareAsync(1, default));
        Assert.Null(await catalog.FindOrdinaryShareAsync(4, default));
        Assert.Null(await catalog.FindOrdinaryShareAsync(6, default));
        Assert.Equal(["فولاد"], (await catalog.SearchOrdinarySharesAsync("فول", 5, default)).Select(share => share.Symbol));
        Assert.Equal(["نارپ"], (await catalog.SearchOrdinarySharesAsync("نار", 5, default)).Select(share => share.Symbol));
        Assert.Empty(await catalog.SearchOrdinarySharesAsync("ضهرم", 5, default));
    }

    [SkippableFact]
    public async Task Individuals_StoredMerged_AreListed_AndRewrittenInPlaceOnlyFromTheSameMergedList()
    {
        // BUG-149: a snapshot stored before «شخص حقیقی» rows were kept apart holds their sum.
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var instrument = Instrument(AddInstrument(db, 1, "خزر", "IRO1KHAZ0001"), 1);
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        var split = ShareholderList.From([new("سایپا", 3_688_843_407, 40.987m), new("شخص حقيقي", 835_945_811, 9.288m),
            new("شخص حقيقي", 197_537_674, 2.194m)]);
        var merged = ShareholderList.From([new("سایپا", 3_688_843_407, 40.987m), new("شخص حقيقي", 1_033_483_485, 11.482m)]);
        var other = ShareholderList.From([new("سایپا", 3_688_843_407, 40.987m), new("شخص حقيقي", 1, 0.01m), new("شخص حقيقي", 2, 0.02m)]);
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, merged), default);

        var listed = Assert.Single(await store.ListIndividualSnapshotsAsync(default));
        Assert.Equal((1L, Tuesday, merged.Fingerprint), (listed.InstrumentCode, listed.ObservedOn, listed.Fingerprint));
        Assert.False(await store.RewriteIndividualsAsync(1, Tuesday, other, default));
        Assert.True(await store.RewriteIndividualsAsync(1, Tuesday, split, default));
        Assert.False(await store.RewriteIndividualsAsync(1, Tuesday, split, default));     // already rewritten

        var (latest, dates) = await store.GetHistoryAsync(1, 10, default);
        Assert.Equal([Tuesday], dates);
        Assert.Equal([3_688_843_407m, 835_945_811m, 197_537_674m], latest[0].Holdings.Select(holding => holding.Shares));
        Assert.Equal(split.Fingerprint, (await store.GetBaselineAsync(1, Tuesday, default)).SameDay!.Fingerprint);
        Assert.Equal(3, await db.MajorShareholderHoldings.CountAsync());
    }

    [SkippableFact]
    public async Task Snapshots_InsertReplaceRemove_AndHistory()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var instrument = Instrument(AddInstrument(db, 1, "فولاد", "IRO1FOLD0009"), 1);
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        var monday = ShareholderList.From([new("سازمان توسعه ونوسازي", 323_334_093_547, 16.709m), new("رفاه", 1_000, 1.5m)]);
        var tuesday = ShareholderList.From([new("سازمان توسعه ونوسازی", 323_334_093_547, 16.709m), new("تازه", 2_000, 2m)]);
        var corrected = ShareholderList.From([new("سازمان توسعه ونوسازی", 323_334_093_547, 16.709m), new("تازه", 2_500, 2.5m)]);

        await store.ApplyAsync(Write(instrument, Tuesday.AddDays(-1), ShareholdingSnapshotAction.Insert, monday), default);
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, tuesday), default);
        var baseline = await store.GetBaselineAsync(1, Tuesday, default);
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.ReplaceDay, corrected), default);
        var (latest, dates) = await store.GetHistoryAsync(1, 10, default);

        Assert.Equal((monday.Fingerprint, tuesday.Fingerprint), (baseline.Earlier!.Fingerprint, baseline.SameDay!.Fingerprint));
        Assert.Equal([Tuesday, Tuesday.AddDays(-1)], dates);
        Assert.Equal(2_500m, latest[0].Holdings.Single(holding => holding.Name.Display == "تازه").Shares);
        Assert.Equal(323_334_093_547m, latest[0].Holdings[0].Shares);
        Assert.Equal(latest[1].Holdings[0].Name, latest[0].Holdings[0].Name);     // same key across the Arabic/Persian spelling
        Assert.Equal(16.709m, latest[0].Holdings[0].Percent);
        Assert.Equal(2, await db.MajorShareholderHoldings.CountAsync(holding =>
            db.MajorShareholderSnapshots.Any(snapshot => snapshot.Id == holding.SnapshotId && snapshot.ObservedOn == Tuesday)));

        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.RemoveDay, monday), default);
        Assert.Equal([Tuesday.AddDays(-1)], (await store.GetHistoryAsync(1, 10, default)).Dates);
        Assert.Equal(2, await db.MajorShareholderHoldings.CountAsync());           // the removed day's holders went with it
    }

    [SkippableFact]
    public async Task Snapshots_KeepTheConfirmedSession_OnEveryWrite_AndAConfirmationOnlyMovesItForward()
    {
        // Change 181 «latest-session-date» (BUG-102, AC-01, AC-02).
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var instrument = Instrument(AddInstrument(db, 1, "فولاد", "IRO1FOLD0009"), 1);
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        var monday = Tuesday.AddDays(-1);
        var wednesday = Tuesday.AddDays(1);
        var thursday = Tuesday.AddDays(2);
        var first = ShareholderList.From([new("الف", 100, 5m)]);
        var second = ShareholderList.From([new("الف", 200, 10m)]);
        var third = ShareholderList.From([new("الف", 300, 15m)]);

        await store.ApplyAsync(Write(instrument, monday, ShareholdingSnapshotAction.Insert, first, session: monday), default);
        Assert.Equal(monday, await ConfirmedAsync(db, monday));
        await store.ConfirmAsync(1, monday, wednesday, default);
        await store.ConfirmAsync(1, monday, Tuesday, default);                         // an older session does not move it back
        await store.ConfirmAsync(1, Tuesday, wednesday, default);                      // no snapshot of that day: nothing
        Assert.Equal(wednesday, await ConfirmedAsync(db, monday));

        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, second, session: Tuesday), default);
        Assert.Equal(Tuesday, await ConfirmedAsync(db, Tuesday));
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.ReplaceDay, third, session: wednesday), default);
        Assert.Equal(wednesday, await ConfirmedAsync(db, Tuesday));
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.ReplaceDay, second), default);
        Assert.Null(await ConfirmedAsync(db, Tuesday));                                // a read without a session sets nothing

        // Back to Monday's list: the Monday snapshot is the newest again and moves forward to the session, never back.
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.RemoveDay, first, session: thursday), default);
        Assert.Equal(thursday, await ConfirmedAsync(db, monday));
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, second), default);
        await store.ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.RemoveDay, first, session: Tuesday), default);
        Assert.Equal(thursday, await ConfirmedAsync(db, monday));

        var (latest, _) = await store.GetHistoryAsync(1, 10, default);
        Assert.Equal((monday, (DateOnly?)thursday), (latest[0].ObservedOn, latest[0].ConfirmedThrough));
    }

    [SkippableFact]
    public async Task Snapshots_ListListed_NamesEveryShareWithAStoredList_Once()
    {
        // BUG-138: a waiting-only follow-up reads only shares that have a stored list.
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var foolad = Instrument(AddInstrument(db, 1, "فولاد", "IRO1FOLD0009"), 1);
        AddInstrument(db, 2, "شپنا", "IRO1PNES0001");
        await db.SaveChangesAsync();
        var store = new EfCoreShareholdingSnapshotStore(db);
        Assert.Empty(await store.ListListedAsync(default));

        await store.ApplyAsync(Write(foolad, Tuesday.AddDays(-1), ShareholdingSnapshotAction.Insert,
            ShareholderList.From([new("الف", 100, 5m)])), default);
        await store.ApplyAsync(Write(foolad, Tuesday, ShareholdingSnapshotAction.Insert,
            ShareholderList.From([new("الف", 200, 10m)])), default);

        var listed = await store.ListListedAsync(default);
        Assert.Equal(1L, Assert.Single(listed));
    }

    [SkippableFact]
    public async Task TheConfirmedSessionMigration_AddsOneNullableColumn_AndReverts()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("20261203120939_Feature181ShareholderBackfill");
        var before = await ConfirmedColumnsAsync(db);
        await migrator.MigrateAsync();
        var after = await ConfirmedColumnsAsync(db);
        await migrator.MigrateAsync("20261203120939_Feature181ShareholderBackfill");
        var reverted = await ConfirmedColumnsAsync(db);
        await migrator.MigrateAsync();

        Assert.Equal((0, 1, 0), (before, after, reverted));
        Assert.Equal("date:YES", await db.Database.SqlQueryRaw<string>(
            "SELECT data_type || ':' || is_nullable AS \"Value\" FROM information_schema.columns " +
            "WHERE table_name = 'MajorShareholderSnapshots' AND column_name = 'ConfirmedThrough'").SingleAsync());
    }

    private static Task<int> ConfirmedColumnsAsync(FinancialIngestionDbContext db) =>
        db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns " +
            "WHERE table_name = 'MajorShareholderSnapshots' AND column_name = 'ConfirmedThrough'").SingleAsync();

    private static Task<DateOnly?> ConfirmedAsync(FinancialIngestionDbContext db, DateOnly day) =>
        db.MajorShareholderSnapshots.AsNoTracking().Where(row => row.ObservedOn == day).Select(row => row.ConfirmedThrough).SingleAsync();

    [SkippableFact]
    public async Task Snapshots_ASecondInsertOfTheSameDay_IsAConflict()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var setup = database.CreateContext();
        var instrument = Instrument(AddInstrument(setup, 1, "فولاد", "IRO1FOLD0009"), 1);
        await setup.SaveChangesAsync();
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var list = ShareholderList.From([new("الف", 100, 5m)]);

        await new EfCoreShareholdingSnapshotStore(first).ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, list), default);
        await Assert.ThrowsAsync<ShareholdingWriteConflictException>(() =>
            new EfCoreShareholdingSnapshotStore(second).ApplyAsync(Write(instrument, Tuesday, ShareholdingSnapshotAction.Insert, list), default));
    }

    [SkippableFact]
    public async Task Runs_OneActiveAllSymbolsRun_OneRowPerMoment_AndExpiredLeasesAreAbandoned()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var clock = new MutableClock(Now);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var slot = Now;

        var queued = await runs.QueueAllSymbolsAsync("User:admin", default);
        var secondQueue = await runs.QueueAllSymbolsAsync("User:other", default);
        var scheduledWhileQueued = await runs.AddAsync(Scheduled(slot, ShareholderSyncStatus.Running), "worker", ShareholderSyncSettings.Lease, default);
        var claimed = await runs.ClaimQueuedAsync("worker-1", ShareholderSyncSettings.Lease, default);
        var noMoreQueued = await runs.ClaimQueuedAsync("worker-2", ShareholderSyncSettings.Lease, default);
        var single = await runs.AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.SingleSymbol, 1, null,
            "User:admin", ShareholderSyncStatus.Running, null), null, ShareholderSyncSettings.Lease, default);

        Assert.NotNull(queued);
        Assert.Null(secondQueue);
        Assert.Null(scheduledWhileQueued);
        Assert.Equal((queued!.Id, ShareholderSyncStatus.Running), (claimed!.Id, claimed.Status));
        Assert.Null(noMoreQueued);
        Assert.NotNull(single);                                                   // a single symbol does not take the slot of a run

        clock.Now = Now.AddMinutes(4);
        Assert.Equal(0, await runs.AbandonExpiredAsync(default));
        await runs.ReportProgressAsync(claimed.Id, new ShareholderRunCounts(10, 3, 1, 2, 0, 0, 0, 0), null, ShareholderSyncSettings.Lease, default);
        clock.Now = Now.AddMinutes(6);
        Assert.Equal(1, await runs.AbandonExpiredAsync(default));                // the single run never reported; the claimed one did
        Assert.NotNull(await runs.GetActiveAllSymbolsRunAsync(default));
        clock.Now = Now.AddMinutes(10);
        Assert.Equal(1, await runs.AbandonExpiredAsync(default));
        var abandoned = (await runs.ListRecentAsync(10, default)).Single(run => run.Id == claimed.Id);
        Assert.Equal((ShareholderSyncStatus.Abandoned, 3), (abandoned.Status, abandoned.Counts.Processed));
        Assert.Null(await runs.GetActiveAllSymbolsRunAsync(default));

        var noNews = await runs.AddAsync(Scheduled(slot, ShareholderSyncStatus.NoNewData), null, ShareholderSyncSettings.Lease, default);
        var sameMoment = await runs.AddAsync(Scheduled(slot, ShareholderSyncStatus.Running), "worker", ShareholderSyncSettings.Lease, default);
        Assert.NotNull(noNews);
        Assert.Null(sameMoment);
        Assert.True(await runs.IsSlotRecordedAsync(slot, default));
        Assert.False(await runs.IsSlotRecordedAsync(slot.AddDays(1), default));
    }

    [SkippableFact]
    public async Task Runs_TheLastPublicationIsTheNewestCompletedAllSymbolsRun()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var clock = new MutableClock(Now);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var older = await runs.AddAsync(Scheduled(Now.AddDays(-1), ShareholderSyncStatus.Running), "w", ShareholderSyncSettings.Lease, default);
        await runs.CompleteAsync(older!.Id, ShareholderSyncStatus.Completed, ShareholderRunCounts.None,
            new ShareholderPublication(Tuesday, Tuesday.AddDays(-1)), null, default);
        clock.Now = Now.AddMinutes(1);
        var aborted = await runs.AddAsync(Scheduled(Now, ShareholderSyncStatus.Running), "w", ShareholderSyncSettings.Lease, default);
        await runs.CompleteAsync(aborted!.Id, ShareholderSyncStatus.Aborted, ShareholderRunCounts.None,
            new ShareholderPublication(Tuesday.AddDays(1), Tuesday), "provider down", default);

        var last = await runs.GetLastCompletedPublicationAsync(default);

        Assert.Equal(new ShareholderPublication(Tuesday, Tuesday.AddDays(-1)), last);
        var recent = await runs.ListRecentAsync(5, default);
        Assert.Equal(("provider down", (DateOnly?)Tuesday.AddDays(1)), (recent[0].LastError, recent[0].Publication?.PublishedFor));
    }

    [SkippableFact]
    public async Task FullRun_WithTheRealStores()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        AddInstrument(db, 46348559193224090, "فولاد", "IRO1FOLD0009");
        AddInstrument(db, 7745894403636165, "شپنا", "IRO1PNES0000");
        await db.SaveChangesAsync();
        var clock = new MutableClock(Now);
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        var settings = new ShareholderSyncSettings(true, true, schedule, [46348559193224090], TimeSpan.Zero, 20)
        {
            PublicationSettle = TimeSpan.Zero
        };
        var catalog = new EfCoreShareholderInstrumentCatalog(db);
        var snapshots = new EfCoreShareholdingSnapshotStore(db);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var source = new Source();
        var sync = new MajorShareholdersSyncUseCase(source, source, catalog, snapshots, runs, settings, clock);
        var cycle = new ShareholderWorkerCycle(sync, source, runs, settings, clock);

        var scheduled = await cycle.RunDueSlotAsync("worker", default);
        clock.Now = Now.AddMinutes(1);
        var single = await sync.RunOneAsync(7745894403636165, "User:admin", default);

        Assert.Equal(ShareholderCycleOutcome.Ran, scheduled.Outcome);
        Assert.Equal((ShareholderSyncStatus.Completed, 2, 2), (scheduled.Run!.Status, scheduled.Run.Counts.Planned, scheduled.Run.Counts.Changed));
        Assert.Equal(ShareholderReadOutcome.Unchanged, single.Read);
        Assert.Equal(2, single.View!.Latest!.Holdings.Count);
        Assert.Equal(2, await db.MajorShareholderSnapshots.CountAsync());
        Assert.Equal(4, await db.MajorShareholderHoldings.CountAsync());
        var stored = await db.MajorShareholderSyncRuns.AsNoTracking().OrderBy(run => run.RequestedAt).ToListAsync();
        Assert.Equal([("Scheduled", "AllSymbols", "Completed"), ("Manual", "SingleSymbol", "Completed")],
            stored.Select(run => (run.Trigger, run.Scope, run.Status)).ToArray());
        Assert.Equal((new DateOnly(2026, 12, 2), (DateOnly?)Tuesday), (stored[0].PublishedFor!.Value, stored[0].AfterSession));
    }

    /// <summary>
    /// Change «partial-publication» (BUG-126) with the real stores: the first sighting is the earliest Settling record, a
    /// run starts after the settle time, and a repair's request and results survive the database.
    /// </summary>
    [SkippableFact]
    public async Task Settle_ThenRun_AndARepairDryRun_WithTheRealStores()
    {
        Skip.If(fixture.UnavailableReason is not null, fixture.UnavailableReason);
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        AddInstrument(db, 46348559193224090, "فولاد", "IRO1FOLD0009");
        await db.SaveChangesAsync();
        var clock = new MutableClock(Now);
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultVerifySlots, out var verify));
        var settings = new ShareholderSyncSettings(true, true,
            schedule.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(30)), [46348559193224090], TimeSpan.Zero, 20);
        var runs = new EfCoreShareholderSyncRunStore(db, clock);
        var source = new Source();
        var sync = new MajorShareholdersSyncUseCase(source, source, new EfCoreShareholderInstrumentCatalog(db),
            new EfCoreShareholdingSnapshotStore(db), runs, settings, clock);
        var cycle = new ShareholderWorkerCycle(sync, source, runs, settings, clock);

        var first = await cycle.RunDueSlotAsync("worker", default);
        clock.Now = Now.AddMinutes(30);
        var second = await cycle.RunDueSlotAsync("worker", default);
        clock.Now = Now.AddMinutes(60);
        var third = await cycle.RunDueSlotAsync("worker", default);

        Assert.Equal((ShareholderCycleOutcome.Settling, ShareholderCycleOutcome.Settling, ShareholderCycleOutcome.Ran),
            (first.Outcome, second.Outcome, third.Outcome));
        Assert.Equal(Now, await runs.GetFirstSightingAsync(new DateOnly(2026, 12, 2), default));
        Assert.False(await runs.HasCompletedVerifyRunAsync(new DateOnly(2026, 12, 2), default));

        var request = ShareholderRepairRequest.Create([Tuesday], true, [46348559193224090]).Request!;
        var queued = await runs.QueueRepairAsync("User:admin", request, default);
        Assert.Null(await runs.QueueRepairAsync("User:admin", request, default));
        var repaired = await cycle.RunQueuedAsync("worker", default);
        var stored = Assert.Single(await runs.ListRecentAsync(10, default), run => run.Id == queued!.Id);

        Assert.Equal((ShareholderSyncTrigger.Repair, ShareholderSyncStatus.Completed), (stored.Trigger, stored.Status));
        Assert.Equal(ShareholderSyncStatus.Completed, repaired.Run!.Status);
        Assert.Equal([Tuesday], stored.Repair!.Sessions);
        Assert.True(stored.Repair.DryRun);
        var result = Assert.Single(stored.RepairResults!);
        Assert.Equal((Tuesday, 1), (result.Session, result.Waiting));    // this source has no list dated after the session
        Assert.Null(stored.Publication);
    }

    [SkippableFact]
    public async Task MigrationRevertsAndAppliesAgain()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(MigrationBefore);
        var afterDown = await TablesAsync(db);
        await migrator.MigrateAsync();

        Assert.Equal(0, afterDown);
        Assert.Equal(3, await TablesAsync(db));
    }

    private static Task<int> TablesAsync(FinancialIngestionDbContext db) =>
        db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name IN " +
            "('MajorShareholderSnapshots', 'MajorShareholderHoldings', 'MajorShareholderSyncRuns')").SingleAsync();

    private static NewShareholderSyncRun Scheduled(DateTimeOffset slot, ShareholderSyncStatus status) =>
        new(ShareholderSyncTrigger.Scheduled, ShareholderSyncScope.AllSymbols, null, slot, "schedule", status, null);

    private static ShareholdingWrite Write(
        ShareholderInstrument instrument, DateOnly day, ShareholdingSnapshotAction action, ShareholderList list, DateOnly? session = null) =>
        new(instrument, day, action, list, Now, Guid.NewGuid(), session);

    private static ShareholderInstrument Instrument(Guid id, long code) => new(id, code, "فولاد", "فولاد مبارکه", "IRO1FOLD0009");

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin, bool active = true)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, Name = symbol, InstrumentIsin = isin, IsActive = active, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private sealed class Source : IMajorShareholdersSource, IShareholderDatedListSource
    {
        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(ShareholderDatedListsResult.Ok([new DatedShareholderRows(date,
            [
                new ShareholderSourceRow($"سهامدار يك {instrumentCode}", 1_000, 10m),
                new ShareholderSourceRow("صندوق بازنشستگي", 500, 5m)
            ])]));

        public Task<ShareholderSourceResult> GetLatestAsync(long instrumentCode, CancellationToken cancellationToken) =>
            Task.FromResult(ShareholderSourceResult.Ok(
            [
                new ShareholderSourceRow($"سهامدار يك {instrumentCode}", 1_000, 10m),
                new ShareholderSourceRow("صندوق بازنشستگي", 500, 5m)
            ]));

        public Task<ShareholderDatesResult> GetListDatesAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(ShareholderDatesResult.Ok([new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2)]));
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
