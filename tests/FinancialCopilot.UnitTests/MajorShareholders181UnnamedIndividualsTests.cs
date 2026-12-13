using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using static FinancialCopilot.UnitTests.MajorShareholders181UseCaseTests;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-149 (change 181 «unnamed-individuals»): TSETMC names every natural person «شخص حقیقی» with no holder id; two of them
/// were summed into one, so one leaving the list was shown as the other selling. Real rows of خزر (TSETMC dated lists of
/// 20261205 and 20261213).
/// </summary>
public sealed class MajorShareholders181UnnamedIndividualsTests
{
    private const long Khazar = 32821908911812078;

    private static readonly ShareholderSourceRow Saipa = new("شركت مهندسي ومشاوره سازه گسترسايپا-سهامي خاص -", 3_688_843_407, 40.987m);
    private static readonly ShareholderSourceRow Rana = new("شركت سرمايه گذاري گروه صنعتي رنا-سهامي عام -", 1_068_129_149, 11.868m);
    private static readonly ShareholderSourceRow Fanar = new("شركت فنركاوه ايرانيان -سهامي خاص -", 101_658_766, 1.129m);
    private static readonly ShareholderSourceRow PersonA = Person(835_945_811, 9.288m);
    private static readonly ShareholderSourceRow Mofid = new("SFCمفيد-خودران", 103_864_193, 1.154m);

    // dEven 20261205 (14 Azar) and 20261213.
    private static readonly ShareholderSourceRow[] Azar14 = [Saipa, Person(197_537_674, 2.194m), Rana, PersonA, Fanar];
    private static readonly ShareholderSourceRow[] Azar22 = [Mofid, Fanar, PersonA, Rana, Saipa];

    private static ShareholderSourceRow Person(decimal shares, decimal percent) => new("شخص حقيقي", shares, percent);

    [Fact]
    public void List_KeepsEachIndividualApart_StillMergesNamedDuplicates()
    {
        var list = ShareholderList.From([..Azar14, new ShareholderSourceRow("شركت فنركاوه ايرانيان -سهامي خاص -", 10, 0.1m)]);

        var individuals = list.Holdings.Where(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)).ToArray();
        Assert.Equal([835_945_811m, 197_537_674m], individuals.Select(holding => holding.Shares));
        Assert.Equal(101_658_776m, Assert.Single(list.Holdings, holding => holding.Name.Display.Contains("فنرکاوه")).Shares);
        Assert.True(list.HasSeveralIndividuals);
    }

    [Fact]
    public void LegacyFingerprint_IsTheFingerprintOfTheOldMergedList()
    {
        var list = ShareholderList.From(Azar14);
        var merged = ShareholderList.From([Saipa, Rana, Fanar, Person(1_033_483_485, 11.482m)]);

        Assert.Equal(merged.Fingerprint, list.LegacyFingerprint);
        Assert.NotEqual(list.Fingerprint, list.LegacyFingerprint);
        Assert.False(ShareholderList.From(Azar22).HasSeveralIndividuals);
    }

    [Fact]
    public void Khazar_TheUnchangedPersonIsNotASeller_TheOtherLeft_MofidEntered()
    {
        var before = ShareholderList.From(Azar14).Holdings;
        var after = ShareholderList.From(Azar22).Holdings;

        var set = ShareholdingChangeSet.Build(ShareholdingWindow.Days7, new ShareholdingWindowBase(new DateOnly(2026, 12, 5), false),
            new DateOnly(2026, 12, 13), before, after, 3_330m);

        Assert.DoesNotContain(set.Items, item => item.Kind is HolderChangeKind.Decreased or HolderChangeKind.Increased);
        var left = Assert.Single(set.Items, item => item.Kind == HolderChangeKind.Left);
        Assert.Equal(197_537_674m, left.PreviousShares);
        Assert.Equal("شخص حقیقی", left.Name);
        Assert.Contains(set.Items, item => item.Kind == HolderChangeKind.Entered && item.CurrentShares == 103_864_193m);
        Assert.Equal(0, set.Sold.Holders);
        Assert.Equal(1, set.Left);
    }

    [Fact]
    public void Matcher_EqualCountsFirst_ThenNearest_ExtrasEnterOrLeave()
    {
        // Both kept their count.
        Assert.Equal(new int?[] { 1, 0 }, UnnamedIndividualMatcher.Match([500m, 900m], [900m, 500m]));
        // One traded, the other did not: the unchanged one pairs exactly, the trader with the rest.
        Assert.Equal(new int?[] { 0, 1 }, UnnamedIndividualMatcher.Match([900m, 500m], [900m, 450m]));
        // Exact pairing beats nearest: 500 stays with 500 although 505 is nearer to 498.
        Assert.Equal(new int?[] { 1, 0 }, UnnamedIndividualMatcher.Match([505m, 500m], [500m, 498m]));
        // Three before, two now: 900 exact, 300 nearest to 310, 100 left.
        Assert.Equal(new int?[] { 0, 1 }, UnnamedIndividualMatcher.Match([900m, 310m, 100m], [900m, 300m]));
        // One before, three now: 400 → 410, two entered.
        Assert.Equal(new int?[] { null, 0, null }, UnnamedIndividualMatcher.Match([400m], [1_000m, 410m, 50m]));
        Assert.Empty(UnnamedIndividualMatcher.Match([400m], []));
    }

    [Fact]
    public void Compare_TwoIndividualsOneTraded_ShowsOnlyThatOneWithItsDelta_KeysUniqueAndAsTheRows()
    {
        var before = ShareholderList.From([Saipa, Person(900, 9m), Person(500, 5m)]).Holdings;
        var after = ShareholderList.From([Saipa, Person(900, 9m), Person(450, 4.5m)]).Holdings;

        var changes = ShareholdingComparison.Compare(before, after);

        Assert.Equal(changes.Count, changes.Select(change => change.Key).Distinct().Count());
        var traded = Assert.Single(changes, change => change.Kind != HolderChangeKind.Unchanged);
        Assert.Equal(HolderChangeKind.Decreased, traded.Kind);
        Assert.Equal((500m, 450m), (traded.PreviousShares!.Value, traded.CurrentShares!.Value));
        Assert.Equal(HolderRowKeys.Of(after), changes.Select(change => change.Key));
        Assert.True(ShareholderName.IsUnnamedIndividual(traded.Key));
    }

    [Fact]
    public void StorageRule_SameListStoredMerged_IsUnchanged_AndUpgradedInPlace()
    {
        var list = ShareholderList.From(Azar14);
        var day = new DateOnly(2026, 12, 6);
        var stored = new StoredShareholdingSnapshot(new DateOnly(2026, 12, 5), list.LegacyFingerprint, 4);

        var decision = ShareholdingStorageRule.Decide(list, day, stored, null, datedRead: true);

        Assert.Equal(ShareholderReadOutcome.Unchanged, decision.Outcome);
        Assert.Equal(ShareholdingSnapshotAction.UpgradeInPlace, decision.Action);
        Assert.Equal(stored.ObservedOn, decision.UpgradeDay);
        // A list with one individual never asks for an upgrade.
        var single = ShareholderList.From(Azar22);
        Assert.Equal(ShareholdingSnapshotAction.None,
            ShareholdingStorageRule.Decide(single, day, stored with { Fingerprint = single.Fingerprint }, null).Action);
    }

    [Fact]
    public void RepairRule_UsesOnlyTheListWhoseMergedFormIsStored()
    {
        var day = new DateOnly(2026, 12, 5);
        var older = ShareholderList.From([Saipa, Rana, Fanar, PersonA, Person(207_537_674, 2.305m)]);
        var published = ShareholderList.From(Azar14);
        var lists = new[] { new DatedShareholderList(day, older), new DatedShareholderList(day.AddDays(1), published) };

        var choice = IndividualsRepairRule.Choose(day, null, published.LegacyFingerprint, lists);
        Assert.Equal(IndividualsRepairOutcome.Rewrite, choice.Outcome);
        Assert.Same(published, choice.List);

        Assert.Equal(IndividualsRepairOutcome.Rewrite, IndividualsRepairRule.Choose(day, null, older.LegacyFingerprint, lists).Outcome);
        Assert.Equal(IndividualsRepairOutcome.AlreadySeparate, IndividualsRepairRule.Choose(day, null, published.Fingerprint, lists).Outcome);
        Assert.Equal(IndividualsRepairOutcome.Mismatch, IndividualsRepairRule.Choose(day, null, "other", lists).Outcome);
    }

    [Fact]
    public async Task RunReadingTheSameListStoredMerged_RewritesThatSnapshot_StoresNoNewOne()
    {
        var test = new Setup();
        var merged = ShareholderList.From([Saipa, Rana, Fanar, Person(1_033_483_485, 11.482m)]);
        test.Snapshots.Rows.Add(new StoredRow(Khazar, new DateOnly(2026, 12, 5), merged, test.Clock.Now, null, null));
        test.Source.Lists[Khazar] = Azar14;

        var result = await test.Sync.RunOneAsync(Khazar, "User:admin", default);

        Assert.Equal(ShareholderReadOutcome.Unchanged, result.Read);
        var row = Assert.Single(test.Snapshots.Rows);
        Assert.Equal(new DateOnly(2026, 12, 5), row.ObservedOn);
        Assert.Equal(ShareholderList.From(Azar14).Fingerprint, row.List.Fingerprint);
        Assert.Empty(test.Snapshots.Writes);
    }

    [Fact]
    public async Task Repair_DryRunWritesNothing_RealRunRewritesMatchingSnapshots_LeavesMismatchAlone()
    {
        var test = new Setup();
        var merged = ShareholderList.From([Saipa, Rana, Fanar, Person(1_033_483_485, 11.482m)]);
        var other = ShareholderList.From([Saipa, Person(1, 0.01m)]);
        test.Snapshots.Rows.Add(new StoredRow(Khazar, new DateOnly(2026, 12, 5), merged, test.Clock.Now, null, null));
        test.Snapshots.Rows.Add(new StoredRow(Khazar, new DateOnly(2026, 12, 8), other, test.Clock.Now, null, null));
        test.Dated[new DateOnly(2026, 12, 5)] = Azar14;
        test.Dated[new DateOnly(2026, 12, 8)] = Azar22;

        var dry = await test.RepairAsync(dryRun: true);
        var dryResult = Assert.Single(dry.Run.RepairResults!);
        Assert.Equal((1, 1), (dryResult.Replaced, dryResult.Mismatch));
        Assert.Empty(test.Snapshots.Rewrites);

        var real = await test.RepairAsync(dryRun: false);
        var realResult = Assert.Single(real.Run.RepairResults!);
        Assert.Equal((1, 1, 0), (realResult.Replaced, realResult.Mismatch, realResult.Failed));
        Assert.Equal([(Khazar, new DateOnly(2026, 12, 5))], test.Snapshots.Rewrites);
        Assert.Equal(2, test.Snapshots.Rows[0].List.Holdings.Count(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)));
        Assert.Same(other, test.Snapshots.Rows[1].List);

        // Run again: the snapshot is already separate.
        var again = Assert.Single((await test.RepairAsync(dryRun: true)).Run.RepairResults!);
        Assert.Equal((0, 1), (again.Replaced, again.Unchanged));
    }

    [Fact]
    public void RepairRequest_ForIndividuals_HasNoSessions()
    {
        var (request, error) = ShareholderRepairRequest.ForIndividuals(true, [Khazar]);
        Assert.Null(error);
        Assert.True(request!.Individuals);
        Assert.Empty(request.Sessions);
        Assert.Null(ShareholderRepairRequest.ForIndividuals(true, [1, 2, 3, 4, 5, 6]).Request);
    }

    private sealed class Setup
    {
        public Setup()
        {
            Clock = new MutableClock(DateTimeOffset.Parse("2026-12-13T12:00:00Z"));
            Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var slots));
            var settings = new ShareholderSyncSettings(true, true, slots, [Khazar], TimeSpan.Zero, 20);
            Catalog.Shares.Clear();
            Catalog.Shares.Add(new ShareholderInstrument(Guid.NewGuid(), Khazar, "خزر", "فنرسازی زر", "IRO1KHAZ0001"));
            Runs = new InMemoryRuns(Clock);
            Sync = new MajorShareholdersSyncUseCase(Source, new DatedSource(Dated), Catalog, Snapshots, Runs, settings, Clock);
            Cycle = new ShareholderWorkerCycle(Sync, Source, Runs, settings, Clock);
        }

        public MutableClock Clock { get; }
        public FakeSource Source { get; } = new();
        public FakeCatalog Catalog { get; } = new();
        public InMemorySnapshots Snapshots { get; } = new();
        public InMemoryRuns Runs { get; }
        public MajorShareholdersSyncUseCase Sync { get; }
        public ShareholderWorkerCycle Cycle { get; }

        /// <summary>The list TSETMC published after each session (dated with the next day here).</summary>
        public Dictionary<DateOnly, ShareholderSourceRow[]> Dated { get; } = new();

        public async Task<ShareholderRunResult> RepairAsync(bool dryRun)
        {
            Assert.NotNull(await Runs.QueueRepairAsync("User:admin", ShareholderRepairRequest.ForIndividuals(dryRun, [Khazar]).Request!, default));
            var cycle = await Cycle.RunQueuedAsync("test", default);
            return Assert.IsType<ShareholderRunResult>(cycle.Run);
        }
    }

    private sealed class DatedSource(Dictionary<DateOnly, ShareholderSourceRow[]> dated) : IShareholderDatedListSource
    {
        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(dated.TryGetValue(date, out var rows)
                ? ShareholderDatedListsResult.Ok([new DatedShareholderRows(date, [Saipa]), new DatedShareholderRows(date.AddDays(1), rows)])
                : ShareholderDatedListsResult.Ok([]));
    }
}
