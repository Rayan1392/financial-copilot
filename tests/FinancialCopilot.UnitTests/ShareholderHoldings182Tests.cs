using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 182 «holder-holdings»: which shares a holder, named in full or in part, is a major shareholder of. The name
/// query, the fixed rules and their collisions, the card, its text, the answers without a card, billing, the cache and
/// the gate route. No model and no provider call.
/// </summary>
public sealed class ShareholderHoldings182Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    private static readonly DateOnly Dec3 = new(2026, 12, 3);
    private static readonly DateOnly Nov20 = new(2026, 11, 20);

    // TSETMC writes Arabic letters and irregular spaces.
    private const string Imidro = "سازمان توسعه ونوسازي معادن وصنايع معدني ايران";
    private const string ImidroKeyDisplay = "سازمان توسعه ونوسازی معادن وصنایع معدنی ایران";

    // ---- Requirements 4–7: the name query (AC-1, AC-2) ----

    [Theory]
    [InlineData("سازمان توسعه ونوسازی معادن", HolderMatchRank.StartsWith)]
    [InlineData("سازمان توسعه و نوسازی معادن", HolderMatchRank.StartsWith)]
    [InlineData("سازمان‌توسعه", HolderMatchRank.StartsWith)]
    [InlineData("صنایع معدنی", HolderMatchRank.ContainsWhole)]
    [InlineData("سازمان معادن", HolderMatchRank.ContainsAllWords)]
    [InlineData("معادن سازمان", HolderMatchRank.ContainsAllWords)]
    [InlineData("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", HolderMatchRank.SameName)]
    [InlineData("سازمان توسعه ونوسازي معادن وصنايع معدني ايران", HolderMatchRank.SameName)]
    public void APartialName_InAnyOrderAndSpacing_FindsTheHolder(string typed, HolderMatchRank expected)
    {
        var key = ShareholderName.Create(Imidro)!.Key;

        Assert.Equal(expected, HolderNameQuery.Create(typed)!.Rank(key));
    }

    [Fact]
    public void LettersTheKeyKeepsApart_AreFolded_AndOtherNamesDoNotMatch()
    {
        var key = ShareholderName.Create("شرکت سرمایه گذاری آتیه دماوند")!.Key;

        Assert.Equal(HolderMatchRank.ContainsWhole, HolderNameQuery.Create("اتیه دماوند")!.Rank(key));
        Assert.Equal(HolderMatchRank.ContainsWhole, HolderNameQuery.Create("سرمايه‌گذاري آتيه")!.Rank(key));
        Assert.Null(HolderNameQuery.Create("تامین اجتماعی")!.Rank(key));
        Assert.Null(HolderNameQuery.Create("دماوند سپه")!.Rank(key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ب")]
    [InlineData("آب")]
    public void FewerThanThreeLetters_IsNoQuery(string typed) => Assert.Null(HolderNameQuery.Create(typed));

    // ---- Requirements 1–2: the fixed rules (AC-3) ----

    [Theory]
    [InlineData("سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟", "سازمان توسعه ونوسازی معادن")]
    [InlineData("سازمان توسعه ونوسازی معادن سهامدار چه سهمهایی است", "سازمان توسعه ونوسازی معادن")]
    [InlineData("سازمان توسعه سهامدار عمدهٔ کدام شرکت‌هاست", "سازمان توسعه")]
    [InlineData("سازمان توسعه سهامدار عمده‌ی کدام شرکت‌ها است؟", "سازمان توسعه")]
    [InlineData("تامین اجتماعی در کدام شرکت‌ها سهامدار عمده است؟", "تامین اجتماعی")]
    [InlineData("تامین اجتماعی تو کدوم سهم‌ها سهامداره", "تامین اجتماعی")]
    [InlineData("بانک ملی در چه سهم‌هایی سهم دارد", "بانک ملی")]
    [InlineData("فولاد مبارکه سهامدار چند شرکت است", "فولاد مبارکه")]
    [InlineData("بگو سازمان توسعه سهام‌دار چه نمادهایی است", "سازمان توسعه")]
    [InlineData("which stocks does Iran Mineral hold", "iran mineral")]
    [InlineData("Iran Mineral is a major shareholder of which companies?", "iran mineral")]
    public void TheReverseQuestion_IsMatched_WithTheHolderText(string message, string holder) =>
        Assert.Equal(holder, ShareholderHoldingsIntentRules.TryMatch(message)?.HolderText);

    [Theory]
    [InlineData("سهامداران عمده فولاد کیست؟")]
    [InlineData("سهامداران عمده فولاد")]
    [InlineData("کدام صندوق‌ها سهامدار فولاد هستند؟")]
    [InlineData("صندوق اهرم سهامدار چه سهم‌هایی است")]
    [InlineData("سهامداران عمده کدام سهم بیشتر خریدند")]
    [InlineData("سهامدار عمده چه سهم‌هایی است")]
    [InlineData("سهم‌های بانکی")]
    [InlineData("کدام سهم‌ها بیشترین سود را دارند")]
    [InlineData("سازمان توسعه سهامدار چه سهم‌هایی است و چقدر سود گرفته")]
    [InlineData("کی سهامدار چه سهمی است")]
    public void OtherQuestions_AreNotMatched(string message) => Assert.Null(ShareholderHoldingsIntentRules.TryMatch(message));

    // ---- Requirements 11–14: the card (AC-1, AC-4, AC-6) ----

    [Fact]
    public async Task TheOwnersExample_ListsTheFiveShares_BiggestValueFirst()
    {
        var reader = new Reader(OwnersExample(), Prices());

        var result = await new GetShareholderHoldingsCardUseCase(reader).ExecuteAsync("سازمان توسعه ونوسازی معادن", default);

        var card = Assert.IsType<ShareholderHoldingsCard>(result.Card);
        var holder = Assert.Single(card.Holders);
        Assert.Equal(ImidroKeyDisplay, holder.Name);
        Assert.Equal(["فولاد", "فملی", "احیا", "آلومینا", "نی ریز"], holder.Rows.Select(row => row.Symbol));
        Assert.Equal(5, holder.ShareCount);
        Assert.Equal(1, holder.RowsWithoutValue);
        Assert.Null(holder.Rows[^1].ValueToman);
        // 1,000 × 5,000 rial = 500,000 toman for فولاد
        Assert.Equal(500_000m, holder.Rows[0].ValueToman);
        Assert.Equal(holder.Rows.Where(row => row.ValueToman is not null).Sum(row => row.ValueToman!.Value), holder.TotalValueToman);
        Assert.Equal(Dec3, holder.AsOf.Date);
        Assert.Equal(Nov20, holder.Rows.Single(row => row.Symbol == "نی ریز").ListDate?.Date);
        Assert.Null(holder.Rows[0].ListDate);
        Assert.Equal(0, card.MoreHolders);
        Assert.Equal(Nov20.AddDays(-ShareholderHoldingsCardBuilder.MaximumPriceAgeDays), reader.PricesSince);
    }

    [Fact]
    public void APriceOlderThanAWeekBeforeTheList_GivesNoValue()
    {
        var query = HolderNameQuery.Create("سازمان توسعه")!;
        var matched = ShareholderHoldingsCardBuilder.Match(query, OwnersExample());

        var card = ShareholderHoldingsCardBuilder.Build(query, matched, [new InstrumentClosingPrice(1, Dec3.AddDays(-8), 5_000m)]);

        Assert.All(card.Holders[0].Rows, row => Assert.Null(row.ValueToman));
        Assert.Null(card.Holders[0].TotalValueToman);
    }

    [Fact]
    public void SeveralHolders_AreShownBestMatchFirst_AtMostEight()
    {
        var holdings = Enumerable.Range(1, 10)
            .Select(index => Holding($"بانک شماره {index}", index, "سهم" + index, 1_000m * index, 2m))
            .Append(Holding("بانک", 99, "بانک", 10m, 1.5m))
            .ToArray();
        var query = HolderNameQuery.Create("بانک")!;

        var card = ShareholderHoldingsCardBuilder.Build(query, ShareholderHoldingsCardBuilder.Match(query, holdings),
            holdings.Select(holding => new InstrumentClosingPrice(holding.InstrumentCode, Dec3, 1_000m)).ToArray());

        Assert.Equal(ShareholderHoldingsCardBuilder.MaximumHolders, card.Holders.Count);
        Assert.Equal(3, card.MoreHolders);
        Assert.Equal("بانک", card.Holders[0].Name);
        // Same rank: the biggest total value first.
        Assert.Equal("بانک شماره 10", card.Holders[1].Name);
        Assert.True(card.HasRows());
    }

    [Fact]
    public void TwoSpellingsOfOneName_AreOneHolder()
    {
        var holdings = new[]
        {
            Holding("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", 1, "فولاد", 10m, 10m),
            Holding("سازمان توسعه و نوسازی معادن و صنایع معدنی ایران", 2, "فملی", 10m, 10m),
            Holding("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", 3, "احیا", 10m, 10m)
        };
        var query = HolderNameQuery.Create("سازمان توسعه")!;

        var card = ShareholderHoldingsCardBuilder.Build(query, ShareholderHoldingsCardBuilder.Match(query, holdings), []);

        var holder = Assert.Single(card.Holders);
        Assert.Equal(3, holder.ShareCount);
        Assert.Equal("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", holder.Name);
    }

    [Fact]
    public void TheText_NamesTheHolder_TheShares_AndTheOtherHolders()
    {
        var holdings = OwnersExample().Append(Holding("سازمان توسعه تجارت", 77, "تجارت", 10m, 3m)).ToArray();
        var query = HolderNameQuery.Create("سازمان توسعه")!;
        var card = ShareholderHoldingsCardBuilder.Build(query, ShareholderHoldingsCardBuilder.Match(query, holdings), Prices());

        var text = ShareholderHoldingsTextComposer.Compose(card);

        Assert.StartsWith(ImidroKeyDisplay + " — آخرین فهرست‌ها تا ۱۴۰۵/۰۹/۱۲", text);
        Assert.Contains("سهامدار عمدهٔ ۵ سهم", text);
        Assert.Contains("• فولاد — ۱۸٪", text);
        Assert.Contains("• نی ریز — ۱۲٪ (فهرست ۱۴۰۵/۰۸/۲۹)", text);
        Assert.Contains("سهامداران دیگر با این نام: سازمان توسعه تجارت", text);
        Assert.EndsWith(ShareholderHoldingsTextComposer.SourceLine, text);
        Assert.DoesNotContain("خرید", text);
    }

    [Theory]
    [InlineData(950_000_000_000_000, "۹۵۰ همت")]
    [InlineData(1_250_000_000_000, "۱٫۳ همت")]
    [InlineData(850_000_000_000, "۸۵۰ میلیارد تومان")]
    [InlineData(12_000_000, "۱۲ میلیون تومان")]
    public void Values_AreWrittenInWords(double toman, string expected) =>
        Assert.Equal(expected, ShareholderHoldingsTextComposer.Toman((decimal)toman));

    // ---- Requirements 15–17, 23, 25: executor, billing, log (AC-5, AC-7) ----

    [Fact]
    public async Task ACard_SettlesAtOneCredit_AndIsLogged()
    {
        var observer = new Observer();
        var executor = new ShareholderHoldingsCapabilityExecutor(
            new GetShareholderHoldingsCardUseCase(new Reader(OwnersExample(), Prices())), new Resolver(null), observer);

        var result = await executor.ExecuteAsync(Frame("سازمان توسعه ونوسازی معادن"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        Assert.IsType<ShareholderHoldingsCard>(result.Payload);
        var status = SemanticBillingCompletionStatus.For(result);
        Assert.Equal(ShareholderHoldingsBillingPolicy.AnsweredStatus, status);
        Assert.Equal(1m, ShareholderHoldingsBillingPolicy.FixedCredits(status));
        Assert.Null(ShareholderHoldingsBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(ShareholderHoldingsCapability.Code, "سازمان توسعه سهامدار چه سهم‌هایی است"));
        var log = Assert.Single(observer.Logs);
        Assert.Equal(("سازمان توسعه ونوسازی معادن".Length, 1, 5, "None"), (log.QueryLength, log.MatchedHolders, log.Rows, log.Outcome));
    }

    [Fact]
    public async Task NoHolder_IsAFreeSentence_WithASymbolHintWhenTheTextIsASymbol()
    {
        var shasta = new CanonicalQueryEntity(Guid.NewGuid(), "شستا", "سرمایه گذاری تامین اجتماعی", "company", "test");
        var plain = Executor(new Reader(OwnersExample(), []), new Resolver(null));
        var symbol = Executor(new Reader(OwnersExample(), []), new Resolver(shasta));

        var first = await plain.ExecuteAsync(Frame("سازمان بنادر"), Context(), default);
        var second = await symbol.ExecuteAsync(Frame("شستا"), Context(), default);

        Assert.Equal((CapabilityExecutionStatus.NoData, ShareholderHoldingsCapabilityExecutor.NoHolderReasonCode), (first.Status, first.ReasonCode));
        Assert.Equal(ShareholderHoldingsTextComposer.NoHolder("سازمان بنادر", null), first.Payload);
        Assert.EndsWith("اگر سهامداران عمدهٔ شستا را می‌خواهید، بپرسید «سهامداران عمده شستا».", Assert.IsType<string>(second.Payload));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(first));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(second));
    }

    [Fact]
    public async Task TooShort_AndNoLists_AreFreeSentences()
    {
        var shortResult = await Executor(new Reader(OwnersExample(), []), new Resolver(null)).ExecuteAsync(Frame("آب"), Context(), default);
        var noLists = await Executor(new Reader([], []), new Resolver(null)).ExecuteAsync(Frame("سازمان توسعه"), Context(), default);

        Assert.Equal(ShareholderHoldingsTextComposer.QueryTooShortText, shortResult.Payload);
        Assert.Equal(ShareholderHoldingsCapabilityExecutor.QueryTooShortReasonCode, shortResult.ReasonCode);
        Assert.Equal(ShareholderHoldingsTextComposer.NoListsText, noLists.Payload);
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(noLists));
    }

    // ---- Requirement 9: the cache ----

    [Fact]
    public async Task TheLists_AreReadOncePerTenMinutes_AndAFailureIsNotKept()
    {
        var clock = new Clock();
        var cache = new ShareholderHoldingsCache(clock);
        var loads = 0;
        Task<IReadOnlyList<CurrentHolding>> Load(CancellationToken _) { loads++; return Task.FromResult<IReadOnlyList<CurrentHolding>>(OwnersExample()); }

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => cache.GetAsync(Load, default)));
        clock.Advance(TimeSpan.FromMinutes(9));
        await cache.GetAsync(Load, default);
        Assert.Equal(1, loads);

        clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(_ => throw new InvalidOperationException("db"), default));
        await cache.GetAsync(Load, default);
        Assert.Equal(2, loads);
    }

    // ---- Requirements 1–3: the gate (AC-3, AC-8) ----

    [Theory]
    [InlineData("سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟", "holder=سازمان توسعه ونوسازی معادن")]
    [InlineData("تامین اجتماعی در کدام شرکت‌ها سهامدار عمده است؟", "holder=تامین اجتماعی")]
    [InlineData("فولاد مبارکه سهامدار چند شرکت است", "holder=فولاد مبارکه")]
    public async Task TheReverseQuestion_IsRoutedHere_WithoutAskingTheModel(string message, string slot)
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal(
            [MajorShareholdersCapability.Code], [], null, 0.9m, ["major shareholders"]));

        var result = await RunGateAsync(message, Hybrid(provider));

        Assert.Equal(0, provider.Calls);
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(ShareholderHoldingsCapability.Code, frame.CapabilityCode);
        Assert.Equal(slot, Assert.Single(frame.Slots, item => item.Type == QuerySlotType.MetricSet).Value);
        Assert.DoesNotContain(frame.Slots, item => item.Type == QuerySlotType.CompanyOrSymbol);
    }

    [Theory]
    [InlineData("سهامداران عمده فولاد", MajorShareholdersCapability.Code)]
    [InlineData("کدام صندوق‌ها سهامدار فولاد هستند؟", FundHoldersCapability.Code)]
    public async Task ShareQuestions_KeepTheirAnswers(string message, string capability)
    {
        var result = await RunGateAsync(message, hybrid: null);

        Assert.Equal(capability, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchedOff_NoMessageIsRoutedHere()
    {
        var result = await RunGateAsync("سازمان توسعه سهامدار چه سهم‌هایی است", hybrid: null, enabled: false);

        Assert.NotEqual(ShareholderHoldingsCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public void TheCapability_IsGateRoutedOnly_AndBehindTheShareholdersSwitch()
    {
        var definition = Registry.Find(ShareholderHoldingsCapability.Code);
        Assert.NotNull(definition);
        Assert.True(definition.GateRoutedOnly);
        Assert.False(Availability(false).EvaluateForV2(CapabilityExecutionRoutes.ShareholderHoldings, ShareholderHoldingsCapability.Code).IsAvailable);
        Assert.True(Availability(true).EvaluateForV2(CapabilityExecutionRoutes.ShareholderHoldings, ShareholderHoldingsCapability.Code).IsAvailable);
    }

    // ---- helpers ----

    private static CurrentHolding Holding(string holder, long code, string symbol, decimal shares, decimal percent, DateOnly? listDate = null)
    {
        var name = ShareholderName.Create(holder)!;
        return new CurrentHolding(name.Key, name.Display, code, symbol, symbol + " شرکت", shares, percent, listDate ?? Dec3);
    }

    /// <summary>A card as the builder makes it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static ShareholderHoldingsCard SampleCard()
    {
        var query = HolderNameQuery.Create("سازمان توسعه")!;
        return ShareholderHoldingsCardBuilder.Build(query, ShareholderHoldingsCardBuilder.Match(query, OwnersExample()),
            [new InstrumentClosingPrice(1, Dec3, 5_000m)]);
    }

    private static CurrentHolding[] OwnersExample() =>
    [
        Holding(Imidro, 1, "فولاد", 1_000m, 18m),
        Holding(Imidro, 2, "فملی", 500m, 17m),
        Holding(Imidro, 3, "احیا", 300m, 15m),
        Holding(Imidro, 4, "آلومینا", 100m, 20m),
        Holding(Imidro, 5, "نی ریز", 200m, 12m, Nov20),
        Holding("سرمایه گذاری تامین اجتماعی", 1, "فولاد", 400m, 9m)
    ];

    /// <summary>Rial prices; «نی ریز» (5) has none.</summary>
    private static InstrumentClosingPrice[] Prices() =>
    [
        new(1, Dec3, 5_000m),
        new(2, Dec3, 8_000m),
        new(3, Dec3.AddDays(-2), 6_000m),
        new(4, Dec3, 10_000m)
    ];

    private static ValidatedQueryFrame Frame(string holder) =>
        new(ShareholderHoldingsCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.MetricSet, ShareholderHoldingsCapability.SlotValue(holder), QueryValueProvenance.UserExplicit, 1m,
                QuerySlotValidationState.Valid, ShareholderHoldingsCapability.Code)],
            ShareholderHoldingsIntentRules.BuildInterpretation(holder + " سهامدار چه سهم‌هایی است", Registry.Version));

    private static ShareholderHoldingsCapabilityExecutor Executor(IShareholderHoldingsReader reader, ICanonicalQueryEntityResolver resolver) =>
        new(new GetShareholderHoldingsCardUseCase(reader), resolver);

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "182h", "fa");

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: enabled);

    private static HybridCapabilityInterpreter Hybrid(IQueryInterpretationProposalProvider provider) =>
        new(new DeterministicCapabilityInterpreter(Registry), Registry, new QueryInterpretationValidator(Registry), provider);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(string message, HybridCapabilityInterpreter? hybrid, bool enabled = true)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = Availability(enabled);
        var gate = new ConversationDialogueGate(
            new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            new DeterministicCapabilityInterpreter(Registry),
            resolver,
            new CapabilitySlotValidator(Registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            hybridInterpreter: hybrid,
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(SymbolCatalog.Value),
            entityResolutionOptions: ResolutionOptions,
            fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases()),
            fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
            majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()),
            shareholderHoldingsMatcher: new ShareholderHoldingsMatcher(availability));
        var conversationId = Guid.NewGuid();
        var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
        return await gate.PrepareForV2Async(request, conversationId, CancellationToken.None);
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

    private sealed class Reader(IReadOnlyList<CurrentHolding> holdings, IReadOnlyList<InstrumentClosingPrice> prices) : IShareholderHoldingsReader
    {
        public DateOnly? PricesSince { get; private set; }

        public Task<IReadOnlyList<CurrentHolding>> LoadCurrentAsync(CancellationToken cancellationToken) => Task.FromResult(holdings);

        public Task<IReadOnlyList<InstrumentClosingPrice>> LoadClosingPricesAsync(
            IReadOnlyCollection<long> instrumentCodes, DateOnly since, CancellationToken cancellationToken)
        {
            PricesSince = since;
            return Task.FromResult<IReadOnlyList<InstrumentClosingPrice>>(
                prices.Where(price => instrumentCodes.Contains(price.InstrumentCode) && price.TradingDate >= since).ToArray());
        }
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class Observer : IShareholderHoldingsObserver
    {
        public List<ShareholderHoldingsAnswerLog> Logs { get; } = [];
        public void Answered(ShareholderHoldingsAnswerLog answer) => Logs.Add(answer);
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

    private sealed class Aliases : IFundAliasCatalog
    {
        private static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Funds);
    }

    private sealed class ProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<QueryInterpretationProposal?>(proposal);
        }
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
}
