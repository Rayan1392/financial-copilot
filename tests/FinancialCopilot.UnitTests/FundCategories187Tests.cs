using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.FundCatalog;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 187: fund categories. Name rules on real exchange and official names, the automatic decision (provider type,
/// portfolio), admin wins, board copies, the run, the chat question and its routing, the card, its text and billing.
/// No database, no model, no provider.
/// </summary>
public sealed class FundCategories187Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    // ---- Requirement 3: name rules ----

    [Theory]
    [InlineData("صندوق س سهامي كاريزما- اهرمي", FundCategory.Leveraged)]
    [InlineData("صندوق س. اهرمي مفيد", FundCategory.Leveraged)]
    [InlineData("ص.س.د.ثابت كمند", FundCategory.FixedIncome)]
    [InlineData("ص.س.د.ثابت آبي هامون ايرانيان", FundCategory.FixedIncome)]
    [InlineData("صندوق شاخص50نمادبزرگ رئيس-سهام", FundCategory.EquityIndex)]
    [InlineData("صندوق س.بازده نقره نوا", FundCategory.Silver)]
    [InlineData("صندوق س درآمد.ث آسمان", FundCategory.FixedIncome)]
    [InlineData("صندوق سرمايه گذاري با درآمد ثابت كيان", FundCategory.FixedIncome)]
    [InlineData("صندوق سرمایه گذاری اوراق دولتی صبا", FundCategory.FixedIncome)]
    [InlineData("صندوق سرمایه گذاری در سهام برلیان", FundCategory.EquityActive)]
    [InlineData("صندوق سرمایه گذاری سهامی تیام", FundCategory.EquityActive)]
    [InlineData("صندوق سرمایه گذاری شاخصی آرام مفید", FundCategory.EquityIndex)]
    [InlineData("صندوق سرمایه گذاری بخشی صنایع دایا ۳", FundCategory.EquitySector)]
    [InlineData("صندوق سرمایه گذاری صنایع پیشرفت صبا ۱", FundCategory.EquitySector)]
    [InlineData("صندوق صنایع گنجینه فولاد ۱", FundCategory.EquitySector)]
    [InlineData("صندوق سرمایه گذاری مختلط آرمان", FundCategory.Mixed)]
    [InlineData("صندوق سرمایه گذاری املاک و مستغلات خانه آگاه", FundCategory.RealEstate)]
    [InlineData("صندوق سرمایه گذاری تضمین اصل سرمایه کاریزما", FundCategory.CapitalProtected)]
    [InlineData("صندوق سرمایه گذاری صندوق در صندوق صنم", FundCategory.FundOfFunds)]
    [InlineData("صندوق س. پشتوانه طلای لوتوس", FundCategory.Gold)]
    [InlineData("صندوق س. پشتوانه نقره", FundCategory.Silver)]
    [InlineData("صندوق س. جسورانه فیروزه", FundCategory.VentureCapital)]
    [InlineData("صندوق س. پروژه آرمان", FundCategory.Project)]
    public void TheName_SaysTheCategory(string name, FundCategory expected) =>
        Assert.Equal(expected, FundNameCategoryRules.Classify(name).Category);

    [Theory]
    [InlineData("صندوق س. كالاي پارسيان")]
    [InlineData("صندوق سرمایه گذاری در اوراق بهادار مبتنی بر کالای آشنا")]
    [InlineData("صندوق سرمایه گذاری مبتنی برکالای کهربا")]
    public void ACommodityName_WithoutMetal_IsUnknownSuggestingGold(string name)
    {
        var result = FundNameCategoryRules.Classify(name);
        Assert.Equal(FundCategory.Unknown, result.Category);
        Assert.True(result.IsCommodityWithoutMetal);
    }

    [Theory]
    [InlineData("صندوق سرمایه گذاری دریای آبی فیروزه")]
    [InlineData("صندوق سرمایه گذاری با درآمد ثابت و سهام")]
    public void AKindlessOrMixedUpName_IsUnknown(string name) =>
        Assert.Equal(FundCategory.Unknown, FundNameCategoryRules.Classify(name).Category);

    [Fact]
    public void TheOfficialName_Decides_WhenTheExchangeNameIsKindless()
    {
        var result = FundNameCategoryRules.ClassifyNames("صندوق س. پرتو", "صندوق سرمایه گذاری سهام دینا");
        Assert.Equal(FundCategory.EquityActive, result.Category);
        Assert.Contains("نام رسمی", result.Evidence);
    }

    [Fact]
    public void TheExchangeName_Wins_OverTheOfficialName()
    {
        var result = FundNameCategoryRules.ClassifyNames("صندوق س. اهرمی پرتو", "صندوق سرمایه گذاری سهام دینا");
        Assert.Equal(FundCategory.Leveraged, result.Category);
    }

    [Fact]
    public void TheOwnersOfficialNameList_IsEmbedded()
    {
        Assert.True(FundOfficialNames.Count > 250);
        Assert.Equal("صندوق سرمایه گذاری سهام دینا", FundOfficialNames.ForSymbol("پرتو"));
        Assert.Null(FundOfficialNames.ForSymbol("نمادی-که-نیست"));
    }

    // ---- Requirement 4: the automatic decision ----

    [Fact]
    public void TheProviderType_OfAnotherFamily_LeavesTheFundUnknown()
    {
        var result = FundAutomaticClassifier.Decide(FundNameCategoryRules.Classify("صندوق سهامی آسمان"),
            FundCategory.FixedIncome, "با درآمد ثابت", null);
        Assert.Equal(FundCategory.Unknown, result.Category);
        Assert.Equal(FundCategory.EquityActive, result.Suggested);
    }

    [Fact]
    public void AFamilyOnlyProviderType_IsASuggestion()
    {
        var result = FundAutomaticClassifier.Decide(FundNameCategoryRules.Classify("صندوق دریا"), FundCategory.EquityActive, "سهام", null);
        Assert.Equal(FundCategory.Unknown, result.Category);
        Assert.Equal(FundCategory.EquityActive, result.Suggested);
    }

    [Theory]
    [InlineData(0.95, 0.0, FundCategory.Gold)]
    [InlineData(0.0, 0.97, FundCategory.Silver)]
    [InlineData(0.02, 0.03, FundCategory.OtherCommodity)]
    [InlineData(0.5, 0.0, FundCategory.Unknown)]
    public void ACommodityFund_IsDecidedByItsPortfolio(double gold, double silver, FundCategory expected)
    {
        var result = FundAutomaticClassifier.Decide(FundNameCategoryRules.Classify("صندوق س. كالاي آسمان"),
            null, null, (decimal)gold, (decimal)silver);
        Assert.Equal(expected, result.Category);
    }

    [Theory]
    [InlineData(0.85, FundCategory.EquityActive)]
    [InlineData(0.70, FundCategory.EquityActive)]
    [InlineData(0.55, FundCategory.Unknown)]
    [InlineData(3.0, FundCategory.Unknown)]
    public void AKindlessName_WithMostlyShares_IsPlainEquity(double equityShare, FundCategory expected)
    {
        var result = FundAutomaticClassifier.Decide(FundNameCategoryRules.Classify("صندوق سرمایه گذاری دریای آبی فیروزه"),
            null, null, null, null, (decimal)equityShare);
        Assert.Equal(expected, result.Category);
        if (expected == FundCategory.EquityActive) Assert.Equal(FundClassificationSource.Portfolio, result.Source);
    }

    [Fact]
    public void ACommodityName_IsNeverPlainEquity_ByShares()
    {
        var result = FundAutomaticClassifier.Decide(FundNameCategoryRules.Classify("صندوق س. كالاي آسمان"),
            null, null, null, null, 0.9m);
        Assert.Equal(FundCategory.Unknown, result.Category);
    }

    [Fact]
    public void AnAdminDecision_IsNeverOverwritten()
    {
        var key = FundListingKey.ForInstrument(Guid.NewGuid());
        var classification = FundClassification.FromAutomatic(key,
            new FundAutomaticClassification(FundCategory.Unknown, FundCategory.Gold, FundClassificationSource.NameRule, "کالای"), Now);
        classification.Override(FundCategory.OtherCommodity, "admin", "زعفران است", Now);
        Assert.False(classification.ApplyAutomatic(
            new FundAutomaticClassification(FundCategory.Gold, null, FundClassificationSource.Portfolio, "پرتفوی"), Now));
        Assert.Equal(FundCategory.OtherCommodity, classification.Category);
        Assert.Throws<ArgumentException>(() => classification.Override(FundCategory.Gold, "admin", " ", Now));
    }

    [Fact]
    public void ListingKeys_RoundTrip()
    {
        var instrument = FundListingKey.ForInstrument(Guid.NewGuid());
        var fund = FundListingKey.ForUnlistedFund(Guid.NewGuid());
        Assert.Equal(instrument, FundListingKey.Parse(instrument.ToString()));
        Assert.Equal(fund, FundListingKey.Parse(fund.ToString()));
        Assert.Null(FundListingKey.Parse("x:1"));
    }

    [Fact]
    public void BoardCopies_FoldIntoTheMainSymbol()
    {
        Assert.True(FundBoardCopies.IsCopyOf("اهرم2", "اهرم"));
        Assert.False(FundBoardCopies.IsCopyOf("اهرم", "اهرم"));
        Assert.Equal(["اهرم2", "اهرم4"], FundBoardCopies.Copies(["اهرم", "اهرم2", "اهرم4"]).Order());
    }

    // ---- Requirements 5–7: the run ----

    [Fact]
    public async Task TheDryRun_WritesNothing_AndApply_KeepsAdminDecisions()
    {
        var gold = new FundUniverseEntry(FundListingKey.ForInstrument(Guid.NewGuid()), "طلا", "صندوق س. كالاي پارسيان", null, null, 0.98m);
        var leveraged = new FundUniverseEntry(FundListingKey.ForInstrument(Guid.NewGuid()), "اهرم", "صندوق س سهامي كاريزما- اهرمي", null, null, null);
        var store = new Store();
        var useCases = new FundCategoryAdminUseCases(new Universe([gold, leveraged]), store, new FixedClock(Now), null);

        var dry = await useCases.RunAsync(false, "admin", "c1", CancellationToken.None);
        Assert.False(dry.Applied);
        Assert.Equal(2, dry.Added);
        Assert.Empty(store.Saved);

        var applied = await useCases.RunAsync(true, "admin", "c2", CancellationToken.None);
        Assert.True(applied.Applied);
        Assert.Equal(2, store.Saved.Count);
        Assert.Equal(FundCategory.Gold, store.Saved[gold.Key].Category);

        var overridden = await useCases.OverrideAsync(gold.Key.ToString(), "other-commodity", "گواهی زعفران", "admin", "c3", CancellationToken.None);
        Assert.Equal(FundCategoryOverrideFailure.None, overridden.Failure);
        var again = await useCases.RunAsync(true, "system", "c4", CancellationToken.None);
        Assert.Equal(1, again.KeptAdminDecisions);
        Assert.Equal(FundCategory.OtherCommodity, store.Saved[gold.Key].Category);

        Assert.Equal(FundCategoryOverrideFailure.ReasonRequired,
            (await useCases.OverrideAsync(gold.Key.ToString(), "gold", "", "admin", "c5", CancellationToken.None)).Failure);
        Assert.Equal(FundCategoryOverrideFailure.InvalidCategory,
            (await useCases.OverrideAsync(gold.Key.ToString(), "crypto", "x", "admin", "c6", CancellationToken.None)).Failure);
        Assert.Equal(FundCategoryOverrideFailure.UnknownFund,
            (await useCases.OverrideAsync(FundListingKey.ForInstrument(Guid.NewGuid()).ToString(), "gold", "x", "admin", "c7",
                CancellationToken.None)).Failure);
    }

    [Fact]
    public void TheDailyRun_IsAt2030Tehran()
    {
        Assert.Equal(TimeSpan.FromHours(1), FundCategoryClassificationWorker.DelayUntilNextRun(new DateTimeOffset(2026, 12, 6, 16, 0, 0, TimeSpan.Zero)));
        Assert.Equal(TimeSpan.FromHours(23), FundCategoryClassificationWorker.DelayUntilNextRun(new DateTimeOffset(2026, 12, 6, 18, 0, 0, TimeSpan.Zero)));
    }

    // ---- Requirement 8: the chat question ----

    [Theory]
    [InlineData("فهرست صندوق‌های سهامی عادی", FundCategory.EquityActive)]
    [InlineData("فهرست صندوق های سهامی عادی", FundCategory.EquityActive)]
    [InlineData("صندوق‌های درآمد ثابت", FundCategory.FixedIncome)]
    [InlineData("لیست صندوق‌های با درآمد ثابت", FundCategory.FixedIncome)]
    [InlineData("صندوق‌های اهرمی کدامند؟", FundCategory.Leveraged)]
    [InlineData("فهرست صندوق‌های طلا", FundCategory.Gold)]
    [InlineData("چه صندوق‌هایی طلا هستند", FundCategory.Gold)]
    [InlineData("لیست صندوق‌های اهرمی", FundCategory.Leveraged)]
    [InlineData("فهرست صندوق‌های بخشی", FundCategory.EquitySector)]
    [InlineData("فهرست صندوق‌های تضمین سرمایه", FundCategory.CapitalProtected)]
    [InlineData("فهرست صندوق‌های کالایی", FundCategory.OtherCommodity)]
    [InlineData("فهرست صندوق‌های فراصندوق", FundCategory.FundOfFunds)]
    [InlineData("فهرست صندوق های املاک", FundCategory.RealEstate)]
    [InlineData("فهرست صندوق‌های سهامی شاخصی", FundCategory.EquityIndex)]
    public void TheQuestion_IsMatched(string message, FundCategory category) =>
        Assert.Equal(category, FundCategoryIntentRules.TryMatch(message, Aliases.Funds));

    [Theory]
    [InlineData("پرتفوی اهرم")]
    [InlineData("صندوق اهرمی کاریزما")]
    [InlineData("صندوق اهرم")]
    [InlineData("پرتفوی صندوق اهرم")]
    [InlineData("اهرم مؤثر ضمخا9021")]
    [InlineData("قیمت اهرم")]
    [InlineData("قیمت طلا")]
    [InlineData("کدام صندوق‌ها فولاد دارند؟")]
    [InlineData("صندوق‌های درآمد ثابت و سهامی")]
    [InlineData("بهترین صندوق‌های درآمد ثابت برای خرید")]
    [InlineData("فهرست صندوق‌های اهرمی کاریزما")]
    public void OtherQuestions_AreNotMatched(string message) =>
        Assert.Null(FundCategoryIntentRules.TryMatch(message, Aliases.Funds));

    [Fact]
    public async Task TheGate_RoutesTheQuestion_OnlyWhenTheSwitchIsOn()
    {
        var on = await RunGateAsync("فهرست صندوق‌های درآمد ثابت", enabled: true);
        Assert.Equal(FundCategoryListCapability.Code, on.Request.SemanticFrame?.CapabilityCode);
        var off = await RunGateAsync("فهرست صندوق‌های درآمد ثابت", enabled: false);
        Assert.NotEqual(FundCategoryListCapability.Code, off.Request.SemanticFrame?.CapabilityCode);
    }

    [Theory]
    [InlineData("پرتفوی صندوق اهرم", FundPortfolioCapability.Code)]
    public async Task FundPortfolioQuestions_KeepTheirAnswers(string message, string capability)
    {
        var result = await RunGateAsync(message, enabled: true);
        Assert.Equal(capability, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- Requirements 9–10: the card, its text, billing ----

    /// <summary>A card as the builder makes it, for other features' tests (Feature 191 «answer-card-images»).</summary>
    internal static FundCategoryListCard SampleCard()
    {
        var day = new DateOnly(2026, 12, 6);
        FundCategoryMember M(string symbol, decimal? price, decimal? units) =>
            new(FundListingKey.ForInstrument(Guid.NewGuid()), FundCategory.EquityActive, symbol, $"صندوق {symbol}", false, price, 0.5m, units, day);
        return FundCategoryListCardBuilder.Build(FundCategory.EquityActive,
            [M("آگاس", 30_000m, 2_000_000m), M("الف", 10m, 100m), M("ب", 20m, 100m), M("ج", null, null)]);
    }

    [Fact]
    public void TheCard_IsSortedByMarketValue_WithRelatedCategories()
    {
        var day = new DateOnly(2026, 12, 6);
        FundCategoryMember M(string symbol, FundCategory category, decimal? price, decimal? units) =>
            new(FundListingKey.ForInstrument(Guid.NewGuid()), category, symbol, $"صندوق {symbol}", false, price, 0.5m, units, day);
        var card = FundCategoryListCardBuilder.Build(FundCategory.EquityActive,
        [
            M("الف", FundCategory.EquityActive, 10m, 100m),
            M("ب", FundCategory.EquityActive, 20m, 100m),
            M("ج", FundCategory.EquityActive, null, null),
            M("د", FundCategory.Leveraged, 5m, 5m),
            M("ه", FundCategory.FixedIncome, 5m, 5m)
        ]);
        Assert.Equal(["ب", "الف", "ج"], card.Rows.Select(row => row.Symbol));
        Assert.Equal(3, card.Total);
        Assert.Equal("/funds-guide#equity-active", card.GuideUrl);
        Assert.Equal(["leveraged"], card.RelatedCategories.Select(item => item.Code));

        var text = FundCategoryListTextComposer.Compose(card);
        Assert.Contains("ب", text);
        Assert.Contains(FundCategoryListTextComposer.NoAdviceLine, text);
        Assert.DoesNotContain("http", text);
    }

    [Fact]
    public void Billing_IsOneCredit_OnlyForAnAnsweredList()
    {
        Assert.Equal(1m, FundCategoryListBillingPolicy.FixedCredits(FundCategoryListBillingPolicy.AnsweredStatus));
        Assert.Null(FundCategoryListBillingPolicy.FixedCredits("Clarification"));
    }

    // ---- helpers ----

    private static ChatCapabilityAvailability Availability(bool enabled) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: true, fundCategoryListEnabled: enabled);

    internal static async Task<ConversationDialogueGateResult> RunGateAsync(string message, bool enabled) =>
        (await RunGateWithStateAsync(message, enabled, Aliases.Funds, technicalScreen: false, pending: null)).Result;

    /// <summary>BUG-159: the gate with a chosen fund list, the technical screen switch and a pending action already stored.</summary>
    internal static async Task<(ConversationDialogueGateResult Result, ConversationTaskState? State)> RunGateWithStateAsync(
        string message, bool enabled, IReadOnlyList<FundAliasEntry> funds, bool technicalScreen, PendingDialogueAction? pending,
        bool recordAnswered = false)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty,
            fundPortfolioEnabled: true, fundHoldersEnabled: true, majorShareholdersEnabled: true, fundCategoryListEnabled: enabled,
            technicalScreenEnabled: technicalScreen);
        var stateService = new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions());
        var catalog = new ListAliases(funds);
        var gate = new ConversationDialogueGate(
            stateService,
            new DeterministicCapabilityInterpreter(Registry),
            resolver,
            new CapabilitySlotValidator(Registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(SymbolCatalog.Value),
            entityResolutionOptions: ResolutionOptions,
            capabilityAvailability: availability,
            fundPortfolioMatcher: new FundPortfolioMatcher(availability, catalog),
            fundCategoryMatcher: new FundCategoryMatcher(availability, catalog));
        var conversationId = Guid.NewGuid();
        var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
        var scope = new ConversationTaskStateScope(conversationId, request.TenantId, request.ActorId);
        if (pending is not null)
            await stateService.RecordPendingAsync(scope, null, [], pending, "earlier-turn", CancellationToken.None);
        var result = await gate.PrepareForV2Async(request, conversationId, CancellationToken.None);
        if (recordAnswered)
            await gate.RecordOutcomeAsync(result.Request, conversationId, clarificationRequired: false, clarificationReason: null, CancellationToken.None);
        return (result, await stateService.GetActiveAsync(scope, CancellationToken.None));
    }

    private sealed class ListAliases(IReadOnlyList<FundAliasEntry> funds) : IFundAliasCatalog
    {
        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(funds);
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

    private sealed class Universe(IReadOnlyList<FundUniverseEntry> entries) : IFundUniverseReader
    {
        public Task<IReadOnlyList<FundUniverseEntry>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(entries);
    }

    private sealed class Store : IFundClassificationStore
    {
        public Dictionary<FundListingKey, FundClassification> Saved { get; } = [];

        public Task<IReadOnlyList<FundClassification>> LoadAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundClassification>>(Saved.Values.ToList());

        public Task SaveAsync(IReadOnlyCollection<FundClassification> classifications, FundCategoryAuditEntry? audit,
            CancellationToken cancellationToken)
        {
            foreach (var item in classifications) Saved[item.Key] = item;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    internal sealed class Aliases : IFundAliasCatalog
    {
        public static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Funds);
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
