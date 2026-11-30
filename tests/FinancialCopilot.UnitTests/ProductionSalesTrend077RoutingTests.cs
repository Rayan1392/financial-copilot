using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.ProductionSales;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 077 «production-sales-quantity-chart», AC-06 and AC-14: which messages become a production question. A message
/// the matcher leaves alone keeps the route it has without this answer.
/// </summary>
public sealed class ProductionSalesTrend077RoutingTests
{
    [Theory]
    [InlineData("روند تولید و فروش بکابل", null)]
    [InlineData("روند فروش و تولید بکابل", null)]
    [InlineData("روند تولید و فروش ماهانه بکابل را نشان بده", null)]
    [InlineData("تولید و فروش بکابل", null)]
    [InlineData("نمودار تولید بکابل", null)]
    [InlineData("چارت تولید ماهانه بکابل", null)]
    [InlineData("لطفا روند تولید نماد بکابل رو نشونم بده", null)]
    [InlineData("بکابل روند تولید", null)]
    [InlineData("تولید بکابل", null)]
    [InlineData("تولید ماهانه بکابل", null)]
    [InlineData("میزان تولید و فروش بکابل چقدر است؟", null)]
    [InlineData("روند تولید بکابل در ۶ ماه اخیر", 6)]
    [InlineData("روند تولید بکابل در شش ماه گذشته", 6)]
    [InlineData("روند تولید و فروش ۱۲ماهه بکابل", 12)]
    // The example of the Telegram help text.
    [InlineData("روند تولید و فروش بکابل را در ۱۲ ماه اخیر بررسی کن", 12)]
    [InlineData("production trend بکابل", null)]
    [InlineData("show me the production and sales trend of بکابل", null)]
    public async Task ProductionQuestions_GetTheProductionAnswer(string message, int? lastMonths)
    {
        var match = await Matcher().MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.Equal("بکابل", match.CompanyText);
        Assert.Equal(lastMonths, match.LastMonths);
        Assert.False(match.MonthsNotSupported);
        Assert.Equal((lastMonths, false), ProductionSalesTrendRequest.ParseSlot(match.SlotValue));
    }

    [Theory]
    // The sales chart.
    [InlineData("روند فروش ماهانه بکابل")]
    [InlineData("چارت فروش بکابل")]
    [InlineData("نمودار فروش بکابل")]
    [InlineData("فروش بکابل")]
    // Products.
    [InlineData("روند تولید گندله کگل")]
    [InlineData("نمودار تولید گندله کگل")]
    [InlineData("روند تولید محصولات بکابل")]
    [InlineData("تولید گندله کگل")]
    [InlineData("نرخ فروش گندله کگل")]
    // Rankings, screens, lists and comparisons.
    [InlineData("شرکت هایی که تولید ماهانه آنها رشد داشته")]
    [InlineData("کیفیت فروش ماهانه بکابل")]
    [InlineData("لیست گزارش های تولید و فروش امروز")]
    [InlineData("گزارش تولید و فروش ماهانه منتشر شده امروز")]
    [InlineData("مقایسه تولید بکابل و کگل")]
    [InlineData("روند تولید بکابل و کگل")]
    // One month, conditions, interpretation, advice and alerts.
    [InlineData("تولید بکابل در مهر ۱۴۰۵")]
    [InlineData("روند تولید بکابل از ۱۴۰۳")]
    [InlineData("رشد تولید بکابل بالای ۲۰ درصد")]
    [InlineData("تحلیل روند تولید بکابل")]
    [InlineData("چرا تولید بکابل کم شد")]
    [InlineData("روند تولید بکابل خوب است بخرم؟")]
    [InlineData("هزینه تولید بکابل")]
    [InlineData("بهای تمام شده تولید بکابل")]
    [InlineData("وقتی گزارش تولید بکابل آمد خبر بده")]
    // Names and general talk.
    [InlineData("تولید نیروی برق آبادان")]
    [InlineData("روند تولید نیروی برق آبادان")]
    [InlineData("تولید")]
    [InlineData("تولید ناخالص داخلی چیست")]
    [InlineData("تولید ناشناس")]
    [InlineData("بررسی تولید بکابل")]
    [InlineData("سلام")]
    public async Task OtherQuestions_KeepTheirRoute(string message) =>
        Assert.Null(await Matcher().MatchAsync(Request(message), default));

    [Fact]
    public async Task AnUnknownCompanyInAnExplicitForm_IsThisQuestion_SoItGetsTheExistingClarification()
    {
        var match = await Matcher().MatchAsync(Request("روند تولید و فروش ناشناس"), default);

        Assert.Equal("ناشناس", match?.CompanyText);
    }

    [Fact]
    public async Task MoreThanTwelveMonths_IsKeptAsNotSupported()
    {
        var match = await Matcher().MatchAsync(Request("روند تولید بکابل در ۲۴ ماه اخیر"), default);

        Assert.True(match?.MonthsNotSupported);
        Assert.Equal(((int?)null, true), ProductionSalesTrendRequest.ParseSlot(match!.SlotValue));
    }

    [Theory]
    [InlineData("روند تولید و فروش بکابل")]
    [InlineData("نمودار تولید بکابل")]
    [InlineData("تولید بکابل")]
    public async Task SwitchOff_OrAnotherDataSource_MatchesNothing(string message)
    {
        Assert.Null(await Matcher(enabled: false).MatchAsync(Request(message), default));
        Assert.Null(await Matcher(provider: FinancialDataChatProvider.CyclicalWaves).MatchAsync(Request(message), default));
    }

    [Fact]
    public async Task AFailedCompanyCatalog_LeavesTheExistingRoute() =>
        Assert.Null(await new ProductionSalesTrendMatcher(Availability(true), new Companies(fails: true))
            .MatchAsync(Request("روند تولید بکابل"), default));

    [Theory]
    [InlineData("months=0")]
    [InlineData("months=13")]
    [InlineData("months=-1")]
    [InlineData("other")]
    [InlineData(null)]
    public void AnUnreadableWindowSlot_IsTheDefaultWindow(string? slot) =>
        Assert.Equal(((int?)null, false), ProductionSalesTrendRequest.ParseSlot(slot));

    [Fact]
    public void Billing_UsesTheMonthlyTrendPrice() =>
        Assert.Equal(
            AiQueryBillingOperationSelector.Select("monthly_activity_trend", "سؤال"),
            AiQueryBillingOperationSelector.Select(ProductionSalesTrendCapability.Code, "سؤال"));

    [Fact]
    public async Task TheSalesChartOffersTheProductionChart_OnlyWhenItWouldAnswer()
    {
        var registry = new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create());
        async Task<SuggestedAction?> Offer(bool enabled, ProductionSalesSource? source) =>
            await new ProductionSalesTrendFollowUpAction(registry, Matcher(enabled), new Reader(source))
                .TryCreateAsync(Context(DetectedIntent.MonthlyActivityTrend, DialogueOutcome.Answered), "بکابل", default);

        var action = await Offer(true, ProductionSalesFixtures.Bakabl());
        Assert.Equal("روند تولید و فروش بکابل", action?.Message);
        Assert.Null(await Offer(false, ProductionSalesFixtures.Bakabl()));
        Assert.Null(await Offer(true, null));
        Assert.Null(await Offer(true, ProductionSalesFixtures.Bakabl() with { Rows = [] }));
    }

    [Theory]
    [InlineData(DialogueOutcome.Answered, true)]
    [InlineData(DialogueOutcome.NoData, true)]
    [InlineData(DialogueOutcome.Failed, false)]
    [InlineData(DialogueOutcome.ClarificationNeeded, false)]
    public void TheProductionAnswerAndItsNonAnswer_OfferTheSalesChart(DialogueOutcome outcome, bool offered)
    {
        var provider = new ProductionSalesTrendFollowUpProvider(null!);
        var result = ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Bakabl()).Result;

        Assert.Equal(offered, provider.CanHandle(
            Context(DetectedIntent.ProductionSalesTrend, outcome) with { ProductionSalesTrend = result }));
        Assert.False(provider.CanHandle(Context(DetectedIntent.ProductionSalesTrend, outcome)));
    }

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "077");

    private static FollowUpSuggestionContext Context(DetectedIntent intent, DialogueOutcome outcome) =>
        new(Request("روند فروش ماهانه بکابل"), intent, outcome, "fa");

    private static ProductionSalesTrendMatcher Matcher(
        bool enabled = true, FinancialDataChatProvider provider = FinancialDataChatProvider.NoavaranAmin) =>
        new(Availability(enabled, provider), new Companies());

    private static ChatCapabilityAvailability Availability(
        bool enabled, FinancialDataChatProvider provider = FinancialDataChatProvider.NoavaranAmin) =>
        new(provider, ChatCapabilitySourceMap.Empty, productionSalesTrendEnabled: enabled);

    private sealed class Reader(ProductionSalesSource? source) : IProductionSalesQuantityReader
    {
        public Task<ProductionSalesSource?> ReadAsync(string symbol, CancellationToken cancellationToken) => Task.FromResult(source);
    }

    private sealed class Companies(bool fails = false) : ICanonicalQueryEntityResolver
    {
        private static readonly string[] Known = ["بکابل", "کگل", "تولید نیروی برق آبادان"];

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default)
        {
            if (fails) throw new InvalidOperationException("catalog");
            return Task.FromResult<EntityResolutionResult>(Known.Contains(mention)
                ? new EntityResolutionResult.Resolved(
                    new CanonicalQueryEntity(Guid.NewGuid(), mention!, mention!, "company", "exact_ticker", "4"),
                    new EntityResolutionEvidence("exact_ticker", 1m))
                : new EntityResolutionResult.Missing("CompanyOrSymbol"));
        }

        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(text, cancellationToken);

        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            ResolveMentionAsync(null, cancellationToken);

        public Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EntityResolutionResult.Resolved>>([]);
    }
}
