using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 182: the major shareholders of one share in chat. The change sets and the capital change guard, the fixed
/// routing rules with every wording of the approved list and every row of the collision table, the card and its text,
/// the answers without a card, billing, and the gate route. The model is always a fake.
/// </summary>
public sealed class MajorShareholders182Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    private static readonly DateOnly Dec2 = new(2026, 12, 2);
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private static readonly DateOnly Nov24 = new(2026, 11, 24);
    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private const long FooladCode = 46348559193224090;

    // ---- Requirement 11: the base of a window ----

    [Fact]
    public void TheLatestChange_ComparesWithTheSnapshotBefore_AndAPeriodWithTheListInForceAtItsStart()
    {
        DateOnly[] days = [Dec1, Sep1, Dec2, Nov24];

        Assert.Equal(new ShareholdingWindowBase(Dec1, false), ShareholdingWindowBases.Choose(days, ShareholdingWindow.Latest));
        // Seven days before 2 December is 25 November: the list of 24 November was in force.
        Assert.Equal(new ShareholdingWindowBase(Nov24, false), ShareholdingWindowBases.Choose(days, ShareholdingWindow.Days7));
        Assert.Equal(new ShareholdingWindowBase(Sep1, false), ShareholdingWindowBases.Choose(days, ShareholdingWindow.Days30));
        Assert.Equal(new ShareholdingWindowBase(Sep1, false), ShareholdingWindowBases.Choose(days, ShareholdingWindow.Days90));
    }

    [Fact]
    public void AShareTrackedForLessThanThePeriod_ComparesWithItsFirstList_AndOneListHasNoChangeSet()
    {
        Assert.Equal(new ShareholdingWindowBase(Nov24, true), ShareholdingWindowBases.Choose([Dec2, Dec1, Nov24], ShareholdingWindow.Days30));
        Assert.Equal(new ShareholdingWindowBase(Dec1, true), ShareholdingWindowBases.Choose([Dec2, Dec1], ShareholdingWindow.Days7));
        Assert.Null(ShareholdingWindowBases.Choose([Dec2], ShareholdingWindow.Latest));
        Assert.Null(ShareholdingWindowBases.Choose([Dec2, Dec2], ShareholdingWindow.Days90));
        Assert.Equal(["latest", "d7", "d30", "d90"], ShareholdingWindows.All.Select(ShareholdingWindows.Code));
        Assert.Equal(ShareholdingWindow.Days30, ShareholdingWindows.Parse("d30"));
        Assert.Null(ShareholdingWindows.Parse("d5"));
    }

    // ---- Requirement 12: the capital change guard ----

    [Fact]
    public void Trades_AreNotACapitalChange_ADoubledShareCountIs()
    {
        var before = List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m));
        var traded = List(("الف", 1_000, 10m), ("ب", 560, 5.6m), ("ج", 250, 2.5m));
        var doubled = List(("الف", 2_000, 10m), ("ب", 1_100, 5.5m), ("ج", 500, 2.5m));

        Assert.False(CapitalChangeGuard.HasChanged(before, traded));
        Assert.True(CapitalChangeGuard.HasChanged(before, doubled));
        Assert.Equal(10_000m, CapitalChangeGuard.ImpliedShareCount(before));
        Assert.False(CapitalChangeGuard.HasChanged([], traded));
    }

    [Fact]
    public void TheRoundingOfAHolderNearOnePercent_DoesNotLookLikeACapitalChange()
    {
        // The small holder's percent is published as 1.004 one day and 1.005 the next for the same shares: 0.1% apart alone.
        var before = List(("بزرگ", 400_000, 40m), ("میانه", 100_000, 10m), ("کوچک", 10_040, 1.004m));
        var after = List(("بزرگ", 400_000, 40m), ("میانه", 100_000, 10m), ("کوچک", 10_040, 1.005m));

        Assert.False(CapitalChangeGuard.HasChanged(before, after));
    }

    [Fact]
    public void AShortList_NeedsALargerDifference()
    {
        var before = List(("الف", 1_000, 10m), ("ب", 500, 5m));
        // 0.7% more shares for the same percent.
        var after = List(("الف", 1_007, 10m), ("ب", 503.5m, 5m));

        Assert.False(CapitalChangeGuard.HasChanged(before, after));
        Assert.True(CapitalChangeGuard.HasChanged([.. before, Holding("ج", 300, 3m)], [.. after, Holding("ج", 302.1m, 3m)]));
    }

    // ---- Requirements 11 and 13: the change set ----

    [Fact]
    public void AChangeSet_NamesBuyersSellersEntriesAndExits_LargestFirst_WithValues()
    {
        var before = List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m), ("د", 110, 1.1m));
        var after = List(("الف", 1_000, 10m), ("ب", 560, 5.6m), ("ج", 250, 2.5m), ("ه", 120, 1.2m));

        var set = ShareholdingChangeSet.Build(ShareholdingWindow.Latest, new ShareholdingWindowBase(Dec1, false), Dec2, before, after, 5_000m);

        Assert.False(set.CapitalChanged);
        Assert.Equal((Dec1, Dec2, false), (set.BaseDay, set.CurrentDay, set.Partial));
        // Buyers and entries first (the entry by the holding that crossed 1%), then sellers and exits.
        Assert.Equal(
            [("ه", HolderChangeKind.Entered), ("ب", HolderChangeKind.Increased), ("د", HolderChangeKind.Left), ("ج", HolderChangeKind.Decreased)],
            set.Items.Select(item => (item.Name, item.Kind)));
        var bought = set.Items[1];
        Assert.Equal((60m, 0.6m, 30_000m), (bought.SharesDelta, bought.PercentDelta, bought.ValueToman));   // 60 × 5,000 rial ÷ 10
        var sold = set.Items[3];
        Assert.Equal((-50m, -0.5m, 25_000m), (sold.SharesDelta, sold.PercentDelta, sold.ValueToman));
        // A holder that crossed 1% has no known change: its holding below 1% is not published.
        Assert.Null(set.Items[0].SharesDelta);
        Assert.Null(set.Items[0].PercentDelta);
        Assert.Null(set.Items[0].ValueToman);
        Assert.Null(set.Items[0].PreviousShares);
        Assert.Equal(120m, set.Items[0].CurrentShares);
        Assert.Equal(110m, set.Items[2].PreviousShares);
        Assert.Null(set.Items[2].CurrentShares);
        Assert.Equal(new ShareholdingChangeTotal(1, 60m, 30_000m), set.Bought);
        Assert.Equal(new ShareholdingChangeTotal(1, 50m, 25_000m), set.Sold);
        Assert.Equal((1, 1), (set.Entered, set.Left));
    }

    [Fact]
    public void WithoutAPrice_AChangeSetHasNoValue_AndAnUnchangedListHasNoItem()
    {
        var before = List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m));
        var after = List(("الف", 1_000, 10m), ("ب", 560, 5.6m), ("ج", 300, 3m));

        var set = ShareholdingChangeSet.Build(ShareholdingWindow.Days30, new ShareholdingWindowBase(Nov24, true), Dec2, before, after, null);
        var same = ShareholdingChangeSet.Build(ShareholdingWindow.Latest, new ShareholdingWindowBase(Dec1, false), Dec2, before, before, 5_000m);

        Assert.True(set.Partial);
        Assert.Null(Assert.Single(set.Items).ValueToman);
        Assert.Equal(new ShareholdingChangeTotal(1, 60m, null), set.Bought);
        Assert.Equal(new ShareholdingChangeTotal(0, 0m, null), set.Sold);
        Assert.Empty(same.Items);
    }

    [Fact]
    public void ACapitalChange_IsReadInPercentagePointsOnly()
    {
        var before = List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m), ("د", 110, 1.1m));
        // The company's shares doubled; ب's share of the company rose, ج's fell, الف's stayed, د fell below 1%.
        var after = List(("الف", 2_000, 10m), ("ب", 1_100, 5.5m), ("ج", 500, 2.5m));

        var set = ShareholdingChangeSet.Build(ShareholdingWindow.Latest, new ShareholdingWindowBase(Dec1, false), Dec2, before, after, 5_000m);

        Assert.True(set.CapitalChanged);
        Assert.Equal(
            [("ب", HolderChangeKind.Increased), ("د", HolderChangeKind.Left), ("ج", HolderChangeKind.Decreased)],
            set.Items.Select(item => (item.Name, item.Kind)));
        Assert.All(set.Items, item =>
        {
            Assert.Null(item.SharesDelta);
            Assert.Null(item.ValueToman);
        });
        Assert.Equal((0.5m, -0.5m), (set.Items[0].PercentDelta, set.Items[2].PercentDelta));
        Assert.Equal(new ShareholdingChangeTotal(1, null, null), set.Bought);
        Assert.Equal(new ShareholdingChangeTotal(1, null, null), set.Sold);
    }

    // ---- Requirements 1, 2 and 6: the fixed rules (AC-01) ----

    [Theory]
    [InlineData("سهامداران فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمدهٔ فولاد کیست؟", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران درصدی فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران بالای یک درصد فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران بالای ۱٪ فولاد را لیست کن", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران بالای 1% فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران بالای ١ درصد فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران بیشتر از یک درصد فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران یک‌درصدی فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("درصدی‌های فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("مالکان فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("ترکیب سهامداران فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("ترکیب سهامداری فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("ساختار مالکیت فولاد چیه", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهام‌داران عمده فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد رو نشونم بده", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد را نشان بده", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران فولاد را فهرست کن", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("لیست سهامداران فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران فولاد رو بده", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد را بنویس", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران فولاد رو می‌خوام", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("بهم بگو سهامداران عمده فولاد کیا هستن", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران فولاد کدام‌ها هستند", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامدارای فولاد کدوما هستن", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامدار عمده فولاد کیه", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("فولاد چند سهامدار عمده دارد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده شركت فولاد كيست", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد مبارکه اصفهان", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد مبارکه اصفهان")]
    [InlineData("shareholders of فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("Major shareholders فولاد", MajorShareholdersView.List, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("تغییرات سهامداران عمده فولاد", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("خرید و فروش سهامداران عمده فولاد", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامداران عمده فولاد خریدند یا فروختند؟", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("کدام سهامدار عمده فولاد فروخته", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("سهامدار جدید فولاد", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("ورود و خروج سهامداران درصدی فولاد", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("جابه‌جایی سهامداران عمده فولاد", MajorShareholdersView.Changes, ShareholdingWindow.Latest, "فولاد")]
    [InlineData("تغییر سهامداران فولاد در ۳۰ روز اخیر", MajorShareholdersView.Changes, ShareholdingWindow.Days30, "فولاد")]
    [InlineData("سهامداران عمده فولاد در یک هفته اخیر", MajorShareholdersView.Changes, ShareholdingWindow.Days7, "فولاد")]
    [InlineData("تغییرات سهامداران فولاد در سه ماه گذشته", MajorShareholdersView.Changes, ShareholdingWindow.Days90, "فولاد")]
    [InlineData("سهامداران عمده فولاد در ۹۰ روز گذشته چه تغییری کردند", MajorShareholdersView.Changes, ShareholdingWindow.Days90, "فولاد")]
    public void ShareholderQuestions_AboutOneShare_Match(string message, MajorShareholdersView view, ShareholdingWindow window, string company)
    {
        var match = MajorShareholdersIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(new MajorShareholdersRequest(view, window), match.Request);
        Assert.Equal(company, match.CompanyText);
    }

    [Theory]
    [InlineData("سهامداران عمده", MajorShareholdersView.List)]
    [InlineData("سهامدارانش؟", MajorShareholdersView.List)]
    [InlineData("تغییرات سهامداران عمده", MajorShareholdersView.Changes)]
    public void AQuestionWithoutAShare_MatchesWithNoShareWords(string message, MajorShareholdersView view)
    {
        var match = MajorShareholdersIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Null(match.CompanyText);
        Assert.Equal(view, match.Request.View);
    }

    // ---- Requirement 7: the collision table (AC-02) ----

    [Theory]
    [InlineData("کدام صندوق‌ها سهامدار فولاد هستند؟")]        // fund word: Feature 180
    [InlineData("سهامداران صندوق اهرم")]
    [InlineData("پرتفوی صندوق اهرم")]                          // no shareholder word
    [InlineData("اهرم")]
    [InlineData("فروش فولاد")]
    [InlineData("روند فروش فولاد")]
    [InlineData("اختیار خرید فولاد")]
    [InlineData("حقیقی حقوقی فولاد")]
    [InlineData("فولاد")]
    [InlineData("سهم فولاد")]
    [InlineData("حقوق مالکانه فولاد")]
    [InlineData("حقوق صاحبان سهام فولاد")]
    [InlineData("سود سهامداران فولاد")]                        // unknown word
    [InlineData("مجمع سهامداران فولاد")]
    [InlineData("سهامداران عمده فولاد را بخرم؟")]
    [InlineData("سهامداران فولاد و فملی")]                     // two shares
    [InlineData("سهامداران فولاد یا فملی")]
    [InlineData("شستا سهامدار عمده کدام شرکت‌هاست؟")]          // the reverse question
    [InlineData("سهامداران فولاد ۱۴۰۵")]                       // a number that is neither 1% nor a period
    [InlineData("سهامداران بالای ۵ درصد فولاد")]
    [InlineData("سهامداران فولاد در ۶ ماه اخیر")]
    [InlineData("تغییر سهامداران فولاد در ۷ روز و ۳۰ روز اخیر")]  // two periods
    [InlineData("سهامداران عمده شرکت سرمایه گذاری توسعه معادن و فلزات ایران")]
    [InlineData("")]
    [InlineData("   ")]
    public void OtherQuestions_DoNotMatch(string message) => Assert.Null(MajorShareholdersIntentRules.TryMatch(message));

    [Fact]
    public void ALongMessage_IsLeftToTheModel() =>
        Assert.Null(MajorShareholdersIntentRules.TryMatch("سهامداران عمده فولاد " + string.Concat(Enumerable.Repeat("را نشان بده ", 10))));

    [Fact]
    public void AModelRoute_TakesTheOperation_ThenTheWords_ThenThePeriod()
    {
        Assert.Equal(new MajorShareholdersRequest(MajorShareholdersView.Changes),
            MajorShareholdersIntentRules.RequestFrom("کی داره فولاد می‌فروشه؟", Interpretation("کی داره فولاد می‌فروشه؟", ["sellers"], null)));
        Assert.Equal(new MajorShareholdersRequest(MajorShareholdersView.List),
            MajorShareholdersIntentRules.RequestFrom("فولاد دست کیه؟", Interpretation("فولاد دست کیه؟", ["list"], null)));
        // No operation: the words decide.
        Assert.Equal(MajorShareholdersView.Changes,
            MajorShareholdersIntentRules.RequestFrom("کی فولاد خریده", Interpretation("کی فولاد خریده", ["everything"], null)).View);
        Assert.Equal(MajorShareholdersView.List,
            MajorShareholdersIntentRules.RequestFrom("فولاد دست کیه؟", Interpretation("فولاد دست کیه؟", [], null)).View);
        // A period opens the changes, from the words first, then from the model.
        Assert.Equal(new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days7),
            MajorShareholdersIntentRules.RequestFrom("فولاد در یک هفته اخیر دست کی بوده", Interpretation("x", ["list"], new PeriodSelection("recent_months", QueryValueProvenance.ModelProposed, 3))));
        Assert.Equal(new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days90),
            MajorShareholdersIntentRules.RequestFrom("فولاد دست کیه", Interpretation("x", [], new PeriodSelection("recent_months", QueryValueProvenance.ModelProposed, 3))));
        Assert.Equal(ShareholdingWindow.Latest,
            MajorShareholdersIntentRules.RequestFrom("فولاد دست کیه", Interpretation("x", [], new PeriodSelection("recent_months", QueryValueProvenance.ModelProposed, 6))).Window);
    }

    [Fact]
    public void TheSlot_RoundTrips_AndAnUnreadableOneIsNoRequest()
    {
        var request = new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days30);

        Assert.Equal("view=changes;window=d30", request.SlotValue);
        Assert.Equal(request, MajorShareholdersRequest.ParseSlot(request.SlotValue));
        Assert.Equal(new MajorShareholdersRequest(MajorShareholdersView.List), MajorShareholdersRequest.ParseSlot("view=list;window=d5"));
        Assert.Null(MajorShareholdersRequest.ParseSlot("view=everything"));
        Assert.Null(MajorShareholdersRequest.ParseSlot("measure=holders"));
        Assert.Null(MajorShareholdersRequest.ParseSlot(null));
        Assert.Equal(MajorShareholdersView.Changes, MajorShareholdersOperations.ViewFrom(["Exits"]));
        Assert.Null(MajorShareholdersOperations.ViewFrom(["holders"]));
    }

    // ---- Requirement 3: the matcher (AC-03) ----

    [Fact]
    public async Task TheMatcher_NeedsTheSwitch_AnExactShare_AndNoFundName()
    {
        var foolad = new CanonicalQueryEntity(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "company", "test");

        Assert.NotNull(await Matcher(new Resolver(foolad)).MatchAsync(Request("سهامداران عمده فولاد"), default));
        Assert.Null(await Matcher(new Resolver(foolad), enabled: false).MatchAsync(Request("سهامداران عمده فولاد"), default));
        // A fund's name is about fund units.
        Assert.Null(await Matcher(new Resolver(foolad)).MatchAsync(Request("سهامداران اهرم"), default));
        // BUG-100: a word one edit from a symbol is a mistyped share: the gate corrects it or asks "did you mean".
        Assert.NotNull(await Matcher(new Resolver(foolad, EntityResolutionMatchKinds.FuzzyCandidate)).MatchAsync(Request("سهامداران فولد"), default));
        Assert.Null(await Matcher(new Resolver(null)).MatchAsync(Request("سهامداران عمده فولاد"), default));
        Assert.Null(await new MajorShareholdersMatcher(Availability(true), new Resolver(foolad), new Aliases(fails: true))
            .MatchAsync(Request("سهامداران عمده فولاد"), default));
        // Without a share the resolver is not asked.
        Assert.NotNull(await Matcher(new Resolver(null)).MatchAsync(Request("سهامداران عمده"), default));
        Assert.Equal(ChatCapabilityAvailability.MajorShareholdersUnavailableReasonCode,
            Availability(false).EvaluateForV2(CapabilityExecutionRoutes.MajorShareholders, MajorShareholdersCapability.Code).ReasonCode);
        Assert.Equal(ChatCapabilityAvailability.MajorShareholdersUnavailableMessageFa,
            ChatCapabilityAvailability.MessageForReasonCode(ChatCapabilityAvailability.MajorShareholdersUnavailableReasonCode, persian: true));
    }

    [Theory]
    [InlineData("سهامداران عمده فولاد")]
    [InlineData("سهامداران اهرم")]
    [InlineData("تغییرات سهامداران عمده فولاد")]
    public async Task TheFundAnswers_DoNotTakeShareholderQuestions(string message)
    {
        Assert.Null(await new FundPortfolioMatcher(Availability(true), new Aliases()).MatchAsync(Request(message), default));
        Assert.Null(FundHoldersIntentRules.TryMatch(message));
    }

    // ---- Requirement 5: registry and prompt ----

    [Fact]
    public void TheCapability_IsRegisteredForTheModel_WithItsOperationsInThePrompt()
    {
        var definition = Registry.Find(MajorShareholdersCapability.Code);

        Assert.NotNull(definition);
        Assert.False(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.MajorShareholders, definition.ExecutionRoute);
        Assert.Equal(["canonical_company_identity", "tsetmc_major_shareholder_snapshots"], definition.DataRequirements);
        Assert.Contains(CapabilityExecutionRoutes.MajorShareholders, CapabilityExecutionRoutes.All);
        Assert.Contains(definition.Examples, example => example.Text == "فولاد دست کیه؟");
        var line = CapabilityPromptSection.Build(Registry).Split('\n').Single(item => item.StartsWith("- major_shareholders:", StringComparison.Ordinal));
        Assert.EndsWith(" | operations: list, changes, buyers, sellers, entries, exits", line);
        Assert.True(CapabilityPromptSection.EstimateTokens(CapabilityPromptSection.Build(Registry)) <= CapabilityPromptSection.TokenBudget);
        // The fund answer keeps its own wording.
        Assert.Contains(Registry.Find(FundHoldersCapability.Code)!.Aliases, alias => alias.Value == "صندوق‌های دارنده یا خریدار و فروشندهٔ یک سهم");
    }

    // ---- Requirements 9, 10, 13, 15: the card (AC-05, AC-07) ----

    [Fact]
    public async Task TheCard_HoldsTheLatestList_TheChangeSetsThatExist_AndValues()
    {
        var reader = new Reader(Snapshots());
        var prices = new Prices(new DailyPricePoint(Dec2, 5_000m, 4_900m));
        var useCase = new GetMajorShareholdersCardUseCase(reader, prices);
        var companyId = Guid.NewGuid();

        var result = await useCase.ExecuteAsync(companyId, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days30), default);

        Assert.Equal(MajorShareholdersFailure.None, result.Failure);
        var card = result.Card!;
        Assert.Equal((2, "فولاد", "فولاد مبارکه اصفهان", "changes", "d30"), (card.SchemaVersion, card.Symbol, card.CompanyName, card.View, card.Window));
        // The newest list was stored by a daily run that recorded the session it follows.
        Assert.Equal(new MajorShareholdersDay(Dec2, "1405/09/11", true), card.AsOf);
        // The oldest list came from the backfill: its day is the session it follows.
        Assert.Equal(new MajorShareholdersDay(Sep1, "1405/06/10", true), card.TrackedSince);
        Assert.Equal(new MajorShareholdersTotals(4, 19.3m, 80.7m), card.Totals);
        Assert.Equal([(1, "الف", 1_000m, 10m), (2, "ب", 560m, 5.6m), (3, "ج", 250m, 2.5m), (4, "ه", 120m, 1.2m)],
            card.Holders.Select(holder => (holder.Rank, holder.Name, holder.Shares, holder.Percent)));
        Assert.Equal(["latest", "d7", "d30", "d90"], card.ChangeSets.Select(set => set.Window));

        var latest = card.ChangeSets[0];
        // The list of 1 December was read by hand (no session recorded): the day it was read.
        Assert.Equal(new MajorShareholdersDay(Dec1, "1405/09/10", false), latest.Base);
        Assert.Equal((false, false, (DateOnly?)Dec2), (latest.Partial, latest.CapitalChanged, latest.PriceDate));
        Assert.Equal([("ب", "increased"), ("ج", "decreased")], latest.Items.Select(item => (item.Name, item.Kind)));
        Assert.Equal(new MajorShareholdersChangeTotal(1, 10m, 5_000m), latest.Bought);
        Assert.Equal(Nov24, card.ChangeSets[1].Base.Date);
        // 30 and 90 days back both reach the list of 1 September.
        var month = card.ChangeSets[2];
        Assert.Equal((Sep1, false), (month.Base.Date, month.Partial));
        Assert.Equal([("ه", "entered"), ("ب", "increased"), ("د", "left"), ("ج", "decreased")], month.Items.Select(item => (item.Name, item.Kind)));
        Assert.Equal((1, 1), (month.Entered, month.Left));

        Assert.Equal(companyId, reader.LastCompanyId);
        Assert.Equal([Dec2, Dec1, Nov24, Sep1], reader.LoadedDays.OrderDescending());
        Assert.Equal((FooladCode, Dec2, 1), prices.Asked);
    }

    [Fact]
    public async Task AnAbsentWindow_FallsBackToTheLatestChange_AndOneListHasNoChangeSet()
    {
        var two = Snapshots().Take(2).ToArray();
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(two), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days90), default)).Card!;
        var one = (await new GetMajorShareholdersCardUseCase(new Reader(two.Take(1).ToArray()), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days90), default)).Card!;

        // Tracked for one day: every period compares with the first list.
        Assert.Equal(["latest", "d7", "d30", "d90"], card.ChangeSets.Select(set => set.Window));
        Assert.Equal([false, true, true, true], card.ChangeSets.Select(set => set.Partial));
        Assert.Equal("d90", card.Window);
        Assert.All(card.ChangeSets, set => Assert.Null(set.PriceDate));
        Assert.Null(card.ChangeSets[0].Items[0].ValueToman);

        Assert.Empty(one.ChangeSets);
        Assert.Equal("latest", one.Window);
        Assert.Equal(one.AsOf, one.TrackedSince);
        Assert.True(one.HasRows());
    }

    [Fact]
    public async Task AnOldPrice_IsNotUsed()
    {
        var stale = new Prices(new DailyPricePoint(Dec2.AddDays(-MajorShareholdersCardBuilder.MaximumPriceAgeDays - 1), 5_000m, null));
        var recent = new Prices(new DailyPricePoint(Dec2.AddDays(-MajorShareholdersCardBuilder.MaximumPriceAgeDays), 5_000m, null));

        var without = (await new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), stale)
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.List), default)).Card!;
        var with = (await new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), recent)
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.List), default)).Card!;

        Assert.Null(without.ChangeSets[0].Bought.ValueToman);
        Assert.Equal(5_000m, with.ChangeSets[0].Bought.ValueToman);
        Assert.Equal("list", with.View);
    }

    [Fact]
    public async Task ACapitalChange_GivesNoValue_AndNoPriceDate()
    {
        MajorShareholdersSnapshot[] snapshots =
        [
            new(Dec2, Dec2, null, List(("الف", 2_000, 10m), ("ب", 1_100, 5.5m), ("ج", 500, 2.5m))),
            new(Dec1, Dec1, null, List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m)))
        ];

        var card = (await new GetMajorShareholdersCardUseCase(new Reader(snapshots), new Prices(new DailyPricePoint(Dec2, 5_000m, null)))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes), default)).Card!;

        var set = card.ChangeSets[0];
        Assert.True(set.CapitalChanged);
        Assert.Null(set.PriceDate);
        Assert.Equal(new MajorShareholdersChangeTotal(1, null, null), set.Bought);
        Assert.Contains(MajorShareholdersTextComposer.CapitalChangedText, MajorShareholdersTextComposer.Compose(card));
        Assert.Contains("• افزایش سهم: ب — ۰٫۵ واحد درصد (۵٪ ← ۵٫۵٪)", MajorShareholdersTextComposer.Compose(card));
    }

    // ---- Change 181 «latest-session-date» (BUG-102): the card of a list the latest session left unchanged (AC-06–AC-08) ----

    /// <summary>
    /// «اخابر»-like: the list of 16 November (a daily run after that session) was read unchanged through 3 December; the
    /// list before it is of 1 November, and of 1 September.
    /// </summary>
    /// <summary>A card as the use case builds it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static async Task<MajorShareholdersCard> SampleCard(MajorShareholdersView view = MajorShareholdersView.List) =>
        (await new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), new Prices(new DailyPricePoint(Dec2, 5_000m, 4_900m)))
            .ExecuteAsync(Guid.NewGuid(), "فولاد", new MajorShareholdersRequest(view, ShareholdingWindow.Days30), default)).Card!;

    // ---- BUG-149 (owner, 2026-12-14): several «شخص حقیقی» in one card are numbered ----

    /// <summary>
    /// خزر: on 6 December two individuals held the share; by 13 December the smaller one fell below 1% and SFC entered.
    /// The card names the one that stays «شخص حقیقی ۱» everywhere and the one that left «شخص حقیقی ۲».
    /// </summary>
    [Fact]
    public async Task SeveralIndividuals_AreNumbered_TheSameInTheHolderListAndEveryWindow()
    {
        var dec13 = new DateOnly(2026, 12, 13);
        var dec6 = new DateOnly(2026, 12, 6);
        MajorShareholdersSnapshot[] snapshots =
        [
            new(dec13, dec13, null, List(("شرکت الف", 3_000_000_000, 33.3m), ("شخص حقیقی", 835_945_811, 9.29m), ("سبدگردان", 100_000_000, 1.11m))),
            new(dec6, dec6, null, List(("شرکت الف", 3_000_000_000, 33.3m), ("شخص حقیقی", 835_945_811, 9.29m), ("شخص حقیقی", 157_537_674, 1.75m)))
        ];
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(snapshots), new Prices(null))
            .ExecuteAsync(null, "خزر", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days7), default)).Card!;

        Assert.Equal(["شرکت الف", "شخص حقیقی ۱", "سبدگردان"], card.Holders.Select(holder => holder.Name));
        var week = card.ChangeSets.Single(set => set.Window == "d7");
        var left = Assert.Single(week.Items, item => item.Kind == "left");
        Assert.Equal(("شخص حقیقی ۲", 157_537_674m), (left.Name, left.PreviousShares));
        Assert.DoesNotContain(week.Items, item => item.Name == "شخص حقیقی ۱");
    }

    [Fact]
    public async Task OneIndividual_KeepsThePlainName()
    {
        MajorShareholdersSnapshot[] snapshots =
        [
            new(Dec2, Dec2, null, List(("الف", 1_000, 10m), ("شخص حقیقی", 560, 5.6m))),
            new(Nov24, Nov24, null, List(("الف", 1_000, 10m), ("شخص حقیقی", 500, 5m)))
        ];
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(snapshots), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days30), default)).Card!;

        Assert.Equal(["الف", "شخص حقیقی"], card.Holders.Select(holder => holder.Name));
        Assert.All(card.ChangeSets.SelectMany(set => set.Items), item => Assert.DoesNotContain("۱", item.Name));
    }

    private static MajorShareholdersSnapshot[] UnchangedSnapshots() =>
    [
        new(new(2026, 11, 16), new(2026, 11, 16), null, List(("الف", 1_000, 10m), ("ب", 560, 5.6m)), new DateOnly(2026, 12, 3)),
        new(new(2026, 11, 1), new(2026, 11, 1), null, List(("الف", 1_000, 10m), ("ب", 500, 5m)), new DateOnly(2026, 11, 15)),
        new(Sep1, null, new DateOnly(2026, 9, 2), List(("الف", 900, 9m), ("ب", 500, 5m)))
    ];

    [Fact]
    public async Task AnUnchangedLatestSession_DatesTheCardByIt_AndItsLatestSetIsEmpty()
    {
        var prices = new Prices(new DailyPricePoint(new(2026, 12, 3), 5_000m, null));
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(UnchangedSnapshots()), prices)
            .ExecuteAsync(null, "اخابر", new MajorShareholdersRequest(MajorShareholdersView.Changes), default)).Card!;

        Assert.Equal(2, card.SchemaVersion);
        Assert.Equal(new MajorShareholdersDay(new(2026, 12, 3), "1405/09/12", true), card.AsOf);
        Assert.Equal(new MajorShareholdersDay(new(2026, 11, 16), "1405/08/25", true), card.LastChange);
        Assert.Equal("latest", card.Window);
        var latest = card.ChangeSets[0];
        Assert.Equal(("latest", card.AsOf, card.AsOf, false), (latest.Window, latest.Base, latest.Current, latest.Partial));
        Assert.Empty(latest.Items);
        Assert.Null(latest.PriceDate);
        // Seven days before 3 December the list of 16 November was in force: no change; 30 days back, 1 November's.
        Assert.Equal(["latest", "d7", "d30", "d90"], card.ChangeSets.Select(set => set.Window));
        Assert.Empty(card.ChangeSets[1].Items);
        Assert.Equal(new DateOnly(2026, 11, 16), card.ChangeSets[1].Base.Date);
        Assert.Equal((new DateOnly(2026, 11, 1), 1), (card.ChangeSets[2].Base.Date, card.ChangeSets[2].Items.Count));
        Assert.Equal((Sep1, 2), (card.ChangeSets[3].Base.Date, card.ChangeSets[3].Items.Count));
        // Requirement 9: the price of the as-of day.
        Assert.Equal((FooladCode, new DateOnly(2026, 12, 3), 1), prices.Asked);
        Assert.Equal(new DateOnly(2026, 12, 3), card.ChangeSets[2].PriceDate);
    }

    [Fact]
    public async Task AChangedLatestSession_KeepsTheLastChange_DatedByThatSession()
    {
        var snapshots = Snapshots();
        snapshots[0] = snapshots[0] with { ConfirmedThrough = Dec2 };
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(snapshots), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes), default)).Card!;

        Assert.Null(card.LastChange);
        Assert.Equal(new MajorShareholdersDay(Dec2, "1405/09/11", true), card.AsOf);
        Assert.Equal(Dec1, card.ChangeSets[0].Base.Date);
        Assert.Equal(2, card.ChangeSets[0].Items.Count);
    }

    [Fact]
    public async Task TheText_OfAnUnchangedLatestSession_NamesTheSessionAndTheLastChange()
    {
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(UnchangedSnapshots()), new Prices(null))
            .ExecuteAsync(null, "اخابر", new MajorShareholdersRequest(MajorShareholdersView.Changes), default)).Card!;
        var changed = (await new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes), default)).Card!;

        var text = MajorShareholdersTextComposer.Compose(card);

        Assert.StartsWith("سهامداران عمدهٔ اخابر — پس از معاملات ۱۴۰۵/۰۹/۱۲ · بدون تغییر از ۱۴۰۵/۰۸/۲۵\n", text);
        Assert.Contains("\nدر آخرین روز معاملاتی (۱۴۰۵/۰۹/۱۲) فهرست تغییری نکرد؛ آخرین تغییر در ۱۴۰۵/۰۸/۲۵ بود.\n", text);
        Assert.DoesNotContain(MajorShareholdersTextComposer.NoChangeText, text);
        Assert.Contains("\nدر آخرین روز معاملاتی (نسبت به فهرست ۱۴۰۵/۰۹/۱۰):\n", MajorShareholdersTextComposer.Compose(changed));
        Assert.DoesNotContain("بدون تغییر از", MajorShareholdersTextComposer.Compose(changed));
    }

    // ---- Requirement 17: the text (AC-10) ----

    [Fact]
    public async Task TheText_NamesTheLargestHolders_AndTheChangesOfTheAskedWindow()
    {
        var card = (await new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), new Prices(null))
            .ExecuteAsync(null, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days30), default)).Card!;

        var text = MajorShareholdersTextComposer.Compose(card);

        Assert.Equal(
            """
            سهامداران عمدهٔ فولاد — پس از معاملات ۱۴۰۵/۰۹/۱۱
            ۴ سهامدار بالای ۱٪ در مجموع ۱۹٫۳٪ شرکت را دارند.

            بزرگ‌ترین سهامداران:
            • الف — ۱۰٪ (۱٬۰۰۰ سهم)
            • ب — ۵٫۶٪ (۵۶۰ سهم)
            • ج — ۲٫۵٪ (۲۵۰ سهم)
            • ه — ۱٫۲٪ (۱۲۰ سهم)

            تغییر خالص در ۳۰ روز اخیر (نسبت به فهرست ۱۴۰۵/۰۶/۱۰):
            • ورود به فهرست: ه (۱٫۲٪)
            • خرید: ب — ۶۰ سهم (۵٪ ← ۵٫۶٪)
            • خروج از فهرست: د (آخرین ثبت ۱٫۱٪)
            • فروش: ج — ۵۰ سهم (۳٪ ← ۲٫۵٪)

            منبع: TSETMC، فهرست سهامداران بالای ۱٪. «ورود» و «خروج» یعنی گذشتن سهم سهامدار از ۱٪.
            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public void TheText_SaysSinceWhenAShareIsTracked_AndWritesLargeCountsInWords()
    {
        var day = new MajorShareholdersDay(Dec2, "1405/09/11", false);
        var holders = Enumerable.Range(1, 7)
            .Select(rank => new MajorShareholdersHolder(rank, $"k{rank}", $"سهامدار {rank}", 13_760_000_000m / rank, 17.2m / rank))
            .ToArray();
        var card = new MajorShareholdersCard(1, "فولاد", "فولاد", "list", "latest", day, day, new MajorShareholdersTotals(7, 44.6m, 55.4m), holders, []);

        var text = MajorShareholdersTextComposer.Compose(card);

        Assert.StartsWith("سهامداران عمدهٔ فولاد — دریافت‌شده در ۱۴۰۵/۰۹/۱۱\n", text);
        Assert.Contains("• سهامدار 1 — ۱۷٫۲٪ (۱۳٫۷۶ میلیارد سهم)\n", text);
        Assert.Contains("و ۲ سهامدار دیگر\n", text);
        Assert.Contains("فهرست این نماد از ۱۴۰۵/۰۹/۱۱ پایش می‌شود و تا امروز تغییری نداشته است.\n", text);
        Assert.Equal("۱۲٫۵ میلیون سهم", MajorShareholdersTextComposer.Shares(-12_500_000m));
        Assert.Equal("۸۵۰٬۰۰۰ سهم", MajorShareholdersTextComposer.Shares(850_000m));
    }

    // ---- Requirements 16 and 22: answers without a card, billing, log ----

    [Fact]
    public async Task ACardWithHolders_SettlesAtOneCredit_AndIsLogged()
    {
        var observer = new Observer();
        var executor = new MajorShareholdersCapabilityExecutor(
            new GetMajorShareholdersCardUseCase(new Reader(Snapshots()), new Prices(null)), new Resolver(null), observer);

        var result = await executor.ExecuteAsync(Frame(new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days30)), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        var card = Assert.IsType<MajorShareholdersCard>(result.Payload);
        Assert.Equal(("changes", "d30"), (card.View, card.Window));
        var status = SemanticBillingCompletionStatus.For(result);
        Assert.Equal(MajorShareholdersBillingPolicy.AnsweredStatus, status);
        Assert.Equal(1m, MajorShareholdersBillingPolicy.FixedCredits(status));
        Assert.Null(MajorShareholdersBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(MajorShareholdersCapability.Code, "سهامداران عمده فولاد"));
        var log = Assert.Single(observer.Logs);
        Assert.Equal(("فولاد", "changes", "d30", "None", 4, 4, false), (log.Symbol, log.View, log.Window, log.Outcome, log.Holders, log.Changes, log.CapitalChanged));
    }

    [Fact]
    public async Task AnswersWithoutACard_AreOneSentence_AndFree()
    {
        var noSnapshot = Executor(new Reader([]));
        var notAShare = Executor(new Reader([], listed: false));

        var first = await noSnapshot.ExecuteAsync(Frame(new MajorShareholdersRequest(MajorShareholdersView.List)), Context(), default);
        var second = await notAShare.ExecuteAsync(Frame(new MajorShareholdersRequest(MajorShareholdersView.List)), Context(), default);

        Assert.Equal((CapabilityExecutionStatus.NoData, MajorShareholdersCapabilityExecutor.NoSnapshotReasonCode), (first.Status, first.ReasonCode));
        Assert.Equal("برای فولاد هنوز فهرست سهامداران عمده ثبت نشده است.", first.Payload);
        Assert.Equal((CapabilityExecutionStatus.NoData, MajorShareholdersCapabilityExecutor.NotAListedShareReasonCode), (second.Status, second.ReasonCode));
        Assert.Equal(MajorShareholdersTextComposer.NotAListedShareText, second.Payload);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(first));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(second));
    }

    [Fact]
    public async Task WithoutASlot_TheExecutorReadsTheQuestion_AndResolvesTheShare()
    {
        var companyId = Guid.NewGuid();
        var reader = new Reader(Snapshots());
        var executor = new MajorShareholdersCapabilityExecutor(
            new GetMajorShareholdersCardUseCase(reader, new Prices(null)),
            new Resolver(new CanonicalQueryEntity(companyId, "فولاد", "فولاد مبارکه اصفهان", "company", "test")));
        const string message = "کی در یک هفته اخیر فولاد فروخته";
        var frame = new ValidatedQueryFrame(MajorShareholdersCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, "فولاد", QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, MajorShareholdersCapability.Code)],
            Interpretation(message, [], null));

        var result = await executor.ExecuteAsync(frame, Context(), default);

        var card = Assert.IsType<MajorShareholdersCard>(result.Payload);
        Assert.Equal(("changes", "d7"), (card.View, card.Window));
        Assert.Equal(companyId, reader.LastCompanyId);
    }

    [Fact]
    public async Task WithoutASymbol_TheExecutorAsksForIt()
    {
        var frame = new ValidatedQueryFrame(MajorShareholdersCapability.Code, Registry.Version, [], Interpretation("سهامداران عمده", [], null));

        var result = await Executor(new Reader(Snapshots())).ExecuteAsync(frame, Context(), default);

        Assert.Equal(DialogueOutcomeReasonCodes.RequiredInputMissing, result.ReasonCode);
        Assert.IsNotType<MajorShareholdersCard>(result.Payload);
    }

    // ---- Requirements 4, 6 and 7: the gate (AC-02, AC-04) ----

    [Theory]
    [InlineData("سهامداران عمده فولاد", "view=list;window=latest")]
    [InlineData("خرید و فروش سهامداران عمده فولاد", "view=changes;window=latest")]
    [InlineData("تغییر سهامداران فولاد در ۳۰ روز اخیر", "view=changes;window=d30")]
    public async Task TheFixedRules_RouteToTheAnswer_WithoutAskingTheModel(string message, string slot)
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal(
            ["monthly_activity_trend"], [], null, 0.9m, ["sales"], Entities: [new SemanticEntityProposal("فولاد", "company", null, 0.9m)]));

        var result = await RunGateAsync(message, Hybrid(provider));

        Assert.Equal(0, provider.Calls);
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(MajorShareholdersCapability.Code, frame.CapabilityCode);
        Assert.Equal(slot, Assert.Single(frame.Slots, item => item.Type == QuerySlotType.MetricSet).Value);
        Assert.Equal("فولاد", Assert.Single(frame.Slots, item => item.Type == QuerySlotType.CompanyOrSymbol).CanonicalEntity?.DisplaySymbol);
    }

    [Fact]
    public async Task AFreeWording_GoesThroughTheModel_WithItsOperation()
    {
        var proposal = new QueryInterpretationProposal(
            [MajorShareholdersCapability.Code], [], null, 0.9m, ["major shareholders"],
            Entities: [new SemanticEntityProposal("فولاد", "company", null, 0.9m)], Operations: ["sellers"]);
        var provider = new ProposalProvider(proposal);

        var result = await RunGateAsync("کی داره فولاد می‌فروشه؟", Hybrid(provider));

        Assert.Equal(1, provider.Calls);
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(MajorShareholdersCapability.Code, frame.CapabilityCode);
        Assert.Equal("view=changes;window=latest", Assert.Single(frame.Slots, item => item.Type == QuerySlotType.MetricSet).Value);
    }

    [Fact]
    public async Task AFundQuestion_StaysWithTheFundAnswer()
    {
        var result = await RunGateAsync("کدام صندوق‌ها سهامدار فولاد هستند؟", hybrid: null);

        Assert.Equal(FundHoldersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Theory]
    [InlineData("روند فروش فولاد")]
    [InlineData("فولاد")]
    [InlineData("سهامداران فولاد و فملی")]
    [InlineData("سود سهامداران فولاد")]
    public async Task OtherQuestions_KeepTheirRoute(string message)
    {
        var result = await RunGateAsync(message, hybrid: null);

        Assert.NotEqual(MajorShareholdersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchedOff_NoMessageIsRoutedHere()
    {
        var result = await RunGateAsync("سهامداران عمده فولاد", hybrid: null, enabled: false);

        Assert.NotEqual(MajorShareholdersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- helpers ----

    private static MajorShareholding Holding(string name, decimal shares, decimal percent) =>
        new(ShareholderName.Create(name)!, shares, percent);

    private static IReadOnlyList<MajorShareholding> List(params (string Name, decimal Shares, decimal Percent)[] holders) =>
        holders.Select(holder => Holding(holder.Name, holder.Shares, holder.Percent)).ToArray();

    /// <summary>
    /// Four lists of one share, newest first: 2 December (daily run with its session), 1 December (read by hand, no
    /// session), 24 November (daily run) and 1 September (backfill). ب buys, ج sells, د leaves and ه enters over time.
    /// </summary>
    private static MajorShareholdersSnapshot[] Snapshots() =>
    [
        new(Dec2, Dec2, null, List(("الف", 1_000, 10m), ("ب", 560, 5.6m), ("ج", 250, 2.5m), ("ه", 120, 1.2m))),
        new(Dec1, null, null, List(("الف", 1_000, 10m), ("ب", 550, 5.5m), ("ج", 260, 2.6m), ("ه", 120, 1.2m))),
        new(Nov24, Nov24, null, List(("الف", 1_000, 10m), ("ب", 540, 5.4m), ("ج", 280, 2.8m), ("ه", 120, 1.2m))),
        new(Sep1, null, new DateOnly(2026, 9, 2), List(("الف", 1_000, 10m), ("ب", 500, 5m), ("ج", 300, 3m), ("د", 110, 1.1m)))
    ];

    private static QueryInterpretation Interpretation(string message, IReadOnlyList<string> operations, PeriodSelection? period) =>
        new(message, QueryNormalization.Normalize(message), "fa",
            [new CapabilityCandidate(MajorShareholdersCapability.Code, Registry.Version, 0.9m, [])],
            [], [], period, null, null, [], [], 0.9m, [], Registry.Version, InterpretationConfidenceBand.High, operations);

    private static ValidatedQueryFrame Frame(MajorShareholdersRequest request) =>
        new(MajorShareholdersCapability.Code, Registry.Version,
            [
                new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, "فولاد", QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid,
                    MajorShareholdersCapability.Code, CanonicalEntity: new CanonicalQueryEntity(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "company", "test")),
                new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, MajorShareholdersCapability.Code)
            ],
            Interpretation("سهامداران عمده فولاد", [], null));

    private static MajorShareholdersCapabilityExecutor Executor(IMajorShareholdersReader reader) =>
        new(new GetMajorShareholdersCardUseCase(reader, new Prices(null)), new Resolver(null));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "182", "fa");

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "182");

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: enabled);

    private static MajorShareholdersMatcher Matcher(ICanonicalQueryEntityResolver resolver, bool enabled = true) =>
        new(Availability(enabled), resolver, new Aliases());

    private static HybridCapabilityInterpreter Hybrid(IQueryInterpretationProposalProvider provider) =>
        new(new DeterministicCapabilityInterpreter(Registry), Registry, new QueryInterpretationValidator(Registry), provider);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(string message, HybridCapabilityInterpreter? hybrid, bool enabled = true)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = Availability(enabled);
        var gate = new ConversationDialogueGate(
            new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            new DeterministicCapabilityInterpreter(Registry),
            resolver,
            new CapabilitySlotValidator(Registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            hybridInterpreter: hybrid,
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(SymbolCatalog.Value),
            entityResolutionOptions: ResolutionOptions,
            fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases()),
            fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
            majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()));
        var conversationId = Guid.NewGuid();
        var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
        return await gate.PrepareForV2Async(request, conversationId, CancellationToken.None);
    }

    private static SymbolCatalogSnapshot LoadFixtureCatalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature178", "symbol-catalog.tsv");
        var companies = File.ReadLines(path, Encoding.UTF8)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 3 && parts[0].Length > 0)
            .Select(parts => new SymbolCatalogCompany(Guid.NewGuid(), parts[0], parts[1], parts[2] == "1" ? 0 : 1,
                IsCanonicalProvider: true, TseSymbol: parts[0], CompanySymbol: parts[0]))
            .ToArray();
        return new SymbolCatalogSnapshot(companies, DateTimeOffset.UtcNow);
    }

    /// <summary>The stored lists of one share; <paramref name="listed"/> false stands for a fund unit or a bond.</summary>
    private sealed class Reader(IReadOnlyList<MajorShareholdersSnapshot> snapshots, bool listed = true) : IMajorShareholdersReader
    {
        public Guid? LastCompanyId { get; private set; }
        public List<DateOnly> LoadedDays { get; } = [];

        public Task<MajorShareholdersLookup> FindInstrumentAsync(Guid? companyId, string symbol, CancellationToken cancellationToken)
        {
            LastCompanyId = companyId;
            return Task.FromResult(!listed
                ? new MajorShareholdersLookup(false, null)
                : snapshots.Count == 0
                    ? new MajorShareholdersLookup(true, null)
                    : new MajorShareholdersLookup(true, new MajorShareholdersInstrument(
                        FooladCode, "فولاد مبارکه اصفهان", snapshots.Select(snapshot => snapshot.ObservedOn).OrderDescending().ToArray(),
                        snapshots.MaxBy(snapshot => snapshot.ObservedOn)!.ConfirmedThrough)));
        }

        public Task<IReadOnlyList<MajorShareholdersSnapshot>> LoadAsync(
            long instrumentCode, IReadOnlyCollection<DateOnly> days, CancellationToken cancellationToken)
        {
            LoadedDays.AddRange(days);
            return Task.FromResult<IReadOnlyList<MajorShareholdersSnapshot>>(snapshots.Where(snapshot => days.Contains(snapshot.ObservedOn)).ToArray());
        }
    }

    private sealed class Prices(DailyPricePoint? price) : IRawDailyPriceReader
    {
        public (long Code, DateOnly AsOf, int Days) Asked { get; private set; }

        public Task<PriceInstrument?> FindBySymbolAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult<PriceInstrument?>(null);

        public Task<IReadOnlyList<DailyPricePoint>> GetDailyPricesAsync(long insCode, DateOnly asOf, int tradingDays, CancellationToken cancellationToken)
        {
            Asked = (insCode, asOf, tradingDays);
            return Task.FromResult<IReadOnlyList<DailyPricePoint>>(price is null ? [] : [price]);
        }
    }

    private sealed class Observer : IMajorShareholdersObserver
    {
        public List<MajorShareholdersAnswerLog> Logs { get; } = [];
        public void Answered(MajorShareholdersAnswerLog answer) => Logs.Add(answer);
    }

    private sealed class Resolver(CanonicalQueryEntity? entity, string matchKind = EntityResolutionMatchKinds.ExactTicker) : ICanonicalQueryEntityResolver
    {
        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(interpretation.EntityMentions.FirstOrDefault()?.Text, cancellationToken);

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) =>
            Task.FromResult<EntityResolutionResult>(entity is null
                ? new EntityResolutionResult.NotFound(mention ?? string.Empty)
                : matchKind == EntityResolutionMatchKinds.FuzzyCandidate
                    ? new EntityResolutionResult.Ambiguous([new EntityResolutionCandidate(entity, 0.6m, matchKind)], mention)
                    : new EntityResolutionResult.Resolved(entity, new EntityResolutionEvidence(matchKind, 1m)));

        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(text, cancellationToken);

        public async Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            await ResolveFromInterpretationAsync(interpretation, cancellationToken) is EntityResolutionResult.Resolved resolved ? [resolved] : [];
    }

    private sealed class Aliases(bool fails = false) : IFundAliasCatalog
    {
        private static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) =>
            fails ? throw new InvalidOperationException("catalog") : Task.FromResult(Funds);
    }

    private sealed class ProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<QueryInterpretationProposal?>(proposal);
        }
    }

    private sealed class FixedCatalog(SymbolCatalogSnapshot snapshot) : ISymbolCatalog
    {
        public ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) => ValueTask.FromResult(snapshot);
    }

    private sealed class InMemoryTaskStateRepository : IConversationTaskStateRepository
    {
        private readonly Dictionary<ConversationTaskStateScope, ConversationTaskState> states = [];

        public Task<ConversationTaskState?> FindAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(states.GetValueOrDefault(scope));

        public Task<ConversationTaskStateWriteResult> TryWriteAsync(ConversationTaskState state, long? expectedVersion, CancellationToken cancellationToken)
        {
            states[new(state.ConversationId, state.TenantId, state.ActorId)] = state;
            return Task.FromResult(new ConversationTaskStateWriteResult(true, state));
        }

        public Task DeleteAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken)
        {
            states.Remove(scope);
            return Task.CompletedTask;
        }
    }

    private sealed class EmptyMessageRepository : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            Task.FromResult(Guid.NewGuid());

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>([]);
    }

    private sealed class EmptyDirectMetricRoutingRegistry : IDirectMetricRoutingRegistry
    {
        public DirectMetricRoutingMatch? TryResolve(string userMessage, DateOnly asOf) => null;
        public IReadOnlyList<DirectMetricRoutingMatch> ResolveAll(string userMessage, DateOnly asOf) => [];
        public bool ContainsDirectMetricTerm(string userMessage, DateOnly asOf) => false;
        public SymbolLookupPeriodSelector? ResolvePeriodSelector(string userMessage, MetricCode metricCode) => null;
        public string ResolveDisplayLabel(MetricCode metricCode, SymbolLookupPeriodSelector? selector) => metricCode.Value;
        public string StripResolvedPhrase(string userMessage, DirectMetricRoutingMatch match) => userMessage;
    }
}
