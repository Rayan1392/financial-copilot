using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 205 Slice C: FR-9 wordings, FR-12 billing, AC-7 (113 non-regression) and AC-10 (switch off).</summary>
public sealed class Ime205ChatAnswerTests
{
    [Theory]
    [InlineData("فروش بورس کالای فولاد", "فولاد", null)]
    [InlineData("فروش فولاد در بورس کالا", "فولاد", null)]
    [InlineData("فولاد این ماه در بورس کالا چقدر فروخته", "فولاد", null)]
    [InlineData("فولاد این ماه در بورس کالا چقدر فروخته؟", "فولاد", null)]
    [InlineData("پیش‌بینی گزارش ماهانه فولاد", "فولاد", null)]
    [InlineData("پیش بینی گزارش ماهانه فملی", "فملی", null)]
    [InlineData("گزارش ماهانه آذر فولاد چطور میشه", "فولاد", 9)]
    [InlineData("گزارش ماهانه آذر فولاد چطور می‌شه؟", "فولاد", 9)]
    [InlineData("تخمین فروش ماهانه شاراک", "شاراک", null)]
    [InlineData("فروش آبان ۱۴۰۵ شاراک در بورس کالا", "شاراک", 8)]
    [InlineData("آمار بورس کالا فولاد مبارکه", "فولاد مبارکه", null)]
    public void FR9_wordings_route_to_the_preview(string message, string company, int? month)
    {
        var request = ImeSalesPreviewIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.Equal(company, request.CompanyText);
        Assert.Equal(month, request.Month);
    }

    [Fact]
    public void A_sales_question_without_a_share_asks_for_one_and_the_exchange_alone_is_not_a_question_of_this_kind()
    {
        Assert.Null(ImeSalesPreviewIntentRules.TryMatch("فروش بورس کالا")!.CompanyText);
        Assert.Null(ImeSalesPreviewIntentRules.TryMatch("بورس کالا چیست"));
    }

    /// <summary>AC-7: wordings of Features 113/077/129/136 keep their routes (no anchor, or another kind of question).</summary>
    [Theory]
    [InlineData("روند فروش ماهانه فملی")]
    [InlineData("روند فروش ماهانه فملی را نشان بده")]
    [InlineData("فروش ماهانه فملی چقدر بوده؟")]
    [InlineData("نمودار فروش ماهانه کهمدا")]
    [InlineData("آخرین فروش کگل چقدر بوده؟")]
    [InlineData("فروش امسال نسبت به پارسال کچاد")]
    [InlineData("گزارش عملکرد ماهانه فباهنر")]
    [InlineData("گزارش فعالیت ماهانه فباهنر")]
    [InlineData("روند تولید و فروش کگل")]
    [InlineData("نمودار تولید و فروش ماهانه فملی")]
    [InlineData("نرخ فروش آهن اسفنجی کچاد")]
    [InlineData("پرفروش‌ترین محصول کچاد")]
    [InlineData("مقایسه فروش سال جاری و سال گذشته کهمدا")]
    [InlineData("گزارش ماهانه فولاد")]
    [InlineData("گزارش ماهانه آذر فولاد")]
    [InlineData("گزارش ماهانه فولاد چطور بود")]
    [InlineData("فروش آذر فولاد")]
    [InlineData("بورس کالا فولاد و فملی")]
    [InlineData("کدام شرکت‌ها در بورس کالا بیشترین فروش را داشتند")]
    [InlineData("قیمت فولاد در بورس کالا")]
    [InlineData("پیش بینی سود فولاد")]
    public void Existing_wordings_keep_their_routes(string message) =>
        Assert.Null(ImeSalesPreviewIntentRules.TryMatch(message));

    [Theory]
    [InlineData(null, null, 140509, null)]
    [InlineData(8, null, 140509, 140508)]
    [InlineData(11, null, 140509, 140411)]
    [InlineData(11, 1403, 140509, 140311)]
    public void The_named_month_travels_in_the_slot_and_resolves_to_the_latest_such_month(int? month, int? year, int current, int? expected)
    {
        var request = new ImeSalesPreviewRequest("فولاد", month, year);
        var (parsedMonth, parsedYear) = ImeSalesPreviewRequest.ParseSlot(request.SlotValue);

        Assert.Equal(month, parsedMonth);
        Assert.Equal(year, parsedYear);
        Assert.Equal(expected, new ImeSalesPreviewRequest(null, parsedMonth, parsedYear).ResolveYearMonth(current));
    }

    [Theory]
    [InlineData(ImeSalesPreviewCapability.Code, "P/E فولاد")]
    [InlineData(null, "فروش بورس کالای فولاد")]
    [InlineData(null, "پیش‌بینی گزارش ماهانه فولاد")]
    public void FR12_the_answer_is_billed_as_the_monthly_sales_answer(string? capability, string message) =>
        Assert.Equal(AiQueryBillingOperationSelector.MonthlySalesTrendOperationCode,
            AiQueryBillingOperationSelector.Select(capability, message));

    [Fact]
    public async Task AC10_with_the_switch_off_the_question_keeps_its_route()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty);
        var on = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, imeSalesPreviewEnabled: true);
        var request = new AiQueryRequest("فروش بورس کالای فولاد", Guid.NewGuid(), Guid.NewGuid(), "c1");
        var entity = new CanonicalQueryEntity(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "company", "test");

        Assert.Null(await new ImeSalesPreviewMatcher(off, new Resolver(entity)).MatchAsync(request, CancellationToken.None));
        Assert.Equal("فولاد", (await new ImeSalesPreviewMatcher(on, new Resolver(entity)).MatchAsync(request, CancellationToken.None))!.CompanyText);
        // An unknown word in the company place is another kind of question.
        Assert.Null(await new ImeSalesPreviewMatcher(on, new Resolver(null)).MatchAsync(request, CancellationToken.None));
    }

    [Fact]
    public void The_capability_is_registered_gate_routed_with_a_required_symbol()
    {
        var definition = new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()).Find(ImeSalesPreviewCapability.Code)!;

        Assert.True(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.ImeSalesPreview, definition.ExecutionRoute);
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
}
