using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 180: which funds hold, entered, left, bought or sold one share. The measure and window rules, the card
/// computed from the stored lines, the no-data answers, billing, the fixed fallback rules and the gate route. The
/// model is always a fake.
/// </summary>
public sealed class FundHolders180Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    private static readonly Guid FundA = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid FundB = Guid.Parse("b0000000-0000-0000-0000-000000000002");
    private static readonly Guid FundC = Guid.Parse("c0000000-0000-0000-0000-000000000003");
    private static readonly Guid FundD = Guid.Parse("d0000000-0000-0000-0000-000000000004");
    private static readonly Guid AhromId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly FundHoldersMonth Shahrivar = new(new DateOnly(2026, 9, 22), "1405/06/31");
    private static readonly FundHoldersMonth Mehr = new(new DateOnly(2026, 10, 22), "1405/07/30");
    private static readonly FundHoldersMonth Aban = new(new DateOnly(2026, 11, 21), "1405/08/30");

    private static readonly FundShareRef Foolad = new("فولاد", "فولاد مبارکه اصفهان", [Guid.NewGuid(), Guid.NewGuid()]);

    // ---- Requirement 2: measures and operations ----

    [Fact]
    public void TheSevenOperationWords_AreTheMeasures()
    {
        Assert.Equal(["holders", "top_holders", "entries", "exits", "buyers", "sellers", "overview"], FundHoldersMeasures.All);
        foreach (var code in FundHoldersMeasures.All)
            Assert.Equal(code, FundHoldersMeasures.Code(FundHoldersMeasures.Parse(code)!.Value));
        Assert.Equal(FundHoldersMeasure.TopHolders, FundHoldersMeasures.FromOperations(["compare", "Top-Holders"]));
        Assert.Null(FundHoldersMeasures.FromOperations(["compare"]));
        Assert.Null(FundHoldersMeasures.FromOperations(null));
        Assert.Null(FundHoldersMeasures.Parse("Holders"));
    }

    // ---- Requirement 5 (OQ-321): the window ----

    [Theory]
    [InlineData(FundHoldersMeasure.Holders, null, 1, false)]
    [InlineData(FundHoldersMeasure.TopHolders, null, 1, false)]
    [InlineData(FundHoldersMeasure.Entries, null, 3, false)]
    [InlineData(FundHoldersMeasure.Overview, null, 3, false)]
    [InlineData(FundHoldersMeasure.Sellers, 0, 3, false)]
    [InlineData(FundHoldersMeasure.Exits, 6, 6, false)]
    [InlineData(FundHoldersMeasure.Exits, 12, 6, true)]
    [InlineData(FundHoldersMeasure.Holders, 2, 2, false)]
    public void TheWindow_DefaultsByMeasure_AndIsCappedAtSix(FundHoldersMeasure measure, int? requested, int months, bool capped)
    {
        var window = FundHoldersWindow.For(measure, requested);

        Assert.Equal(months, window.Months);
        Assert.Equal(capped, window.Capped);
    }

    [Fact]
    public void TheSlot_RoundTrips()
    {
        var request = new FundHoldersRequest(FundHoldersMeasure.TopHolders, 12, FundHoldersOrder.Value);

        Assert.Equal("measure=top_holders;months=12;order=value", request.SlotValue);
        Assert.Equal(request, FundHoldersRequest.ParseSlot(request.SlotValue));
        Assert.Equal("measure=exits;order=weight", new FundHoldersRequest(FundHoldersMeasure.Exits, null).SlotValue);
        Assert.Equal(new FundHoldersRequest(FundHoldersMeasure.Exits, null), FundHoldersRequest.ParseSlot("measure=exits;months=x;order=nope"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("months=3")]
    [InlineData("measure=everything")]
    [InlineData("fund=11111111-1111-1111-1111-111111111111")]
    public void AnUnreadableSlot_IsNoRequest(string? slot) => Assert.Null(FundHoldersRequest.ParseSlot(slot));

    // ---- Requirement 3: the fixed fallback rules ----

    [Theory]
    [InlineData("کدام صندوق‌ها فولاد دارند؟", FundHoldersMeasure.Holders, null, "فولاد")]
    [InlineData("چه صندوق‌هایی فملی دارند", FundHoldersMeasure.Holders, null, "فملی")]
    [InlineData("کدام صندوق‌ها در سه ماه اخیر وارد فولاد شدند؟", FundHoldersMeasure.Entries, 3, "فولاد")]
    [InlineData("صندوق‌ها در ۶ ماه گذشته از فولاد خارج شدند", FundHoldersMeasure.Exits, 6, "فولاد")]
    [InlineData("صندوق‌هایی که خودرو را کامل فروختند", FundHoldersMeasure.Exits, null, "خودرو")]
    [InlineData("صندوق‌ها فملی را فروختند", FundHoldersMeasure.Sellers, null, "فملی")]
    [InlineData("صندوق‌ها در یک سال اخیر فولاد خریدند", FundHoldersMeasure.Buyers, 12, "فولاد")]
    [InlineData("بیشترین صندوق‌های دارنده فولاد بر اساس ارزش", FundHoldersMeasure.TopHolders, null, "فولاد")]
    [InlineData("صندوق‌ها این ماه فولاد خریدند", FundHoldersMeasure.Buyers, 1, "فولاد")]
    [InlineData("which funds sold فملی", FundHoldersMeasure.Sellers, null, "فملی")]
    public void FundQuestions_AboutOneShare_Match(string message, FundHoldersMeasure measure, int? months, string company)
    {
        var match = FundHoldersIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(measure, match.Request.Measure);
        Assert.Equal(months, match.Request.RequestedMonths);
        Assert.Equal(company, match.CompanyText);
    }

    [Fact]
    public void TopHolders_AreOrderedByTheNamedFigure()
    {
        Assert.Equal(FundHoldersOrder.Value, FundHoldersIntentRules.TryMatch("بیشترین صندوق‌های دارنده فولاد بر اساس ارزش")!.Request.Order);
        Assert.Equal(FundHoldersOrder.Quantity, FundHoldersIntentRules.TryMatch("بیشترین تعداد سهم فولاد در صندوق‌ها")!.Request.Order);
        Assert.Equal(FundHoldersOrder.Weight, FundHoldersIntentRules.TryMatch("بزرگترین صندوق‌های دارنده فولاد")!.Request.Order);
    }

    [Theory]
    [InlineData("صندوق اهرم")]
    [InlineData("پرتفوی صندوق اهرم")]
    [InlineData("کدام صندوق‌ها بهترین هستند")]
    [InlineData("صندوق‌ها فولاد و فملی دارند")]
    [InlineData("کدام صندوق‌ها فولاد دارند ۱۴۰۵")]
    [InlineData("صندوق‌ها دارند")]
    [InlineData("فولاد را بخرم؟")]
    [InlineData("کدام صندوق‌ها سهام شرکت فولاد مبارکه اصفهان و ذوب آهن را دارند")]
    [InlineData("")]
    public void OtherQuestions_DoNotMatch(string message) => Assert.Null(FundHoldersIntentRules.TryMatch(message));

    [Fact]
    public void AModelRoute_TakesTheOperation_ThenTheWords_ThenThePeriodCount()
    {
        var fromOperation = Interpretation("صندوق‌ها و فولاد", ["exits"], new PeriodSelection("recent_months", QueryValueProvenance.ModelProposed, 4));
        var fromWords = Interpretation("کدام صندوق‌ها در دو ماه اخیر وارد فولاد شدند", [], new PeriodSelection("recent_months", QueryValueProvenance.ModelProposed, 5));
        var yearsAreNotMonths = Interpretation("صندوق‌ها و فولاد", [], new PeriodSelection("recent_years", QueryValueProvenance.ModelProposed, 2));

        Assert.Equal(new FundHoldersRequest(FundHoldersMeasure.Exits, 4), FundHoldersIntentRules.RequestFrom(fromOperation.OriginalText, fromOperation));
        Assert.Equal(new FundHoldersRequest(FundHoldersMeasure.Entries, 2), FundHoldersIntentRules.RequestFrom(fromWords.OriginalText, fromWords));
        Assert.Equal(new FundHoldersRequest(FundHoldersMeasure.Overview, null), FundHoldersIntentRules.RequestFrom(yearsAreNotMonths.OriginalText, yearsAreNotMonths));
    }

    // ---- Requirements 6–8: the card ----

    [Fact]
    public void TheCard_ListsHoldersEntriesExitsBuyersAndSellers()
    {
        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Overview, 3), Source());

        Assert.Equal([Shahrivar, Mehr, Aban], card.Months);
        Assert.Equal(4, card.FundsOnFile);
        Assert.Equal(3, card.FundsInLatestMonth);
        Assert.Equal(7, card.UnresolvedNotCounted);
        // C did not file Aban: judged by its own latest month, still a holder.
        Assert.Equal([FundC, FundA], card.Holders.Select(row => row.FundId));
        Assert.False(card.Holders[0].FiledLatestMonth);
        Assert.True(card.Holders[1].FiledLatestMonth);
        // A's IRO1 and IRO3 lines of Aban count as one holding.
        Assert.Equal(160m, card.Holders[1].EndingQuantity);
        Assert.Equal(0.031m, card.Holders[1].EndingWeight);
        Assert.Equal("Increase", card.Holders[1].LatestChange);
        Assert.Equal([FundB], card.Entries.Select(row => row.FundId));
        Assert.Equal(Mehr.PeriodEndDate, card.Entries[0].EventPeriodEnd);
        Assert.Equal(0.05m, card.Entries[0].EventWeight);
        Assert.Equal([FundB], card.Exits.Select(row => row.FundId));
        Assert.Equal(Aban.PeriodEndDate, card.Exits[0].EventPeriodEnd);
        Assert.Equal([FundB, FundA], card.Buyers.Select(row => row.FundId));
        Assert.Equal([FundB, FundC], card.Sellers.Select(row => row.FundId));
        Assert.Equal(new FundHoldersTiles(2, 2, 1, 1, -30m), card.Tiles);
        Assert.Equal(new FundHoldersListCounts(2, 1, 1, 2, 2), card.Counts);
        // B's Shahrivar has no line: a month filed without the share is «not held».
        Assert.Equal(["NotHeld", "NewEntry", "FullExit"], card.Exits[0].History.Select(month => month.Change));
        var aban = card.PerMonth[^1];
        Assert.Equal((3, 1, -220m), (aban.Funds, aban.Holders, aban.NetPurchase));
        Assert.True(card.HasRows());
    }

    [Fact]
    public void Entries_AreNewestFirst_AndExits_CarryTheirSale()
    {
        // AC-02, AC-03: D enters in Aban with a smaller weight than B's Mehr entry, and is still listed first.
        var source = Source();
        source = source with { Lines = [.. source.Lines, Line(FundD, Aban, 0, 40, 0.01m, 800, purchase: 40)] };

        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Entries, 3), source);

        Assert.Equal([FundD, FundB], card.Entries.Select(row => row.FundId));
        Assert.Equal([Aban.PeriodEndDate, Mehr.PeriodEndDate], card.Entries.Select(row => row.EventPeriodEnd));
        Assert.Equal(220m, Assert.Single(card.Exits).SaleAmount);
    }

    [Theory]
    [InlineData(FundHoldersOrder.Weight, new[] { "c0000000-0000-0000-0000-000000000003", "a0000000-0000-0000-0000-000000000001" })]
    [InlineData(FundHoldersOrder.Value, new[] { "a0000000-0000-0000-0000-000000000001", "c0000000-0000-0000-0000-000000000003" })]
    [InlineData(FundHoldersOrder.Quantity, new[] { "c0000000-0000-0000-0000-000000000003", "a0000000-0000-0000-0000-000000000001" })]
    public void TopHolders_FollowTheOrder(FundHoldersOrder order, string[] expected)
    {
        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.TopHolders, 3, order), Source());

        Assert.Equal(expected.Select(Guid.Parse), card.Holders.Select(row => row.FundId));
        Assert.Equal(order.ToString().ToLowerInvariant(), card.Order);
    }

    [Fact]
    public void TheText_SaysTheWindowTheCountsAndTheAskedList()
    {
        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Sellers, 12), Source());

        var text = FundHoldersTextComposer.Compose(card);

        Assert.StartsWith("صندوق‌ها و فولاد — سه ماه اخیر (شهریور ۱۴۰۵ تا آبان ۱۴۰۵)", text);
        Assert.Contains("بر اساس گزارش ۴ صندوق؛ ۳ صندوق گزارش آبان ۱۴۰۵ را دارند.", text);
        Assert.Contains("بیش از شش ماه پاسخ داده نمی‌شود", text);
        Assert.Contains("• ۲ صندوق فولاد دارند؛ بیشترین وزن: ", text);
        Assert.Contains("• در سه ماه ۱ صندوق وارد و ۱ صندوق کامل خارج شدند", text);
        Assert.Contains("• فروختند: بتا، گاما", text);
        Assert.EndsWith(FundHoldersTextComposer.SourceLine, text);
        Assert.DoesNotContain("بخرید", text);
    }

    [Fact]
    public void Telegram_SendsTheTextAnswer()
    {
        // AC-11: Telegram has no card; it sends the text answer of requirement 9.
        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Exits, 3), Source());
        var text = FundHoldersTextComposer.Compose(card);
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, text, false, null, null,
            Outcome: DialogueOutcome.Answered, ReplyLanguage: "fa", FundHoldersCard: card);

        var messages = new TelegramAssistantResponseRenderer(new NoChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance)
            .Render(response, "fa-IR");
        var rendered = string.Join("\n", messages.Select(message => message.Text));

        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.Contains("صندوق‌ها و فولاد", rendered);
        Assert.Contains("کامل خارج شدند", rendered);
    }

    private sealed class NoChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }

    // ---- BUG-169: a thin newest month does not stand for "the latest month" ----

    private static readonly FundHoldersMonth Azar = new(new DateOnly(2026, 12, 12), "1405/09/21");

    [Fact]
    public void TheMonthCoverage_MarksThinMonthsPartial_AndReachesBackToTheNewestFullMonth()
    {
        FundReportMonthCoverage.MonthFunds<string> Month(string name, int funds) => new(name, funds);
        var onFile = new[] { Month("آذر", 19), Month("آبان", 588), Month("مهر", 27), Month("شهریور", 300) };

        var one = FundReportMonthCoverage.Window(onFile, 1);
        var three = FundReportMonthCoverage.Window(onFile, 3);

        Assert.Equal([("آذر", true), ("آبان", false)], one.Select(item => (item.Month, item.IsPartial)));
        Assert.Equal([("آذر", true), ("آبان", false), ("مهر", true), ("شهریور", false)], three.Select(item => (item.Month, item.IsPartial)));
        // Exactly half of the largest month is full (AC-4).
        Assert.False(FundReportMonthCoverage.IsPartial(294, 588));
        Assert.True(FundReportMonthCoverage.IsPartial(293, 588));
        Assert.Equal(["آبان"], FundReportMonthCoverage.Window([Month("آبان", 588), Month("مهر", 580)], 1).Select(item => item.Month));
        Assert.Empty(FundReportMonthCoverage.Window(Array.Empty<FundReportMonthCoverage.MonthFunds<string>>(), 1));
    }

    [Fact]
    public void AThinNewestMonth_HoldersAndEntriesAgree()
    {
        // AC-1, AC-2: Azar is partial (only D filed it). A and C hold in Aban and did not file Azar; D sold out in Azar.
        var source = ThinAzarSource();

        var holders = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Holders, null), source);
        var entries = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Entries, null), source);

        Assert.Equal([FundA, FundC], holders.Holders.Select(row => row.FundId).Order());
        Assert.Equal(holders.Holders.Select(row => row.FundId).Order(), entries.Holders.Select(row => row.FundId).Order());
        Assert.Equal(Aban.PeriodEndDate, holders.LatestFullMonth()!.PeriodEndDate);
        Assert.Equal(1, holders.FullWindowMonths());
        Assert.Equal(3, holders.FundsInLatestMonth);
        Assert.Equal([FundD], holders.Exits.Select(row => row.FundId));
        Assert.Equal(Azar.PeriodEndDate, holders.Exits[0].EventPeriodEnd);
        Assert.True(holders.Exits[0].FiledLatestMonth);
        Assert.Equal([(Aban.PeriodEndDate, 2), (Azar.PeriodEndDate, 1)],
            holders.Basis!.Select(month => (month.PeriodEndDate, month.Funds)));
    }

    [Fact]
    public void AThinNewestMonth_TheTextNamesTheBasis()
    {
        // AC-5.
        var card = FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Holders, null), ThinAzarSource());

        var text = FundHoldersTextComposer.Compose(card);

        Assert.StartsWith("صندوق‌ها و فولاد — آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵", text);
        Assert.Contains("بر اساس آخرین گزارش هر صندوق (۳ صندوق): ۲ صندوق آبان ۱۴۰۵، ۱ صندوق آذر ۱۴۰۵. گزارش‌های آذر ۱۴۰۵ هنوز کامل نیست.", text);
        Assert.Contains("• ۲ صندوق فولاد دارند", text);
        Assert.Contains("• در این ماه ", text);
    }

    [Fact]
    public void AThinOlderMonth_IsNamedWithItsCount()
    {
        var thinMehr = Mehr with { IsPartial = true };
        var source = Source() with { Months = [Aban, thinMehr, Shahrivar] };

        var text = FundHoldersTextComposer.Compose(FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Overview, 3), source));

        Assert.StartsWith("صندوق‌ها و فولاد — سه ماه اخیر (شهریور ۱۴۰۵ تا آبان ۱۴۰۵)", text);
        Assert.Contains("گزارش مهر ۱۴۰۵ فقط برای ۳ صندوق ثبت شده است.", text);
    }

    [Fact]
    public async Task AThinNewestMonth_TheNoHolderSentence_CountsTheWholeWindow()
    {
        var empty = new FundHoldersSource([Azar with { IsPartial = true }, Aban], [Fund(FundD, "دلتا"), Fund(FundA, "آلفا")],
            new Dictionary<Guid, IReadOnlyList<DateOnly>> { [FundD] = [Azar.PeriodEndDate], [FundA] = [Aban.PeriodEndDate] }, [], 0);
        var executor = Executor(new Instruments(Foolad), new Query(empty));

        var result = await executor.ExecuteAsync(Frame(new FundHoldersRequest(FundHoldersMeasure.Holders, null)), Context(), default);

        Assert.Equal("در گزارش‌های ۲ صندوق ثبت‌شده، در آخرین گزارش هر صندوق (تا آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵) هیچ صندوقی فولاد نداشت و معامله نکرد.", result.Payload);
    }

    private static FundHoldersSource ThinAzarSource() => new(
        [Azar with { IsPartial = true }, Aban],
        [Fund(FundA, "آلفا"), Fund(FundC, "گاما"), Fund(FundD, "دلتا")],
        new Dictionary<Guid, IReadOnlyList<DateOnly>>
        {
            [FundA] = [Aban.PeriodEndDate],
            [FundC] = [Aban.PeriodEndDate],
            [FundD] = [Aban.PeriodEndDate, Azar.PeriodEndDate]
        },
        [
            Line(FundA, Aban, 100, 100, 0.02m, 2000),
            Line(FundC, Aban, 50, 60, 0.01m, 600, purchase: 10),
            Line(FundD, Aban, 30, 30, 0.01m, 300),
            Line(FundD, Azar, 30, 0, null, null, sale: 35)
        ],
        0);

    // ---- Requirement 10: answers without data ----

    [Fact]
    public async Task NoShare_NoReports_AndNoFundHolds_AreTypedFailures()
    {
        var request = new FundHoldersRequest(FundHoldersMeasure.Holders, null);
        var empty = new FundHoldersSource([Aban], [Fund(FundD, "دلتا")], new Dictionary<Guid, IReadOnlyList<DateOnly>> { [FundD] = [Aban.PeriodEndDate] }, [], 0);

        var noShare = await new GetFundHoldersCardUseCase(new Instruments(null), new Query(Source())).ExecuteAsync(null, "اخزا", request, default);
        var noReports = await new GetFundHoldersCardUseCase(new Instruments(Foolad), new Query(new FundHoldersSource([], [], new Dictionary<Guid, IReadOnlyList<DateOnly>>(), [], 0)))
            .ExecuteAsync(null, "فولاد", request, default);
        var noHolds = await new GetFundHoldersCardUseCase(new Instruments(Foolad), new Query(empty)).ExecuteAsync(null, "فولاد", request, default);

        Assert.Equal(FundHoldersFailure.NotAListedShare, noShare.Failure);
        Assert.Equal(FundHoldersFailure.NoReports, noReports.Failure);
        Assert.Equal(FundHoldersFailure.NoFundHolds, noHolds.Failure);
        Assert.Equal((1, 1), (noHolds.FundsOnFile, noHolds.MonthsRead));
        Assert.All([noShare, noReports, noHolds], result => Assert.Null(result.Card));
    }

    [Fact]
    public async Task TheUseCase_ReadsTheWindowOfTheRequest()
    {
        var query = new Query(Source());

        await new GetFundHoldersCardUseCase(new Instruments(Foolad), query).ExecuteAsync(null, "فولاد", new FundHoldersRequest(FundHoldersMeasure.Exits, 24), default);

        Assert.Equal(6, query.LastMonths);
        Assert.Equal(Foolad.InstrumentIds, query.LastIds);
    }

    [Fact]
    public async Task NoDataAnswers_AreOneSentence_AndFree()
    {
        var empty = new FundHoldersSource([Mehr, Aban], [Fund(FundD, "دلتا"), Fund(FundA, "آلفا")],
            new Dictionary<Guid, IReadOnlyList<DateOnly>> { [FundD] = [Aban.PeriodEndDate], [FundA] = [Mehr.PeriodEndDate] }, [], 0);
        var noHolds = Executor(new Instruments(Foolad), new Query(empty));
        var noShare = Executor(new Instruments(null), new Query(empty));

        var holds = await noHolds.ExecuteAsync(Frame(new FundHoldersRequest(FundHoldersMeasure.Exits, 2)), Context(), default);
        var share = await noShare.ExecuteAsync(Frame(new FundHoldersRequest(FundHoldersMeasure.Exits, 2)), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, holds.Status);
        Assert.Equal(FundHoldersCapabilityExecutor.NoFundHoldsReasonCode, holds.ReasonCode);
        Assert.Equal("در گزارش‌های ۲ صندوق ثبت‌شده، در دو ماه اخیر هیچ صندوقی فولاد نداشت و معامله نکرد.", holds.Payload);
        Assert.Equal(FundHoldersCapabilityExecutor.NotAListedShareReasonCode, share.ReasonCode);
        Assert.Equal(FundHoldersTextComposer.NotAListedShareText, share.Payload);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(holds));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(share));
    }

    // ---- Requirement 11: billing ----

    [Fact]
    public async Task ACardWithFunds_SettlesAtOneCredit_AndIsLogged()
    {
        var observer = new Observer();
        var query = new Query(Source());
        var executor = new FundHoldersCapabilityExecutor(
            new GetFundHoldersCardUseCase(new Instruments(Foolad), query), new Resolver(null), observer);

        var result = await executor.ExecuteAsync(Frame(new FundHoldersRequest(FundHoldersMeasure.Buyers, 3)), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        var card = Assert.IsType<FundHoldersCard>(result.Payload);
        Assert.Equal("buyers", card.Measure);
        var status = SemanticBillingCompletionStatus.For(result);
        Assert.Equal(FundHoldersBillingPolicy.AnsweredStatus, status);
        Assert.Equal(1m, FundHoldersBillingPolicy.FixedCredits(status));
        Assert.Null(FundHoldersBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(FundHoldersCapability.Code, "کدام صندوق‌ها فولاد خریدند"));
        var log = Assert.Single(observer.Logs);
        Assert.Equal(("فولاد", "buyers", 3, "None", 4), (log.Symbol, log.Measure, log.Months, log.Outcome, log.Funds));
    }

    [Fact]
    public async Task WithoutASlot_TheExecutorReadsTheQuestion_AndResolvesTheShare()
    {
        var companyId = Guid.NewGuid();
        var instruments = new Instruments(Foolad);
        var query = new Query(Source());
        var executor = new FundHoldersCapabilityExecutor(
            new GetFundHoldersCardUseCase(instruments, query),
            new Resolver(new CanonicalQueryEntity(companyId, "فولاد", "فولاد مبارکه اصفهان", "company", "test")));
        const string message = "کدام صندوق‌ها در دو ماه اخیر از فولاد خارج شدند";
        var frame = new ValidatedQueryFrame(FundHoldersCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, "فولاد", QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, FundHoldersCapability.Code)],
            Interpretation(message, [], null));

        var result = await executor.ExecuteAsync(frame, Context(), default);

        Assert.Equal("exits", Assert.IsType<FundHoldersCard>(result.Payload).Measure);
        Assert.Equal(2, query.LastMonths);
        Assert.Equal(companyId, instruments.LastCompanyId);
    }

    // ---- Requirement 3: the matcher ----

    [Fact]
    public async Task TheMatcher_NeedsTheSwitch_AnExactShare_AndNoFundName()
    {
        var foolad = new CanonicalQueryEntity(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "company", "test");

        Assert.NotNull(await Matcher(new Resolver(foolad)).MatchAsync(Request("کدام صندوق‌ها فولاد دارند؟"), default));
        Assert.Null(await Matcher(new Resolver(foolad), enabled: false).MatchAsync(Request("کدام صندوق‌ها فولاد دارند؟"), default));
        // A fund's name is about fund units (OQ-324 scope).
        Assert.Null(await Matcher(new Resolver(foolad)).MatchAsync(Request("کدام صندوق‌ها اهرم دارند؟"), default));
        // BUG-100: a word one edit from a symbol is a mistyped share, matched as such (the gate corrects it or asks).
        Assert.True((await Matcher(new Resolver(foolad, EntityResolutionMatchKinds.FuzzyCandidate)).MatchAsync(Request("کدام صندوق‌ها فولاذ دارند؟"), default))?.MistypedShare);
        Assert.Null(await Matcher(new Resolver(foolad)).MatchMistypedShareAsync(Request("کدام صندوق‌ها فولاد دارند؟"), default));
        Assert.Null(await Matcher(new Resolver(null)).MatchAsync(Request("کدام صندوق‌ها فولاد دارند؟"), default));
        Assert.Null(await new FundHoldersMatcher(Availability(true), new Resolver(foolad), new Aliases(fails: true))
            .MatchAsync(Request("کدام صندوق‌ها فولاد دارند؟"), default));
        Assert.Equal(ChatCapabilityAvailability.FundHoldersUnavailableReasonCode,
            Availability(false).EvaluateForV2(CapabilityExecutionRoutes.FundHolders, FundHoldersCapability.Code).ReasonCode);
    }

    [Theory]
    [InlineData("کدام صندوق‌ها فولاد دارند؟")]
    [InlineData("صندوق‌ها فملی را فروختند")]
    [InlineData("کدام صندوق‌ها در سه ماه اخیر وارد فولاد شدند؟")]
    public async Task TheFundCard_DoesNotTakeHoldersQuestions(string message) =>
        Assert.Null(await new FundPortfolioMatcher(Availability(true), new Aliases()).MatchAsync(Request(message), default));

    // ---- Requirement 1: registry and prompt ----

    [Fact]
    public void TheCapability_IsRegisteredWithItsOperationsInThePrompt()
    {
        var definition = Registry.Find(FundHoldersCapability.Code);

        Assert.NotNull(definition);
        Assert.False(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.FundHolders, definition.ExecutionRoute);
        Assert.Equal(["canonical_company_identity", "fund_monthly_portfolio_reports"], definition.DataRequirements);
        Assert.Contains(CapabilityExecutionRoutes.FundHolders, CapabilityExecutionRoutes.All);
        var line = CapabilityPromptSection.Build(Registry).Split('\n').Single(item => item.StartsWith("- fund_holders:", StringComparison.Ordinal));
        Assert.EndsWith(" | operations: holders, top_holders, entries, exits, buyers, sellers, overview", line);
        Assert.True(CapabilityPromptSection.EstimateTokens(CapabilityPromptSection.Build(Registry)) <= CapabilityPromptSection.TokenBudget);
    }

    // ---- Requirement 3: the gate ----

    [Fact]
    public async Task WithoutAModel_TheFixedRules_RouteToTheAnswer_WithTheRequestInTheSlot()
    {
        var result = await RunGateAsync("کدام صندوق‌ها در سه ماه اخیر وارد فولاد شدند؟", hybrid: null);

        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(FundHoldersCapability.Code, frame.CapabilityCode);
        Assert.Equal("measure=entries;months=3;order=weight",
            Assert.Single(frame.Slots, slot => slot.Type == QuerySlotType.MetricSet).Value);
        Assert.Equal("فولاد", Assert.Single(frame.Slots, slot => slot.Type == QuerySlotType.CompanyOrSymbol).CanonicalEntity?.DisplaySymbol);
    }

    [Fact]
    public async Task TheModelsRoute_CarriesItsOperationAndCount()
    {
        var proposal = new QueryInterpretationProposal(
            [FundHoldersCapability.Code], [], null, 0.9m, ["fund holders"],
            Entities: [new SemanticEntityProposal("فولاد", "company", null, 0.9m)],
            Period: "recent_months", PeriodCount: 4, Operations: ["exits"]);
        var provider = new ProposalProvider(proposal);
        var matcher = new CountingMatcher();

        var result = await RunGateAsync("صندوق‌ها با فولاد چه کردند؟", Hybrid(provider), matcher);

        Assert.Equal(1, provider.Calls);
        Assert.Equal(0, matcher.Calls);
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(FundHoldersCapability.Code, frame.CapabilityCode);
        Assert.Equal("measure=exits;months=4;order=weight",
            Assert.Single(frame.Slots, slot => slot.Type == QuerySlotType.MetricSet).Value);
    }

    [Fact]
    public async Task AModelProposalForAnotherAnswer_IsNotOverriddenByTheFixedRules()
    {
        var proposal = new QueryInterpretationProposal(
            ["comprehensive_analysis"], [], null, 0.9m, ["analysis"],
            Entities: [new SemanticEntityProposal("فولاد", "company", null, 0.9m)]);
        var matcher = new CountingMatcher();

        var result = await RunGateAsync("کدام صندوق‌ها فولاد دارند؟", Hybrid(new ProposalProvider(proposal)), matcher);

        Assert.Equal(0, matcher.Calls);
        Assert.NotEqual(FundHoldersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- helpers ----

    /// <summary>
    /// Three months. A holds through (Aban: IRO1 150 + IRO3 10). B enters in Mehr and leaves in Aban. C holds and sells,
    /// and did not file Aban. D filed Aban without the share.
    /// </summary>
    /// <summary>A card as the builder makes it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static FundHoldersCard SampleCard() =>
        FundHoldersCardBuilder.Build(Foolad, new FundHoldersRequest(FundHoldersMeasure.Overview, 3), Source());

    private static FundHoldersSource Source() => new(
        [Aban, Mehr, Shahrivar],
        [Fund(FundA, "آلفا"), Fund(FundB, "بتا"), Fund(FundC, "گاما"), Fund(FundD, "دلتا")],
        new Dictionary<Guid, IReadOnlyList<DateOnly>>
        {
            [FundA] = [Shahrivar.PeriodEndDate, Mehr.PeriodEndDate, Aban.PeriodEndDate],
            [FundB] = [Shahrivar.PeriodEndDate, Mehr.PeriodEndDate, Aban.PeriodEndDate],
            [FundC] = [Shahrivar.PeriodEndDate, Mehr.PeriodEndDate],
            [FundD] = [Aban.PeriodEndDate]
        },
        [
            Line(FundA, Shahrivar, 100, 100, 0.02m, 2000),
            Line(FundA, Mehr, 100, 150, 0.025m, 2800, purchase: 50),
            Line(FundA, Aban, 150, 150, 0.03m, 3000),
            Line(FundA, Aban, 0, 10, 0.001m, 100),
            Line(FundB, Mehr, 0, 200, 0.05m, 4000, purchase: 200),
            Line(FundB, Aban, 200, 0, null, null, sale: 220),
            Line(FundC, Shahrivar, 300, 300, 0.04m, 2900),
            Line(FundC, Mehr, 300, 250, 0.035m, 2500, sale: 60)
        ],
        7);

    private static FundHoldersLine Line(
        Guid fund, FundHoldersMonth month, decimal beginning, decimal ending, decimal? weight, decimal? value,
        decimal purchase = 0, decimal sale = 0) =>
        new(fund, month.PeriodEndDate, month.PeriodEndJalali, beginning, ending, weight, value, purchase, sale);

    private static FundHoldersFundRef Fund(Guid id, string symbol) => new(id, $"صندوق {symbol}", symbol, null);

    private static QueryInterpretation Interpretation(string message, IReadOnlyList<string> operations, PeriodSelection? period) =>
        new(message, QueryNormalization.Normalize(message), "fa",
            [new CapabilityCandidate(FundHoldersCapability.Code, Registry.Version, 0.9m, [])],
            [], [], period, null, null, [], [], 0.9m, [], Registry.Version, InterpretationConfidenceBand.High, operations);

    private static ValidatedQueryFrame Frame(FundHoldersRequest request) =>
        new(FundHoldersCapability.Code, Registry.Version,
            [
                new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, "فولاد", QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid,
                    FundHoldersCapability.Code, CanonicalEntity: new CanonicalQueryEntity(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "company", "test")),
                new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, FundHoldersCapability.Code)
            ],
            Interpretation("صندوق‌ها و فولاد", [], null));

    private static FundHoldersCapabilityExecutor Executor(IFundShareInstruments instruments, IFundHoldersQuery query) =>
        new(new GetFundHoldersCardUseCase(instruments, query), new Resolver(null));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "180", "fa");

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "180");

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: enabled, fundHoldersEnabled: enabled);

    private static FundHoldersMatcher Matcher(ICanonicalQueryEntityResolver resolver, bool enabled = true) =>
        new(Availability(enabled), resolver, new Aliases());

    private static HybridCapabilityInterpreter Hybrid(IQueryInterpretationProposalProvider provider) =>
        new(new DeterministicCapabilityInterpreter(Registry), Registry, new QueryInterpretationValidator(Registry), provider);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(
        string message, HybridCapabilityInterpreter? hybrid, IFundHoldersMatcher? matcher = null)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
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
            fundHoldersMatcher: matcher ?? new FundHoldersMatcher(Availability(true), resolver, new Aliases()));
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

    private sealed class Instruments(FundShareRef? share) : IFundShareInstruments
    {
        public Guid? LastCompanyId { get; private set; }

        public Task<FundShareRef?> FindAsync(Guid? companyId, string symbol, CancellationToken cancellationToken)
        {
            LastCompanyId = companyId;
            return Task.FromResult(share);
        }
    }

    private sealed class Query(FundHoldersSource source) : IFundHoldersQuery
    {
        public int LastMonths { get; private set; }
        public IReadOnlyCollection<Guid> LastIds { get; private set; } = [];

        public Task<FundHoldersSource> ReadAsync(IReadOnlyCollection<Guid> instrumentIds, int months, CancellationToken cancellationToken)
        {
            (LastIds, LastMonths) = (instrumentIds, months);
            var kept = source.Months.Take(source.Months.TakeWhile(month => month.IsPartial).Count() + months).ToArray();
            return Task.FromResult(source with
            {
                Months = kept,
                Lines = source.Lines.Where(line => kept.Any(month => month.PeriodEndDate == line.PeriodEndDate)).ToArray()
            });
        }
    }

    private sealed class Observer : IFundHoldersObserver
    {
        public List<FundHoldersAnswerLog> Logs { get; } = [];
        public void Answered(FundHoldersAnswerLog answer) => Logs.Add(answer);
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
        private static readonly IReadOnlyList<FundAliasEntry> Funds = [new(AhromId, "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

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

    private sealed class CountingMatcher : IFundHoldersMatcher
    {
        /// <summary>Calls of the fallback (after the model).</summary>
        public int Calls { get; private set; }

        public Task<FundHoldersMatch?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<FundHoldersMatch?>(null);
        }

        /// <summary>BUG-100: the mistyped-share check runs before the model; no typo here.</summary>
        public Task<FundHoldersMatch?> MatchMistypedShareAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<FundHoldersMatch?>(null);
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
