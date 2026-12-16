using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 211: «انواع صندوق‌ها» (type titles) and the comparison of the types' total assets. No database, no model.
/// </summary>
public sealed class FundTypes211Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly DateOnly Azar = new(2026, 12, 21);
    private static readonly DateOnly Aban = new(2026, 11, 21);
    private static readonly DateOnly Mordad = new(2026, 8, 22);

    // ---- AC-1: the questions ----

    [Theory]
    [InlineData("انواع صندوق‌ها")]
    [InlineData("انواع صندوق‌ها را نشان بده")]
    [InlineData("انواع صندوق ها")]
    [InlineData("چه نوع صندوق‌هایی داریم؟")]
    [InlineData("صندوق‌ها چند نوع‌اند؟")]
    [InlineData("چند نوع صندوق داریم")]
    [InlineData("دسته‌بندی صندوق‌ها")]
    [InlineData("فهرست انواع صندوق")]
    [InlineData("انواع صندوق‌های سرمایه‌گذاری را نشان بده")]
    public void TypesWordings_AskTheTypesList(string message)
    {
        var question = FundCategoryIntentRules.TryMatchQuestion(message, FundCategories187Tests.Aliases.Funds);
        Assert.NotNull(question);
        Assert.Equal(FundCategoryView.Types, question!.View);
        Assert.Empty(question.Categories);
        Assert.Null(question.Group);
    }

    [Theory]
    [InlineData("انواع صندوق‌های سهامی", FundTypeGroup.Equity)]
    [InlineData("انواع صندوق‌های کالایی", FundTypeGroup.Commodity)]
    public void GroupWordings_AskOneGroup(string message, FundTypeGroup group)
    {
        var question = FundCategoryIntentRules.ParseQuestion(message);
        Assert.NotNull(question);
        Assert.Equal(FundCategoryView.Types, question!.View);
        Assert.Equal(group, question.Group);
    }

    [Theory]
    [InlineData("مقایسه جمع دارایی انواع صندوق‌ها")]
    [InlineData("مقایسهٔ جمع دارایی انواع صندوق‌ها")]
    [InlineData("جمع دارایی انواع صندوق‌ها")]
    [InlineData("جمع دارایی همهٔ صندوق‌ها")]
    [InlineData("جمع دارایی همه صندوق ها")]
    [InlineData("نمودار دارایی انواع صندوق‌ها")]
    [InlineData("کدام نوع صندوق بزرگ‌تر است؟")]
    [InlineData("دارایی صندوق‌ها به تفکیک نوع")]
    [InlineData("مقایسه انواع صندوق‌ها")]
    public void ComparisonWordings_AskEveryType(string message)
    {
        var question = FundCategoryIntentRules.TryMatchQuestion(message, FundCategories187Tests.Aliases.Funds);
        Assert.NotNull(question);
        Assert.Equal(FundCategoryView.Comparison, question!.View);
        Assert.Empty(question.Categories);
    }

    [Theory]
    [InlineData("مقایسه جمع دارایی صندوق‌های طلا و درآمد ثابت", new[] { FundCategory.FixedIncome, FundCategory.Gold })]
    [InlineData("مقایسه صندوق‌های طلا و اهرمی", new[] { FundCategory.Leveraged, FundCategory.Gold })]
    [InlineData("مقایسه جمع دارایی صندوق‌های طلا، درآمد ثابت و اهرمی",
        new[] { FundCategory.Leveraged, FundCategory.FixedIncome, FundCategory.Gold })]
    [InlineData("جمع دارایی صندوق‌های نقره و طلا", new[] { FundCategory.Gold, FundCategory.Silver })]
    public void TwoOrMoreTypes_AskASubset(string message, FundCategory[] categories)
    {
        var question = FundCategoryIntentRules.TryMatchQuestion(message, FundCategories187Tests.Aliases.Funds);
        Assert.NotNull(question);
        Assert.Equal(FundCategoryView.Comparison, question!.View);
        Assert.Equal(categories, question.Categories);
    }

    [Theory]
    [InlineData("جمع دارایی صندوق‌های طلا", FundCategoryView.Assets)]
    [InlineData("فهرست صندوق‌های اهرمی", FundCategoryView.List)]
    [InlineData("صندوق‌های نوع اهرمی", FundCategoryView.List)]
    public void OneType_KeepsItsAnswer(string message, FundCategoryView view)
    {
        var question = FundCategoryIntentRules.ParseQuestion(message);
        Assert.NotNull(question);
        Assert.Equal(view, question!.View);
        Assert.Single(question.Categories);
    }

    [Theory]
    [InlineData("صندوق‌های طلا و اهرمی")]
    [InlineData("همه صندوق‌ها")]
    [InlineData("چند صندوق اهرمی داریم")]
    [InlineData("انواع صندوق‌های طلا")]
    [InlineData("بیشترین دارایی صندوق‌ها")]
    [InlineData("انواع سهام")]
    [InlineData("مقایسه صندوق‌های طلا و اهرمی کاریزما")]
    [InlineData("چرا انواع صندوق‌ها ریختند")]
    public void OtherMessages_KeepTheirRoute(string message) =>
        Assert.Null(FundCategoryIntentRules.TryMatchQuestion(message, FundCategories187Tests.Aliases.Funds));

    // ---- AC-2, AC-3: the cards ----

    [Fact]
    public void TheTypesList_GroupsThePresentTypes()
    {
        var card = FundTypesCardBuilder.BuildTypes(Members(), null);

        Assert.True(card.IsTypesView);
        Assert.Equal(FundCategoryListCard.CurrentSchemaVersion, card.SchemaVersion);
        Assert.Equal(["سهامی", "درآمد ثابت و مختلط", "کالایی", "سایر"], card.Types!.Select(group => group.Title));
        Assert.Equal(["اهرمی"], card.Types![0].Types.Select(type => type.Label));
        Assert.Equal(["طلا", "نقره"], card.Types![2].Types.Select(type => type.Label));
        Assert.Equal(5, card.Total);
        Assert.True(card.HasRows());

        var text = FundCategoryListTextComposer.Compose(card);
        Assert.StartsWith("انواع صندوق‌ها (۵ نوع)", text);
        Assert.Contains("کالایی: طلا، نقره", text);

        var equity = FundTypesCardBuilder.BuildTypes(Members(), FundTypeGroup.Equity);
        Assert.Single(equity.Types!);
        Assert.StartsWith("انواع صندوق‌های سهامی (۱ نوع)", FundCategoryListTextComposer.Compose(equity));
    }

    [Fact]
    public void TheComparison_EqualsTheOneTypeSums_LargestFirst()
    {
        var members = Members();
        var card = FundTypesCardBuilder.BuildComparison(members, []);
        var comparison = card.Comparison!;

        Assert.True(card.IsComparisonView);
        Assert.True(comparison.AllTypes);
        Assert.Equal(["fixed-income", "gold", "leveraged"], comparison.Rows.Select(row => row.Code));
        foreach (var row in comparison.Rows)
        {
            var category = FundCategories.FromCode(row.Code)!.Value;
            var single = FundCategoryListCardBuilder.Build(category, members, FundCategoryView.Assets).Assets!;
            Assert.Equal(single.TotalAssets, row.TotalAssets);
            Assert.Equal(single.IncludedCount, row.IncludedCount);
            Assert.Equal(single.FundCount, row.FundCount);
        }

        Assert.Equal(comparison.Rows.Sum(row => row.TotalAssets), comparison.TotalAssets);
        Assert.InRange(comparison.Rows.Sum(row => row.Share), 0.9999m, 1.0001m);
        // The leveraged fund with an old report is outside its type's sum; silver and project have no report.
        Assert.Equal(4, comparison.IncludedCount);
        Assert.Equal(7, comparison.FundCount);
        Assert.Equal(["نقره", "پروژه"], comparison.WithoutReports.Select(item => item.Label));
        Assert.Equal("1405/09/30", comparison.NewestPeriodEndJalali);
        Assert.Equal("1405/08/30", comparison.OldestIncludedPeriodEndJalali);

        var text = FundCategoryListTextComposer.Compose(card);
        Assert.StartsWith("مقایسهٔ جمع دارایی انواع صندوق‌ها\nجمع همهٔ انواع: ۷۰٬۰۰۰ میلیارد تومان · ۴ از ۷ صندوق · گزارش ماهانهٔ آبان ۱۴۰۵ تا آذر ۱۴۰۵", text);
        Assert.Contains("۱. درآمد ثابت · ۵۰٬۰۰۰ میلیارد تومان (۷۱٫۴٪) · ۲ از ۲ صندوق", text);
        Assert.Contains("بدون گزارش ماهانه در ساپیو: نقره (۱ صندوق)، پروژه (۱ صندوق)", text);
        Assert.Contains(FundCategoryListTextComposer.NoAdviceLine, text);
    }

    [Fact]
    public void ASubset_ComparesOnlyTheNamedTypes()
    {
        var card = FundTypesCardBuilder.BuildComparison(Members(), [FundCategory.Gold, FundCategory.Leveraged]);

        Assert.False(card.Comparison!.AllTypes);
        Assert.Equal(["gold", "leveraged"], card.Comparison.Rows.Select(row => row.Code));
        Assert.Equal("اهرمی، طلا", card.CategoryLabel);
        Assert.Empty(card.Comparison.WithoutReports);
    }

    // ---- AC-4: credits, picture ----

    [Fact]
    public async Task TheTypesList_IsFree_AndTheComparison_IsOneCredit()
    {
        var executor = new FundCategoryListCapabilityExecutor(new GetFundCategoryListCardUseCase(new Reader(Members())));

        var types = await executor.ExecuteAsync(Frame("انواع صندوق‌ها"), Context(), default);
        Assert.Equal(CapabilityExecutionStatus.Executed, types.Status);
        Assert.True(Assert.IsType<FundCategoryListCard>(types.Payload).IsTypesView);
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(types));

        var comparison = await executor.ExecuteAsync(Frame("مقایسه جمع دارایی انواع صندوق‌ها"), Context(), default);
        var card = Assert.IsType<FundCategoryListCard>(comparison.Payload);
        Assert.True(card.IsComparisonView);
        Assert.Equal(FundCategoryListBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(comparison));
        Assert.Equal(FundCategoryListBillingPolicy.CreditsPerAnswer, FundCategoryListBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(comparison)));

        Assert.Null(Picture(Assert.IsType<FundCategoryListCard>(types.Payload)));
        var picture = Picture(card);
        Assert.NotNull(picture);
        Assert.StartsWith("📊 مقایسهٔ جمع دارایی انواع صندوق‌ها", TelegramAnswerPictureCaption.Compose(picture!));
    }

    [Fact]
    public async Task AComparisonWithoutReports_IsAFreeSentence()
    {
        var day = new DateOnly(2026, 12, 6);
        var members = new[]
        {
            new FundCategoryMember(FundListingKey.ForInstrument(Guid.NewGuid()), FundCategory.Project, "نور", "صندوق نور", false, 1m, 0m, 1m, day)
        };
        var executor = new FundCategoryListCapabilityExecutor(new GetFundCategoryListCardUseCase(new Reader(members)));

        var result = await executor.ExecuteAsync(Frame("مقایسه جمع دارایی انواع صندوق‌ها"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        Assert.Contains("پروژه (۱ صندوق)", Assert.IsType<string>(result.Payload));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(result));
    }

    // ---- helpers ----

    private static AnswerPicture? Picture(FundCategoryListCard card) =>
        AnswerPicture.Select(new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, FundCategoryListTextComposer.Compose(card), false, null, null, FundCategoryListCard: card));

    private static IReadOnlyList<FundCategoryMember> Members()
    {
        var day = new DateOnly(2026, 12, 6);
        FundCategoryMember M(FundCategory category, string symbol, decimal? total, DateOnly? period) =>
            new(FundListingKey.ForInstrument(Guid.NewGuid()), category, symbol, $"صندوق {symbol}", total is not null, 1m, 0m, 1m, day)
            {
                TotalAssets = total,
                TotalAssetsPeriodEnd = period
            };
        return
        [
            M(FundCategory.FixedIncome, "ثابت۱", 300_000_000_000_000m, Azar),
            M(FundCategory.FixedIncome, "ثابت۲", 200_000_000_000_000m, Aban),
            M(FundCategory.Gold, "عیار", 150_000_000_000_000m, Aban),
            M(FundCategory.Leveraged, "اهرم", 50_000_000_000_000m, Aban),
            M(FundCategory.Leveraged, "قدیم", 40_000_000_000_000m, Mordad),
            M(FundCategory.Silver, "نقران", null, null),
            M(FundCategory.Project, "نور", null, null)
        ];
    }

    private static ValidatedQueryFrame Frame(string message) =>
        new(FundCategoryListCapability.Code, Registry.Version, [], FundCategoryIntentRules.BuildInterpretation(message, Registry.Version));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "211", "fa");

    private sealed class Reader(IReadOnlyList<FundCategoryMember> members) : IFundCategoryCatalogReader
    {
        public Task<IReadOnlyList<FundCategoryMember>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(members);
    }
}
