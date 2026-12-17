using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 part B tasks 6–7: the hedge use case over a stored chain (B.1, B.2, B.4.7, AC-B01/B13/B16), the chat
/// rules and follow-ups, the executor's free questions, billing (B.4.7 credit rule) and the Persian text (B.7, OQ-410).
/// </summary>
public sealed class OptionHedge188UseCaseAndChatTests
{
    private static readonly string[] BannedWords = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UnderlyingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    // ── Use case ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Shares_GiveAChargeablePlan_PerExpiry_InDateOrder_WithinTheHolding()
    {
        var outcome = await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default);

        var a = Assert.IsType<OptionHedgeAnalysis>(outcome.Analysis);
        Assert.Equal(OptionHedgeCodes.EmptinessNone, a.Emptiness);
        Assert.True(a.IsChargeable);
        Assert.Equal(100_000, a.Holding.Shares);
        Assert.Equal("shares", a.Holding.Reading);
        Assert.Equal(a.Expiries.OrderBy(expiry => expiry.Expiry).Select(expiry => expiry.Expiry), a.Expiries.Select(expiry => expiry.Expiry));
        Assert.Equal(TradingDate.AddDays(73), a.OpenExpiry);
        Assert.Single(a.Expiries, expiry => expiry.IsOpen);
        foreach (var expiry in a.Expiries)
        {
            Assert.True(expiry.MaximumProtection.CoveredShares <= a.Holding.Shares);
            Assert.All(expiry.MaximumProtection.Legs, leg => Assert.Contains(a.Contracts, row => row.ContractSymbol == leg.ContractSymbol && row.Status == "executable"));
        }

        Assert.Contains("entry_price_can_be_added", a.Notes);
        Assert.Single(a.Unhedged);
        Assert.Equal(1_000_000_000m, a.Unhedged[0].AmountRial);
    }

    [Fact]
    public async Task TheOpenExpiry_CarriesTheScenarioOfItsMaximumProtection()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        var open = a.Expiries.Single(expiry => expiry.IsOpen);
        Assert.NotNull(open.MaximumProtection.Scenario);
        Assert.Contains(open.MaximumProtection.Scenario!, node => node.Move == -0.3m && node.DayOffset == open.DaysToExpiry);
        Assert.All(a.Expiries.Where(expiry => !expiry.IsOpen), expiry => Assert.Null(expiry.MaximumProtection.Scenario));
    }

    [Fact]
    public async Task AnAmount_IsReadAtTodaysPrice_ByDefault()
    {
        var a = (await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(null, 1_000_000_000)), default)).Analysis!;

        Assert.Equal(100_000, a.Holding.Shares);
        Assert.Equal("market_value", a.Holding.Reading);
    }

    [Fact]
    public async Task AnAmountWithAFarEntryPriceAndNoBasisWord_AsksOnce_AndTheCostReadingUsesTheEntryPrice()
    {
        var ask = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(null, 1_000_000_000), EntryPriceRial: 8_000), default);
        Assert.Equal(OptionHedgeFailure.AmountReadingNeeded, ask.Failure);

        var cost = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(null, 1_000_000_000, OptionHedgeAmountReading.AcquisitionCost), EntryPriceRial: 8_000), default);
        Assert.Equal(125_000, cost.Analysis!.Holding.Shares);
        Assert.Equal("acquisition_cost", cost.Analysis.Holding.Reading);
        Assert.Equal(2, cost.Analysis.Unhedged.Count);
    }

    [Theory]
    [InlineData(950, 9_500L)]      // toman: 9,500 rial lies in [5,000, 20,000]; 950 rial does not
    [InlineData(12_000, 12_000L)]  // rial
    [InlineData(100, null)]        // neither reading is near today's price
    [InlineData(5_000_000, null)]
    public void AUnitlessPrice_IsReadOnlyWhenExactlyOneReadingIsNearTodaysPrice(long written, long? expected)
    {
        Assert.Equal(expected, ProtectivePutHedgeUseCase.ReadUnitlessPrice(written, 10_000));
    }

    [Fact]
    public async Task AUnitlessEntryPrice_WithoutASingleReading_IsOneFreeQuestion()
    {
        var outcome = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 100, EntryPriceUnitless: true), default);

        Assert.Equal(OptionHedgeFailure.EntryPriceUnitNeeded, outcome.Failure);
    }

    [Fact]
    public async Task AUnitlessEntryPrice_WithOneReading_IsUsedInRial()
    {
        var outcome = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 950, EntryPriceUnitless: true), default);

        Assert.Equal(9_500, outcome.Analysis!.Holding.EntryPriceRial);
    }

    [Fact]
    public async Task AHorizonWithoutPuts_SaysSo()
    {
        var month = OptionComparisonIntentRules.JalaliMonthOf(TradingDate.AddDays(73));
        var farMonth = OptionComparisonIntentRules.JalaliMonthOf(TradingDate.AddDays(150));
        var other = Enumerable.Range(1, 12).First(candidate => candidate != month && candidate != farMonth);

        var outcome = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), JalaliExpiryMonths: [other]), default);
        var kept = await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), JalaliExpiryMonths: [month]), default);

        Assert.Equal(OptionHedgeFailure.NoExpiryInHorizon, outcome.Failure);
        Assert.Single(kept.Analysis!.Expiries);
    }

    [Fact]
    public async Task AStaleBook_IsNoHedge_AndNotChargeable()
    {
        var outcome = await UseCase(Snapshot(orderBookObservedAt: ObservedAt.AddDays(-3))).ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default);

        Assert.Equal(OptionHedgeCodes.EmptinessNoCurrentBook, outcome.Analysis!.Emptiness);
        Assert.False(outcome.Analysis.IsChargeable);
        Assert.All(outcome.Analysis.Contracts, row => Assert.Equal("stale_book", row.Status));
    }

    [Fact] // BUG-143 (owner, اخابر 2026-12-10): the only put offers are above the strike.
    public async Task OnlyImplausibleAsks_AreSetAside_AndSaidSo_NotChargeable()
    {
        var near = TradingDate.AddDays(73);
        var snapshot = Snapshot(contracts:
        [
            Put("طمخا1001", 600m, near, (100_000m, 10)),
            Put("طمخا1002", 9_000m, near, (9_500m, 5))
        ]);

        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        Assert.Equal(OptionHedgeCodes.EmptinessOnlyImplausibleAsks, a.Emptiness);
        Assert.False(a.IsChargeable);
        Assert.All(a.Contracts, row => Assert.Equal(OptionHedgeCodes.RowImplausibleAsk, row.Status));
        Assert.Contains("عرضهٔ قابل استفاده ندارند", OptionHedgeTextComposer.Compose(a));
    }

    [Fact] // BUG-143: an implausible level of a put never reaches the optimizer; its plausible levels do.
    public async Task AnImplausibleLevel_IsDropped_ThePlausibleLevelsStay()
    {
        var near = TradingDate.AddDays(73);
        var snapshot = Snapshot(contracts: [Put("طمخا1002", 10_000m, near, (700m, 50), (12_000m, 80))]);

        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        Assert.Equal(OptionHedgeCodes.EmptinessNone, a.Emptiness);
        var row = Assert.Single(a.Contracts);
        Assert.Equal("executable", row.Status);
        Assert.Equal(50, row.AskDepth);
        Assert.All(a.Expiries.SelectMany(expiry => expiry.MaximumProtection.Legs), leg => Assert.True(leg.Contracts <= 50));
    }

    [Fact] // BUG-143: plausible asks that still cannot lower the loss keep their own (reworded) reason.
    public async Task PlausibleButTooDearAsks_AreNoPutLowersLoss()
    {
        var near = TradingDate.AddDays(73);
        var snapshot = Snapshot(contracts: [Put("طمخا1002", 9_000m, near, (8_995m, 50))]);

        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        Assert.Equal(OptionHedgeCodes.EmptinessNoPutLowersLoss, a.Emptiness);
        Assert.Contains("کف زیان را پایین نمی‌آورد", OptionHedgeTextComposer.Compose(a));
    }

    [Fact]
    public async Task AHoldingBelowOneContract_IsNoHedge_AndNotChargeable()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(500)), default)).Analysis!;

        Assert.Equal(OptionHedgeCodes.EmptinessHoldingBelowOneContract, a.Emptiness);
        Assert.False(a.IsChargeable);
    }

    [Fact]
    public async Task AnUnknownSymbol_HasNoOptionContracts()
    {
        var outcome = await new ProtectivePutHedgeUseCase(new FakeReader(null), Calculator(), new OptionHedgeOptions(),
                new LocalHedgePlanner(new BranchAndBoundHedgeSolver(), new OptionHedgeOptions(), TimeProvider.System), TimeProvider.System)
            .ExecuteAsync(new OptionHedgeQuery("وبملت", new OptionHedgeHolding(1_000)), default);

        Assert.Equal(OptionHedgeFailure.NoOptionContracts, outcome.Failure);
    }

    // ── Intent rules ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("پوشش ریسک اخابر", "اخابر")]
    [InlineData("هج سهم اخابر", "اخابر")]
    [InlineData("hedge اخابر", "اخابر")]
    [InlineData("بیمه‌ی سهام اخابر", "اخابر")]
    [InlineData("چطور ریسک اخابر را با اختیار فروش پوشش بدهم؟", "اخابر")]
    public void HedgeWords_RouteWithTheUnderlying(string message, string symbol)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(symbol, match.SymbolText);
        Assert.True(match.Strong);
        Assert.False(match.Spec.HasHolding);
        Assert.Equal(OptionAnalyticsCapability.HedgeCode, OptionHedgeIntentRules.ToRequest(match.SymbolText, match.Spec).CapabilityCode);
    }

    [Fact]
    public void AFullQuestion_ReadsEveryInput()
    {
        var match = OptionHedgeIntentRules.TryMatch(
            "پوشش ریسک ۱۰۰ هزار سهم فملی با قیمت خرید ۵۰۰۰ تومان، بودجه ۵ میلیون تومان، حداکثر ۱۰٪ زیان، سررسید اسفند")!;

        Assert.Equal("فملی", match.SymbolText);
        Assert.Equal(100_000, match.Spec.Shares);
        Assert.Equal(50_000, match.Spec.EntryPrice!.Rial);
        Assert.Equal(50_000_000, match.Spec.Budget!.Rial);
        Assert.Equal(10m, match.Spec.LossPercent);
        Assert.Equal([12], match.Spec.ExpiryMonths!);
        Assert.Null(match.Spec.PendingQuestion());
    }

    [Theory]
    [InlineData("۱۰۰ هزار سهم فملی دارم؛ با اختیار فروش جلوی ضرر را بگیرم", "فملی")]
    [InlineData("برای سهام اخابرم که دارم با پوت از ریزش محافظت کنم", "اخابرم")]
    public void APutAProtectionWordAndAHolding_Route(string message, string symbol)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(symbol, match.SymbolText);
        Assert.False(match.Strong);
    }

    [Fact]
    public void AnAmountWithItsUnit_IsTheHolding_AndABoughtAmountIsAtCost()
    {
        var value = OptionHedgeIntentRules.TryMatch("پوشش ریسک ۵۰ میلیون تومان فملی")!;
        var cost = OptionHedgeIntentRules.TryMatch("هج ۵۰ میلیون تومان فملی خریدم")!;

        Assert.Equal(500_000_000, value.Spec.Amount!.Rial);
        Assert.Null(value.Spec.Reading);
        Assert.Equal(500_000_000, cost.Spec.Amount!.Rial);
        Assert.Equal(OptionHedgeAmountReading.AcquisitionCost, cost.Spec.Reading);
        Assert.Equal(OptionHedgeQuestion.EntryForCost, cost.Spec.PendingQuestion());
    }

    [Fact]
    public void ABoughtPriceAfterTheHolding_IsTheEntryPrice()
    {
        var match = OptionHedgeIntentRules.TryMatch("هج ۲۰۰ هزار سهم فملی که ۵۰۰۰ تومان خریدم")!;

        Assert.Equal(200_000, match.Spec.Shares);
        Assert.Equal(50_000, match.Spec.EntryPrice!.Rial);
    }

    [Fact]
    public void AUnitlessAmount_IsAskedOnce()
    {
        var match = OptionHedgeIntentRules.TryMatch("پوشش ریسک ۵۰ میلیون فملی")!;

        Assert.Equal(OptionHedgeMoneyUnit.None, match.Spec.Amount!.Unit);
        Assert.Equal(OptionHedgeQuestion.AmountUnit, match.Spec.PendingQuestion());
        Assert.Equal(500_000_000, match.Spec.FollowedBy(OptionHedgeIntentRules.TryMatchFollowUp("تومان")!).Amount!.Rial);
        Assert.Equal(50_000_000, match.Spec.FollowedBy(OptionHedgeIntentRules.TryMatchFollowUp("سهم")!).Shares);
    }

    [Theory]
    [InlineData("اختیار فروش اخابر")]
    // «کدام اختیار فروش اخابر را بخرم» is a hedge question since the owner's ask of 2026-12-08 (HedgeInputForm188Tests).
    [InlineData("بهترین اختیار فروش برای اخابر")]
    [InlineData("نمادهای دارای اختیار فروش")]
    [InlineData("سود و زیان طمخا9021 در سررسید")]
    [InlineData("پوشش ریسک پرتفوی")]
    [InlineData("پوشش ریسک طمخا9021")]
    [InlineData("اخابر ضرر داده؟")]
    public void OtherWordings_KeepTheirRoutes(string message)
    {
        Assert.Null(OptionHedgeIntentRules.TryMatch(message));
    }

    [Theory]
    [InlineData("۱۰۰ هزار سهم")]
    [InlineData("با بودجه‌ی ۵ میلیون تومان")]
    [InlineData("فقط سررسید اسفند")]
    [InlineData("قیمت خرید ۵۰۰۰ تومان")]
    [InlineData("حداکثر ۱۰٪ زیان")]
    [InlineData("ارزش روز")]
    [InlineData("ریال")]
    public void ShortFollowUps_AreHedgeInputs(string message)
    {
        var spec = OptionHedgeIntentRules.TryMatchFollowUp(message);

        Assert.NotNull(spec);
        Assert.False(spec.IsEmpty);
    }

    [Theory]
    [InlineData("نوسان اخابر")]
    [InlineData("دلتاش چقدره؟")]
    [InlineData("سلام")]
    [InlineData("فولاد چطوره")]
    public void OtherShortMessages_AreNotHedgeFollowUps(string message)
    {
        Assert.Null(OptionHedgeIntentRules.TryMatchFollowUp(message));
    }

    // BUG-139: the production messages of 2026-12-09 after «پوشش ریسک اخابر».
    [Fact]
    public void APriceRightAfterTheHolding_IsTheEntryPrice_InAFollowUp()
    {
        var spec = OptionHedgeIntentRules.TryMatchFollowUp("2000000 سهم روی قیمت 99 تومان");

        Assert.NotNull(spec);
        Assert.Null(spec.Problem);
        Assert.Equal(2_000_000, spec.Shares);
        Assert.Equal(990, spec.EntryPrice!.Rial);
    }

    [Fact]
    public void APriceWithoutAHolding_IsStillTheHolding()
    {
        var spec = OptionHedgeIntentRules.TryMatchFollowUp("قیمت ۵۰ میلیون تومان")!;

        Assert.Equal(500_000_000, spec.Amount!.Rial);
        Assert.Null(spec.EntryPrice);
    }

    [Fact]
    public void AFollowUpNamingTheSameUnderlying_IsAFollowUp()
    {
        const string message = "2 میلیون سهم اخابر قیمت خرید 99 تومان";

        Assert.Null(OptionHedgeIntentRules.TryMatchFollowUp(message));
        var spec = OptionHedgeIntentRules.TryMatchFollowUpNaming(message, "اخابر");

        Assert.NotNull(spec);
        Assert.Equal(2_000_000, spec.Shares);
        Assert.Equal(990, spec.EntryPrice!.Rial);
    }

    [Fact]
    public void ABoughtHoldingWithAPrice_ReadsTheEntryPrice()
    {
        // Production, 2026-12-09: the price after «خریدم به قیمت» was an unplaced number, so the question left the hedge.
        var match = OptionHedgeIntentRules.TryMatch("75000 واحد صندوق اهرم خریدم به قیمت 115000 میخوام بیمه کنم");

        Assert.NotNull(match);
        Assert.Null(match.Spec.Problem);
        Assert.Equal(75_000, match.Spec.Shares);
        Assert.Equal(115_000L, match.Spec.EntryPrice!.Written);
        Assert.Equal("صندوق اهرم", match.SymbolText);
    }

    [Theory]
    [InlineData("2 میلیون سهم فملی قیمت خرید 99 تومان")]
    [InlineData("نوسان اخابر")]
    [InlineData("اخابر")]
    public void AnotherSymbolOrNoInput_IsNotAFollowUpOfTheHedge(string message)
    {
        Assert.Null(OptionHedgeIntentRules.TryMatchFollowUpNaming(message, "اخابر"));
    }

    [Fact]
    public void AFollowUp_KeepsTheEarlierInputs_AndReplacesWhatItNames()
    {
        var earlier = OptionHedgeIntentRules.TryMatch("پوشش ریسک ۱۰۰ هزار سهم فملی با قیمت خرید ۵۰۰۰ تومان")!.Spec;

        var budget = earlier.FollowedBy(OptionHedgeIntentRules.TryMatchFollowUp("با بودجه ۵ میلیون تومان")!);
        var month = budget.FollowedBy(OptionHedgeIntentRules.TryMatchFollowUp("فقط سررسید اسفند")!);

        Assert.Equal(100_000, month.Shares);
        Assert.Equal(50_000, month.EntryPrice!.Rial);
        Assert.Equal(50_000_000, month.Budget!.Rial);
        Assert.Equal([12], month.ExpiryMonths!);
    }

    [Fact]
    public void TheSlot_RoundTripsEveryInput()
    {
        var spec = new OptionHedgeSpec(
            Amount: new OptionHedgeMoney(1.5m, OptionHedgeMoneyUnit.Toman),
            Reading: OptionHedgeAmountReading.AcquisitionCost,
            EntryPrice: new OptionHedgeMoney(950, OptionHedgeMoneyUnit.None),
            Budget: new OptionHedgeMoney(5_000_000, OptionHedgeMoneyUnit.Rial),
            LossAmount: new OptionHedgeMoney(2_000_000, OptionHedgeMoneyUnit.Toman),
            LossBaseline: HedgeBaseline.Entry,
            ExpiryMonths: [12, 1]);
        var request = OptionHedgeIntentRules.ToRequest("فملی", spec);

        var parsed = OptionHedgeSpec.Parse(request.SlotValue);

        Assert.StartsWith("kind=hedge;", request.SlotValue);
        Assert.Equal(spec.SlotParts, parsed.SlotParts);
        Assert.Equal(spec.Amount, parsed.Amount);
        Assert.Equal(HedgeBaseline.Entry, parsed.LossBaseline);
    }

    [Fact]
    public void TheQuery_CarriesAUnitlessPriceAsWritten()
    {
        var query = new OptionHedgeSpec(Shares: 1_000, EntryPrice: new OptionHedgeMoney(950, OptionHedgeMoneyUnit.None)).ToQuery("فملی");

        Assert.True(query.EntryPriceUnitless);
        Assert.Equal(950, query.EntryPriceRial);
    }

    // ── Executor and billing ─────────────────────────────────────────────────

    [Fact]
    public async Task AMissingHolding_IsOneFreeQuestion_WithoutRunningTheOptimizer()
    {
        var useCase = new CountingUseCase(UseCase());
        var executor = new OptionHedgeCapabilityExecutor(useCase, Resolver());

        var result = await executor.ExecuteAsync(Frame("اخابر", "kind=hedge;qty=1"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.ClarificationRequired, result.Status);
        var question = Assert.IsType<OptionHedgeClarification>(result.Payload);
        Assert.Equal(OptionHedgeQuestion.Holding, question.Question);
        Assert.Contains("چند سهم", OptionHedgeTextComposer.Question(question));
        Assert.Equal(0, useCase.Calls);
        Assert.Null(OptionAnalyticsBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public async Task AHedge_SettlesAtThreeCredits_AndHoldsThemBeforeRunning()
    {
        var executor = new OptionHedgeCapabilityExecutor(UseCase(), Resolver());

        var result = await executor.ExecuteAsync(Frame("اخابر", "kind=hedge;qty=1;sh=100000"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        var payload = Assert.IsType<OptionAnalytics>(result.Payload);
        Assert.Equal(OptionAnalyticsKind.Hedge, payload.Kind);
        Assert.True(payload.HasFigures());
        var status = SemanticBillingCompletionStatus.For(result);
        Assert.Equal(OptionAnalyticsBillingPolicy.HedgeAnsweredStatus, status);
        Assert.Equal(3m, OptionAnalyticsBillingPolicy.FixedCredits(status));
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.VolatilityAnsweredStatus));
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.ScenarioAnsweredStatus));
        Assert.Equal(3m, OptionAnalyticsBillingPolicy.HedgeRequiredCredits(Frame("اخابر", "kind=hedge;qty=1;sh=100000")));
        Assert.Null(OptionAnalyticsBillingPolicy.HedgeRequiredCredits(Frame("اخابر", "kind=hedge")));
    }

    [Fact]
    public async Task ANoHedgeAnswer_IsFree()
    {
        var executor = new OptionHedgeCapabilityExecutor(UseCase(), Resolver());

        var result = await executor.ExecuteAsync(Frame("اخابر", "kind=hedge;qty=1;sh=500"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(result));
    }

    [Fact]
    public async Task ASymbolWithoutPuts_IsOneFreeSentence()
    {
        var executor = new OptionHedgeCapabilityExecutor(
            new ProtectivePutHedgeUseCase(new FakeReader(null), Calculator(), new OptionHedgeOptions(), new LocalHedgePlanner(new BranchAndBoundHedgeSolver(), new OptionHedgeOptions(), TimeProvider.System), TimeProvider.System),
            Resolver());

        var result = await executor.ExecuteAsync(Frame("اخابر", "kind=hedge;qty=1;sh=1000"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        var unavailable = Assert.IsType<OptionHedgeUnavailable>(result.Payload);
        Assert.Contains("اختیار فروش قابل معامله‌ای نیست", OptionHedgeTextComposer.Unavailable(unavailable));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(result));
    }

    [Fact]
    public void Billing_SelectsTheDefaultOperation()
    {
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(OptionAnalyticsCapability.HedgeCode, "پوشش ریسک اخابر"));
    }

    // ── Text (B.7, B.4.7, OQ-410) ───────────────────────────────────────────

    [Fact]
    public async Task TheText_OpensWithTheVerdict_ThenThePlanAndTheDrops_WithoutTheZeroPriceLoss()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Hedge, Hedge: a));
        var lines = text.Split('\n');

        Assert.Equal("پوشش ریسک ۱۰۰٬۰۰۰ سهم اخابر با اختیار فروش", lines[0]);
        Assert.StartsWith("قیمت امروز ۱۰٬۰۰۰ ریال · ارزش ۱۰۰ میلیون تومان", lines[1]);
        // Change hedge-cost-and-wording D1–D2: protection verdict, then the cost level, then the fair-price reference.
        Assert.StartsWith("✓ قدرت پوشش: مؤثر، تا سررسید ۲۱ بهمن ۱۴۰۵ (۷۳ روز).", lines[3]);
        Assert.Equal("هزینهٔ پوشش: معقول (معادل سالانه ۲۷٪، آستانه ۳۰٪). قیمت این اختیارها حدود ۱۶۲٪ بالاتر از ارزش نظری با نوسان ۹۰روزهٔ ۳۳٪ است. نوسان ضمنی قیمت عرضهٔ آن‌ها ۵۸٪ است.", lines[4]);
        // Change hedge-answer-clarity D1: the reason of the default expiry follows the verdict.
        Assert.Equal("این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده است که پوشش آن مؤثر و هزینه‌اش معقول است.", lines[5]);
        Assert.StartsWith("خرید: ۶۰ قرارداد طمخا1002 (اعمال ۱۰٬۰۰۰ ریال، ۷۰۰ تا ۷۶۰ ریال) + ۴۰ قرارداد طمخا1001", lines[6]);
        // D4: cash today, the maximum loss at expiry and the loss if unchanged are three separate figures.
        Assert.StartsWith("پول لازم امروز ", lines[7]);
        Assert.Contains("حداکثر زیان در سررسید", lines[7]);
        Assert.Contains("معادل سالانه ۲۷٪، اگر همین پوشش با همین قیمت تمدید شود", text);
        Assert.Contains("اگر قیمت تا سررسید بیش از ۹٫۷٪ پایین بیاید، زیان شما با پوشش کمتر از حالت بدون پوشش است.", text);
        Assert.DoesNotContain("سود می‌دهد", text);
        Assert.Contains("زیان اگر قیمت ثابت بماند ۵٫۴۷ میلیون تومان", text);
        Assert.Contains("نسبت به قیمت امروز و به شرط اعمال و تسویهٔ موفق", text);
        Assert.Contains("سهام تحت پوشش ۱۰۰٪ (تعداد تحت پوشش، نه حذف زیان)", text);
        Assert.Contains("ریزش ۳۰٪: بدون پوشش زیان ۳۰ میلیون تومان", text);
        Assert.Contains("سررسیدهای دیگر: ۸ اردیبهشت مؤثر", text);
        Assert.EndsWith(OptionHedgeWording.Footer, text);
        Assert.DoesNotContain("صفر", text);
        Assert.DoesNotContain("بهینه", text);
        Assert.All(BannedWords, word => Assert.DoesNotContain(word, text));
        // Change «hedge-profiles-and-explainability» (AC-8): the profiles add at most three lines to the earlier 20.
        Assert.Contains("«حداکثر محافظت»: ۳۰ قرارداد طمخا1003 + ۷۰ قرارداد طمخا1002 · پول لازم امروز ۹٫۲۳ میلیون تومان", text);
        Assert.Contains("«کم‌هزینه»: ۲۷ قرارداد طمخا1002 + ۷۳ قرارداد طمخا1001", text);
        Assert.True(lines.Length <= 23, text);
    }

    [Fact]
    public async Task TheText_AnswersCapitalAndProfitSeparately_WithAnEntryPrice()
    {
        var below = OptionHedgeTextComposer.Compose((await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 8_000), default)).Analysis!);
        var above = OptionHedgeTextComposer.Compose((await UseCase().ExecuteAsync(
            new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 12_000), default)).Analysis!);

        Assert.Contains("با قیمت خرید ۸٬۰۰۰ ریال:", below);
        Assert.Contains(OptionHedgeWording.CapitalByMainPlan, below);
        Assert.Contains("حفظ سود فعلی (۲۰ میلیون تومان): با همین پوشش در بدترین حالت دست‌کم ۵۰٪ آن می‌ماند؛ حفظ کامل آن ممکن نیست.", below);
        Assert.Contains("حفظ اصل سرمایه: در این سررسید ممکن نیست؛ کمترین زیان ممکن نسبت به قیمت خرید ۲۶٫۸ میلیون تومان.", above);
        Assert.Contains(OptionHedgeWording.NoProfit, above);
    }

    [Fact]
    public async Task TheText_ForNoEffectiveHedge_GivesTheReasonsWithTheirFigures()
    {
        var snapshot = Snapshot(contracts: [Put("طمخا1009", 7_000m, TradingDate.AddDays(73), (100m, 200))]);
        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        var text = OptionHedgeTextComposer.Compose(a);

        Assert.Contains("✕ در شرایط فعلی پوشش مؤثری برای اخابر نیست.", text);
        Assert.Contains("کف قیمت مؤثر", text);
        Assert.Contains("زیر قیمت امروز است (آستانه ۲۰٪)", text);
        Assert.Contains("بیشترین کاهش زیان در سررسید", text);
        Assert.DoesNotContain("خرید:", text);
    }

    [Fact]
    public async Task APartialCover_StatesNoWorstCaseFromTheZeroPrice()
    {
        var snapshot = Snapshot(contracts:
        [
            Put("طمخا1009", 7_000m, TradingDate.AddDays(73), (100m, 200)),
            Put("طمخا1002", 10_000m, TradingDate.AddDays(30), (700m, 50))
        ]);
        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 8_000), default)).Analysis!;

        var shown = a.Insight!.Expiries.Single(expiry => expiry.Expiry == a.Insight.DisplayExpiry);
        Assert.Equal("limited", shown.Verdict);
        Assert.Equal(0.5m, shown.MainPlan!.Coverage);
        Assert.Null(shown.Entry!.Profit!.KeptByMainPlan);
        Assert.Null(shown.Entry.Capital.MinimumLossRial);
        var text = OptionHedgeTextComposer.Compose(a);
        Assert.Contains("◐ قدرت پوشش: محدود", text);
        Assert.Contains("هزینهٔ پوشش: بالا (معادل سالانه ۴۳٪، آستانه ۳۰٪).", text);
        Assert.Contains("سهام تحت پوشش ۵۰٪", text);
        Assert.Contains("حفظ سود فعلی (۲۰ میلیون تومان): حفظ کامل آن ممکن نیست.", text);
        Assert.Contains(OptionHedgeWording.CapitalNotPossibleNoFigure, text);
    }

    [Theory]
    [InlineData(54_654_600, "۵٫۴۷ میلیون تومان")]
    [InlineData(1_000_000_000, "۱۰۰ میلیون تومان")]
    [InlineData(9_997_000, "۱ میلیون تومان")]
    [InlineData(12_345_678_900, "۱٫۲۳ میلیارد تومان")]
    [InlineData(5_000, "۵۰۰ تومان")]
    public void Totals_AreTomanWithThreeSignificantDigits(long rial, string expected) =>
        Assert.Equal(expected, OptionHedgeTextComposer.Toman(rial));

    [Theory]
    [InlineData(0.0966, "۹٫۷٪")]
    [InlineData(0.2733, "۲۷٪")]
    [InlineData(0.0003, "کمتر از ۰٫۱٪")]
    [InlineData(0, "۰٪")]
    public void Percents_HaveOneDecimalBelowTen(double fraction, string expected) =>
        Assert.Equal(expected, OptionHedgeTextComposer.Percent((decimal)fraction));

    [Fact]
    public async Task AnEmptyCase_SaysWhy_WithoutAHedge()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(500)), default)).Analysis!;

        var text = OptionHedgeTextComposer.Compose(a);

        Assert.Contains(OptionHedgeWording.Emptiness[OptionHedgeCodes.EmptinessHoldingBelowOneContract], text);
        Assert.DoesNotContain(OptionHedgeWording.Footer, text);
    }

    [Fact]
    public void EveryFixedText_IsNeutral_AndQuestionsNameTheUnderlying()
    {
        Assert.All(OptionHedgeWording.All, text => Assert.All(BannedWords, word => Assert.DoesNotContain(word, text)));
        Assert.DoesNotContain(OptionHedgeWording.All, text => text.Contains("تضمین", StringComparison.Ordinal));
        Assert.All(Enum.GetValues<OptionHedgeQuestion>().Where(question => question is not (OptionHedgeQuestion.BudgetUnit or OptionHedgeQuestion.LossUnit or OptionHedgeQuestion.Symbol or OptionHedgeQuestion.SymbolForHolding)),
            question => Assert.Contains("اخابر", OptionHedgeTextComposer.Question(new OptionHedgeClarification("اخابر", question))));
    }

    [Fact]
    public void TheGuideLine_OpensTheProtectivePutSection()
    {
        Assert.Equal("protective-put", OptionGuideLine.AnchorFor(OptionAnalyticsKind.Hedge));
    }

    // ── Dialogue gate (AC-B15: switch off keeps «اختیار فروش X» on Feature 168) ────────────────────────────

    [Theory]
    [InlineData("پوشش ریسک اخابر")]
    [InlineData("۱۰۰ هزار سهم اخابر دارم؛ با اختیار فروش جلوی ضرر را بگیرم")]
    public async Task SwitchOn_RoutesToTheHedge(string message)
    {
        var result = await RunGateAsync(message, hedge: true);

        Assert.Equal(OptionAnalyticsCapability.HedgeCode, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchOn_ThePutWordingKeepsTheFeature168Route()
    {
        var result = await RunGateAsync("اختیار فروش اخابر", hedge: true);

        Assert.Equal(OptionComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchOff_NothingRoutesToTheHedge()
    {
        var hedge = await RunGateAsync("پوشش ریسک اخابر", hedge: false);
        var put = await RunGateAsync("اختیار فروش اخابر", hedge: false);

        Assert.NotEqual(OptionAnalyticsCapability.HedgeCode, hedge.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(OptionComparisonCapability.Code, put.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task AFollowUp_AfterTheHoldingQuestion_KeepsTheUnderlyingAndAddsTheHolding()
    {
        var scope = new ConversationTaskStateScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var states = new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions());
        await states.RecordAnsweredAsync(scope, OptionAnalyticsCapability.HedgeCode,
        [
            new ConversationTaskSlot(QuerySlotType.CompanyOrSymbol, "اخابر", null, QueryValueProvenance.UserExplicit, 1m, null, 1),
            new ConversationTaskSlot(QuerySlotType.MetricSet, "kind=hedge;qty=1;ep=12000:r", null, QueryValueProvenance.UserExplicit, 1m, null, 1)
        ], Guid.Empty, "seed", default);

        var result = await RunGateAsync("۱۰۰ هزار سهم", hedge: true, states, scope);

        var frame = Assert.IsType<ValidatedQueryFrame>(result.Request.SemanticFrame);
        Assert.Equal(OptionAnalyticsCapability.HedgeCode, frame.CapabilityCode);
        Assert.Equal("اخابر", frame.Value(QuerySlotType.CompanyOrSymbol));
        var spec = OptionHedgeSpec.Parse(frame.Value(QuerySlotType.MetricSet));
        Assert.Equal(100_000, spec.Shares);
        Assert.Equal(12_000, spec.EntryPrice!.Rial);
    }

    // ── Investor-centric answer (payload v2, change investor-centric-hedge-answer) ─

    [Fact]
    public async Task TheInsight_OpensTheNearestEffectiveExpiry_WithAnEffectiveMainPlan()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        Assert.Equal(2, a.Version);
        var insight = Assert.IsType<OptionHedgeInsight>(a.Insight);
        Assert.Equal("effective", insight.Verdict);
        Assert.Equal(TradingDate.AddDays(73), insight.DisplayExpiry);
        Assert.Equal(insight.DisplayExpiry, a.OpenExpiry);
        Assert.Equal(1_000_000_000m, insight.HoldingValueRial);
        var near = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        var main = Assert.IsType<OptionHedgePlanView>(near.MainPlan);
        Assert.Equal("effective", main.Verdict);
        Assert.Empty(main.Shortfalls);
        Assert.True(main.Coverage >= insight.Policy.MinimumCoverage);
        Assert.True(main.FloorRatio >= insight.Policy.MinimumFloorRatio);
        Assert.True(main.AnnualCostRatio <= insight.Policy.MaximumAnnualCost);
        Assert.True(main.StressReduction >= insight.Policy.MinimumStressReduction);
        Assert.True(main.CostIfUnchangedRial > 0);
        Assert.True(near.ParetoPoints.Count >= 3);
        Assert.Null(near.Entry);
    }

    [Fact]
    public async Task TheMainPlanScenarios_CompareTheSameDropWithAndWithoutTheHedge()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var main = a.Insight!.Expiries.First().MainPlan!;

        Assert.Equal([0.10m, 0.20m, 0.30m, 0.50m], main.Scenarios!.Select(s => s.Drop));
        foreach (var s in main.Scenarios!)
        {
            Assert.Equal(10_000m * (1 - s.Drop), s.PriceRial);
            Assert.Equal(-100_000m * 10_000m * s.Drop, s.UnhedgedProfitLossRial);
            Assert.True(s.HedgedProfitLossRial > s.UnhedgedProfitLossRial);
            Assert.Equal(1 - s.HedgedProfitLossRial / s.UnhedgedProfitLossRial, s.Reduction, 3);
        }

        Assert.Equal(main.StressReduction, main.Scenarios!.Single(s => s.Drop == 0.30m).Reduction);
    }

    [Fact]
    public async Task ThePayoff_CoversMinusSixtyToPlusFortyPercent_WithTheKinks()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var main = a.Insight!.Expiries.First().MainPlan!;
        var payoff = main.Payoff!;

        Assert.Equal(4_000m, payoff[0].PriceRial);
        Assert.Equal(14_000m, payoff[^1].PriceRial);
        Assert.Equal(payoff.Select(point => point.PriceRial).Order(), payoff.Select(point => point.PriceRial));
        Assert.All(payoff, point => Assert.Equal(100_000m * (point.PriceRial - 10_000m), point.UnhedgedProfitLossRial));
        Assert.Contains(payoff, point => point.PriceRial % 250m != 0);
        var today = payoff.Single(point => point.PriceRial == 10_000m);
        Assert.Equal(-main.CostIfUnchangedRial, today.HedgedProfitLossRial);
        var breakeven = 10_000m * (1 - main.BreakevenDrop!.Value);
        Assert.Contains(payoff, point => Math.Abs(point.PriceRial - breakeven) < 1m && Math.Abs(point.HedgedProfitLossRial - point.UnhedgedProfitLossRial) < 1_000_000m);
    }

    [Fact]
    public async Task AnEntryBelowToday_AnswersCapitalAndProfitSeparately()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 8_000), default)).Analysis!;
        var entry = a.Insight!.Expiries.First().Entry!;

        Assert.True(entry.Capital.Possible);
        Assert.True(entry.Capital.ByMainPlan);
        Assert.Null(entry.Capital.MinimumLossRial);
        var profit = Assert.IsType<OptionHedgeProfitView>(entry.Profit);
        Assert.Equal(200_000_000m, profit.ProfitRial);
        Assert.InRange(profit.KeptByMainPlan!.Value, 0.01m, 0.99m);
        Assert.False(profit.FullPossible);
        Assert.Null(profit.Plan);
    }

    [Fact]
    public async Task AnEntryAboveToday_HasNoProfit_AndGivesTheSmallestLossWhenCapitalCannotBeKept()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000), EntryPriceRial: 12_000), default)).Analysis!;
        var entry = a.Insight!.Expiries.First().Entry!;

        Assert.Null(entry.Profit);
        Assert.False(entry.Capital.Possible);
        Assert.False(entry.Capital.ByMainPlan);
        Assert.Null(entry.Capital.Plan);
        Assert.True(entry.Capital.MinimumLossRial > 200_000_000m);
    }

    [Fact]
    public async Task OnlyFarPuts_AreNoEffectiveHedge_WithReasons_AndKeepTheEngineResults()
    {
        var near = TradingDate.AddDays(73);
        var snapshot = Snapshot(contracts: [Put("طمخا1009", 7_000m, near, (100m, 200))]);

        var a = (await UseCase(snapshot).ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;

        Assert.Equal(OptionHedgeCodes.EmptinessNone, a.Emptiness);
        Assert.Equal("not_effective", a.Insight!.Verdict);
        Assert.Null(a.Insight.DisplayExpiry);
        Assert.Equal(near, a.OpenExpiry);
        var expiry = Assert.Single(a.Insight.Expiries);
        Assert.Null(expiry.MainPlan);
        Assert.NotNull(expiry.Strongest);
        Assert.Contains(expiry.Shortfalls, shortfall => shortfall.Code == "far_strike" && shortfall.Value < shortfall.Threshold);
        Assert.Empty(expiry.ParetoPoints);
        Assert.NotEmpty(a.Expiries.Single().MaximumProtection.Legs);
    }

    [Fact]
    public async Task NoHedge_HasTheVerdictNone()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(500)), default)).Analysis!;

        Assert.Equal("none", a.Insight!.Verdict);
        Assert.Null(a.Insight.DisplayExpiry);
    }

    // ── Change hedge-answer-clarity (BUG-130): a fund underlying shaped like the owner's اهرم answer ─────────────

    /// <summary>
    /// 10,000 units of a fund at 111,000 rial; an 8-day expiry and a 43-day one with in-the-money puts. Test data only
    /// (the owner's answer had 25 Azar / 30 Dey); nothing in the code depends on these figures. With
    /// <c>HEDGE_FIXTURE_OUT</c> set, the payload is written for the web tests
    /// (src/frontend/src/components/app/__tests__/fixtures/option-hedge-v2-fund-clarity.json).
    /// </summary>
    private static OptionMarketSnapshot FundSnapshot()
    {
        var near = TradingDate.AddDays(8);
        var later = TradingDate.AddDays(43);
        return new OptionMarketSnapshot(
            "اهرم",
            "IRT1AHRM0001",
            new OptionUnderlyingQuote(111_000m, TradingDate, ObservedAt),
            [near, later],
            [
                Put("طهرم1001", 112_000m, near, (1_500m, 6), (1_900m, 10)),
                Put("طهرم2001", 128_000m, later, (22_000m, 4), (23_200m, 10)),
                Put("طهرم2002", 116_000m, later, (7_600m, 3), (8_400m, 10)),
                Put("طهرم2003", 108_000m, later, (2_300m, 10)),
                Put("طهرم2004", 100_000m, later, (700m, 10))
            ],
            ObservedAt,
            ObservedAt,
            UnderlyingId);
    }

    private static ProtectivePutHedgeUseCase FundUseCase() =>
        new(new FakeReader(FundSnapshot()), Calculator(111_000m), new OptionHedgeOptions(),
            new LocalHedgePlanner(new BranchAndBoundHedgeSolver(), new OptionHedgeOptions(), TimeProvider.System), TimeProvider.System);

    [Fact]
    public async Task FundAnswer_ExplainsTheExpiry_SeparatesCashFromLoss_AndSaysUnits()
    {
        var a = (await FundUseCase().ExecuteAsync(new OptionHedgeQuery("اهرم", new OptionHedgeHolding(10_000)), default)).Analysis!;
        var insight = a.Insight!;

        Assert.Equal(OptionUnderlyingClass.FundUnit, a.UnderlyingClass);
        Assert.Equal(TradingDate.AddDays(43), insight.DisplayExpiry);
        Assert.NotNull(insight.DisplayReason);
        Assert.Equal(HedgePresentation.MinimumDisplayDays, insight.MinimumDisplayDays);
        var near = insight.Expiries.Single(expiry => expiry.DaysToExpiry == 8);
        Assert.NotNull(near.MainPlan);

        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        foreach (var plan in new[] { shown.MainPlan! }.Concat(shown.Alternatives).Append(near.MainPlan!))
        {
            var cash = plan.CashBreakdown!;
            Assert.InRange(cash.PremiumRial + cash.TradeFeeRial - plan.CashRial, -2m, 2m);
            Assert.InRange(cash.PremiumRial + cash.TradeFeeRial - (cash.ExerciseValueRial - cash.ExerciseCostsRial) - plan.CostIfUnchangedRial, -3m, 3m);
            Assert.Equal(plan.Shortfalls, plan.Reasons!.Select(reason => reason.Code));
        }

        var text = OptionHedgeTextComposer.Compose(a);
        Assert.StartsWith("پوشش ریسک ۱۰٬۰۰۰ واحد صندوق اهرم با اختیار فروش", text);
        Assert.Contains("این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده است", text);
        Assert.Contains("سررسید کوتاه‌تر ", text);
        Assert.Contains("پول لازم امروز", text);
        Assert.Contains("حداکثر زیان در سررسید", text);
        Assert.Contains("واحدهای صندوق تحت پوشش", text);
        Assert.DoesNotContain(" سهم اهرم", text);
        Assert.All(BannedWords, word => Assert.DoesNotContain(word, text));
        Assert.DoesNotContain("بهتر", text);
        Assert.DoesNotContain("بدتر", text);

        if (Environment.GetEnvironmentVariable("HEDGE_FIXTURE_OUT") is { Length: > 0 } path)
        {
            var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(a, options));
        }
    }

    // Change «hedge-targets» (BUG-131): 10,000 units of اهرم bought at 120,000 (today 111,000), loss target from entry.
    private static Task<OptionHedgeOutcome> TargetAnswer(long budgetRial, decimal percent) =>
        FundUseCase().ExecuteAsync(new OptionHedgeQuery("اهرم", new OptionHedgeHolding(10_000), 120_000, budgetRial,
            new OptionHedgeLossLimitInput(percent, null, HedgeBaseline.Entry)), default);

    [Fact]
    public async Task TargetMetWithinBudget_IsTheMainPlan_AndTheShownExpiry()
    {
        var a = (await TargetAnswer(10_000_000, 20m)).Analysis!;
        var insight = a.Insight!;

        Assert.Equal(OptionHedgeDisplayReasons.NearestMeetingTarget, insight.DisplayReason);
        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        Assert.Equal(OptionHedgeTargetStatuses.Met, shown.Target!.Status);
        Assert.Equal(shown.Target.TargetPlan!.Legs, shown.MainPlan!.Legs);
        Assert.True(shown.MainPlan.CashRial <= 10_000_000);
        var loss = shown.MainPlan.WorstCase.Single(outcome => outcome.Baseline == OptionHedgeCodes.Entry);
        Assert.True(loss.PercentOfBaseline <= 0.20m, loss.ToString());
        Assert.Equal(0.075m, insight.Targets!.BaselineLossToday);

        var text = OptionHedgeTextComposer.Compose(a);
        Assert.Contains("هدف شما: حداکثر زیان ۲۰٪ نسبت به قیمت خرید ۱۲۰٬۰۰۰ ریال · بودجه ۱ میلیون تومان", text);
        Assert.Contains("قیمت امروز ۷٫۵٪ زیر قیمت خرید است", text);
        Assert.Contains("در این سررسید برآورده می‌شود: پول لازم امروز", text);
        Assert.Contains("که هدف شما در آن برآورده می‌شود", text);
        Assert.All(BannedWords, word => Assert.DoesNotContain(word, text));
        await WriteFixtureAsync(a, "HEDGE_TARGETS_MET_OUT");
    }

    [Fact]
    public async Task TargetAboveBudget_SaysTheBudgetLoss_AndWhatTheTargetNeeds()
    {
        var a = (await TargetAnswer(10_000_000, 15m)).Analysis!;
        var insight = a.Insight!;
        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);

        Assert.Equal(OptionHedgeTargetStatuses.MetAboveBudget, shown.Target!.Status);
        Assert.Equal("budget", shown.MainPlan!.Kind);
        Assert.True(shown.Target.TargetPlan!.CashRial > 10_000_000);
        var text = OptionHedgeTextComposer.Compose(a);
        Assert.Contains("با بودجهٔ ۱ میلیون تومان حداکثر زیان در سررسید", text);
        Assert.Contains("برای رسیدن به هدف پول لازم امروز", text);
        Assert.Contains("بیشتر از بودجه", text);
        await WriteFixtureAsync(a, "HEDGE_TARGETS_ABOVE_OUT");
    }

    [Fact]
    public async Task UnreachableTarget_SaysTheLowestLoss_AndThatNoExpiryMeetsIt()
    {
        var a = (await TargetAnswer(50_000_000, 5m)).Analysis!;

        Assert.All(a.Insight!.Expiries.Where(expiry => expiry.Target is not null),
            expiry => Assert.Equal(OptionHedgeTargetStatuses.Unreachable, expiry.Target!.Status));
        var text = OptionHedgeTextComposer.Compose(a);
        Assert.Contains("در این سررسید با هیچ ترکیبی به هدف نمی‌رسد؛ کمترین زیان ممکن", text);
        Assert.Contains("در هیچ سررسیدی هدف شما در بودجه برآورده نمی‌شود.", text);
    }

    [Fact]
    public async Task ASmallBudget_WithNoUsefulPlan_StillAnswersTheTarget()
    {
        var a = (await TargetAnswer(2_000_000, 15m)).Analysis!;

        Assert.Null(a.Insight!.DisplayExpiry);
        var text = OptionHedgeTextComposer.Compose(a);
        Assert.Contains("هدف شما: حداکثر زیان ۱۵٪", text);
        Assert.Contains("برای رسیدن به هدف پول لازم امروز", text);
    }

    private static async Task WriteFixtureAsync(OptionHedgeAnalysis a, string variable)
    {
        if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } path) return;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
        await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(a, options));
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    private static ProtectivePutHedgeUseCase UseCase(OptionMarketSnapshot? snapshot = null) =>
        new(new FakeReader(snapshot ?? Snapshot()), Calculator(), new OptionHedgeOptions(), new LocalHedgePlanner(new BranchAndBoundHedgeSolver(), new OptionHedgeOptions(), TimeProvider.System), TimeProvider.System);

    private static OptionAnalyticsCalculator Calculator(decimal price = 10_000m)
    {
        var states = new FixedStates(new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.Allowed, new DailyPriceBand(price * 0.95m, price * 1.05m))
        });
        return new OptionAnalyticsCalculator(
            new FixedSeries(Closes(91, price)), states, new OptionAnswersOptions(), new FixedRate(new DateOnly(2026, 11, 1), 0.415m));
    }

    private static OptionMarketSnapshot Snapshot(DateTimeOffset? orderBookObservedAt = null, IReadOnlyList<OptionMarketContract>? contracts = null)
    {
        var near = TradingDate.AddDays(73);
        var far = TradingDate.AddDays(150);
        return new OptionMarketSnapshot(
            "اخابر",
            "IRO1MKBT0001",
            new OptionUnderlyingQuote(10_000m, TradingDate, ObservedAt),
            contracts is null ? [near, far] : contracts.Select(contract => contract.ExpiryDate).Distinct().Order().ToList(),
            contracts ??
            [
                Put("طمخا1001", 9_000m, near, (300m, 40), (320m, 60)),
                Put("طمخا1002", 10_000m, near, (700m, 50), (760m, 80)),
                Put("طمخا1003", 11_000m, near, (1_400m, 30)),
                Put("طمخا2001", 9_000m, far, (500m, 40)),
                Put("طمخا2002", 10_000m, far, (1_000m, 120)),
                new OptionMarketContract("ضمخا1001", OptionSide.Call, 10_000m, near, 1_000, 100, 600m, [], TradingDate)
            ],
            orderBookObservedAt ?? ObservedAt,
            ObservedAt,
            UnderlyingId);
    }

    private static OptionMarketContract Put(string symbol, decimal strike, DateOnly expiry, params (decimal Price, long Volume)[] asks)
    {
        var levels = asks.Select((ask, index) =>
        {
            Assert.True(OptionOrderBookLevel.TryCreate(index + 1, ask.Price - 20m, 10, 1, ask.Price, ask.Volume, 1, out var level));
            return level!;
        }).ToList();
        return new OptionMarketContract(symbol, OptionSide.Put, strike, expiry, 1_000, 500, asks[0].Price, levels, TradingDate);
    }

    private static decimal[] Closes(int count, decimal price = 10_000m) =>
        Enumerable.Range(0, count)
            .Select(index => Math.Round(price * (decimal)Math.Exp(0.02 * Math.Sin(index * 1.7)), 2))
            .ToArray();

    private static ValidatedQueryFrame Frame(string symbol, string slot)
    {
        var slots = new List<ResolvedQuerySlot>
        {
            new(QuerySlotType.MetricSet, slot, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, OptionAnalyticsCapability.HedgeCode),
            new(QuerySlotType.CompanyOrSymbol, symbol, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, OptionAnalyticsCapability.HedgeCode)
        };
        var request = new OptionAnalyticsRequest(OptionAnalyticsKind.Hedge, symbol);
        return new ValidatedQueryFrame(OptionAnalyticsCapability.HedgeCode, 1, slots,
            OptionAnalyticsIntentRules.BuildInterpretation("پوشش ریسک " + symbol, request, 1));
    }

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test", "fa");

    private static CanonicalQueryEntityResolver Resolver() => new(
        new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
        Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
        null,
        new FixedCatalog(SymbolCatalog.Value));

    private static async Task<ConversationDialogueGateResult> RunGateAsync(
        string message, bool hedge, ConversationTaskStateService? states = null, ConversationTaskStateScope? scope = null)
    {
        var availability = new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty,
            optionAnswersEnabled: true, optionHedgeEnabled: hedge);
        var gate = new ConversationDialogueGate(
            states ?? new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            new DeterministicCapabilityInterpreter(Registry),
            Resolver(),
            new CapabilitySlotValidator(Registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(SymbolCatalog.Value),
            entityResolutionOptions: ResolutionOptions,
            capabilityAvailability: availability,
            optionMarket: new FakeReader(Snapshot()));
        var actual = scope ?? new ConversationTaskStateScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var request = new AiQueryRequest(message, actual.TenantId, actual.ActorId, Guid.NewGuid().ToString("N"), ConversationId: actual.ConversationId);
        return await gate.PrepareForV2Async(request, actual.ConversationId, CancellationToken.None);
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

    private sealed class CountingUseCase(IProtectivePutHedgeUseCase inner) : IProtectivePutHedgeUseCase
    {
        public int Calls { get; private set; }

        public Task<OptionHedgeOutcome> ExecuteAsync(OptionHedgeQuery query, CancellationToken cancellationToken)
        {
            Calls++;
            return inner.ExecuteAsync(query, cancellationToken);
        }
    }

    private sealed class FakeReader(OptionMarketSnapshot? snapshot) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult(snapshot);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(snapshot is null ? [] : [snapshot.UnderlyingSymbol]);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

    private sealed class FixedSeries(IReadOnlyList<decimal> closes) : IAdjustedPriceService
    {
        public Task<AdjustedPriceResult> GetDailySeriesAsync(AdjustedPriceRequest request, CancellationToken cancellationToken)
        {
            var taken = closes.Skip(Math.Max(0, closes.Count - request.TradingDays)).ToArray();
            var points = taken
                .Select((close, index) => new AdjustedPricePoint(request.AsOf.AddDays(index - taken.Length + 1), close, 1m, close))
                .ToArray();
            return Task.FromResult(new AdjustedPriceResult(
                AdjustedPriceFailure.None, 1, request.Symbol, new AdjustedPriceSeries(request.AsOf, points, [], [])));
        }
    }

    private sealed class FixedStates(IReadOnlyDictionary<Guid, InstrumentStateOnDate> states) : IInstrumentTradingStateReader
    {
        public Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, InstrumentStateOnDate>>(
                states.Where(pair => instrumentIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

        public Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
            Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<DateOnly, DailyPriceBand>>(new Dictionary<DateOnly, DailyPriceBand>());
    }

    private sealed class FixedRate(DateOnly effectiveFrom, decimal rate) : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(RiskFreeRate.FromStored(rate, effectiveFrom, "test", null));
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

    // ── Change hedge-cost-and-wording (D2, D3, AC-3, AC-4, AC-7) ─────────────────

    [Theory]
    [InlineData(1.03, "قیمت این اختیارها نزدیک ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.")]
    [InlineData(0.95, "قیمت این اختیارها نزدیک ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.")]
    [InlineData(1.25, "قیمت این اختیارها حدود ۲۵٪ بالاتر از ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.")]
    [InlineData(0.8, "قیمت این اختیارها حدود ۲۰٪ پایین‌تر از ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.")]
    public async Task TheFairPriceLine_ReadsNear_WithinFivePercent(double ratio, string expected)
    {
        var main = await MainPlanAsync();

        Assert.Equal(expected, OptionHedgeTextComposer.FairLine(main with { FairPremiumRatio = (decimal)ratio, HistoricalVolatility = 0.6m, ImpliedVolatility = null }));
        // Change «hedge-profiles-and-explainability» (AC-5): the asks' implied volatility follows when it was solved.
        Assert.Equal(expected + " نوسان ضمنی قیمت عرضهٔ آن‌ها ۱۰۵٪ است.",
            OptionHedgeTextComposer.FairLine(main with { FairPremiumRatio = (decimal)ratio, HistoricalVolatility = 0.6m, ImpliedVolatility = 1.05m }));
        Assert.Null(OptionHedgeTextComposer.FairLine(main with { FairPremiumRatio = null, HistoricalVolatility = null }));
    }

    [Fact]
    public async Task ALockedPrice_SaysTheUpsideIsGivenUp_InsteadOfTheBreakeven()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var insight = a.Insight!;
        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        string Text(decimal? exerciseFloor)
        {
            var locked = shown with
            {
                MainPlan = shown.MainPlan! with { PriceLocked = true, UpsideBreakevenRial = 10_600m, UpsideBreakevenRise = 0.06m, ExerciseFloorRial = exerciseFloor }
            };
            return OptionHedgeTextComposer.Compose(a with
            {
                Insight = insight with { Expiries = insight.Expiries.Select(expiry => expiry.Expiry == shown.Expiry ? locked : expiry).ToList() }
            });
        }

        // Change «hedge-profiles-and-explainability» (AC-4): the exercise floor is named, and the upside has no cap.
        var text = Text(10_400m);
        Assert.Contains("کف اعمال این ترکیب ۱۰٬۴۰۰ ریال (+۴٪ نسبت به امروز) است: تا ۲۱ بهمن ۱۴۰۵ نتیجهٔ سهام تحت پوشش در هر قیمتی زیر آن ثابت است و زیان شما از ۹٫۹۹ میلیون تومان بیشتر نمی‌شود؛ سود از قیمت ۱۰٬۶۰۰ ریال (+۶٪) شروع می‌شود و سقفی ندارد.", text);
        Assert.DoesNotContain("قفل", text);
        Assert.DoesNotContain("کف این ترکیب نزدیک یا بالای قیمت امروز", text);
        Assert.DoesNotContain("زیان شما با پوشش کمتر از حالت بدون پوشش است", text);

        // A saved answer without the exercise floor keeps its sentence (AC-8).
        Assert.Contains("کف این ترکیب نزدیک یا بالای قیمت امروز است: تا سررسید زیان شما در هیچ ریزشی از ۹٫۹۹ میلیون تومان بیشتر نمی‌شود و سود فقط بالای قیمت ۱۰٬۶۰۰ ریال (+۶٪) شروع می‌شود؛ عملاً قیمت را تا ۲۱ بهمن ۱۴۰۵ قفل کرده‌اید.", Text(null));
    }

    // ── Change hedge-profiles-and-explainability (AC-3, AC-6, AC-7, AC-8) ─────────────

    [Fact]
    public async Task TheLongerExpiryFact_FollowsTheReason_AndTheProfilesMergeIntoOneLine()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var insight = a.Insight!;
        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        var main = shown.MainPlan!;
        var later = shown.Expiry.AddDays(70);
        var oneProfile = shown with
        {
            Profiles = [new OptionHedgeProfileView([OptionHedgeProfiles.MaximumProtection, OptionHedgeProfiles.Balanced, OptionHedgeProfiles.CostEfficient], main)]
        };

        var text = OptionHedgeTextComposer.Compose(a with
        {
            Insight = insight with
            {
                Expiries = insight.Expiries.Select(expiry => expiry.Expiry == shown.Expiry ? oneProfile : expiry).ToList(),
                LongerExpiry = new OptionHedgeLongerExpiryView(later, shown.DaysToExpiry + 70, 5_800_000m, 0.058m, 7_000_000m)
            }
        });
        var lines = text.Split('\n');
        var reason = Array.FindIndex(lines, line => line.StartsWith("این سررسید نشان داده شده", StringComparison.Ordinal));

        Assert.StartsWith("سررسید ", lines[reason + 1]);
        Assert.Contains("(۱۴۳ روز): ۷۰ روز پوشش بیشتر با زیان اگر قیمت ثابت بماند ۵۸۰ هزار تومان (۵٫۸٪)؛ پول لازم امروز ۷۰۰ هزار تومان.", lines[reason + 1]);
        Assert.Contains("این ترکیب در این سررسید هم‌زمان «حداکثر محافظت»، «متعادل»، «کم‌هزینه» است.", text);
        Assert.DoesNotContain("حالت‌های دیگر", text);
    }

    [Fact]
    public async Task AVeryHighCost_ReadsBisyarBala_AgainstItsOwnThreshold()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var insight = a.Insight!;
        var shown = insight.Expiries.Single(expiry => expiry.Expiry == insight.DisplayExpiry);
        var costly = shown with { MainPlan = shown.MainPlan! with { CostLevel = OptionHedgeInsightCodes.CostVeryHigh, AnnualCostRatio = 0.73m } };

        var text = OptionHedgeTextComposer.Compose(a with
        {
            Insight = insight with { Expiries = insight.Expiries.Select(expiry => expiry.Expiry == shown.Expiry ? costly : expiry).ToList() }
        });

        Assert.Contains("هزینهٔ پوشش: بسیار بالا (معادل سالانه ۷۳٪، بیش از ۶۰٪).", text);
    }

    [Fact]
    public async Task ASavedAnswer_WithoutTheCostLevel_KeepsItsOldVerdictLines()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        var insight = a.Insight!;
        var saved = insight with
        {
            Expiries = insight.Expiries.Select(expiry => expiry.MainPlan is null ? expiry : expiry with
            {
                MainPlan = expiry.MainPlan with { CostLevel = null, FairPremiumRatio = null, HistoricalVolatility = null, PriceLocked = null }
            }).ToList()
        };

        var text = OptionHedgeTextComposer.Compose(a with { Insight = saved });

        Assert.DoesNotContain("هزینهٔ پوشش:", text);
        Assert.DoesNotContain("ارزش نظری", text);
    }

    [Fact]
    public async Task TheMainPlan_CarriesTheCostLevel_TheReferenceVolatility_AndTheUpsideBreakeven()
    {
        var main = await MainPlanAsync();

        Assert.Equal(OptionHedgeInsightCodes.CostReasonable, main.CostLevel);
        Assert.NotNull(main.FairPremiumRatio);
        Assert.NotNull(main.HistoricalVolatility);
        Assert.False(main.PriceLocked);
        Assert.True(main.UpsideBreakevenRial > 10_000m);
        Assert.Equal(Math.Round(main.UpsideBreakevenRial!.Value / 10_000m - 1, 4), main.UpsideBreakevenRise);
    }

    private async Task<OptionHedgePlanView> MainPlanAsync()
    {
        var a = (await UseCase().ExecuteAsync(new OptionHedgeQuery("اخابر", new OptionHedgeHolding(100_000)), default)).Analysis!;
        return a.Insight!.Expiries.Single(expiry => expiry.Expiry == a.Insight.DisplayExpiry).MainPlan!;
    }
}
