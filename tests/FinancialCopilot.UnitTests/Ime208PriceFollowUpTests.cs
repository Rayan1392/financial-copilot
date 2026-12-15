using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 208 change «ime-price-follow-ups» (owner, 2026-12-15): IME product price suggestions under the sales answers,
/// from IME trades, after the answer's own suggestions (at most 4, at most 8 in all), only while the answer is on.
/// </summary>
public sealed class Ime208PriceFollowUpTests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static readonly ChatCapabilityAvailability On =
        new(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, imeProductPriceEnabled: true);

    [Fact]
    public async Task Sales_answer_gets_one_price_suggestion_per_IME_product_after_its_own()
    {
        var pipeline = Pipeline(Own(3), Source("کگهر", "گندله", "کنسانتره سنگ آهن", "آهن اسفنجی"));

        var result = await pipeline.BuildAsync(Context(DetectedIntent.MonthlyActivityTrend), default);

        var messages = result.Actions!.Select(action => action.Message).ToArray();
        Assert.Equal(["a0", "a1", "a2",
            "روند قیمت گندله کگهر در بورس کالا",
            "روند قیمت کنسانتره سنگ آهن کگهر در بورس کالا",
            "روند قیمت آهن اسفنجی کگهر در بورس کالا"], messages);
        var ime = result.Actions!.Skip(3).ToArray();
        Assert.All(ime, action =>
        {
            Assert.Equal(ImeProductPriceCapability.Code, action.CapabilityCode);
            Assert.Equal(SuggestedActionKind.RunRelatedCapability, action.Kind);
            Assert.Equal(ImeProductPriceFollowUps.RelevanceReason, action.RelevanceReason);
        });
    }

    [Fact]
    public async Task At_most_four_IME_suggestions_and_eight_in_all()
    {
        var pipeline = Pipeline(Own(5), Source("کگهر", "گندله", "کنسانتره", "آهن اسفنجی", "سنگ آهن", "شمش"));

        var result = await pipeline.BuildAsync(Context(DetectedIntent.ProductRevenueMix), default);

        Assert.Equal(FollowUpSuggestionPipeline.MaximumPresentedActionsWithImePrices, result.Actions!.Count);
        Assert.Equal(3, result.Actions!.Count(action => action.CapabilityCode == ImeProductPriceCapability.Code));
        Assert.Equal(4, (await new ImeProductPriceFollowUps(On, Registry, Source("کگهر", "گندله", "کنسانتره", "آهن اسفنجی", "سنگ آهن", "شمش"))
            .BuildAsync(Context(DetectedIntent.ProductionSalesTrend), default)).Count);
    }

    [Fact]
    public async Task Switch_off_adds_nothing()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin);
        var pipeline = new FollowUpSuggestionPipeline([Own(2)], null, new ImeProductPriceFollowUps(off, Registry, Source("کگهر", "گندله")));

        var result = await pipeline.BuildAsync(Context(DetectedIntent.MonthlyActivityTrend), default);

        Assert.Equal(["a0", "a1"], result.Actions!.Select(action => action.Message));
    }

    [Theory]
    [InlineData(DetectedIntent.FinancialStatementTableLookup, DialogueOutcome.Answered)]
    [InlineData(DetectedIntent.MonthlyActivityTrend, DialogueOutcome.NoData)]
    public async Task Other_answers_and_non_answers_get_none(DetectedIntent intent, DialogueOutcome outcome)
    {
        var pipeline = Pipeline(Own(1), Source("کگهر", "گندله"));

        var result = await pipeline.BuildAsync(Context(intent, outcome), default);

        Assert.Equal(["a0"], result.Actions!.Select(action => action.Message));
    }

    [Fact]
    public async Task A_company_without_IME_sales_or_a_failed_read_loses_only_the_buttons()
    {
        var none = await new ImeProductPriceFollowUps(On, Registry, new Fake(_ => null)).BuildAsync(Context(DetectedIntent.MonthlyActivityTrend), default);
        var failed = await new ImeProductPriceFollowUps(On, Registry, new Fake(_ => throw new InvalidOperationException("db")))
            .BuildAsync(Context(DetectedIntent.MonthlyActivityTrend), default);

        Assert.Empty(none);
        Assert.Empty(failed);
    }

    [Fact]
    public async Task Labels_that_would_not_route_back_are_dropped_and_duplicates_of_own_suggestions_skipped()
    {
        // «تولید» is a reject word of the price rules; the own suggestion already holds the گندله text.
        var own = new FixedProvider(["روند قیمت گندله کگهر در بورس کالا"]);
        var pipeline = new FollowUpSuggestionPipeline([own], null,
            new ImeProductPriceFollowUps(On, Registry, Source("کگهر", "گندله", "تولید ویژه", "آهن اسفنجی")));

        var result = await pipeline.BuildAsync(Context(DetectedIntent.MonthlyActivityTrend), default);

        Assert.Equal(["روند قیمت گندله کگهر در بورس کالا", "روند قیمت آهن اسفنجی کگهر در بورس کالا"],
            result.Actions!.Select(action => action.Message));
    }

    [Fact]
    public async Task Every_suggestion_text_is_understood_by_the_price_rules()
    {
        var actions = await new ImeProductPriceFollowUps(On, Registry, Source("فملی", "کاتد مس", "مس"))
            .BuildAsync(Context(DetectedIntent.MonthlyActivityTrend, symbol: "فملی"), default);

        Assert.Equal(2, actions.Count);
        Assert.All(actions, action => Assert.NotNull(ImeProductPriceIntentRules.TryMatch(action.Message)));
    }

    private static FollowUpSuggestionPipeline Pipeline(IFollowUpSuggestionProvider own, IImeFollowUpProductSource source) =>
        new([own], null, new ImeProductPriceFollowUps(On, Registry, source));

    private static FixedProvider Own(int count) => new(Enumerable.Range(0, count).Select(index => $"a{index}").ToArray());

    private static Fake Source(string symbol, params string[] labels) => new(_ => new ImeFollowUpProducts(symbol, labels));

    private static FollowUpSuggestionContext Context(
        DetectedIntent intent, DialogueOutcome outcome = DialogueOutcome.Answered, string symbol = "کگهر") =>
        new(new AiQueryRequest("پرسش", Guid.NewGuid(), Guid.NewGuid(), "c") { SemanticFrame = Frame(symbol) }, intent, outcome, "fa");

    private static ValidatedQueryFrame Frame(string symbol) => new(
        "monthly_activity_trend", 1,
        [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, symbol, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid,
            "monthly_activity_trend", CanonicalEntity: new CanonicalQueryEntity(Guid.NewGuid(), symbol, "شرکت", "company", "exact_ticker"))],
        new(symbol, symbol, "fa", [], [], [], null, null, null, [], [], 1m, [], 1));

    private sealed class Fake(Func<string, ImeFollowUpProducts?> find) : IImeFollowUpProductSource
    {
        public Task<ImeFollowUpProducts?> FindAsync(string symbol, CancellationToken cancellationToken) => Task.FromResult(find(symbol));
    }

    private sealed class FixedProvider(string[] messages) : IFollowUpSuggestionProvider
    {
        public int Order => 10;
        public bool CanHandle(FollowUpSuggestionContext context) => true;
        public Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<SuggestedAction>>(messages
                .Select(message => new SuggestedAction(message, SuggestedActionKind.RunRelatedCapability, message, message, "x",
                    new Dictionary<string, string>(), "test", 1))
                .ToArray());
    }
}
