using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 208 Slice B: wordings (AC-6), non-regression (AC-8), Codal overlay (AC-7), card, text and billing.</summary>
public sealed class Ime208ChatAnswerTests
{
    [Theory]
    [InlineData("روند قیمت گندله کگهر در بورس کالا", new[] { "گندله", "کگهر" }, null, false)]
    [InlineData("قیمت گندله کگهر در بورس کالا", new[] { "گندله", "کگهر" }, null, false)]
    [InlineData("نرخ فروش کاتد فملی در بورس کالا", new[] { "کاتد", "فملی" }, null, false)]
    [InlineData("قیمت هر تن گندله کگهر در بورس کالا چقدر است؟", new[] { "گندله", "کگهر" }, null, false)]
    [InlineData("روند قیمت گندله کگهر در بورس کالا در ۶ ماه اخیر", new[] { "گندله", "کگهر" }, 6, false)]
    [InlineData("نمودار قیمت شمش فولاد در بورس کالا در ۲ سال گذشته", new[] { "شمش", "فولاد" }, 24, false)]
    [InlineData("قیمت گندله در بورس کالا یکسال اخیر", new[] { "گندله" }, 12, false)]
    [InlineData("محصولات کگهر در بورس کالا", new[] { "کگهر" }, null, true)]
    [InlineData("محصولات کگهر در بورس کالا چیست", new[] { "کگهر" }, null, true)]
    public void AC6_wordings_match(string message, string[] words, int? months, bool listOnly)
    {
        var request = ImeProductPriceIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.Equal(words, request.Words);
        Assert.Equal(months, request.Months);
        Assert.Equal(listOnly, request.ListOnly);
    }

    /// <summary>AC-8: without «بورس کالا», or with another kind of question, a wording keeps its route.</summary>
    [Theory]
    [InlineData("روند فروش گندله کگهر در ۱۲ ماههٔ اخیر")]
    [InlineData("روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟")]
    [InlineData("نرخ فروش آهن اسفنجی کچاد")]
    [InlineData("قیمت فولاد")]
    [InlineData("فروش فولاد در بورس کالا")]
    [InlineData("فروش بورس کالای فولاد")]
    [InlineData("روند فروش ماهانه فملی")]
    [InlineData("پیش بینی قیمت گندله کگهر در بورس کالا")]
    [InlineData("مقایسه قیمت گندله کگهر و گل گهر در بورس کالا")]
    [InlineData("بورس کالا چیست")]
    [InlineData("قیمت سهام کگهر در بورس کالا")]
    public void AC8_other_wordings_keep_their_routes(string message) =>
        Assert.Null(ImeProductPriceIntentRules.TryMatch(message));

    [Fact]
    public void The_sales_preview_rules_do_not_take_price_questions() =>
        Assert.Null(ImeSalesPreviewIntentRules.TryMatch("روند قیمت گندله کگهر در بورس کالا"));

    [Fact]
    public void Splits_try_the_share_at_the_end_first()
    {
        var splits = ImeProductPriceIntentRules.Splits(["کاتد", "مس", "فملی"]).ToList();

        Assert.Equal(("فملی", "کاتد مس"), splits[0]);
        Assert.Equal(("مس فملی", "کاتد"), splits[1]);
        Assert.Contains(("کاتد", "مس فملی"), splits);
    }

    [Theory]
    [InlineData(12, "گندله")]
    [InlineData(null, "شمش 5SP")]
    [InlineData(6, null)]
    public void The_product_and_window_travel_in_the_slot(int? months, string? product)
    {
        var request = new ImeProductPriceQuestion([], "کگهر", product, months);

        Assert.Equal((months, product), ImeProductPriceQuestion.ParseSlot(request.SlotValue));
    }

    [Fact]
    public async Task The_matcher_finds_the_share_and_leaves_the_product()
    {
        var on = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, imeProductPriceEnabled: true);
        var resolver = new Resolver("کگهر", "فملی", "فولاد");

        var trend = await new ImeProductPriceMatcher(on, resolver).MatchAsync(Request("روند قیمت گندله کگهر در بورس کالا"), CancellationToken.None);
        Assert.Equal(("کگهر", "گندله"), (trend!.CompanyText, trend.ProductText));

        var list = await new ImeProductPriceMatcher(on, resolver).MatchAsync(Request("محصولات کگهر در بورس کالا"), CancellationToken.None);
        Assert.Equal(("کگهر", (string?)null), (list!.CompanyText, list.ProductText));

        // No share among the words: they are the product and the gate asks which share.
        var unnamed = await new ImeProductPriceMatcher(on, resolver).MatchAsync(Request("قیمت گندله در بورس کالا"), CancellationToken.None);
        Assert.Equal(((string?)null, "گندله"), (unnamed!.CompanyText, unnamed.ProductText));
    }

    [Fact]
    public async Task AC6_with_the_switch_off_the_question_is_not_routed()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty);

        Assert.Null(await new ImeProductPriceMatcher(off, new Resolver("کگهر")).MatchAsync(Request("روند قیمت گندله کگهر در بورس کالا"), CancellationToken.None));
    }

    [Theory]
    [InlineData(ImeProductPriceCapability.Code, "x")]
    [InlineData(null, "روند قیمت گندله کگهر در بورس کالا")]
    public void OQ543_a_trend_is_billed_as_the_monthly_sales_answer(string? capability, string message) =>
        Assert.Equal(AiQueryBillingOperationSelector.MonthlySalesTrendOperationCode, AiQueryBillingOperationSelector.Select(capability, message));

    [Fact]
    public void OQ543_the_product_list_settles_free_and_the_trend_does_not()
    {
        var list = ImeProductPriceCardBuilder.ProductList("کگهر", "سنگ آهن گهرزمین", Day1, Day2, [Item("گندله")], null);
        var trend = Card();

        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(Executed(list)));
        Assert.Equal("Completed", SemanticBillingCompletionStatus.For(Executed(trend)));
    }

    [Fact]
    public void The_card_takes_the_cash_line_as_main_and_keeps_credit_apart()
    {
        var card = Card();

        Assert.Equal(ImeProductPriceCardMode.Trend, card.Mode);
        Assert.Equal(ImePriceBucket.Cash, card.MainSeries!.Bucket);
        Assert.Equal(ImePriceBucket.Credit, Assert.Single(card.OtherSeries).Bucket);
        Assert.Equal("گندله", card.ProductLabel);
        var summary = card.Summary!;
        Assert.Equal(6_000_000m, summary.LastPrice);
        Assert.Equal(6_000_000m, summary.LastMonthPrice);
        // Aban 5,000,000 → Azar 6,000,000.
        Assert.Equal(20m, summary.MonthChangePercent);
        Assert.Equal("آبان ۱۴۰۵", summary.PreviousMonthLabelFa);
    }

    [Fact]
    public void AC7_the_Codal_rate_shows_only_when_the_unit_matches()
    {
        var card = Card();

        var matched = ImeProductPriceCardBuilder.WithCodal(card, card.MainSeries!, Codal("تن"));
        var point = Assert.Single(matched.CodalRates);
        Assert.Equal(140508, point.YearMonth);
        Assert.Equal(4_800_000m, point.RateToman);
        Assert.Null(matched.CodalNoteFa);

        var otherUnit = ImeProductPriceCardBuilder.WithCodal(card, card.MainSeries!, Codal("کیلوگرم"));
        Assert.Empty(otherUnit.CodalRates);
        Assert.Equal(ImeProductPriceCardBuilder.CodalNotShownFa, otherUnit.CodalNoteFa);
    }

    [Fact]
    public void The_text_carries_the_price_the_change_the_Codal_rate_and_the_disclaimer()
    {
        var card = ImeProductPriceCardBuilder.WithCodal(Card(), Card().MainSeries!, Codal("تن"));

        var text = ImeProductPriceTextComposer.Compose(card);

        Assert.Contains("روند قیمت گندله کگهر در بورس کالا", text);
        Assert.Contains("۶٬۰۰۰٬۰۰۰ تومان بر تن", text);
        Assert.Contains("+۲۰٫۰٪ نسبت به آبان ۱۴۰۵", text);
        Assert.Contains("(کدال: ۴٬۸۰۰٬۰۰۰)", text);
        Assert.Contains("نسیه", text);
        Assert.Contains(ImeProductPriceCardBuilder.DisclaimerFa, text);
    }

    [Fact]
    public void The_list_text_names_each_product_and_how_to_ask_for_its_trend()
    {
        var list = ImeProductPriceCardBuilder.ProductList("کگهر", "سنگ آهن گهرزمین", Day1, Day2, [Item("گندله"), Item("کنسانتره")], null);

        var text = ImeProductPriceTextComposer.Compose(list);

        Assert.Contains("محصولات کگهر در بورس کالا", text);
        Assert.Contains("• کنسانتره", text);
        Assert.Contains("«روند قیمت گندله کگهر در بورس کالا»", text);
    }

    [Fact]
    public void The_capability_is_registered_gate_routed()
    {
        var definition = new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()).Find(ImeProductPriceCapability.Code)!;

        Assert.True(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.ImeProductPrice, definition.ExecutionRoute);
    }

    private static readonly DateOnly Day1 = new(2026, 11, 1); // 1405/08/10
    private static readonly DateOnly Day2 = new(2026, 11, 29); // 1405/09/08

    private static ImePriceTrade Trade(DateOnly day, decimal price, ImePriceBucket bucket = ImePriceBucket.Cash) =>
        new(day, "گندله", "تن", bucket, 1_000, price * 1_000, price * 1_000, null, price, price * 0.9m, price, price, 1_000, 2_000);

    private static ImeProductPriceCard Card()
    {
        // Price in rial per kg = thousand rial per ton; 50,000 → 5,000,000 toman per ton.
        var series = ImeProductPriceCalculator.Series(
            [Trade(Day1, 50_000), Trade(Day2, 60_000), Trade(Day2, 70_000, ImePriceBucket.Credit)], ImeShamsiDate.YearMonthOf);
        var group = new ImeProductGroupView("گندله", "گندله", ["گندله"], 180_000_000m, Day2);
        var result = new ImeProductPriceResult(
            ImeProductPriceStatus.Ok,
            new ImeMappedCompanyView(Guid.NewGuid(), "سنگ آهن گهرزمین", "کگهر", "NoavaranAmin", "1"),
            Day1, Day2, [group], group, ["گندله"], series);
        return ImeProductPriceCardBuilder.Trend("کگهر", "سنگ آهن گهرزمین", result);
    }

    private static ImeProductPriceListItem Item(string label) =>
        new(label, label, [], 1_000m, Day2, "۸ آذر ۱۴۰۵", 6_000_000m, "تومان بر تن");

    private static MonthlyProductTrendResult Codal(string unit) => new(
        MonthlyProductTrendResult.Discriminator, MonthlyProductTrendResult.CurrentVersion, MonthlyProductTrendResolutionState.Resolved,
        "کگهر", "1", "سنگ آهن گهرزمین", "کگهر", "k", null, null, "گندله", unit,
        [
            new MonthlyProductTrendPoint(new JalaliPeriod(1405, 8), "آبان", "k", "گندله", unit, 1, 1, 1, 1, 4_800_000m,
                MonthlyProductTrendRateStatus.ValidRate, []),
            // Outside the card's window.
            new MonthlyProductTrendPoint(new JalaliPeriod(1404, 1), "فروردین", "k", "گندله", unit, 1, 1, 1, 1, 3_000_000m,
                MonthlyProductTrendRateStatus.ValidRate, [])
        ],
        [], []);

    private static CapabilityExecutionResult Executed(ImeProductPriceCard card) =>
        new(ImeProductPriceCapability.Code, 1, CapabilityExecutionStatus.Executed, "ok", card);

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "c1");

    private sealed class Resolver(params string[] symbols) : ICanonicalQueryEntityResolver
    {
        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(interpretation.EntityMentions.FirstOrDefault()?.Text, cancellationToken);

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) =>
            Task.FromResult<EntityResolutionResult>(mention is not null && symbols.Contains(mention)
                ? new EntityResolutionResult.Resolved(
                    new CanonicalQueryEntity(Guid.NewGuid(), mention, mention, "company", "test"),
                    new EntityResolutionEvidence(EntityResolutionMatchKinds.ExactTicker, 1m))
                : new EntityResolutionResult.NotFound(mention ?? string.Empty));

        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(text, cancellationToken);

        public async Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            await ResolveFromInterpretationAsync(interpretation, cancellationToken) is EntityResolutionResult.Resolved resolved ? [resolved] : [];
    }
}
