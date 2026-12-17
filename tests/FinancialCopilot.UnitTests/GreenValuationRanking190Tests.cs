using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.GreenValuationRanking;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 190: today's all-green shares ordered by how far each gauge sits below its middle. The discount, the orders,
/// the count, the card, its text and wording, billing, the fixed rules, the gate, the rewrite target and the catalog.
/// </summary>
public sealed class GreenValuationRanking190Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    // 2026-12-05 12:00 Tehran (1405/09/14).
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 8, 30, 0, TimeSpan.Zero);
    private static readonly ValuationVerdict AllGreen = new(GaugeVerdict.Green, GaugeVerdict.Green, GaugeVerdict.Green);

    // ---- AC-01: the discount ----

    [Fact]
    public void Akhaber_On14Azar_HasItsThreeDiscounts()
    {
        var discount = ValuationDiscount.Create(AllGreen, 10.44m, 14.22m, 3.76m, 6.08m, 1_647m, 4_713m);

        Assert.Equal(0.266m, Math.Round(discount.Pe, 3));
        Assert.Equal(0.382m, Math.Round(discount.Ps, 3));
        Assert.Equal(0.651m, Math.Round(discount.Equilibrium, 3));
        Assert.Equal(0.433m, Math.Round(discount.Average, 3));
        Assert.Equal(discount.Pe, discount.Weakest);
    }

    [Fact]
    public void ANotAllGreenShare_HasNoDiscount()
    {
        var notGreen = ValuationVerdict.Create(3, 2, 100m, 200m);

        Assert.Throws<ArgumentException>(() => ValuationDiscount.Create(notGreen, 10m, 14m, 3m, 6m, 100m, 200m));
    }

    [Fact]
    public void APriceJustBelowTheMedian_HasASmallPositiveDiscount_AndAValueAtTheMeanIsZero()
    {
        var discount = ValuationDiscount.Create(AllGreen, 14m, 14m, 3m, 6m, 199.9m, 200m);

        Assert.Equal(0.0005m, discount.Equilibrium);
        Assert.Equal(0m, discount.Pe);
        Assert.Equal(0m, discount.Weakest);
    }

    // ---- AC-02: the orders ----

    [Theory]
    [InlineData(ValuationDiscountOrder.Average, "اخابر,فولاد,خودرو,شستا")]
    [InlineData(ValuationDiscountOrder.Weakest, "اخابر,فولاد,خودرو,شستا")]
    [InlineData(ValuationDiscountOrder.Pe, "فولاد,اخابر,خودرو,شستا")]
    [InlineData(ValuationDiscountOrder.Ps, "خودرو,اخابر,شستا,فولاد")]
    [InlineData(ValuationDiscountOrder.Equilibrium, "اخابر,خودرو,فولاد,شستا")]
    public void EachOrder_SortsByItsDiscount_BiggestFirst_TiesBySymbol(ValuationDiscountOrder order, string expected)
    {
        var card = GreenValuationRankingCardBuilder.Build(Screen(), new GreenRankingRequest(order, 0, 5));

        Assert.Equal(expected.Split(','), card.Rows.Select(row => row.Symbol));
        Assert.Equal([1, 2, 3, 4], card.Rows.Select(row => row.Rank));
        Assert.Equal(GreenRankingOrders.Code(order), card.Order);
    }

    // ---- AC-03 / change «paged-paid-list» AC-01–AC-03: the page ----

    [Theory]
    [InlineData("سه سهم سه‌سبز اول رو بگو", 0, 3)]
    [InlineData("۵ سهم سه‌سبز اول", 0, 5)]
    [InlineData("۳۰ سهم سه‌سبز", 0, 5)]
    [InlineData("ده تا سهم سه سبز رو بگو", 0, 5)]
    [InlineData("کدام سهم‌ها سه‌سبزند؟", 0, 5)]
    [InlineData("فهرست سهم‌های سه‌تا سبز", 0, 5)]
    [InlineData("سهام سه‌سبز، ردیف ۶ تا ۱۰", 5, 5)]
    [InlineData("سهام سه‌سبز ردیف 11 تا 30", 10, 5)]
    [InlineData("سهم‌های سه‌سبز ۲۱ تا ۲۳", 20, 3)]
    public void ThePage_IsTheQuestionsCountOrRange_AtMostFive(string message, int offset, int size)
    {
        var request = GreenValuationRankingIntentRules.TryMatch(message);

        Assert.Equal((offset, size), (request?.Offset, request?.Size));
    }

    [Theory]
    [InlineData(ValuationDiscountOrder.Average)]
    [InlineData(ValuationDiscountOrder.Weakest)]
    [InlineData(ValuationDiscountOrder.Pe)]
    [InlineData(ValuationDiscountOrder.Ps)]
    [InlineData(ValuationDiscountOrder.Equilibrium)]
    public void TheOfferedQuestions_ReadBack_AsTheirPageAndOrder(ValuationDiscountOrder order)
    {
        var next = GreenValuationRankingIntentRules.TryMatch(GreenRankingQuestions.Page(order, 6, 10));
        var first = GreenValuationRankingIntentRules.TryMatch(GreenRankingQuestions.Page(order, 1, 5));

        Assert.Equal(new GreenRankingRequest(order, 5, 5), next);
        Assert.Equal(new GreenRankingRequest(order, 0, 5), first);
    }

    [Fact]
    public void ThePage_HoldsOnlyItsRows_WithGlobalRanks_AndOffersTheNextPage()
    {
        var shares = Enumerable.Range(1, 23)
            .Select(index => Share($"S{index:000}", 10m, 20m, 3m, 6m, 100m - index * 0.5m, 200m))
            .ToArray();
        var screen = new GreenValuationScreenResult(shares, Coverage(23), Now, Now);

        var first = GreenValuationRankingCardBuilder.Build(screen, GreenRankingRequest.Default);
        var second = GreenValuationRankingCardBuilder.Build(screen, GreenRankingRequest.Range(ValuationDiscountOrder.Average, 6, 10));
        var last = GreenValuationRankingCardBuilder.Build(screen, GreenRankingRequest.Range(ValuationDiscountOrder.Average, 21, 25));
        var past = GreenValuationRankingCardBuilder.Build(screen, GreenRankingRequest.Range(ValuationDiscountOrder.Average, 26, 30));

        Assert.Equal(["S023", "S022", "S021", "S020", "S019"], first.Rows.Select(row => row.Symbol));
        Assert.Equal([1, 2, 3, 4, 5], first.Rows.Select(row => row.Rank));
        Assert.Equal("سهام سه‌سبز، ردیف ۶ تا ۱۰", first.NextQuestion);
        Assert.Equal([6, 7, 8, 9, 10], second.Rows.Select(row => row.Rank));
        Assert.Equal("سهام سه‌سبز، ردیف ۱۱ تا ۱۵", second.NextQuestion);
        Assert.Equal([21, 22, 23], last.Rows.Select(row => row.Rank));
        Assert.False(last.HasNext);
        Assert.False(past.HasRows());
        Assert.Equal(23, first.GreenShares);
        Assert.Equal(3, first.CreditsPerPage);
        Assert.Equal(5, first.OrderChoices.Count);
        Assert.Equal("سهام سه‌سبز مرتب بر اساس P/E", first.OrderChoices.Single(choice => choice.Order == "pe").Question);
    }

    // ---- AC-06: the text and the wording ----

    [Fact]
    public void TheText_NamesTheOrder_TheFirstShares_AndTheNoAdviceLine()
    {
        var card = GreenValuationRankingCardBuilder.Build(Screen(), new GreenRankingRequest(ValuationDiscountOrder.Average, 0, 3));

        var text = GreenValuationRankingTextComposer.Compose(card);

        Assert.StartsWith("سهام سه‌سبز امروز — ۴ سهم\nمرتب‌شده بر اساس: میانگین فاصله از میانگین تاریخی\nارزش‌گذاری: امروز، ۱۴۰۵/۰۹/۱۴\n", text);
        Assert.Contains("۱. اخابر — P/E ۲۶٫۶٪، P/S ۳۸٫۲٪، قیمت تعادلی ۶۵٫۱٪ زیر میانگین؛ میانگین ۴۳٫۳٪\n", text);
        Assert.Contains("۳. خودرو — ", text);
        Assert.DoesNotContain("۴. ", text);
        Assert.Contains("ردیف ۱ تا ۳ از ۴\n", text);
        Assert.Contains("برای ۵ سهم بعدی بنویسید: سهام سه‌سبز، ردیف ۴ تا ۸ (۳ اعتبار)\n", text);
        Assert.Contains("۲ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.", text);
        Assert.EndsWith(GreenValueBuyersTextComposer.NoAdviceLine, text);
    }

    [Fact]
    public void NoText_LabelOrFollowUp_UsesAdviceWords()
    {
        var texts = new List<string>
        {
            GreenValuationRankingTextComposer.Title,
            GreenValueBuyersFollowUpProvider.FundsQuestion,
            GreenValueBuyersFollowUpProvider.HoldersQuestion
        };
        foreach (var order in Enum.GetValues<ValuationDiscountOrder>())
        {
            texts.Add(GreenRankingOrders.LabelFa(order));
            texts.Add(GreenValuationRankingTextComposer.Compose(
                GreenValuationRankingCardBuilder.Build(Screen(), new GreenRankingRequest(order, 0, 5))));
        }

        Assert.All(texts, text => Assert.All(GreenValuationRankingTextComposer.ForbiddenWords,
            word => Assert.DoesNotContain(word, text)));
    }

    // ---- AC-07: billing, empty state, log ----

    [Fact]
    public async Task APage_SettlesAtThreeCredits_NoGreenShareOrAPagePastTheEndIsFree_AndAllAreLogged()
    {
        var observer = new Observer();
        var answered = await new GreenValuationRankingCapabilityExecutor(
                new GetGreenValuationRankingUseCase(new FixedScreen(Screen())), observer)
            .ExecuteAsync(Frame("سه سهم سه‌سبز اول رو بگو"), Context(), default);
        var empty = new GreenValuationScreenResult([], Coverage(0), Now, null);
        var none = await new GreenValuationRankingCapabilityExecutor(
                new GetGreenValuationRankingUseCase(new FixedScreen(empty)), observer)
            .ExecuteAsync(Frame("کدام سهم‌ها سه‌سبزند؟"), Context(), default);
        var past = await new GreenValuationRankingCapabilityExecutor(
                new GetGreenValuationRankingUseCase(new FixedScreen(Screen())), observer)
            .ExecuteAsync(Frame("سهام سه‌سبز، ردیف ۶ تا ۱۰"), Context(), default);

        var card = Assert.IsType<GreenValuationRankingCard>(answered.Payload);
        Assert.Equal(3, card.Rows.Count);
        var status = SemanticBillingCompletionStatus.For(answered);
        Assert.Equal(GreenValuationRankingBillingPolicy.AnsweredStatus, status);
        Assert.Equal(3m, GreenValuationRankingBillingPolicy.FixedCredits(status));
        Assert.Null(GreenValuationRankingBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(GreenValuationRankingCapability.Code, "کدام سهم‌ها سه‌سبزند؟"));

        Assert.Equal(CapabilityExecutionStatus.NoData, none.Status);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(none));
        Assert.StartsWith("امروز هیچ سهمی هر سه عقربه‌اش", Assert.IsType<string>(none.Payload));

        Assert.Equal(CapabilityExecutionStatus.NoData, past.Status);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(past));
        Assert.Equal("ردیف‌های ۶ تا ۱۰ وجود ندارد؛ امروز ۴ سهم سه‌سبز است.", Assert.IsType<string>(past.Payload));

        Assert.Equal(
            [("ranking", "average/1-3", 4, 3, "None"), ("ranking", "average/1-5", 0, 0, "NoGreenShares"),
                ("ranking", "average/6-10", 4, 0, GreenValuationRankingCapabilityExecutor.PageOutOfRangeReasonCode)],
            observer.Logs.Select(log => (log.Kind, log.Period, log.GreenShares, log.Rows, log.Outcome)));
    }

    // ---- AC-04: the fixed rules and the gate ----

    [Theory]
    [InlineData("سه سهم سه‌سبز اول رو بگو", ValuationDiscountOrder.Average)]
    [InlineData("کدام سهم‌ها سه‌سبزند؟", ValuationDiscountOrder.Average)]
    [InlineData("فهرست سهام سه‌سبز", ValuationDiscountOrder.Average)]
    [InlineData("رتبه‌بندی سهام سه‌سبز بر اساس ضعیف‌ترین عقربه", ValuationDiscountOrder.Weakest)]
    [InlineData("سهام سه‌سبز به ترتیب کمترین فاصله", ValuationDiscountOrder.Weakest)]
    [InlineData("سهم‌های سه سبز را بر اساس P/E مرتب کن", ValuationDiscountOrder.Pe)]
    [InlineData("سهم‌های سه سبز را بر اساس قیمت تعادلی مرتب کن", ValuationDiscountOrder.Equilibrium)]
    [InlineData("کدام سهم‌ها هر سه عقربه‌شان سبز است؟", ValuationDiscountOrder.Average)]
    [InlineData("which stocks are all green", ValuationDiscountOrder.Average)]
    // BUG-170: a request to show or introduce shares, singular «سهمی» included.
    [InlineData("سهمی رو نشون بده که سه گیجش در منطقه سبز باشه", ValuationDiscountOrder.Average)]
    [InlineData("سهم‌هایی که هر سه گیجشان سبز است را معرفی کن", ValuationDiscountOrder.Average)]
    [InlineData("سهامی با سه عقربهٔ سبز بیار", ValuationDiscountOrder.Average)]
    [InlineData("یه سهم سه‌سبز پیدا کن", ValuationDiscountOrder.Average)]
    public void TheQuestion_IsMatched_WithItsOrder(string message, ValuationDiscountOrder order) =>
        Assert.Equal(order, GreenValuationRankingIntentRules.TryMatch(message)?.Order);

    [Theory]
    [InlineData("کدام صندوق‌ها سهام سه‌سبز خریدند؟")]
    [InlineData("کدام سهامداران عمده سهام سه‌سبز خریدند؟")]
    [InlineData("اخابر سه‌سبز است؟")]
    [InlineData("گیج‌های ارزش‌گذاری اخابر")]
    [InlineData("کدام سهم‌ها P/E زیر ۵ دارند؟")]
    [InlineData("عقربه P/E فولاد سبز است؟")]
    public void OtherQuestions_AreNotMatched(string message) => Assert.Null(GreenValuationRankingIntentRules.TryMatch(message));

    [Theory]
    [InlineData("سه سهم سه‌سبز اول رو بگو")]
    [InlineData("کدام سهم‌ها سه‌سبزند؟")]
    [InlineData("سهمی رو نشون بده که سه گیجش در منطقه سبز باشه")]
    public async Task TheQuestion_IsRoutedHere_OnlyWithItsSwitchOn(string message)
    {
        var on = await GreenValueBuyers184Tests.RunGateForRankingAsync(message, rankingEnabled: true);
        var off = await GreenValueBuyers184Tests.RunGateForRankingAsync(message, rankingEnabled: false);

        Assert.Equal(GreenValuationRankingCapability.Code, on.Request.SemanticFrame?.CapabilityCode);
        Assert.NotEqual(GreenValuationRankingCapability.Code, off.Request.SemanticFrame?.CapabilityCode);
    }

    [Theory]
    [InlineData("کدام صندوق‌ها سهام سه‌سبز خریدند؟", GreenValueFundBuyersCapability.Code)]
    [InlineData("کدام سهامداران عمده سهام سه‌سبز خریدند؟", GreenValueMajorHolderBuyersCapability.Code)]
    [InlineData("سهامداران عمده فولاد", MajorShareholdersCapability.Code)]
    [InlineData("گیج‌های ارزش‌گذاری اخابر", ValuationGaugeCapability.Code)]
    public async Task OtherQuestions_KeepTheirAnswers_WithTheSwitchOn(string message, string capability)
    {
        var result = await GreenValueBuyers184Tests.RunGateForRankingAsync(message, rankingEnabled: true);

        Assert.Equal(capability, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- AC-05 and AC-09: rewrite target, switch, catalog ----

    [Fact]
    public void TheCapability_IsAGateRoutedRewriteTarget_BehindItsSwitch()
    {
        var definition = Registry.Find(GreenValuationRankingCapability.Code);
        Assert.NotNull(definition);
        Assert.True(definition.GateRoutedOnly);
        Assert.True(definition.IsRewriteTarget);
        Assert.False(Availability(false).EvaluateForV2(CapabilityExecutionRoutes.GreenValuationRanking, GreenValuationRankingCapability.Code).IsAvailable);
        Assert.True(Availability(true).EvaluateForV2(CapabilityExecutionRoutes.GreenValuationRanking, GreenValuationRankingCapability.Code).IsAvailable);
        Assert.Equal(GreenValuationRankingCapability.Code, SemanticRouteMapping.FromIntent(DetectedIntent.GreenValuationRanking));
        Assert.Contains("Feature 190", LlmQuestionRewriteProvider.RewriteTargetRules);
    }

    [Fact]
    public async Task TheRankingCard_OffersBothBuyerQuestions_EachOnlyWhenAvailable()
    {
        var on = new GreenValueBuyersFollowUpProvider(Registry, new GreenValueBuyersMatcher(
            new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty,
                greenValueFundBuyersEnabled: true, greenValueMajorHolderBuyersEnabled: false, greenValuationRankingEnabled: true)));
        var context = new FollowUpSuggestionContext(
            new AiQueryRequest("کدام سهم‌ها سه‌سبزند؟", Guid.NewGuid(), Guid.NewGuid(), "190"),
            DetectedIntent.GreenValuationRanking, DialogueOutcome.Answered, "fa");

        Assert.True(on.CanHandle(context));
        var actions = await on.BuildAsync(context, CancellationToken.None);

        Assert.Equal([GreenValueBuyersFollowUpProvider.FundsQuestion], actions.Select(action => action.Message));
    }

    // ---- Support ----

    /// <summary>A card as the builder makes it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static GreenValuationRankingCard SampleCard() =>
        GreenValuationRankingCardBuilder.Build(Screen(), GreenRankingRequest.Default);

    private static GreenValuationScreenResult Screen() => new(
    [
        // Average 43.3%, weakest 26.6% (P/E).
        Share("اخابر", 10.44m, 14.22m, 3.76m, 6.08m, 1_647m, 4_713m),
        // P/E 10%, P/S 40%, eq 30%: average 26.7%, weakest 10%.
        Share("خودرو", 9m, 10m, 3m, 5m, 70m, 100m),
        // P/E 5%, P/S 30%, eq 20%: average 18.3%, weakest 5%.
        Share("شستا", 9.5m, 10m, 3.5m, 5m, 80m, 100m),
        // P/E 30%, P/S 30%, eq 25%: average 28.3%, weakest 25%.
        Share("فولاد", 7m, 10m, 3.5m, 5m, 75m, 100m)
    ], Coverage(4), Now, Now);

    private static GreenValuationShare Share(string symbol, decimal pe, decimal peMean, decimal ps, decimal psMean, decimal price, decimal median) =>
        new(symbol, "IR" + symbol, symbol, pe, peMean, ps, psMean, price, new DateOnly(2026, 12, 5), median, Now);

    private static GreenValuationCoverage Coverage(int green) => new(green + 12, 0, 2, 0, 10, green);

    private static ValidatedQueryFrame Frame(string message) =>
        new(GreenValuationRankingCapability.Code, Registry.Version, [],
            GreenValueBuyersIntentRules.BuildInterpretation(message, GreenValuationRankingCapability.Code, Registry.Version));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "190", "fa");

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, greenValuationRankingEnabled: enabled);

    private sealed class FixedScreen(GreenValuationScreenResult result) : IGreenValuationScreen
    {
        public Task<GreenValuationScreenResult> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class Observer : IGreenValueBuyersObserver
    {
        public List<GreenValueBuyersAnswerLog> Logs { get; } = [];
        public void Answered(GreenValueBuyersAnswerLog answer) => Logs.Add(answer);
    }
}
