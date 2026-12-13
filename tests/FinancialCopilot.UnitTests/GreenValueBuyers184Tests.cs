using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Domain.Financial.Valuation;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 184 slice 1: funds that bought today's all-green shares in the latest report month. The green rule, the
/// screen, the card, its text, the answers without a card, billing, the cache and the gate route. No model, no provider.
/// </summary>
public sealed class GreenValueBuyers184Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    // 2026-12-05 12:00 Tehran (Saturday, 1405/09/14).
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 8, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly Guid FundA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid FundB = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid FundC = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");
    private static readonly Guid LateFund = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000004");
    private const string Akhaber = "IRO1MKBT0001";
    private const string Folad = "IRO1FOLD0001";
    private const string Shasta = "IRO1TAMN0001";

    // ---- Requirement 1: the green rule (AC-01, AC-02) ----

    [Theory]
    [InlineData(1, 1, 100, 200, true)]
    [InlineData(2, 2, 100, 200, true)]
    [InlineData(1, 2, 199.9, 200, true)]
    [InlineData(3, 2, 100, 200, false)]
    [InlineData(2, 4, 100, 200, false)]
    [InlineData(2, 2, 200, 200, false)]
    [InlineData(2, 2, 250, 200, false)]
    [InlineData(0, 2, 100, 200, false)]
    [InlineData(5, 2, 100, 200, false)]
    public void AShareIsAllGreen_OnlyWhenEachGaugeIsBelowItsMiddle(int pe, int ps, double price, double median, bool green) =>
        Assert.Equal(green, ValuationVerdict.Create(pe, ps, (decimal)price, (decimal)median).IsAllGreen);

    [Fact]
    public void AMissingGauge_IsMissing_NeverGreen()
    {
        Assert.Equal(GaugeVerdict.Missing, ValuationVerdict.Create(null, 2, 100m, 200m).Pe);
        Assert.Equal(GaugeVerdict.Missing, ValuationVerdict.Create(2, null, 100m, 200m).Ps);
        Assert.Equal(GaugeVerdict.Missing, ValuationVerdict.Create(2, 2, null, 200m).Equilibrium);
        Assert.Equal(GaugeVerdict.Missing, ValuationVerdict.Create(2, 2, 0m, 200m).Equilibrium);
        Assert.Equal(GaugeVerdict.Missing, ValuationVerdict.Create(2, 2, 100m, null).Equilibrium);
        Assert.True(ValuationVerdict.Create(2, 2, 100m, null).HasMissing);
        Assert.False(ValuationVerdict.Create(2, 2, 100m, null).IsAllGreen);
    }

    [Fact]
    public void Akhaber_On14Azar_IsAllGreen()
    {
        // The owner's picture: P/E 10.44 (status 2, mean 14.22), P/S 3.76 (status 2, mean 6.08), price 1,647 < median 4,713.
        var verdict = ValuationVerdict.Create(2, 2, 1_647m, 4_713m);

        Assert.True(verdict.IsAllGreen);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TheGaugeCardPosition_AndTheGreenVerdict_ReadTheStatusAlike(int? status)
    {
        var position = ValuationGaugeProjector.PositionFor(status);
        var verdict = RatioGaugeStatus.Verdict(status);

        Assert.Equal(position is ValuationRatioPosition.BelowMin or ValuationRatioPosition.MinToAverage, verdict == GaugeVerdict.Green);
        Assert.Equal(position == ValuationRatioPosition.Unranked, verdict == GaugeVerdict.Missing);
    }

    // ---- Requirement 2: the screen (AC-03, unit part) ----

    [Fact]
    public async Task TheScreen_KeepsTheAllGreenShares_AndCountsWhatItLeftOut()
    {
        var rows = new[]
        {
            Row("اخابر", Akhaber, 2, 2, 4_713m),
            Row("فولاد", Folad, 1, 2, 9_000m),
            Row("بی‌پی‌اس", "IRO1NOPS0001", 2, null, 5_000m),         // no P/S gauge
            Row("بی‌بازه", "IRO1NORG0001", 2, 2, null),               // no equilibrium range
            Row("گران", "IRO1EXPN0001", 3, 2, 5_000m),                 // P/E above its mean
            Row("کهنه", "IRO1OLDP0001", 2, 2, 5_000m),                 // price older than a week
            Row("بالا", "IRO1HIGH0001", 2, 2, 5_000m),                 // price above the median
            Row("بی‌قیمت", "IRO1NOPR0001", 2, 2, 5_000m)               // no price at all
        };
        var quotes = new Quotes(new Dictionary<string, ValuationGaugeQuote>
        {
            [Akhaber] = Quote(1_647m, Today),
            [Folad] = Quote(8_000m, Today.AddDays(-2)),
            ["IRO1OLDP0001"] = Quote(1_000m, Today.AddDays(-10)),
            ["IRO1HIGH0001"] = Quote(6_000m, Today)
        });
        var screen = new GreenValuationScreen(new Sources(rows, unmatched: 3), quotes, new Clock(Now));

        var result = await screen.ReadAsync(default);

        Assert.Equal(["اخابر", "فولاد"], result.Shares.Select(share => share.Symbol));
        Assert.Equal(new GreenValuationCoverage(11, 3, 2, 2, 2, 2), result.Coverage);
        Assert.DoesNotContain("IRO1EXPN0001", quotes.Asked);
        Assert.DoesNotContain("IRO1NOPS0001", quotes.Asked);
        var akhaber = result.Shares[0];
        Assert.Equal((10.44m, 14.22m, 3.76m, 6.08m, 1_647m, 4_713m), (akhaber.PeToday, akhaber.PeMean, akhaber.PsToday, akhaber.PsMean, akhaber.Price, akhaber.EquilibriumMedian));
        Assert.Equal("مخابرات ایران", akhaber.CompanyName);
    }

    [Fact]
    public async Task TheScreen_IsReadOncePerTenMinutes_AndAFailureIsNotKept()
    {
        var clock = new Clock(Now);
        var cache = new GreenValuationScreenCache(clock);
        var loads = 0;
        var empty = new GreenValuationScreenResult([], new GreenValuationCoverage(0, 0, 0, 0, 0, 0), Now, null);
        Task<GreenValuationScreenResult> Load(CancellationToken _) { loads++; return Task.FromResult(empty); }

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => cache.GetAsync(Load, default)));
        clock.Advance(TimeSpan.FromMinutes(9));
        await cache.GetAsync(Load, default);
        Assert.Equal(1, loads);

        clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(_ => throw new InvalidOperationException("db"), default));
        await cache.GetAsync(Load, default);
        Assert.Equal(2, loads);
    }

    // ---- Requirements 3–5: the card (AC-04 builder part, AC-05) ----

    [Fact]
    public void AFundBuysAShare_WhenItsPurchasesMinusSalesOverAllBoardsArePositive()
    {
        var card = GreenValueBuyersCardBuilder.BuildForFunds(Screen(), Source(
        [
            Line(FundA, Akhaber, 30_000_000_000m, 0m, 0.02m),
            Line(FundA, Akhaber, 5_000_000_000m, 0m, 0.01m),           // IRO3 board of the same issuer
            Line(FundB, Akhaber, 10_000_000_000m, 12_000_000_000m, 0.01m), // net sale
            Line(FundB, Folad, 8_000_000_000m, 0m, 0.03m),
            Line(FundC, Folad, 2_000_000_000m, 1_000_000_000m, null),
            Line(LateFund, Akhaber, 99_000_000_000m, 0m, 0.05m)       // did not file the month
        ]));

        Assert.Equal([Akhaber, Folad], card.Shares.Select(share => share.Isin));
        var akhaber = card.Shares[0];
        Assert.Equal((1, 35_000_000_000m), (akhaber.BuyerCount, akhaber.NetAmount));
        Assert.Equal(0.03m, Assert.Single(akhaber.Buyers).EndingWeight);
        Assert.Equal([8_000_000_000m, 1_000_000_000m], card.Shares[1].Buyers.Select(buyer => buyer.NetAmount));
        Assert.Equal(new GreenValueTiles(3, 2, 3, 44_000_000_000m), card.Tiles);
        Assert.Equal(["صندوق‌آ", "صندوق‌ب", "صندوق‌ج"], card.Buyers.Select(buyer => buyer.Name));
        Assert.Equal((GreenValueBuyerKinds.Funds, "1405/08/30", 3), (card.BuyerKind, card.PeriodEndJalali, card.BuyersInPeriod));
        Assert.True(card.HasRows());
    }

    [Fact]
    public void Lists_AreOrderedByNetBuy_AndCutAtFifty()
    {
        var shares = Enumerable.Range(0, 60).Select(index => Share($"س{index:00}", $"IRO1S{index:000}0001")).ToArray();
        var screen = new GreenValuationScreenResult(shares, new GreenValuationCoverage(60, 0, 0, 0, 0, 60), Now, Now);
        var lines = shares.Select((share, index) => Line(FundA, share.Isin, (index + 1) * 1_000m, 0m, null)).ToArray();

        var card = GreenValueBuyersCardBuilder.BuildForFunds(screen, Source(lines));

        Assert.Equal(GreenValueBuyersCardBuilder.ListLimit, card.Shares.Count);
        Assert.Equal(10, card.MoreShares);
        Assert.Equal("س59", card.Shares[0].Symbol);
        Assert.Equal(60, Assert.Single(card.Buyers).ShareCount);
        Assert.Equal(60, card.Tiles.GreenSharesBought);
    }

    // ---- Requirements 10, 12–14: executor, text, billing, log (AC-08, AC-10) ----

    [Fact]
    public async Task ACard_SettlesAtOneCredit_AndIsLogged()
    {
        var observer = new Observer();
        var executor = new GreenValueFundBuyersCapabilityExecutor(
            new GetGreenValueFundBuyersCardUseCase(new FixedScreen(Screen()), new FixedQuery(Source([Line(FundA, Akhaber, 1_000m, 0m, null)]))),
            observer);

        var result = await executor.ExecuteAsync(Frame(), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        Assert.IsType<GreenValueBuyersCard>(result.Payload);
        var status = SemanticBillingCompletionStatus.For(result);
        // Feature 185: the funds answer has its own status, counted toward the fund fair-use limit.
        Assert.Equal(GreenValueBuyersBillingPolicy.FundsAnsweredStatus, status);
        Assert.True(FundFairUsePolicy.IsCounted(status));
        Assert.Equal(1m, GreenValueBuyersBillingPolicy.FixedCredits(status));
        Assert.Null(GreenValueBuyersBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(GreenValueFundBuyersCapability.Code, "کدام صندوق‌ها سهام سه‌سبز خریدند"));
        var log = Assert.Single(observer.Logs);
        Assert.Equal(("funds", "1405/08/30", 3, 1, 1, "None"), (log.Kind, log.Period, log.GreenShares, log.Buyers, log.Rows, log.Outcome));
    }

    [Fact]
    public async Task NoGreenShare_NoReport_AndNoBuyer_AreFreeSentences()
    {
        var empty = new GreenValuationScreenResult([], new GreenValuationCoverage(10, 0, 4, 0, 6, 0), Now, null);
        var noGreen = await Executor(new FixedScreen(empty), new FixedQuery(Source([]))).ExecuteAsync(Frame(), Context(), default);
        var noReports = await Executor(new FixedScreen(Screen()), new FixedQuery(new GreenFundBuyersSource(null, [], [], 0)))
            .ExecuteAsync(Frame(), Context(), default);
        var noBuyers = await Executor(new FixedScreen(Screen()), new FixedQuery(Source([Line(FundA, Akhaber, 0m, 5m, null)])))
            .ExecuteAsync(Frame(), Context(), default);

        Assert.Equal((CapabilityExecutionStatus.NoData, GreenValueFundBuyersCapabilityExecutor.NoGreenSharesReasonCode), (noGreen.Status, noGreen.ReasonCode));
        Assert.Equal("امروز هیچ سهمی هر سه عقربه‌اش (P/E، P/S و قیمت تعادلی) زیر میانگین نیست. ۴ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.", noGreen.Payload);
        Assert.Equal(GreenValueBuyersTextComposer.NoReportsText, noReports.Payload);
        Assert.Equal(GreenValueFundBuyersCapabilityExecutor.NoBuyersReasonCode, noBuyers.ReasonCode);
        Assert.Equal("در گزارش آبان ۱۴۰۵ (۳ صندوق)، هیچ صندوقی در ۳ سهم سه‌سبز امروز خرید خالص نداشت.", noBuyers.Payload);
        Assert.All([noGreen, noReports, noBuyers], result => Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public void TheText_NamesTheMonth_TheDay_TheShares_AndTheNoAdviceLine()
    {
        var card = GreenValueBuyersCardBuilder.BuildForFunds(Screen(), Source(
        [
            Line(FundA, Akhaber, 123_000_000_000m, 0m, 0.02m),
            Line(FundB, Akhaber, 10_000_000_000m, 0m, 0.01m),
            Line(FundB, Folad, 5_000_000_000m, 0m, 0.03m)
        ]));

        var text = GreenValueBuyersTextComposer.Compose(card);

        Assert.StartsWith("صندوق‌های خریدار سهام سه‌سبز — آبان ۱۴۰۵\nارزش‌گذاری: امروز، ۱۴۰۵/۰۹/۱۴ · خرید و فروش: گزارش آبان ۱۴۰۵ (۳ صندوق)\n", text);
        Assert.Contains("• ۳ سهم امروز سه‌سبز است؛ ۲ صندوق در ۲ سهم از آن‌ها خرید خالص داشتند، جمعاً ۱۳/۸ میلیارد تومان.".Replace('/', '٫'), text);
        Assert.Contains("۱. اخابر — ۲ صندوق، خرید خالص ۱۳/۳ میلیارد تومان".Replace('/', '٫'), text);
        Assert.Contains("۲. فولاد — ۱ صندوق، خرید خالص ۰/۵ میلیارد تومان".Replace('/', '٫'), text);
        Assert.Contains("۱ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.", text);
        Assert.EndsWith(GreenValueBuyersTextComposer.NoAdviceLine, text);
    }

    // ---- Requirement 11: the fixed rules and the gate (AC-07) ----

    [Theory]
    [InlineData("کدام صندوق‌ها سهامی خریدند که هر سه عقربه‌اش سبز است؟")]
    [InlineData("کدام صندوق‌ها در آخرین ماه سهامی خریدند که هر سه عقربه‌اش سبز است؟")]
    [InlineData("کدام صندوق‌ها سهام سه‌سبز خریدند؟")]
    [InlineData("چه صندوقهایی در آخرین دوره سهام سه‌سبز خریدند؟")]
    [InlineData("کدوم صندوقا سهم های سه سبز رو خریدن")]
    [InlineData("صندوق‌هایی که در آبان سهم‌هایی با هر سه گیج سبز خریده‌اند")]
    [InlineData("کدام صندوق‌ها خرید خالص در سهامی داشتند که P/E و P/S و قیمت تعادلی آن‌ها زیر میانگین است؟")]
    [InlineData("which funds bought all-green stocks")]
    [InlineData("funds buying shares with all three gauges green")]
    public void TheQuestion_IsMatched(string message) => Assert.True(GreenValueBuyersIntentRules.TryMatch(message));

    [Theory]
    [InlineData("گیج‌های ارزش‌گذاری اخابر")]
    [InlineData("کدام صندوق‌ها اخابر خریدند؟")]
    [InlineData("کدام سهم‌ها سه‌سبزند؟")]
    [InlineData("کدام صندوق‌ها سهام سه‌سبز فروختند؟")]
    [InlineData("کدام سهامداران عمده سهام سه‌سبز خریدند؟")]
    [InlineData("پرتفوی صندوق اهرم")]
    [InlineData("عقربه P/E فولاد سبز است؟")]
    public void OtherQuestions_AreNotMatched(string message) => Assert.False(GreenValueBuyersIntentRules.TryMatch(message));

    [Theory]
    [InlineData("کدام صندوق‌ها سهامی خریدند که هر سه عقربه‌اش سبز است؟")]
    [InlineData("چه صندوق‌هایی در آبان سهام سه‌سبز خریدند؟")]
    public async Task TheQuestion_IsRoutedHere_WithoutAskingTheModel(string message)
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal(
            [FundHoldersCapability.Code], [], null, 0.9m, ["fund holders"]));

        var result = await RunGateAsync(message, Hybrid(provider));

        Assert.Equal(0, provider.Calls);
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(GreenValueFundBuyersCapability.Code, frame.CapabilityCode);
        Assert.DoesNotContain(frame.Slots, item => item.Type == QuerySlotType.CompanyOrSymbol);
    }

    [Theory]
    [InlineData("کدام صندوق‌ها فولاد دارند؟", FundHoldersCapability.Code)]
    [InlineData("پرتفوی صندوق اهرم", FundPortfolioCapability.Code)]
    [InlineData("سهامداران عمده فولاد", MajorShareholdersCapability.Code)]
    public async Task OtherQuestions_KeepTheirAnswers(string message, string capability)
    {
        var result = await RunGateAsync(message, hybrid: null);

        Assert.Equal(capability, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchedOff_NoMessageIsRoutedHere()
    {
        var result = await RunGateAsync("کدام صندوق‌ها سهام سه‌سبز خریدند؟", hybrid: null, enabled: false);

        Assert.NotEqual(GreenValueFundBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public void TheCapability_IsGateRoutedOnly_AndBehindItsSwitch()
    {
        var definition = Registry.Find(GreenValueFundBuyersCapability.Code);
        Assert.NotNull(definition);
        Assert.True(definition.GateRoutedOnly);
        Assert.False(Availability(false).EvaluateForV2(CapabilityExecutionRoutes.GreenValueFundBuyers, GreenValueFundBuyersCapability.Code).IsAvailable);
        Assert.True(Availability(true).EvaluateForV2(CapabilityExecutionRoutes.GreenValueFundBuyers, GreenValueFundBuyersCapability.Code).IsAvailable);
        Assert.Equal(GreenValueFundBuyersCapability.Code, SemanticRouteMapping.FromIntent(DetectedIntent.GreenValueFundBuyers));
    }

    // ---- Slice 2: major shareholders (AC-06, AC-07, AC-08, AC-10) ----

    [Fact]
    public void AHolderBuys_WhenItEnteredOrRaisedItsHolding_AndACapitalChangeIsReadInPercent()
    {
        var lists = new[]
        {
            // اخابر: X raised 1,000 → 1,200 shares, Y sold, Z entered. Price 1,000 rial: X bought 200 000 rial.
            Lists(Akhaber, (Today.AddDays(-40), [H("X", 1_000, 10), H("Y", 500, 5)]), (Today.AddDays(-1), [H("X", 1_200, 12), H("Y", 400, 4), H("Z", 300, 3)])),
            // فولاد: the share count doubled (capital increase): X's percent rose, W's stayed and V's fell although its shares rose.
            Lists(Folad, (Today.AddDays(-40), [H("X", 1_000, 10), H("W", 1_000, 10), H("V", 1_000, 10)]),
                (Today.AddDays(-1), [H("X", 2_200, 11), H("W", 2_000, 10), H("V", 1_500, 7.5m)])),
            // شستا: one list only, nothing to compare.
            Lists(Shasta, (Today.AddDays(-3), [H("X", 10, 1)]))
        };

        var comparisons = GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days30);
        var card = GreenValueBuyersCardBuilder.BuildForHolders(Screen(), comparisons, ShareholdingWindow.Days30);

        Assert.Equal(("major_holders", "d30", 2, 1, 0), (card.BuyerKind, card.Window, card.BuyersInPeriod, card.SharesWithoutLists, card.PartialShares));
        Assert.Equal(new GreenValueTiles(3, 2, 2, 200_000m), card.Tiles);
        Assert.Equal(["اخابر", "فولاد"], card.Shares.Select(row => row.Symbol));
        var akhaber = card.Shares[0];
        Assert.Equal([("x", "increased", (decimal?)200_000m, (decimal?)2m), ("z", "entered", null, null)],
            akhaber.Buyers.Select(buyer => (buyer.Key, buyer.Change!, buyer.NetAmount, buyer.PercentDelta)));
        Assert.Equal(0.03m, akhaber.Buyers[1].EndingWeight);
        var folad = Assert.Single(card.Shares[1].Buyers);
        Assert.Equal(("x", (decimal?)null, (decimal?)1m), (folad.Key, folad.NetAmount, folad.PercentDelta));
        Assert.Equal([("x", 2, 200_000m), ("z", 1, 0m)], card.Buyers.Select(row => (row.Key, row.ShareCount, row.NetAmount)));
        Assert.Equal(Today.AddDays(-1), card.PeriodEndDate);
    }

    [Fact]
    public void AnUnnamedIndividual_IsOneHolderRowPerShare_AndASmallValueIsNotZero()
    {
        var individual = ShareholderName.Create("شخص حقيقي")!;
        Assert.True(ShareholderName.IsUnnamedIndividual(individual.Key));
        Assert.False(ShareholderName.IsUnnamedIndividual(ShareholderName.Create("بانک ملت")!.Key));
        MajorShareholding I(decimal shares, decimal percent) => new(individual, shares, percent);

        var lists = new[]
        {
            Lists(Akhaber, (Today.AddDays(-40), [I(1_000, 10), H("X", 1_000, 10)]), (Today.AddDays(-1), [I(1_100, 11), H("X", 1_100, 11)])),
            Lists(Folad, (Today.AddDays(-40), [I(1_000, 10), H("X", 1_000, 10)]), (Today.AddDays(-1), [I(1_300, 13), H("X", 1_100, 11)]))
        };

        var card = GreenValueBuyersCardBuilder.BuildForHolders(
            Screen(), GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days30), ShareholdingWindow.Days30);

        Assert.Equal(3, card.Tiles.Buyers);
        Assert.Equal(["شخص حقیقی (فولاد)", "X", "شخص حقیقی (اخابر)"], card.Buyers.Select(row => row.Name));
        Assert.Equal(2, card.Buyers.Single(row => row.Name == "X").ShareCount);
        Assert.Equal("کمتر از ۰٫۱", GreenValueBuyersTextComposer.About(300_000_000m));
        Assert.Equal("حدود ۱۰", GreenValueBuyersTextComposer.About(100_000_000_000m));
    }

    [Fact]
    public void TwoIndividualsOfOneShare_AreTwoPeople_ANewOneIsNotTheOtherBuying()
    {
        // BUG-149: an individual of 1,000 kept its shares, a new one of 300 entered; before, they were one buyer of 300.
        var individual = ShareholderName.Create("شخص حقيقي")!;
        MajorShareholding I(decimal shares, decimal percent) => new(individual, shares, percent);
        var lists = new[] { Lists(Akhaber, (Today.AddDays(-40), [I(1_000, 10), H("X", 1_000, 10)]),
            (Today.AddDays(-1), [I(1_000, 10), I(300, 3), H("X", 1_000, 10)])) };

        var card = GreenValueBuyersCardBuilder.BuildForHolders(
            Screen(), GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days30), ShareholdingWindow.Days30);

        var buyer = Assert.Single(card.Buyers);
        Assert.Equal("شخص حقیقی (اخابر)", buyer.Name);
        var share = Assert.Single(buyer.Shares);
        Assert.Null(share.NetAmount);                                          // an entry, not 300 bought by the first
    }

    [Fact]
    public void TheWindow_ComparesWithTheListInForceThen_AndAnUnchangedLatestSessionIsNoChange()
    {
        var lists = new[]
        {
            Lists(Akhaber, (Today.AddDays(-60), [H("X", 900, 9)]), (Today.AddDays(-40), [H("X", 1_000, 10)]),
                (Today.AddDays(-10), [H("X", 1_100, 11)]), (Today.AddDays(-2), [H("X", 1_150, 11.5m)]))
        };

        var d30 = Assert.Single(GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days30));
        var d7 = Assert.Single(GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days7));
        var d90 = Assert.Single(GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days90));

        Assert.Equal((Today.AddDays(-40), 150m), (d30.Changes.BaseDay, d30.Changes.Items[0].SharesDelta!.Value));
        Assert.Equal((Today.AddDays(-10), 50m), (d7.Changes.BaseDay, d7.Changes.Items[0].SharesDelta!.Value));
        Assert.True(d90.Changes.Partial);

        // A later session confirmed the newest list unchanged: the latest change is none.
        var confirmed = new[]
        {
            new GreenHolderLists(Akhaber, [Today.AddDays(-5), Today.AddDays(-9)],
            [
                new MajorShareholdersSnapshot(Today.AddDays(-5), null, null, [H("X", 1_200, 12)], Today.AddDays(-1)),
                new MajorShareholdersSnapshot(Today.AddDays(-9), null, null, [H("X", 1_000, 10)])
            ])
        };
        var latest = Assert.Single(GreenValueBuyersCardBuilder.CompareHolders(Screen(), confirmed, ShareholdingWindow.Latest));
        Assert.Empty(latest.Changes.Items);
    }

    [Fact]
    public async Task TheHolderAnswer_SettlesAtOneCredit_ReadsItsWindow_AndItsEmptyStatesAreFree()
    {
        var observer = new Observer();
        var query = new FixedHolderQuery([Lists(Akhaber, (Today.AddDays(-40), [H("X", 1_000, 10)]), (Today.AddDays(-1), [H("X", 1_200, 12)]))]);
        var executor = new GreenValueMajorHolderBuyersCapabilityExecutor(
            new GetGreenValueMajorHolderBuyersCardUseCase(new FixedScreen(Screen()), query), observer);

        var result = await executor.ExecuteAsync(HolderFrame("کدام سهامداران عمده در ۷ روز اخیر سهام سه‌سبز خریدند؟"), Context(), default);

        Assert.Equal(ShareholdingWindow.Days7, query.Window);
        Assert.Equal(GreenValueBuyersBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(result));
        Assert.False(FundFairUsePolicy.IsCounted(SemanticBillingCompletionStatus.For(result)));
        Assert.Equal(("major_holders", "d7", "None"), (observer.Logs[0].Kind, observer.Logs[0].Period, observer.Logs[0].Outcome));

        var noLists = await new GreenValueMajorHolderBuyersCapabilityExecutor(
                new GetGreenValueMajorHolderBuyersCardUseCase(new FixedScreen(Screen()), new FixedHolderQuery([])))
            .ExecuteAsync(HolderFrame("کدام سهامداران عمده سهام سه‌سبز خریدند؟"), Context(), default);
        var noBuyers = await new GreenValueMajorHolderBuyersCapabilityExecutor(
                new GetGreenValueMajorHolderBuyersCardUseCase(new FixedScreen(Screen()),
                    new FixedHolderQuery([Lists(Akhaber, (Today.AddDays(-40), [H("X", 1_000, 10)]), (Today.AddDays(-1), [H("X", 900, 9)]))])))
            .ExecuteAsync(HolderFrame("کدام سهامداران عمده سهام سه‌سبز خریدند؟"), Context(), default);

        Assert.Equal(GreenValueMajorHolderBuyersCapabilityExecutor.NoListsReasonCode, noLists.ReasonCode);
        Assert.Equal("برای هیچ‌کدام از ۳ سهم سه‌سبز امروز دو فهرست سهامداران عمده برای مقایسه ثبت نشده است.", noLists.Payload);
        Assert.Equal("در ۳۰ روز گذشته، هیچ سهامدار عمده‌ای در ۳ سهم سه‌سبز امروز (۱ سهم با فهرست) وارد فهرست نشد یا سهمش را بیشتر نکرد.", noBuyers.Payload);
        Assert.All([noLists, noBuyers], item => Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(item)));
    }

    [Fact]
    public void TheHolderText_NamesTheWindow_TheShares_AndTheEntryNote()
    {
        var lists = new[]
        {
            // The share count stays 10 billion: X bought 100 million shares × 1,000 rial = 10 billion toman.
            Lists(Akhaber, (Today.AddDays(-40), [H("X", 1_000_000_000, 10)]), (Today.AddDays(-1), [H("X", 1_100_000_000, 11), H("Z", 300_000_000, 3)]))
        };
        var card = GreenValueBuyersCardBuilder.BuildForHolders(Screen(), GreenValueBuyersCardBuilder.CompareHolders(Screen(), lists, ShareholdingWindow.Days30),
            ShareholdingWindow.Days30);

        var text = GreenValueBuyersTextComposer.Compose(card);

        Assert.StartsWith("سهامداران عمدهٔ خریدار سهام سه‌سبز — ۳۰ روز گذشته\nارزش‌گذاری: امروز، ۱۴۰۵/۰۹/۱۴ · تغییر سهامداران: ۳۰ روز گذشته تا ۱۴۰۵/۰۹/۱۳ (۱ سهم با فهرست)\n", text);
        Assert.Contains("۱. اخابر — ۲ سهامدار، حدود ۱۰ میلیارد تومان", text);
        Assert.Contains("۲ سهم سه‌سبز دو فهرست سهامداران برای مقایسه ندارد.", text);
        Assert.Contains("ورود به فهرست یعنی رسیدن به یک درصد یا بیشتر", text);
        Assert.EndsWith(GreenValueBuyersTextComposer.NoAdviceLine, text);
    }

    [Theory]
    [InlineData("کدام سهامداران عمده سهام سه‌سبز خریدند؟", ShareholdingWindow.Days30)]
    [InlineData("سهامداران عمده در ۷ روز اخیر کدام سهم‌های سه سبز را خریدند", ShareholdingWindow.Days7)]
    [InlineData("کدام سهامدارها در سه ماه گذشته سهامی خریدند که هر سه عقربه‌اش سبز است؟", ShareholdingWindow.Days90)]
    [InlineData("آخرین تغییر سهامداران عمده در سهام سه‌سبز: چه کسی خرید؟", ShareholdingWindow.Latest)]
    [InlineData("which major shareholders bought all-green stocks", ShareholdingWindow.Days30)]
    public void TheHolderQuestion_IsMatched_WithItsWindow(string message, ShareholdingWindow window)
    {
        Assert.Equal(window, GreenValueBuyersIntentRules.TryMatchHolders(message));
        Assert.False(GreenValueBuyersIntentRules.TryMatch(message));
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, GreenValueBuyersIntentRules.CapabilityOf(message));
    }

    [Theory]
    [InlineData("سهامداران عمده فولاد")]
    [InlineData("کدام صندوق‌ها سهام سه‌سبز خریدند؟")]
    [InlineData("صندوق‌ها و سهامداران عمده کدام سهام سه‌سبز را خریدند؟")]
    [InlineData("کدام سهامداران عمده سهام سه‌سبز فروختند؟")]
    public void OtherQuestions_AreNotTheHolderQuestion(string message) => Assert.Null(GreenValueBuyersIntentRules.TryMatchHolders(message));

    [Fact]
    public async Task TheHolderQuestion_IsRoutedHere_WithoutAskingTheModel_AndOnlyWithItsSwitchOn()
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal([MajorShareholdersCapability.Code], [], null, 0.9m, ["holders"]));

        var on = await RunGateAsync("کدام سهامداران عمده سهام سه‌سبز خریدند؟", Hybrid(provider));
        var off = await RunGateAsync("کدام سهامداران عمده سهام سه‌سبز خریدند؟", hybrid: null, enabled: true, holdersEnabled: false);
        var funds = await RunGateAsync("کدام صندوق‌ها سهام سه‌سبز خریدند؟", hybrid: null, enabled: false, holdersEnabled: true);

        Assert.Equal(0, provider.Calls);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, on.Request.SemanticFrame?.CapabilityCode);
        Assert.NotEqual(GreenValueMajorHolderBuyersCapability.Code, off.Request.SemanticFrame?.CapabilityCode);
        Assert.NotEqual(GreenValueFundBuyersCapability.Code, funds.Request.SemanticFrame?.CapabilityCode);
        var definition = Registry.Find(GreenValueMajorHolderBuyersCapability.Code);
        Assert.True(definition!.GateRoutedOnly);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, SemanticRouteMapping.FromIntent(DetectedIntent.GreenValueMajorHolderBuyers));
    }

    // ---- helpers ----

    private static GreenValuationSourceRow Row(string ticker, string isin, int? pe, int? ps, decimal? median) =>
        new(ticker, isin, ticker == "اخابر" ? "مخابرات ایران" : null,
            pe, ticker == "اخابر" ? 10.44m : 5m, ticker == "اخابر" ? 14.22m : 8m,
            ps, ps is null ? null : ticker == "اخابر" ? 3.76m : 1m, ps is null ? null : ticker == "اخابر" ? 6.08m : 2m,
            median, Now.AddHours(-2));

    private static ValuationGaugeQuote Quote(decimal price, DateOnly date) => new(price, "tsetmc", "IntradayToday", Now, date);

    private static GreenValuationShare Share(string symbol, string isin) =>
        new(symbol, isin, symbol + " شرکت", 5m, 8m, 1m, 2m, 1_000m, Today, 2_000m, Now.AddHours(-2));

    /// <summary>A card as the builder makes it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static GreenValueBuyersCard SampleCard() =>
        GreenValueBuyersCardBuilder.BuildForFunds(Screen(), Source(
        [
            Line(FundA, Akhaber, 30_000_000_000m, 0m, 0.02m),
            Line(FundB, Folad, 8_000_000_000m, 0m, 0.03m),
            Line(FundC, Folad, 2_000_000_000m, 1_000_000_000m, null)
        ]));

    private static GreenValuationScreenResult Screen() => new(
        [Share("اخابر", Akhaber), Share("فولاد", Folad), Share("شستا", Shasta)],
        new GreenValuationCoverage(10, 1, 1, 0, 5, 3), Now, Now.AddHours(-2));

    private static GreenFundBuyLine Line(Guid fund, string isin, decimal purchase, decimal sale, decimal? weight) =>
        new(fund, isin, purchase, sale, weight);

    private static GreenFundBuyersSource Source(IReadOnlyList<GreenFundBuyLine> lines) => new(
        new FundHoldersMonth(new DateOnly(2026, 11, 21), "1405/08/30"),
        [
            new FundHoldersFundRef(FundA, "صندوق الف", "صندوق‌آ", null),
            new FundHoldersFundRef(FundB, "صندوق ب", "صندوق‌ب", null),
            new FundHoldersFundRef(FundC, "صندوق ج", "صندوق‌ج", null)
        ],
        lines,
        0);

    private static ValidatedQueryFrame Frame() =>
        new(GreenValueFundBuyersCapability.Code, Registry.Version, [],
            GreenValueBuyersIntentRules.BuildInterpretation("کدام صندوق‌ها سهام سه‌سبز خریدند", Registry.Version));

    private static GreenValueFundBuyersCapabilityExecutor Executor(IGreenValuationScreen screen, IGreenValueFundBuyersQuery query) =>
        new(new GetGreenValueFundBuyersCardUseCase(screen, query));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "184", "fa");

    private static ChatCapabilityAvailability Availability(bool enabled, bool holdersEnabled = true, bool rankingEnabled = false) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: true, greenValueFundBuyersEnabled: enabled, greenValueMajorHolderBuyersEnabled: holdersEnabled,
            greenValuationRankingEnabled: rankingEnabled, valuationGaugeCardsEnabled: rankingEnabled);

    /// <summary>Feature 190: the same gate with the ranking switch set (the buyer switches on).</summary>
    internal static Task<ConversationDialogueGateResult> RunGateForRankingAsync(string message, bool rankingEnabled) =>
        RunGateAsync(message, hybrid: null, rankingEnabled: rankingEnabled);

    private static MajorShareholding H(string name, decimal shares, decimal percent) =>
        new(ShareholderName.Stored(name, name.ToLowerInvariant()), shares, percent);

    private static GreenHolderLists Lists(string isin, params (DateOnly Day, MajorShareholding[] Holdings)[] snapshots) =>
        new(isin, snapshots.Select(item => item.Day).OrderDescending().ToArray(),
            snapshots.OrderByDescending(item => item.Day).Select(item => new MajorShareholdersSnapshot(item.Day, null, null, item.Holdings)).ToArray());

    private static ValidatedQueryFrame HolderFrame(string message) =>
        new(GreenValueMajorHolderBuyersCapability.Code, Registry.Version, [],
            GreenValueBuyersIntentRules.BuildInterpretation(message, GreenValueMajorHolderBuyersCapability.Code, Registry.Version));

    private sealed class FixedHolderQuery(IReadOnlyList<GreenHolderLists> lists) : IGreenValueMajorHolderBuyersQuery
    {
        public ShareholdingWindow? Window { get; private set; }

        public Task<IReadOnlyList<GreenHolderLists>> ReadAsync(
            IReadOnlyCollection<string> isins, ShareholdingWindow window, CancellationToken cancellationToken)
        {
            Window = window;
            return Task.FromResult(lists);
        }
    }

    private static HybridCapabilityInterpreter Hybrid(IQueryInterpretationProposalProvider provider) =>
        new(new DeterministicCapabilityInterpreter(Registry), Registry, new QueryInterpretationValidator(Registry), provider);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(
        string message, HybridCapabilityInterpreter? hybrid, bool enabled = true, bool holdersEnabled = true, bool rankingEnabled = false)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = Availability(enabled, holdersEnabled, rankingEnabled);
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
            capabilityAvailability: availability,
            fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases()),
            fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
            majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()),
            shareholderHoldingsMatcher: new ShareholderHoldingsMatcher(availability),
            greenValueBuyersMatcher: new GreenValueBuyersMatcher(availability));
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

    private sealed class Sources(IReadOnlyList<GreenValuationSourceRow> rows, int unmatched) : IGreenValuationSourceReader
    {
        public Task<GreenValuationSourceSet> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new GreenValuationSourceSet(rows, unmatched));
    }

    private sealed class Quotes(IReadOnlyDictionary<string, ValuationGaugeQuote> quotes) : IValuationGaugeBulkQuoteReader
    {
        public List<string> Asked { get; } = [];

        public Task<IReadOnlyDictionary<string, ValuationGaugeQuote>> ReadManyAsync(
            IReadOnlyCollection<string> isins, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Asked.AddRange(isins);
            return Task.FromResult<IReadOnlyDictionary<string, ValuationGaugeQuote>>(
                quotes.Where(pair => isins.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));
        }
    }

    private sealed class FixedScreen(GreenValuationScreenResult result) : IGreenValuationScreen
    {
        public Task<GreenValuationScreenResult> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class FixedQuery(GreenFundBuyersSource source) : IGreenValueFundBuyersQuery
    {
        public Task<GreenFundBuyersSource> ReadAsync(IReadOnlyCollection<string> isins, CancellationToken cancellationToken) =>
            Task.FromResult(source);
    }

    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class Observer : IGreenValueBuyersObserver
    {
        public List<GreenValueBuyersAnswerLog> Logs { get; } = [];
        public void Answered(GreenValueBuyersAnswerLog answer) => Logs.Add(answer);
    }

    private sealed class Resolver(CanonicalQueryEntity? entity) : ICanonicalQueryEntityResolver
    {
        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(interpretation.EntityMentions.FirstOrDefault()?.Text, cancellationToken);

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) =>
            Task.FromResult<EntityResolutionResult>(entity is null
                ? new EntityResolutionResult.NotFound(mention ?? string.Empty)
                : new EntityResolutionResult.Resolved(entity, new EntityResolutionEvidence(EntityResolutionMatchKinds.ExactTicker, 1m)));

        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(text, cancellationToken);

        public async Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            await ResolveFromInterpretationAsync(interpretation, cancellationToken) is EntityResolutionResult.Resolved resolved ? [resolved] : [];
    }

    private sealed class Aliases : IFundAliasCatalog
    {
        private static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Funds);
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
