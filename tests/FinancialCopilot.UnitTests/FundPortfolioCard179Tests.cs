using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 179 T6: the fund card computed from the Ahrom workbook (AC-11), the messages that open it (AC-10, AC-15),
/// month selection and the answers without data (AC-12), and billing (AC-13).
/// </summary>
public sealed class FundPortfolioCard179Tests
{
    private static readonly Guid AhromId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid AtlasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static readonly FundIdentity Ahrom = new(AhromId, "صندوق سرمایه گذاری اهرمی کاریزما", "اهرمی کاریزما", "اهرم", null, ["اهرم"]);

    private static readonly IReadOnlyList<FundAliasEntry> Funds =
    [
        new(AhromId, "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"]),
        new(AtlasId, "اطلس", "اطلس", ["اطلس", "مفید اطلس"])
    ];

    // ---- AC-11: the card of the Ahrom workbook ----

    [Fact]
    public void AhromCard_ShowsTheFiguresOfTheWorkbook()
    {
        var card = Build(AhromSource());

        Assert.Equal("۴۸٬۰۹۹", FundPortfolioTextComposer.BillionToman(card.TotalAssets!.Value));
        Assert.Equal("۴٬۶۴۱", FundPortfolioTextComposer.BillionToman(card.Purchases));
        Assert.Equal("۴٬۲۸۲", FundPortfolioTextComposer.BillionToman(card.Sales));
        Assert.Equal("۴۴٫۷٪", FundPortfolioTextComposer.Percent(card.TopTenWeight));
        Assert.Equal(104, card.HoldingsCount);
        Assert.Equal((6, 8, 41, 47), (card.Counts.NewEntries, card.Counts.FullExits, card.Counts.Increases, card.Counts.Decreases));
        Assert.Equal(6, card.NewEntries.Count);
        Assert.Equal(8, card.FullExits.Count);
        Assert.True(card.BonusShareLines >= 1);
        Assert.Equal("none", card.PreviousMonth.Status);
        Assert.True(card.HasRows());
    }

    [Fact]
    public void AhromCard_OrdersItsListsAndAddsUpToAHundredPercent()
    {
        var card = Build(AhromSource());

        Assert.Equal(card.Holdings.OrderByDescending(item => item.EndingWeight).Select(item => item.Key), card.Holdings.Select(item => item.Key));
        Assert.Equal(card.FullExits.OrderByDescending(item => item.SaleAmount).Select(item => item.SaleAmount), card.FullExits.Select(item => item.SaleAmount));
        Assert.True(card.TopPurchases.Count <= 5 && card.TopSales.Count <= 5);
        Assert.All(card.TopPurchases, item => Assert.False(item.BonusShares && item.PurchaseAmount == 0));
        Assert.All(card.Holdings, item => Assert.True(item.EndingQuantity > 0));
        var mix = card.Mix;
        Assert.InRange(mix.Equity + mix.Options + mix.FundUnits + mix.FixedIncome + mix.Deposits + mix.Other, 0.999m, 1.001m);
        Assert.True(mix.Equity > 0.5m);
        // Without saved mappings and without catalog matches every name is shown as written in the report.
        Assert.Equal(card.Holdings.Count + card.FullExits.Count, card.UnresolvedCount);
    }

    [Fact]
    public void AhromText_NamesTheFundMonthTotalTopThreeAndCounts()
    {
        var text = FundPortfolioTextComposer.Compose(Build(AhromSource()));

        Assert.StartsWith("پرتفوی صندوق اهرم — آبان ۱۴۰۵", text);
        Assert.Contains("وضعیت لحظه‌ای نیست", text);
        Assert.Contains("کل دارایی‌ها: ۴۸٬۰۹۹ میلیارد تومان", text);
        Assert.Contains("۶ ورود، ۸ خروج کامل", text);
        Assert.Contains("۱۰۴ نماد", text);
        Assert.DoesNotContain("بخر", text);
    }

    // ---- Requirement 19, OQ-310: linked partly paid line, bonus shares ----

    [Fact]
    public void APartlyPaidLineLinkedToItsMainName_IsOneHoldingThatGrew()
    {
        var main = Line("بیمه زندگی کاریزما", beginning: 0, ending: 1_000, purchasedQty: 1_000, purchaseCost: 0, weight: 0.003m);
        var partly = Line("بیمه زندگی کاریزما50%تادیه", beginning: 600, ending: 0, soldQty: 0);
        var mappings = new Dictionary<string, FundSecurityMapping>
        {
            [partly.NormalizedName] = new(partly.NormalizedName, null, null, "بیمه زندگی کاریزما")
        };

        var card = FundPortfolioCardBuilder.Build(Ahrom, Source(main, partly), Months(), mappings, new Dictionary<Guid, FundInstrumentRef>());

        var holding = Assert.Single(card.Holdings);
        Assert.Equal("بیمه زندگی کاریزما", holding.Name);
        Assert.Equal(nameof(FundHoldingChangeKind.Increase), holding.Change);
        Assert.Equal(600, holding.BeginningQuantity);
        Assert.True(holding.BonusShares);
        Assert.Equal(0, card.Purchases);
        // Change portfolio-accuracy: the 600 partly paid shares leave without a sale or a transfer of the same
        // quantity, so the report does not explain the month; the holding still grew, and is also counted as unclear.
        Assert.Equal(new FundPortfolioChangeCounts(0, 0, 1, 0, 0, Unclear: 1), card.Counts);
        Assert.Empty(card.FullExits);
    }

    [Fact]
    public void LinesOfOneInstrument_AreAddedTogetherAndShowItsSymbol()
    {
        var instrument = Guid.NewGuid();
        var first = Line("فولاد مبارکه", beginning: 100, ending: 150, weight: 0.1m, instrumentId: instrument, purchasedQty: 50, purchaseCost: 5_000);
        var second = Line("فولاد", beginning: 0, ending: 10, weight: 0.01m);
        var mappings = new Dictionary<string, FundSecurityMapping> { ["فولاد"] = new("فولاد", instrument, "فولاد", null) };
        var instruments = new Dictionary<Guid, FundInstrumentRef> { [instrument] = new(instrument, "فولاد", "فولاد مبارکه اصفهان", "IRO1FOLD0001") };

        var card = FundPortfolioCardBuilder.Build(Ahrom, Source(first, second), Months(), mappings, instruments);

        var holding = Assert.Single(card.Holdings);
        Assert.Equal("فولاد", holding.Symbol);
        Assert.True(holding.IsResolved);
        Assert.Equal(160, holding.EndingQuantity);
        Assert.Equal(0.11m, holding.EndingWeight);
        Assert.Equal(60m, holding.QuantityChangePercent);
        Assert.Equal(5_000, card.Purchases);
        Assert.Equal(0, card.UnresolvedCount);
    }

    [Fact]
    public void ALineWithNoListedSymbol_KeepsItsNameAndIsNotCountedAsUnresolved()
    {
        // BUG-095: «نماد بورسی ندارد».
        var gold = Line("شمش طلا", beginning: 0, ending: 10, weight: 0.02m);
        var unknown = Line("سرمایه گذاری نامعلوم", beginning: 0, ending: 5, weight: 0.01m);
        var mappings = new Dictionary<string, FundSecurityMapping>
        {
            [gold.NormalizedName] = new(gold.NormalizedName, null, null, null, NoListedSymbol: true)
        };

        var card = FundPortfolioCardBuilder.Build(Ahrom, Source(gold, unknown), Months(), mappings, new Dictionary<Guid, FundInstrumentRef>());

        Assert.Equal(2, card.Holdings.Count);
        Assert.Contains(card.Holdings, holding => holding.Name == "شمش طلا");
        Assert.Equal(1, card.UnresolvedCount);
    }

    // ---- Requirement 17, AC-12: months ----

    [Fact]
    public async Task WithoutAMonth_TheLatestReportIsUsed_AndANamedMonthSelectsIt()
    {
        var store = new Store();
        var useCase = new GetFundPortfolioCardUseCase(store, new Catalog());

        var latest = await useCase.ExecuteAsync(AhromId, null, null, default);
        var mehr = await useCase.ExecuteAsync(AhromId, null, new FundPortfolioMonthQuery(7, null), default);
        var exact = await useCase.ExecuteAsync(AhromId, new DateOnly(2026, 10, 22), null, default);

        Assert.Equal("1405/08/30", latest.Card?.PeriodEndJalali);
        Assert.Equal("ok", latest.Card?.PreviousMonth.Status);
        Assert.Equal(2, latest.Card?.Months.Count);
        Assert.Equal("1405/07/30", mehr.Card?.PeriodEndJalali);
        Assert.Equal("none", mehr.Card?.PreviousMonth.Status);
        Assert.Equal("1405/07/30", exact.Card?.PeriodEndJalali);
    }

    [Fact]
    public async Task AMonthNotOnFile_AndAFundWithoutReports_AnswerWithOneSentence()
    {
        var executor = new FundPortfolioCapabilityExecutor(new GetFundPortfolioCardUseCase(new Store(), new Catalog()));

        var missingMonth = await executor.ExecuteAsync(Frame(new FundPortfolioRequest(AhromId, "اهرم", 3, 1405)), Context(), default);
        var noReport = await executor.ExecuteAsync(Frame(new FundPortfolioRequest(AtlasId, "اطلس")), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, missingMonth.Status);
        Assert.Equal(FundPortfolioCapabilityExecutor.MonthNotOnFileReasonCode, missingMonth.ReasonCode);
        Assert.Equal("گزارش پرتفوی صندوق اهرم برای خرداد ۱۴۰۵ ثبت نشده است. ماه‌های ثبت‌شده: آبان ۱۴۰۵، مهر ۱۴۰۵.", missingMonth.Payload);
        Assert.Equal(CapabilityExecutionStatus.NoData, noReport.Status);
        Assert.Equal("برای صندوق اطلس هنوز گزارش پرتفوی ثبت نشده است.", noReport.Payload);
        // AC-12: neither is charged.
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(missingMonth));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(noReport));
    }

    // ---- AC-13: billing ----

    [Fact]
    public async Task ACardWithRows_SettlesAtOneCredit()
    {
        var executor = new FundPortfolioCapabilityExecutor(new GetFundPortfolioCardUseCase(new Store(), new Catalog()));

        var result = await executor.ExecuteAsync(Frame(new FundPortfolioRequest(AhromId, "اهرم")), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        Assert.IsType<FundPortfolioCard>(result.Payload);
        var status = SemanticBillingCompletionStatus.For(result);
        Assert.Equal(FundPortfolioBillingPolicy.AnsweredStatus, status);
        Assert.Equal(1m, FundPortfolioBillingPolicy.FixedCredits(status));
        Assert.Null(FundPortfolioBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(FundPortfolioCapability.Code, "پرتفوی صندوق اهرم"));
    }

    // ---- Requirement 16, AC-10, AC-15: matching ----

    [Theory]
    [InlineData("پرتفوی اهرم", null, null)]
    [InlineData("صندوق اهرم", null, null)]
    [InlineData("اهرم", null, null)]
    [InlineData("اهرم؟", null, null)]
    [InlineData("پورتفوی صندوق اهرم", null, null)]
    [InlineData("دارایی‌های صندوق اهرم", null, null)]
    [InlineData("سبد صندوق اهرم را نشان بده", null, null)]
    [InlineData("پرتفوی صندوق اهرمی کاریزما", null, null)]
    [InlineData("ترکیب دارایی های صندوق اهرم چیه", null, null)]
    [InlineData("پرتفوی اهرم آبان", 8, null)]
    [InlineData("پرتفوی صندوق اهرم در مهر ۱۴۰۵", 7, 1405)]
    [InlineData("show me the portfolio of اهرم", null, null)]
    public async Task FundQuestions_OpenTheCard(string message, int? month, int? year)
    {
        var match = await Matcher().MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.Equal(AhromId, match.FundId);
        Assert.Equal(month, match.Month);
        Assert.Equal(year, match.Year);
        Assert.Equal((AhromId, match.MonthQuery), FundPortfolioRequest.ParseSlot(match.SlotValue)!.Value);
    }

    [Theory]
    // AC-10: option wording and the price question keep their routes (OQ-306).
    [InlineData("اهرم مؤثر ضمخا9021")]
    [InlineData("اهرم موثر ضمخا9021")]
    [InlineData("قیمت اهرم")]
    [InlineData("اهرم ساده کال فولاد")]
    [InlineData("اختیار خرید اهرم")]
    // Other kinds of question, two funds, unknown funds.
    [InlineData("چرا صندوق اهرم ریخت")]
    [InlineData("صندوق اهرم بخرم؟")]
    [InlineData("مقایسه صندوق اهرم و اطلس")]
    [InlineData("پرتفوی اهرم و اطلس")]
    [InlineData("صندوق موج")]
    [InlineData("پرتفوی فولاد")]
    [InlineData("اهرم صندوق")]
    [InlineData("پرتفوی صندوق اهرم ۱۴۰۵")]
    [InlineData("پرتفوی اهرم آبان مهر")]
    [InlineData("صندوق")]
    [InlineData("سلام")]
    public async Task OtherQuestions_KeepTheirRoute(string message) =>
        Assert.Null(await Matcher().MatchAsync(Request(message), default));

    [Fact]
    public async Task SwitchOff_MatchesNothing_AndAFailedCatalogLeavesTheRoute()
    {
        Assert.Null(await Matcher(enabled: false).MatchAsync(Request("پرتفوی صندوق اهرم"), default));
        Assert.Null(await new FundPortfolioMatcher(Availability(true), new Aliases(fails: true)).MatchAsync(Request("پرتفوی صندوق اهرم"), default));
        Assert.Equal(ChatCapabilityAvailability.FundPortfolioUnavailableReasonCode,
            Availability(false).EvaluateForV2(CapabilityExecutionRoutes.FundPortfolio, FundPortfolioCapability.Code).ReasonCode);
    }

    [Fact]
    public void TheCapabilityIsRegisteredGateRoutedWithItsDataSource()
    {
        var definition = Registry.Find(FundPortfolioCapability.Code);

        Assert.NotNull(definition);
        Assert.True(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.FundPortfolio, definition.ExecutionRoute);
        Assert.Equal(["fund_monthly_portfolio_reports"], definition.DataRequirements);
        Assert.Contains(CapabilityExecutionRoutes.FundPortfolio, CapabilityExecutionRoutes.All);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("months=3")]
    [InlineData("fund=not-a-guid")]
    public void AnUnreadableSlot_IsNoRequest(string? slot) => Assert.Null(FundPortfolioRequest.ParseSlot(slot));

    // ---- helpers ----

    private static FundPortfolioCardSource AhromSource()
    {
        var disclosure = new MonthlyDisclosureWorkbookReader().Read(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx")), "ahrom.xlsx");
        return new FundPortfolioCardSource(
            Guid.NewGuid(), disclosure.PeriodEndDate!.Value, disclosure.PeriodEndJalali, disclosure.PeriodStartJalali,
            DateTimeOffset.UnixEpoch, disclosure.TotalAssets,
            disclosure.Lines.Select(line => new FundPortfolioStoredLine(
                line.RawName, line.NormalizedName, line.Kind, null, line.BeginningQuantity, line.PurchasedQuantity, line.PurchaseCost,
                line.SoldQuantity, line.SaleProceeds, line.EndingQuantity, line.EndingValue, line.EndingWeight)).ToArray(),
            disclosure.Deposits.Select(deposit => deposit.EndingWeight).ToArray(),
            0);
    }

    /// <summary>A card as the use case builds it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static FundPortfolioCard SampleCard() => Build(AhromSource());

    private static FundPortfolioCard Build(FundPortfolioCardSource source) =>
        FundPortfolioCardBuilder.Build(Ahrom, source, [new FundPortfolioMonthRef(source.ReportId, source.PeriodEndDate, source.PeriodEndJalali)],
            new Dictionary<string, FundSecurityMapping>(), new Dictionary<Guid, FundInstrumentRef>());

    private static FundPortfolioStoredLine Line(
        string name, decimal beginning, decimal ending, decimal? weight = null, Guid? instrumentId = null,
        decimal purchasedQty = 0, decimal? purchaseCost = null, decimal soldQty = 0, decimal? proceeds = null) =>
        new(name, FundSecurityName.Normalize(name), FundEquitySecurityType.OrdinaryEquity, instrumentId, beginning, purchasedQty,
            purchaseCost, soldQty, proceeds, ending, weight is null ? null : weight * 1_000_000m, weight);

    private static FundPortfolioCardSource Source(params FundPortfolioStoredLine[] lines) =>
        new(Guid.NewGuid(), new DateOnly(2026, 11, 21), "1405/08/30", "1405/07/30", DateTimeOffset.UnixEpoch, 1_000_000m, lines, [], 0);

    private static IReadOnlyList<FundPortfolioMonthRef> Months() => [new(Guid.NewGuid(), new DateOnly(2026, 11, 21), "1405/08/30")];

    private static ValidatedQueryFrame Frame(FundPortfolioRequest request) =>
        new(FundPortfolioCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, FundPortfolioCapability.Code)],
            FundPortfolioIntentRules.BuildInterpretation("پرتفوی صندوق", request, Registry.Version));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "179", "fa");

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "179");

    private static FundPortfolioMatcher Matcher(bool enabled = true) => new(Availability(enabled), new Aliases());

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: enabled);

    private sealed class Aliases(bool fails = false) : IFundAliasCatalog
    {
        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) =>
            fails ? throw new InvalidOperationException("catalog") : Task.FromResult(Funds);
    }

    private sealed class Catalog : IFundSecurityCatalog
    {
        public Task<FundSecurityResolver> GetResolverAsync(IReadOnlyList<FundIdentity> funds, CancellationToken cancellationToken) =>
            Task.FromResult(new FundSecurityResolver(new FundSecurityMatchIndex([]), funds));

        public Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundInstrumentRef>>([]);

        public Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(IReadOnlyCollection<Guid> tradingInstrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FundInstrumentRef>>(new Dictionary<Guid, FundInstrumentRef>());
    }

    /// <summary>Ahrom has Mehr and Aban 1405 on file; Atlas has no report.</summary>
    private sealed class Store : IFundPortfolioCardStore
    {
        private static readonly Guid Aban = Guid.NewGuid();
        private static readonly Guid Mehr = Guid.NewGuid();

        public Task<FundIdentity?> GetFundAsync(Guid fundId, CancellationToken cancellationToken) =>
            Task.FromResult<FundIdentity?>(fundId == AhromId ? Ahrom
                : fundId == AtlasId ? new FundIdentity(AtlasId, "صندوق اطلس", null, "اطلس", null, ["اطلس"]) : null);

        public Task<IReadOnlyList<FundPortfolioMonthRef>> GetActiveMonthsAsync(Guid fundId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundPortfolioMonthRef>>(fundId == AhromId
                ? [new(Aban, new DateOnly(2026, 11, 21), "1405/08/30"), new(Mehr, new DateOnly(2026, 10, 22), "1405/07/30")]
                : []);

        public Task<FundPortfolioCardSource?> GetReportSourceAsync(Guid reportId, CancellationToken cancellationToken) =>
            Task.FromResult<FundPortfolioCardSource?>(reportId == Aban
                ? Source(Line("فولاد", 100, 120, 0.2m, purchasedQty: 20, purchaseCost: 2_000))
                : Source(Line("فولاد", 0, 100, 0.2m, purchasedQty: 100, purchaseCost: 9_000)) with
                {
                    ReportId = Mehr, PeriodEndDate = new DateOnly(2026, 10, 22), PeriodEndJalali = "1405/07/30"
                });

        public Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, FundSecurityMapping>>(new Dictionary<string, FundSecurityMapping>());
    }
}
