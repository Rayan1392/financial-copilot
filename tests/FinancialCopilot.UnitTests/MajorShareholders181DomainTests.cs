using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 181: holder names that TSETMC spells with Arabic letters and loose spacing match across days; a list is
/// fingerprinted by holders and share counts; a changed list is stored whole for the day of the read (owner, Gate B);
/// the newest dated list says whether new data is out; and the owner's weekly moments are found in Tehran time.
/// </summary>
public sealed class MajorShareholders181DomainTests
{
    [Fact]
    public void ArabicLettersSpacesAndPunctuation_FoldToTheSameKey()
    {
        var provider = ShareholderName.Create("شركت سرمايه گذاري .ا.فارس  -سهامي عام -")!;
        var persian = ShareholderName.Create("شرکت سرمایه‌گذاری ا.فارس - سهامی عام")!;

        Assert.Equal(provider.Key, persian.Key);
        Assert.Equal(provider, persian);
        Assert.Equal("شرکت سرمایه گذاری .ا.فارس -سهامی عام -", provider.Display);
        Assert.Null(ShareholderName.Create(" .- "));
    }

    [Fact]
    public void List_MergesTheSameHolder_DropsInvalidRows_AndTotalsPercent()
    {
        var list = ShareholderList.From(
        [
            new ShareholderSourceRow("بانك ملت", 1_000, 2.5m),
            new ShareholderSourceRow("بانک  ملت", 500, 1.25m),
            new ShareholderSourceRow("صندوق الف", 2_000, 5m),
            new ShareholderSourceRow("", 10, 1m),
            new ShareholderSourceRow("صفر", 0, 1m),
            new ShareholderSourceRow("بی‌درصد", 10, 0m),
            new ShareholderSourceRow("بیش", 10, 100.1m)
        ]);

        Assert.Equal(4, list.DroppedRows);
        Assert.Equal(2, list.Holdings.Count);
        Assert.Equal(("صندوق الف", 2_000m), (list.Holdings[0].Name.Display, list.Holdings[0].Shares));
        Assert.Equal((1_500m, 3.75m), (list.Holdings[1].Shares, list.Holdings[1].Percent));
        Assert.Equal(8.75m, list.TotalPercent);
        Assert.False(list.ExceedsTotal);
    }

    [Fact]
    public void Fingerprint_FollowsHoldersAndShares_NotOrderSpellingOrPercent()
    {
        var a = ShareholderList.From([new("بانك ملت", 1_000, 2.5m), new("صندوق الف", 2_000, 5m)]);
        var b = ShareholderList.From([new("صندوق الف", 2_000, 5.001m), new("بانک ملت", 1_000, 2.5m)]);
        var moreShares = ShareholderList.From([new("بانک ملت", 1_001, 2.5m), new("صندوق الف", 2_000, 5m)]);
        var otherHolder = ShareholderList.From([new("بانک ملی", 1_000, 2.5m), new("صندوق الف", 2_000, 5m)]);

        Assert.Equal(a.Fingerprint, b.Fingerprint);
        Assert.NotEqual(a.Fingerprint, moreShares.Fingerprint);
        Assert.NotEqual(a.Fingerprint, otherHolder.Fingerprint);
        Assert.Equal(64, a.Fingerprint.Length);
    }

    [Fact]
    public void ATotalAbove100Point5_IsNotTrusted()
    {
        var list = ShareholderList.From([new("الف", 10, 60m), new("ب", 10, 40.6m)]);
        Assert.True(list.ExceedsTotal);
        Assert.Equal(new ShareholdingDecision(ShareholderReadOutcome.Refused, ShareholdingSnapshotAction.None),
            ShareholdingStorageRule.Decide(list, Day, null, null));
    }

    private static readonly DateOnly Day = new(2026, 12, 3);
    private static readonly ShareholderList ListA = ShareholderList.From([new("الف", 100, 10m)]);
    private static readonly ShareholderList ListB = ShareholderList.From([new("الف", 120, 12m)]);
    private static readonly ShareholderList Nobody = ShareholderList.From([]);

    public static TheoryData<string, string?, string?, ShareholderReadOutcome, ShareholdingSnapshotAction> StorageCases => new()
    {
        // list, earlier day's list, same day's list → outcome, action
        { "A", null, null, ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.Insert },
        { "A", "A", null, ShareholderReadOutcome.Unchanged, ShareholdingSnapshotAction.None },
        { "B", "A", null, ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.Insert },
        { "B", "A", "B", ShareholderReadOutcome.Unchanged, ShareholdingSnapshotAction.None },
        { "A", null, "B", ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.ReplaceDay },
        { "A", "A", "B", ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.RemoveDay },
        { "-", "A", null, ShareholderReadOutcome.Empty, ShareholdingSnapshotAction.None },
        { "-", null, null, ShareholderReadOutcome.Empty, ShareholdingSnapshotAction.None },
        { "-", "A", "B", ShareholderReadOutcome.Empty, ShareholdingSnapshotAction.None }
    };

    [Theory]
    [MemberData(nameof(StorageCases))]
    public void Storage_OneWholeSnapshotPerChangedDay(
        string list, string? earlier, string? sameDay, ShareholderReadOutcome outcome, ShareholdingSnapshotAction action)
    {
        var decision = ShareholdingStorageRule.Decide(
            Pick(list)!, Day, Stored(Pick(earlier), Day.AddDays(-2)), Stored(Pick(sameDay), Day));
        Assert.Equal(new ShareholdingDecision(outcome, action), decision);
    }

    [Fact]
    public void Storage_RefusesBaselinesOfTheWrongDay()
    {
        Assert.Throws<ArgumentException>(() => ShareholdingStorageRule.Decide(ListA, Day, Stored(ListA, Day), null));
        Assert.Throws<ArgumentException>(() => ShareholdingStorageRule.Decide(ListA, Day, null, Stored(ListA, Day.AddDays(-1))));
    }

    [Fact]
    public void Comparison_NamesEveryChange_AndListsTheHoldersWhoLeftLast()
    {
        var previous = ShareholderList.From([new("ثابت", 100, 5m), new("خریدار", 100, 5m), new("فروشنده", 100, 5m), new("رفته", 100, 5m)]);
        var current = ShareholderList.From([new("ثابت", 100, 5m), new("خريدار", 150, 7.5m), new("فروشنده", 50, 2.5m), new("تازه", 300, 15m)]);

        var changes = ShareholdingComparison.Compare(previous.Holdings, current.Holdings);

        Assert.Equal(
            [("تازه", HolderChangeKind.Entered), ("خریدار", HolderChangeKind.Increased), ("ثابت", HolderChangeKind.Unchanged),
             ("فروشنده", HolderChangeKind.Decreased), ("رفته", HolderChangeKind.Left)],
            changes.Select(change => (change.Name, change.Kind)).ToArray());
        var left = changes.Single(change => change.Kind == HolderChangeKind.Left);
        Assert.Equal((100m, (decimal?)null), (left.PreviousShares!.Value, left.CurrentShares));
    }

    [Fact]
    public void Publication_TheNewestDateIsTheList_TheOtherTheSessionItFollows()
    {
        // Asked for Wednesday 2026-12-02 on 2026-12-03: Wednesday's list and the list after its trades, dated Saturday.
        var publication = ShareholderPublication.From([new(2026, 12, 2), new(2026, 12, 5), new(2026, 12, 5)])!;

        Assert.Equal(new ShareholderPublication(new(2026, 12, 5), new(2026, 12, 2)), publication);
        Assert.True(publication.IsNewerThan(null));
        Assert.True(publication.IsNewerThan(new DateOnly(2026, 12, 2)));
        Assert.False(publication.IsNewerThan(new DateOnly(2026, 12, 5)));
        Assert.Null(ShareholderPublication.From([]));
        Assert.Equal(new ShareholderPublication(new(2026, 12, 5), null), ShareholderPublication.From([new(2026, 12, 5)]));
    }

    [Theory]
    [InlineData("2026-12-02T18:30:30Z", "2026-12-02T18:30:00Z")]   // Wednesday 22:00:30 Tehran → Wednesday 22:00
    [InlineData("2026-12-02T20:30:10Z", "2026-12-02T20:30:00Z")]   // Thursday 00:00:10 → Thursday 00:00
    [InlineData("2026-12-03T04:31:00Z", "2026-12-03T04:30:00Z")]   // Thursday 08:01 → Thursday 08:00
    [InlineData("2026-12-01T19:30:00Z", "2026-12-01T15:30:00Z")]   // Tuesday 23:00, four hours late → Tuesday 19:00
    [InlineData("2026-12-01T15:29:00Z", null)]                     // Tuesday 18:59; Monday 19:00 is outside the window
    [InlineData("2026-12-02T01:00:00Z", null)]                     // Wednesday 04:30, nine and a half hours after Tuesday 19:00
    public void DueSlot_IsTheLatestMomentInsideTheWindow(string now, string? expected)
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        Assert.Equal(expected is null ? null : DateTimeOffset.Parse(expected),
            schedule.DueSlot(DateTimeOffset.Parse(now), TimeSpan.FromHours(6)));
    }

    [Theory]
    [InlineData("2026-12-02T16:30:00Z", "2026-12-02T18:30:00Z")]   // Wednesday 20:00 → Wednesday 22:00
    [InlineData("2026-12-04T16:30:00Z", "2026-12-05T15:30:00Z")]   // Friday 20:00 exactly → Saturday 19:00
    [InlineData("2026-12-03T04:29:00Z", "2026-12-03T04:30:00Z")]   // Thursday 07:59 → Thursday 08:00
    public void NextSlot_IsTheFirstMomentAfterNow(string now, string expected)
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        Assert.Equal(DateTimeOffset.Parse(expected), schedule.NextSlot(DateTimeOffset.Parse(now)));
    }

    [Theory]
    [InlineData("Wednesday 22:00", true)]
    [InlineData("wednesday 22:00", false)]
    [InlineData("Wednesday 2200", false)]
    [InlineData("3 22:00", false)]
    [InlineData("Wednesday", false)]
    [InlineData("", false)]
    public void Slots_AreEnglishDayAndHHmm(string slot, bool valid) =>
        Assert.Equal(valid, ShareholderAttemptSchedule.TryParse([slot], out _));

    [Theory]
    [InlineData("IRO1FOLD0009", true)]
    [InlineData("IRO3FLBZ0001", true)]
    [InlineData("IRO5GLPA0001", true)]
    [InlineData("IRO7NARP0001", true)]
    [InlineData("IRO9AHRM0G51", false)]
    [InlineData("IROFAHRM1G51", false)]
    [InlineData("IRO4ZOBI1921", false)]
    [InlineData("IRT1TRMF0001", false)]
    [InlineData("IRR1KNRZ0101", false)]
    [InlineData("IRO1FOLD", false)]
    [InlineData(null, false)]
    public void OrdinaryShares_AreIro1Iro3Iro5AndIro7(string? isin, bool share) =>
        Assert.Equal(share, OrdinaryShareIsin.Matches(isin));

    private static ShareholderList? Pick(string? name) => name switch
    {
        "A" => ListA,
        "B" => ListB,
        "-" => Nobody,
        _ => null
    };

    private static StoredShareholdingSnapshot? Stored(ShareholderList? list, DateOnly day) =>
        list is null ? null : new StoredShareholdingSnapshot(day, list.Fingerprint, list.Holdings.Count);
}
