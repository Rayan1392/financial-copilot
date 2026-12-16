using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 209: the total assets of one fund and the sum of a fund category, from the latest Codal monthly reports.
/// No database, no model, no provider.
/// </summary>
public sealed class FundTotalAssets209Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly DateOnly Aban = new(2026, 11, 21);
    private static readonly DateOnly Mehr = new(2026, 10, 22);
    private static readonly DateOnly Mordad = new(2026, 8, 22);

    // ---- AC-1, AC-2: the question ----

    [Theory]
    [InlineData("جمع دارایی صندوق‌های اهرمی", FundCategory.Leveraged)]
    [InlineData("جمع دارایی‌های صندوق‌های اهرمی", FundCategory.Leveraged)]
    [InlineData("دارایی صندوق‌های طلا چقدره؟", FundCategory.Gold)]
    [InlineData("مجموع دارایی صندوق‌های بخشی", FundCategory.EquitySector)]
    [InlineData("ارزش کل صندوق‌های سهامی", FundCategory.EquityActive)]
    [InlineData("کل دارایی صندوق های درآمد ثابت چقدر است", FundCategory.FixedIncome)]
    [InlineData("دارایی صندوق‌های اهرمی", FundCategory.Leveraged)]
    [InlineData("حجم صندوق‌های طلا", FundCategory.Gold)]
    public void ASizeQuestion_AsksForTheAssetsView(string message, FundCategory category)
    {
        Assert.Equal((category, FundCategoryView.Assets), FundCategoryIntentRules.ParseRequest(message));
        Assert.Equal(category, FundCategoryIntentRules.TryMatch(message, FundCategories187Tests.Aliases.Funds));
    }

    [Theory]
    [InlineData("فهرست صندوق‌های اهرمی", FundCategory.Leveraged)]
    [InlineData("صندوق‌های طلا کدامند؟", FundCategory.Gold)]
    [InlineData("فهرست کل صندوق‌های سهامی", FundCategory.EquityActive)]
    [InlineData("لیست دارایی صندوق‌های اهرمی", FundCategory.Leveraged)]
    public void AListQuestion_KeepsTheList(string message, FundCategory category) =>
        Assert.Equal((category, FundCategoryView.List), FundCategoryIntentRules.ParseRequest(message));

    [Theory]
    [InlineData("چند صندوق اهرمی داریم")]
    [InlineData("جمع صندوق‌های اهرمی")]
    [InlineData("جمع دارایی صندوق اهرم")]
    [InlineData("جمع دارایی صندوق‌های اهرمی کاریزما")]
    public void OtherQuestions_AreNotCategoryQuestions(string message) =>
        Assert.Null(FundCategoryIntentRules.TryMatch(message, FundCategories187Tests.Aliases.Funds));

    [Theory]
    [InlineData("جمع دارایی صندوق اهرم", true)]
    [InlineData("ارزش صندوق اهرم چقدر است", true)]
    [InlineData("صندوق اهرم چقدر دارایی دارد", true)]
    [InlineData("کل دارایی صندوق اهرم", true)]
    [InlineData("دارایی صندوق اهرم", false)]
    [InlineData("دارایی‌های صندوق اهرم", false)]
    [InlineData("پرتفوی صندوق اهرم", false)]
    [InlineData("ارزش پرتفوی صندوق اهرم", false)]
    public void OneFund_SizeQuestion_IsTold(string message, bool totalAssetsOnly)
    {
        Assert.Equal(totalAssetsOnly, FundPortfolioIntentRules.IsTotalAssetsQuestion(message));
        Assert.NotNull(FundPortfolioIntentRules.TryMatch(message, FundCategories187Tests.Aliases.Funds));
    }

    [Theory]
    [InlineData("جمع دارایی صندوق‌های اهرمی", true, FundCategoryListCapability.Code)]
    [InlineData("جمع دارایی صندوق اهرم", true, FundPortfolioCapability.Code)]
    [InlineData("دارایی صندوق اهرم", true, FundPortfolioCapability.Code)]
    public async Task TheGate_RoutesTheQuestion(string message, bool enabled, string capability)
    {
        var result = await FundCategories187Tests.RunGateAsync(message, enabled);
        Assert.Equal(capability, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task TheGate_LeavesTheSumQuestion_WhenTheSwitchIsOff()
    {
        // AC-6
        var result = await FundCategories187Tests.RunGateAsync("جمع دارایی صندوق‌های اهرمی", enabled: false);
        Assert.NotEqual(FundCategoryListCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- AC-3: the sum ----

    [Fact]
    public void TheAssetsView_SumsTheCurrentReports_AndNamesTheOthers()
    {
        var card = FundCategoryListCardBuilder.Build(FundCategory.Leveraged, Members(), FundCategoryView.Assets);

        Assert.Equal(FundCategoryListCard.AssetsView, card.View);
        Assert.Equal(FundCategoryListCard.CurrentSchemaVersion, card.SchemaVersion);
        Assert.NotNull(card.Assets);
        Assert.Equal(480_000_000_000_000m + 120_000_000_000_000m, card.Assets!.TotalAssets);
        Assert.Equal(2, card.Assets.IncludedCount);
        Assert.Equal(4, card.Assets.FundCount);
        Assert.Equal("1405/08/30", card.Assets.NewestPeriodEndJalali);
        Assert.Equal("1405/07/30", card.Assets.OldestIncludedPeriodEndJalali);
        Assert.Equal(["اهرم", "موج", "قدیم", "بی"], card.Rows.Select(row => row.Symbol));
        Assert.Equal(0.8m, card.Rows[0].ShareOfSum);
        Assert.Equal(0.2m, card.Rows[1].ShareOfSum);
        Assert.False(card.Rows[2].InSum);
        Assert.Null(card.Rows[2].ShareOfSum);
        Assert.Equal(50_000_000_000_000m, card.Rows[2].TotalAssets);
        Assert.Null(card.Rows[3].TotalAssets);

        var text = FundCategoryListTextComposer.Compose(card);
        Assert.StartsWith("جمع دارایی صندوق‌های اهرمی: ۶۰٬۰۰۰ میلیارد تومان\n۲ از ۴ صندوق · گزارش ماهانهٔ مهر ۱۴۰۵ تا آبان ۱۴۰۵", text);
        Assert.Contains("۱. اهرم (صندوق اهرم) · ۴۸٬۰۰۰ میلیارد تومان · ۸۰٪", text);
        Assert.Contains("(در جمع نیامده): قدیم، بی", text);
        Assert.Contains(FundCategoryListTextComposer.NoAdviceLine, text);
    }

    [Fact]
    public void TheListView_IsUnchanged()
    {
        var card = FundCategoryListCardBuilder.Build(FundCategory.Leveraged, Members());

        Assert.Equal(FundCategoryListCard.ListView, card.View);
        Assert.Null(card.Assets);
        Assert.All(card.Rows, row => Assert.False(row.InSum));
        Assert.StartsWith("صندوق‌های اهرمی — ۴ صندوق", FundCategoryListTextComposer.Compose(card));
    }

    [Fact]
    public async Task NoReports_IsAFreeSentence()
    {
        // Requirement 6
        var day = new DateOnly(2026, 12, 6);
        var members = new[]
        {
            new FundCategoryMember(FundListingKey.ForInstrument(Guid.NewGuid()), FundCategory.Gold, "عیار", "صندوق عیار", false, 10m, 0m, 10m, day)
        };
        var executor = new FundCategoryListCapabilityExecutor(new GetFundCategoryListCardUseCase(new Reader(members)));

        var result = await executor.ExecuteAsync(CategoryFrame("جمع دارایی صندوق‌های طلا"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        Assert.Equal(FundCategoryListCapabilityExecutor.NoAssetsReasonCode, result.ReasonCode);
        Assert.Equal(FundCategoryListTextComposer.NoAssetsText(FundCategory.Gold), result.Payload);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(result));
    }

    [Fact]
    public async Task TheExecutor_AnswersTheAssetsView()
    {
        var executor = new FundCategoryListCapabilityExecutor(new GetFundCategoryListCardUseCase(new Reader(Members())));

        var result = await executor.ExecuteAsync(CategoryFrame("جمع دارایی صندوق‌های اهرمی"), Context(), default);

        var card = Assert.IsType<FundCategoryListCard>(result.Payload);
        Assert.True(card.IsAssetsView);
        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
    }

    // ---- AC-4: one fund ----

    [Fact]
    public async Task OneFund_SizeQuestion_GetsOneSentence_AndNoPicture()
    {
        var sample = FundPortfolioCard179Tests.SampleCard();
        var executor = new FundPortfolioCapabilityExecutor(new FixedPortfolio(sample));

        var result = await executor.ExecuteAsync(PortfolioFrame("جمع دارایی صندوق اهرم"), Context(), default);

        var card = Assert.IsType<FundPortfolioCard>(result.Payload);
        Assert.True(card.TotalAssetsOnly);
        var text = FundPortfolioTextComposer.Compose(card);
        Assert.StartsWith($"کل دارایی صندوق {FundPortfolioTextComposer.FundName(card.Symbol, card.OfficialName, card.FundName)} طبق گزارش ماهانهٔ ۱۴۰۵/۰۸/۳۰ در کدال:", text);
        Assert.Contains("«پرتفوی صندوق", text);
        Assert.Equal(FundPortfolioBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(result));
        Assert.Null(AnswerPicture.Select(new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.FundPortfolio,
            null, null, null, null, null, text, false, null, null, FundPortfolioCard: card)));

        var full = await executor.ExecuteAsync(PortfolioFrame("دارایی صندوق اهرم"), Context(), default);
        Assert.False(Assert.IsType<FundPortfolioCard>(full.Payload).TotalAssetsOnly);
    }

    // ---- helpers ----

    private static IReadOnlyList<FundCategoryMember> Members()
    {
        var day = new DateOnly(2026, 12, 6);
        FundCategoryMember M(string symbol, decimal? price, decimal? units, decimal? total, DateOnly? period) =>
            new(FundListingKey.ForInstrument(Guid.NewGuid()), FundCategory.Leveraged, symbol, $"صندوق {symbol}", total is not null, price, 0.5m, units, day)
            {
                TotalAssets = total,
                TotalAssetsPeriodEnd = period
            };
        return
        [
            M("موج", 10m, 1000m, 120_000_000_000_000m, Mehr),
            M("اهرم", 5m, 10m, 480_000_000_000_000m, Aban),
            M("قدیم", 100m, 1000m, 50_000_000_000_000m, Mordad),
            M("بی", 1m, 1m, null, null),
            new(FundListingKey.ForInstrument(Guid.NewGuid()), FundCategory.Gold, "عیار", "صندوق عیار", true, 1m, 0m, 1m, day)
            {
                TotalAssets = 999m,
                TotalAssetsPeriodEnd = Aban
            }
        ];
    }

    private static ValidatedQueryFrame CategoryFrame(string message) =>
        new(FundCategoryListCapability.Code, Registry.Version, [],
            FundCategoryIntentRules.BuildInterpretation(message, Registry.Version));

    private static ValidatedQueryFrame PortfolioFrame(string message)
    {
        var request = new FundPortfolioRequest(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم");
        return new(FundPortfolioCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, FundPortfolioCapability.Code)],
            FundPortfolioIntentRules.BuildInterpretation(message, request, Registry.Version));
    }

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "209", "fa");

    private sealed class Reader(IReadOnlyList<FundCategoryMember> members) : IFundCategoryCatalogReader
    {
        public Task<IReadOnlyList<FundCategoryMember>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(members);
    }

    private sealed class FixedPortfolio(FundPortfolioCard card) : IGetFundPortfolioCardUseCase
    {
        public Task<FundPortfolioCardResult> ExecuteAsync(Guid fundId, DateOnly? periodEnd, FundPortfolioMonthQuery? month,
            CancellationToken cancellationToken) =>
            Task.FromResult(new FundPortfolioCardResult(card, FundPortfolioCardFailure.None));
    }
}
