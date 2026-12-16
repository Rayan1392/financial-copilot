using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 183: the askable question catalog. Expected texts are literals on purpose: they are the approved content
/// (OQ-348) and the wording the former starter cards sent.
/// </summary>
public sealed class AskableQuestionCatalog183Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static readonly DateTimeOffset Today = DateTimeOffset.Parse("2026-12-04T08:00:00Z");

    // ---- AC-01, AC-02: the content ----

    [Fact]
    public void Content_HasUniqueIdsKnownTopicsAndRegisteredCapabilities()
    {
        var topics = AskableQuestionCatalogContent.Topics;
        var questions = AskableQuestionCatalogContent.Questions;

        Assert.Equal(topics.Count, topics.Select(topic => topic.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(questions.Count, questions.Select(question => question.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(topics, topic => Assert.True(AskableQuestionRules.IsValidId(topic.Id), topic.Id));
        Assert.All(questions, question =>
        {
            Assert.True(AskableQuestionRules.IsValidId(question.Id), question.Id);
            Assert.Contains(topics, topic => topic.Id == question.TopicId);
            Assert.NotNull(Registry.Find(question.CapabilityCode));
        });
    }

    [Fact]
    public void Content_IsTheApprovedNineteenQuestionsInSixTopics()
    {
        Assert.Equal(
            ["صندوق‌ها", "پوشش ریسک", "سهامداران", "ارزش‌گذاری", "صورت‌های مالی", "تولید و فروش", "اختیار معامله", "تحلیل تکنیکال"],
            AskableQuestionCatalogContent.Topics.OrderBy(topic => topic.Order).Select(topic => topic.Title));
        // OQ-348 approved 18 questions; the owner added «سهامداران عمده ‹نماد›» on 2026-12-04; Feature 187 added the
        // fixed-income and leveraged fund lists (Gate B, 2026-12-06); Feature 190 the all-green ranking (2026-12-07);
        // change «hedge-beta-launch» the protective put hedge (2026-12-08); Feature 205 the commodity-exchange sales
        // preview (2026-12-14, hidden while its switch is off).
        // Feature 208 Slice B: the commodity-exchange product price (2026-12-15, hidden while its switch is off).
        // Feature 199 launch guide: the technical-analysis topic (overview, screens, radar) and the P/E-only list
        // (2026-12-15, each hidden while its switch is off).
        // Feature 209: the leveraged funds' total assets (2026-12-15, hidden while FundCategories:ChatEnabled is off).
        // Feature 211: the fund types and their comparison (2026-12-16, the same switch).
        Assert.Equal(36, AskableQuestionCatalogContent.Questions.Count);
    }

    // ---- Change funds-experimental-mark: «آزمایشی» topics ----

    [Fact]
    public void Content_MarksOnlyTheHedgeTopicExperimental_NotFundsOrShareholders()
    {
        // The owner dropped the funds mark on 2026-12-16; shareholders never had one.
        var experimental = AskableQuestionCatalogContent.Topics.Where(topic => topic.IsExperimental).ToArray();

        Assert.Equal(["hedge"], experimental.Select(topic => topic.Id));
        Assert.Equal("موتور پوشش ریسک تازه است؛ ارقام برای روز سررسید است و پیش از خرید، دفتر سفارش را ببینید.", experimental[0].ExperimentalNote);
    }

    // ---- Change hedge-beta-launch: the hedge as a new, experimental topic ----

    [Fact]
    public void Read_HedgeQuestion_FollowsTheHedgeSwitchOnly_AndIsNew()
    {
        var hiddenStarter = new OptionAnswersOptions { Enabled = true, StarterCardEnabled = false };
        var on = Catalog(EverythingOn(), optionAnswers: hiddenStarter, now: DateTimeOffset.Parse("2026-12-08T08:00:00Z")).Read();
        var off = Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin)).Read();

        var hedge = on.FindTopic("hedge")!;
        Assert.Equal(["protective-put-hedge"], hedge.Questions.Select(item => item.Question.Id));
        Assert.True(hedge.IsNew);
        Assert.True(hedge.Topic.IsExperimental);
        Assert.Equal("پوشش ریسک سهام وبملت با اختیار فروش", on.FindQuestion("protective-put-hedge")!.AskExample());
        Assert.Null(on.FindTopic("options"));
        Assert.Null(off.FindTopic("hedge"));
    }

    [Fact]
    public void Topic_WithABlankExperimentalNote_IsRejected_AndANoteIsTrimmed()
    {
        Assert.Throws<ArgumentException>(() => new AskableTopic("t", "عنوان", 1, experimentalNote: "  "));
        Assert.Equal("دلیل", new AskableTopic("t", "عنوان", 1, experimentalNote: " دلیل ").ExperimentalNote);
        Assert.False(new AskableTopic("t", "عنوان", 1).IsExperimental);
    }

    [Fact]
    public void Read_KeepsTheTopicsExperimentalNote()
    {
        var catalog = new AskableQuestionCatalog(
            [new AskableTopic("t", "عنوان", 1, experimentalNote: "ناقص")],
            [new AskableQuestion("a", "t", "monthly_activity_trend", "یک")],
            Registry,
            timeProvider: new FixedTimeProvider(Today)).Read();

        Assert.Equal("ناقص", Assert.Single(catalog.Topics).Topic.ExperimentalNote);
    }

    [Theory]
    [InlineData("Fund-Holders")]
    [InlineData("fund holders")]
    [InlineData("صندوق")]
    [InlineData("-fund")]
    [InlineData("fund-")]
    [InlineData("")]
    [InlineData("a-question-id-that-is-longer-than-forty-chars")]
    public void Id_ThatBreaksTheRule_IsRejected(string id)
    {
        Assert.False(AskableQuestionRules.IsValidId(id));
        Assert.Throws<ArgumentException>(() => new AskableTopic(id, "عنوان", 1));
    }

    [Fact]
    public void Question_WhoseTextDoesNotMatchItsSlot_IsRejected()
    {
        const string slot = AskableQuestionRules.SlotToken;

        // A slot kind without the token, the token without a slot kind, the token twice, a slot without an example.
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", "بدون جای خالی", slot: AskableQuestionSlot.Symbol, example: "فولاد"));
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", $"با {slot}"));
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", $"{slot} و {slot}", slot: AskableQuestionSlot.Symbol, example: "فولاد"));
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", $"با {slot}", slot: AskableQuestionSlot.Symbol));
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", $"با {slot}", "بدون جای خالی", AskableQuestionSlot.Symbol, "فولاد"));
        Assert.Throws<ArgumentException>(() => new AskableQuestion("q", "t", "c", "ثابت", example: "فولاد"));
    }

    [Fact]
    public void Catalog_WithADuplicateIdOrAnUnknownTopic_IsRejected()
    {
        AskableTopic[] topics = [new("t", "عنوان", 1)];

        Assert.Throws<InvalidOperationException>(() => new AskableQuestionCatalog(
            topics, [new AskableQuestion("q", "t", "c", "یک"), new AskableQuestion("q", "t", "c", "دو")], Registry));
        Assert.Throws<InvalidOperationException>(() => new AskableQuestionCatalog(
            topics, [new AskableQuestion("q", "other", "c", "یک")], Registry));
    }

    // ---- AC-06: the wording the former starter cards sent ----

    [Theory]
    [InlineData("valuation-gauges", "گدنا", "گیج‌های ارزش‌گذاری گدنا")]
    [InlineData("option-calls", "اخابر", "اختیار خرید اخابر")]
    [InlineData("monthly-sales", "کگهر", "روند فروش ماهانه کگهر را نشان بده")]
    [InlineData("industry-comparison", "شاراک", "شاراک را با صنعت خودش مقایسه کن")]
    [InlineData("quarterly-report", "فولاد", "عملکرد مالی فصلی فولاد را بررسی کن")]
    [InlineData("balance-sheet", "فاذر", "صورت وضعیت مالی فاذر را بررسی کن")]
    [InlineData("cash-flow", "اخابر", "جریان وجه نقد اخابر")]
    [InlineData("sales-mix", "", "ترکیب فروش محصولات کگهر را بررسی کن")]
    [InlineData("product-trend", "", "روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟")]
    [InlineData("ranking", "", "رتبه‌بندی گزارش‌های ماهانه را نشان بده")]
    public void FormerStarterCard_SendsTheSameQuestion(string id, string symbol, string expected)
    {
        var question = AskableQuestionCatalogContent.Questions.Single(item => item.Id == id);

        Assert.Equal(expected, question.Ask(symbol));
        if (question.Slot != AskableQuestionSlot.None)
            Assert.Equal(symbol, question.Example);
    }

    // ---- AC-03: availability ----

    [Fact]
    public void Read_WithEverythingOn_ListsEveryQuestion()
    {
        var view = Catalog(EverythingOn()).Read();

        Assert.Equal(29, view.QuestionCount);
        Assert.Equal(8, view.TopicCount);
        Assert.Equal(view.QuestionCount, view.Topics.Sum(topic => topic.Questions.Count));
    }

    [Fact]
    public void Read_WithTheOptionalSwitchesOff_ListsOnlyTheAlwaysAvailableQuestions()
    {
        var view = Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin)).Read();

        Assert.Equal(["statements", "production-sales"], view.Topics.Select(topic => topic.Topic.Id));
        Assert.Equal(
            ["quarterly-report", "balance-sheet", "cash-flow", "monthly-sales", "sales-mix", "product-trend", "ranking"],
            view.Topics.SelectMany(topic => topic.Questions).Select(item => item.Question.Id));
        Assert.Equal(7, view.QuestionCount);
        Assert.Equal(2, view.TopicCount);
        Assert.Null(view.FindTopic("funds"));
        Assert.Null(view.FindQuestion("fund-holders"));
    }

    [Fact]
    public void Read_WithoutTheV2Path_HidesTheV2OnlyQuestions()
    {
        var view = Catalog(EverythingOn(), routingScope: Feature154RoutingScope.V1Frozen).Read();

        Assert.DoesNotContain(view.Topics.SelectMany(topic => topic.Questions), item => item.Question.V2Only);
        Assert.NotNull(view.FindQuestion("monthly-sales"));
    }

    [Fact]
    public void Read_FundSwitches_ListEachFundQuestionOnItsOwn()
    {
        var holdersOnly = Catalog(new ChatCapabilityAvailability(
            FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, fundHoldersEnabled: true)).Read();
        var portfolioOnly = Catalog(new ChatCapabilityAvailability(
            FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true)).Read();

        Assert.Equal(["fund-holders", "fund-entered", "fund-exited"], holdersOnly.FindTopic("funds")!.Questions.Select(item => item.Question.Id));
        Assert.Equal(["fund-portfolio"], portfolioOnly.FindTopic("funds")!.Questions.Select(item => item.Question.Id));
    }

    [Fact]
    public void Read_MajorShareholdersQuestion_FollowsItsSwitch()
    {
        var on = Catalog(new ChatCapabilityAvailability(
            FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, majorShareholdersEnabled: true)).Read();
        var off = Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin)).Read();

        Assert.Equal(["major-shareholders"], on.FindTopic("shareholders")!.Questions.Select(item => item.Question.Id));
        Assert.Equal("سهامداران عمده فولاد", on.FindQuestion("major-shareholders")!.AskExample());
        Assert.Null(off.FindTopic("shareholders"));
    }

    [Fact]
    public void Read_OptionQuestions_FollowTheStarterCardSwitch()
    {
        var hidden = Catalog(EverythingOn(), optionAnswers: new OptionAnswersOptions { Enabled = true, StarterCardEnabled = false }).Read();
        var shown = Catalog(EverythingOn(), optionAnswers: new OptionAnswersOptions { Enabled = true, StarterCardEnabled = true }).Read();

        Assert.Null(hidden.FindTopic("options"));
        Assert.Equal(
            ["option-calls", "option-contract-analysis", "option-volatility", "option-scenario"],
            shown.FindTopic("options")!.Questions.Select(item => item.Question.Id));
    }

    [Fact]
    public void Read_CashFlowQuestion_FollowsTheFeature161Scope()
    {
        var off = Catalog(EverythingOn(), cashFlowScope: new Feature161CashFlowRoutingScope(false, Feature154RoutingScope.V2)).Read();

        Assert.Null(off.FindQuestion("cash-flow"));
        Assert.NotNull(Catalog(EverythingOn()).Read().FindQuestion("cash-flow"));
    }

    [Fact]
    public void Read_InCyclicalWavesMode_KeepsOnlyWhatThatProviderAnswers()
    {
        var view = Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves)).Read();

        Assert.Equal(["quarterly-report", "balance-sheet", "cash-flow"], view.Topics.SelectMany(topic => topic.Questions).Select(item => item.Question.Id));
    }

    // ---- AC-04: «تازه» ----

    [Theory]
    [InlineData(0, true)]
    [InlineData(14, true)]
    [InlineData(15, false)]
    [InlineData(-1, false)]
    public void Question_IsNewForFourteenDaysFromItsReleaseDate(int daysAfterRelease, bool expected)
    {
        var addedOn = new DateOnly(2026, 11, 1);
        // 12:00 in Tehran on the day in question.
        var now = new DateTimeOffset(addedOn.AddDays(daysAfterRelease).ToDateTime(new TimeOnly(8, 30)), TimeSpan.Zero);
        var catalog = new AskableQuestionCatalog(
            [new AskableTopic("t", "عنوان", 1)],
            [new AskableQuestion("q", "t", "monthly_activity_trend", "پرسش", addedOn: addedOn)],
            Registry,
            timeProvider: new FixedTimeProvider(now));

        var view = catalog.Read();

        Assert.Equal(expected, view.Topics[0].Questions[0].IsNew);
        Assert.Equal(expected, view.Topics[0].IsNew);
        Assert.Equal(expected ? 1 : 0, view.NewQuestionCount);
    }

    [Fact]
    public void AtMostTwoTopicsAreNew_ChosenByTheirNewestQuestion()
    {
        // Feature 213 (OQ-577): three topics have new questions; the two with the newest ones keep «تازه».
        var view = new AskableQuestionCatalog(
            [new AskableTopic("a", "الف", 1), new AskableTopic("b", "ب", 2), new AskableTopic("c", "پ", 3)],
            [
                new AskableQuestion("a1", "a", "monthly_activity_trend", "یک", addedOn: new DateOnly(2026, 11, 25)),
                new AskableQuestion("b1", "b", "monthly_activity_trend", "دو", addedOn: new DateOnly(2026, 12, 1)),
                new AskableQuestion("c1", "c", "monthly_activity_trend", "سه", addedOn: new DateOnly(2026, 11, 30)),
                new AskableQuestion("c2", "c", "monthly_activity_trend", "چهار", addedOn: new DateOnly(2026, 11, 22)),
            ],
            Registry,
            timeProvider: new FixedTimeProvider(Today)).Read();

        Assert.Equal(["b", "c", "a"], view.Topics.Select(topic => topic.Topic.Id));
        Assert.Equal([true, true, false], view.Topics.Select(topic => topic.IsNew));
        Assert.False(view.Topics.Single(topic => topic.Topic.Id == "a").Questions[0].IsNew);
        Assert.Equal(3, view.NewQuestionCount);
    }

    [Fact]
    public void Question_ReleaseDate_IsReadInTehranTime()
    {
        var addedOn = new DateOnly(2026, 11, 1);
        var catalog = (DateTimeOffset now) => new AskableQuestionCatalog(
            [new AskableTopic("t", "عنوان", 1)],
            [new AskableQuestion("q", "t", "monthly_activity_trend", "پرسش", addedOn: addedOn)],
            Registry,
            timeProvider: new FixedTimeProvider(now)).Read();

        // 20:29 UTC on 31 October is 23:59 in Tehran; 20:30 UTC is 00:00 on 1 November.
        Assert.False(catalog(DateTimeOffset.Parse("2026-10-31T20:29:00Z")).Topics[0].IsNew);
        Assert.True(catalog(DateTimeOffset.Parse("2026-10-31T20:30:00Z")).Topics[0].IsNew);
    }

    [Fact]
    public void Read_PutsNewTopicsFirst_ThenTheDefinedOrder()
    {
        var withNew = Catalog(EverythingOn()).Read();
        var afterTheWindow = Catalog(EverythingOn(), now: Today.AddDays(60)).Read();

        Assert.Equal(
            ["funds", "shareholders", "hedge", "valuation", "statements", "production-sales", "options", "technical"],
            withNew.Topics.Select(topic => topic.Topic.Id));
        Assert.True(withNew.Topics[0].IsNew);
        Assert.True(withNew.Topics[1].IsNew);
        Assert.Equal(5, withNew.NewQuestionCount);
        Assert.Equal(0, afterTheWindow.NewQuestionCount);

        var reordered = new AskableQuestionCatalog(
            [new AskableTopic("old", "قدیمی", 1), new AskableTopic("fresh", "تازه", 2)],
            [
                new AskableQuestion("a", "old", "monthly_activity_trend", "یک"),
                new AskableQuestion("b", "fresh", "monthly_activity_trend", "دو", addedOn: new DateOnly(2026, 12, 1))
            ],
            Registry,
            timeProvider: new FixedTimeProvider(Today)).Read();
        Assert.Equal(["fresh", "old"], reordered.Topics.Select(topic => topic.Topic.Id));
    }

    // ---- Task 1.3: the wording of every question reaches its capability through the fixed rules ----

    private static readonly IReadOnlyDictionary<string, Func<string, string?>> RoutingChecks =
        new Dictionary<string, Func<string, string?>>(StringComparer.Ordinal)
        {
            ["fund-holders"] = message => FundMeasure(message, FundHoldersMeasure.Holders, FundHoldersMeasure.Overview),
            ["fund-entered"] = message => FundMeasure(message, FundHoldersMeasure.Entries),
            ["fund-exited"] = message => FundMeasure(message, FundHoldersMeasure.Exits),
            ["fund-portfolio"] = message => FundPortfolioIntentRules.TryMatch(
                message, [new FundAliasEntry(Guid.NewGuid(), "صندوق اهرمی نمونه", "اهرم", ["اهرم"])]) is null ? null : FundPortfolioCapability.Code,
            ["green-value-major-holder-buyers"] = message => GreenValueBuyersIntentRules.TryMatchHolders(message) is null
                ? null : GreenValueMajorHolderBuyersCapability.Code,
            ["green-value-fund-buyers"] = message => GreenValueBuyersIntentRules.TryMatch(message) ? GreenValueFundBuyersCapability.Code : null,
            ["green-valuation-ranking"] = message => GreenValuationRankingIntentRules.TryMatch(message) is null
                ? null : GreenValuationRankingCapability.Code,
            ["major-shareholders"] = message => MajorShareholdersIntentRules.TryMatch(message) is null ? null : MajorShareholdersCapability.Code,
            ["fund-category-fixed-income"] = message => FundCategoryIntentRules.TryMatch(message, []) is null ? null : FundCategoryListCapability.Code,
            ["fund-category-leveraged"] = message => FundCategoryIntentRules.TryMatch(message, []) is null ? null : FundCategoryListCapability.Code,
            ["fund-category-assets-leveraged"] = message => FundCategoryIntentRules.ParseRequest(message) is (_, FundCategoryView.Assets) ? FundCategoryListCapability.Code : null,
            ["fund-types"] = message => FundCategoryIntentRules.TryMatchQuestion(message, []) is { View: FundCategoryView.Types }
                ? FundCategoryListCapability.Code : null,
            ["fund-types-comparison"] = message => FundCategoryIntentRules.TryMatchQuestion(message, []) is { View: FundCategoryView.Comparison }
                ? FundCategoryListCapability.Code : null,
            ["valuation-gauges"] = message => ValuationGaugeIntentRules.TryMatch(message) is null ? null : ValuationGaugeCapability.Code,
            ["industry-comparison"] = message => PeerComparisonIntentRules.IsExplicitComparison(message)
                ? ChatCapabilityAvailability.PeerComparisonCapabilityCode : null,
            ["quarterly-report"] = Interpreted,
            ["balance-sheet"] = Interpreted,
            ["cash-flow"] = Interpreted,
            ["monthly-sales"] = Interpreted,
            ["production-sales-trend"] = message => ProductionSalesTrendIntentRules.TryMatch(message) is null ? null : ProductionSalesTrendCapability.Code,
            ["sales-mix"] = Interpreted,
            ["product-trend"] = Interpreted,
            ["ranking"] = Interpreted,
            ["ime-sales-preview"] = message => ImeSalesPreviewIntentRules.TryMatch(message) is null ? null : ImeSalesPreviewCapability.Code,
            ["ime-product-price"] = message => ImeProductPriceIntentRules.TryMatch(message) is null ? null : ImeProductPriceCapability.Code,
            ["technical-overview"] = message => UnavailableTopicCatalog.Match(message)?.ReasonCode == UnavailableTopicCatalog.TechnicalAnalysisReasonCode
                ? TechnicalOverviewCapability.Code : null,
            ["technical-screen-rsi"] = TechnicalScreen,
            ["technical-screen-golden-cross"] = TechnicalScreen,
            ["technical-screen-combined"] = TechnicalScreen,
            ["valuation-pe-list"] = TechnicalScreen,
            ["technical-radar"] = message => TechnicalRadarIntentRules.Matches(message) ? TechnicalRadarCapability.Code : null,
            ["option-calls"] = message => OptionComparisonIntentRules.TryMatch(message) is null ? null : OptionComparisonCapability.Code,
            ["option-contract-analysis"] = message => OptionAnalyticsIntentRules.TryMatch(message)?.CapabilityCode,
            ["option-volatility"] = message => OptionAnalyticsIntentRules.TryMatch(message)?.CapabilityCode,
            ["option-scenario"] = message => OptionScenarioIntentRules.TryMatch(message)?.CapabilityCode,
            ["protective-put-hedge"] = message => OptionHedgeIntentRules.TryMatch(message) is null ? null : OptionAnalyticsCapability.HedgeCode
        };

    public static TheoryData<string> QuestionIds()
    {
        var data = new TheoryData<string>();
        foreach (var question in AskableQuestionCatalogContent.Questions) data.Add(question.Id);
        return data;
    }

    [Theory]
    [MemberData(nameof(QuestionIds))]
    public void Question_WithItsExample_RoutesToItsCapability(string id)
    {
        var question = AskableQuestionCatalogContent.Questions.Single(item => item.Id == id);
        Assert.True(RoutingChecks.TryGetValue(id, out var check), $"Add a routing check for the new catalog question '{id}'.");

        Assert.Equal(question.CapabilityCode, check!(question.AskExample()));
    }

    private static string? Interpreted(string message) =>
        new DeterministicCapabilityInterpreter(
                Registry, null, Feature154RoutingScope.V2, new Feature161CashFlowRoutingScope(true, Feature154RoutingScope.V2))
            .Interpret(message).CapabilityCandidates.FirstOrDefault()?.CapabilityCode;

    private static string? TechnicalScreen(string message) =>
        TechnicalScreenIntentRules.TryMatch(message) is null ? null : TechnicalScreenCapability.Code;

    private static string? FundMeasure(string message, params FundHoldersMeasure[] expected) =>
        FundHoldersIntentRules.TryMatch(message) is { } match && expected.Contains(match.Request.Measure)
            ? FundHoldersCapability.Code
            : null;

    // ---- Harness ----

    private static ChatCapabilityAvailability EverythingOn() =>
        new(
            FinancialDataChatProvider.NoavaranAmin,
            ChatCapabilitySourceMap.Create(new FinancialDataOptions
            {
                ChatProvider = FinancialDataChatProvider.NoavaranAmin,
                CapabilitySources = { [CapabilityExecutionRoutes.ValuationGauges] = "CyclicalWaves" }
            }),
            cyclicalWavesV2RelativeValuationEnabled: true,
            valuationGaugeCardsEnabled: true,
            optionAnswersEnabled: true,
            optionContractAnalysisEnabled: true,
            optionVolatilityEnabled: true,
            optionScenarioEnabled: true,
            optionScreenEnabled: true,
            productionSalesTrendEnabled: true,
            fundPortfolioEnabled: true,
            fundHoldersEnabled: true,
            majorShareholdersEnabled: true,
            greenValueFundBuyersEnabled: true,
            greenValueMajorHolderBuyersEnabled: true,
            greenValuationRankingEnabled: true,
            optionHedgeEnabled: true,
            technicalOverviewEnabled: true,
            technicalScreenEnabled: true,
            technicalRadarEnabled: true);

    internal static AskableQuestionCatalog Catalog(
        IChatCapabilityAvailability availability,
        Feature154RoutingScope? routingScope = null,
        Feature161CashFlowRoutingScope? cashFlowScope = null,
        OptionAnswersOptions? optionAnswers = null,
        DateTimeOffset? now = null)
    {
        routingScope ??= Feature154RoutingScope.V2;
        return new AskableQuestionCatalog(
            Registry,
            availability,
            routingScope,
            cashFlowScope ?? new Feature161CashFlowRoutingScope(true, routingScope),
            optionAnswers ?? new OptionAnswersOptions { Enabled = true, StarterCardEnabled = true },
            new FixedTimeProvider(now ?? Today));
    }

    internal static AskableQuestionCatalog CatalogWithEverythingOn(DateTimeOffset? now = null) => Catalog(EverythingOn(), now: now);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
