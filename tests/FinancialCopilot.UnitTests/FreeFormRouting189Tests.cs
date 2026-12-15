using System.Text;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 189: a paraphrase reaches a gate-routed answer through the one question rewrite. The rewrite model is a fake;
/// the gate, the fixed rules and the catalog fixture are real.
/// </summary>
public sealed class FreeFormRouting189Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    private const string Paraphrase = "بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟";
    private const string HoldersQuestion = "کدام سهامداران عمده سهام سه‌سبز خریدند؟";
    private const string FundsQuestion = "کدام صندوق‌ها سهام سه‌سبز خریدند؟";

    // No fixed rule takes it; the model reads it as major shareholders with no share named.
    private const string NoShareNamed = "نهنگ‌ها دنبال چی هستن؟";

    private static IReadOnlyList<FundAliasEntry> Funds => FreeFormParaphrases.Funds;

    // ---- BUG-117: whatever the model picks, a first reading that would ask for more input gets the rewrite ----

    public static TheoryData<string> ModelPicks()
    {
        var data = new TheoryData<string>();
        foreach (var definition in Registry.GetEnabled().Where(item => item.Code != "monthly_sales_quality_ranking"))
            data.Add(definition.Code);
        return data;
    }

    [Theory]
    [MemberData(nameof(ModelPicks))]
    public async Task OwnersQuestion_ReachesTheHoldersAnswer_WhateverTheModelPicks(string pick)
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal([pick], [], null, 0.9m, ["x"]));
        var rewriter = new FakeRewriter(_ => new(HoldersQuestion, 0.9m, null));

        var result = await RunGateAsync(Paraphrase, rewriter, Hybrid(provider));

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(new QuestionRewrite(Paraphrase, HoldersQuestion), result.Request.QuestionRewrite);
    }

    [Fact]
    public async Task FirstReadingThatAsksForInput_KeepsItsQuestion_WhenNoFixedAnswerTakesTheRewrite()
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal(["industry_relative_valuation_ranking"], [], null, 0.9m, ["x"]));
        var before = await RunGateAsync(Paraphrase, rewrite: null, Hybrid(provider));
        var rewriter = new FakeRewriter(_ => new("روند فروش ماهانه سهام ارزان", 0.9m, null));

        var after = await RunGateAsync(Paraphrase, rewriter, Hybrid(provider));

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(SecondAttemptReasons.NeedsInput, after.Request.SecondAttemptReason);
        Assert.Equal(SecondAttemptOutcomes.Discarded("not_a_rewrite_target"), after.Request.SecondAttemptOutcome);
        Assert.Equal(before.Request.SemanticFrame?.CapabilityCode, after.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(before.Request.SemanticFrame?.Slots.Select(slot => slot.ValidationState),
            after.Request.SemanticFrame?.Slots.Select(slot => slot.ValidationState));
        Assert.Null(after.Request.QuestionRewrite);
    }

    [Fact]
    public async Task QuestionNamingAnExactShare_IsNeverRewrittenForMissingInput()
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal(["product_sales_value"], [], null, 0.9m, ["x"]));
        var rewriter = new FakeRewriter(_ => throw new InvalidOperationException("must not be called"));

        await RunGateAsync("فروش فولاد چقدر بود؟", rewriter, Hybrid(provider));

        Assert.Equal(0, rewriter.Calls);
    }

    // ---- BUG-124: the model's first answer was cut off at the output-token limit ----

    [Fact]
    public async Task OwnersQuestion_ReachesTheHoldersAnswer_WhenTheFirstModelAnswerWasCutOff()
    {
        var provider = new ThrowingProposalProvider(AiExecutionStatus.InvalidStructuredOutput, "ModelOutputTruncated");
        var rewriter = new FakeRewriter(_ => new(HoldersQuestion, 0.9m, null));

        var result = await RunGateAsync(Paraphrase, rewriter, Hybrid(provider));

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(new QuestionRewrite(Paraphrase, HoldersQuestion), result.Request.QuestionRewrite);
    }

    [Theory]
    [InlineData(AiExecutionStatus.TimedOut, "semantic_interpretation_timeout")]
    [InlineData(AiExecutionStatus.InvalidStructuredOutput, "schema_violation")]
    [InlineData(AiExecutionStatus.RuntimeUnavailable, "down")]
    public async Task FirstModelCallThatFailedOtherwise_IsNeverFollowedByARewrite(AiExecutionStatus status, string code)
    {
        var provider = new ThrowingProposalProvider(status, code);
        var rewriter = new FakeRewriter(_ => throw new InvalidOperationException("must not be called"));

        await RunGateAsync(Paraphrase, rewriter, Hybrid(provider));

        Assert.Equal(0, rewriter.Calls);
    }

    // ---- AC-1: the owner's question reaches the green-value holders answer ----

    [Fact]
    public async Task Paraphrase_IsAnsweredByTheGreenValueHoldersAnswer_ThroughOneRewrite()
    {
        var rewriter = new FakeRewriter(_ => new(HoldersQuestion, 0.9m, "green holders"));

        var result = await RunGateAsync(Paraphrase, rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(new QuestionRewrite(Paraphrase, HoldersQuestion), result.Request.QuestionRewrite);
        Assert.Equal(SecondAttemptOutcomes.Rewritten, result.Request.SecondAttemptOutcome);
        Assert.Equal(SecondAttemptReasons.Screener, result.Request.SecondAttemptReason);
        Assert.Contains(GreenValueMajorHolderBuyersCapability.Code, Assert.Single(rewriter.Requests).OfferedTargets!);
    }

    [Fact]
    public async Task Paraphrase_WithoutTheRewrite_IsNotTheGreenValueAnswer()
    {
        var result = await RunGateAsync(Paraphrase, rewrite: null);
        Assert.Equal("stock_screening", result.Request.SemanticFrame?.CapabilityCode);

        Assert.NotEqual(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- Owner decision 2026-12-07: a screener question keeps the screener unless a gate-routed answer takes the rewrite ----

    [Fact]
    public async Task ScreenerQuestion_WhoseRewriteNoFixedAnswerTakes_StaysWithTheScreener()
    {
        var rewriter = new FakeRewriter(_ => new("روند فروش ماهانه سهام ارزان", 0.9m, null));

        var result = await RunGateAsync(Paraphrase, rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal("stock_screening", result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(Paraphrase, result.Request.Message);
        Assert.Null(result.Request.QuestionRewrite);
        Assert.Equal(SecondAttemptOutcomes.Discarded("not_a_rewrite_target"), result.Request.SecondAttemptOutcome);
    }

    [Fact]
    public async Task PlainScreenerQuestion_ReturnedUnchanged_IsTheScreenerAsBefore()
    {
        const string message = "سهام با P/E زیر ۵";
        var rewriter = new FakeRewriter(request => new(request.Question, 0m, null));

        var result = await RunGateAsync(message, rewriter);

        Assert.Equal("stock_screening", result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(message, result.Request.Message);
        Assert.Equal(SecondAttemptOutcomes.Discarded("unchanged"), result.Request.SecondAttemptOutcome);
    }

    // ---- AC-2, AC-3: what the rewrite is offered ----

    [Fact]
    public async Task AnAnswerSwitchedOff_IsNotOfferedToTheRewrite()
    {
        var rewriter = new FakeRewriter(_ => new(HoldersQuestion, 0.9m, null));

        var result = await RunGateAsync(Paraphrase, rewriter, holdersEnabled: false);

        var offered = Assert.Single(rewriter.Requests).OfferedTargets!;
        Assert.DoesNotContain(GreenValueMajorHolderBuyersCapability.Code, offered);
        Assert.Contains(GreenValueFundBuyersCapability.Code, offered);
        Assert.NotEqual(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        var prompt = LlmQuestionRewriteProvider.SystemPrompt(Registry, offered);
        Assert.DoesNotContain(GreenValueMajorHolderBuyersCapability.Code + ":", prompt);
        Assert.Contains(GreenValueFundBuyersCapability.Code + ":", prompt);
    }

    [Fact]
    public void HelpAndRefusals_AreNeverRewriteTargets()
    {
        var targets = Registry.GetRewriteTargets().Select(item => item.Code).ToArray();

        Assert.DoesNotContain(AssistantHelpCapability.Code, targets);
        Assert.DoesNotContain(UnavailableTopicCapability.Code, targets);
        // 14 since Feature 188 part A made option_underlyings a target; 15 since Feature 190 added green_valuation_ranking;
        // 16 since Feature 188 part B made option_hedge a target.
        // 17 since Feature 205 Slice C made ime_monthly_sales_preview a target.
        // 18 since Feature 199 phase 1 D4 made technical_overview a target; 19 since G2 added technical_screen; 20 with technical_radar (H).
        // 21 since Feature 208 Slice B made ime_product_price_trend a target.
        Assert.Equal(21, targets.Length);
        Assert.All(Registry.GetRewriteTargets(), item => Assert.True(item.GateRoutedOnly));
        var prompt = LlmQuestionRewriteProvider.SystemPrompt(Registry, Registry.GetAll().Select(item => item.Code).ToArray());
        Assert.DoesNotContain(AssistantHelpCapability.Code + ":", prompt);
        Assert.DoesNotContain(UnavailableTopicCapability.Code + ":", prompt);
    }

    [Fact]
    public void RewritePrompt_NamesEachTargetsMeaningWordsAndWording()
    {
        var prompt = LlmQuestionRewriteProvider.SystemPrompt(Registry, [GreenValueMajorHolderBuyersCapability.Code]);

        Assert.Contains("بزرگان بازار", prompt);
        Assert.Contains("«" + HoldersQuestion + "»", prompt);
        Assert.Contains(LlmQuestionRewriteProvider.RewriteTargetRules, prompt);
    }

    // ---- AC-4: every target's wording is accepted by its own fixed rules ----

    [Theory]
    [MemberData(nameof(RewriteTargetCodes))]
    public void EveryTargetsPersianWording_IsAcceptedByItsOwnFixedRules(string code)
    {
        var example = Registry.Find(code)!.Examples.First(item => item.Language == "fa").Text;

        Assert.True(FreeFormParaphrases.RulesAccept(code, example), $"{code}: the fixed rules do not accept «{example}».");
    }

    public static TheoryData<string> RewriteTargetCodes()
    {
        var data = new TheoryData<string>();
        foreach (var definition in Registry.GetRewriteTargets())
            data.Add(definition.Code);
        return data;
    }

    [Theory]
    [InlineData(HoldersQuestion, "green_value_major_holder_buyers")]
    [InlineData(FundsQuestion, "green_value_fund_buyers")]
    [InlineData("پرتفوی صندوق اهرم", "fund_portfolio")]
    public async Task CatalogWordings_RouteThroughTheGate(string message, string code)
    {
        var result = await RunGateAsync(message, rewrite: null);

        Assert.Equal(code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- AC-5: the interpretation prompt is unchanged ----

    [Fact]
    public void InterpretationPrompt_StillListsOnlyTheModelsCapabilities()
    {
        var section = CapabilityPromptSection.Build(Registry);

        Assert.DoesNotContain(GreenValueMajorHolderBuyersCapability.Code, section);
        Assert.DoesNotContain("بزرگان بازار", section);
        Assert.Equal(LlmQuestionRewriteProvider.SystemPrompt(Registry), LlmQuestionRewriteProvider.SystemPrompt(Registry, []));
    }

    // ---- AC-6: a share-needing pick with no share named gets one rewrite ----

    [Fact]
    public async Task ShareNeedingPick_WithNoShareNamed_IsRewrittenOnce()
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal([MajorShareholdersCapability.Code], [], null, 0.9m, ["holders"]));
        var rewriter = new FakeRewriter(_ => new(HoldersQuestion, 0.9m, null));

        var result = await RunGateAsync(NoShareNamed, rewriter, Hybrid(provider));

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(GreenValueMajorHolderBuyersCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(SecondAttemptReasons.MissingShare, result.Request.SecondAttemptReason);
    }

    [Fact]
    public async Task ShareNeedingPick_RewriteUnchanged_EndsAsBefore()
    {
        const string message = NoShareNamed;
        var provider = new ProposalProvider(new QueryInterpretationProposal([MajorShareholdersCapability.Code], [], null, 0.9m, ["holders"]));
        var before = await RunGateAsync(message, rewrite: null, Hybrid(provider));
        var rewriter = new FakeRewriter(request => new(request.Question, 0m, null));

        var after = await RunGateAsync(message, rewriter, Hybrid(provider));

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(SecondAttemptOutcomes.Discarded("unchanged"), after.Request.SecondAttemptOutcome);
        Assert.Equal(before.Request.SemanticFrame?.CapabilityCode, after.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(before.Request.SemanticFrame?.Slots.Select(slot => slot.ValidationState),
            after.Request.SemanticFrame?.Slots.Select(slot => slot.ValidationState));
        Assert.Null(after.Request.QuestionRewrite);
    }

    [Fact]
    public async Task ShareNamed_IsNeverRewritten()
    {
        var provider = new ProposalProvider(new QueryInterpretationProposal([MajorShareholdersCapability.Code], [], null, 0.9m, ["holders"]));
        var rewriter = new FakeRewriter(_ => throw new InvalidOperationException("must not be called"));

        await RunGateAsync("بزرگ‌ترین مالک فولاد کیست؟", rewriter, Hybrid(provider));

        Assert.Equal(0, rewriter.Calls);
    }

    // ---- AC-7: a rewrite that adds a share is still discarded ----

    [Fact]
    public async Task RewriteThatAddsAShare_IsDiscarded()
    {
        var rewriter = new FakeRewriter(_ => new("سهامداران عمده فولاد", 0.9m, null));

        var result = await RunGateAsync(Paraphrase, rewriter);

        Assert.Equal(SecondAttemptOutcomes.Discarded("added_symbol"), result.Request.SecondAttemptOutcome);
        Assert.Null(result.Request.QuestionRewrite);
    }

    // ---- AC-8: each green-value card offers the other one ----

    [Theory]
    [InlineData(DetectedIntent.GreenValueMajorHolderBuyers, true, true, FundsQuestion)]
    [InlineData(DetectedIntent.GreenValueFundBuyers, true, true, HoldersQuestion)]
    [InlineData(DetectedIntent.GreenValueMajorHolderBuyers, false, true, null)]
    [InlineData(DetectedIntent.GreenValueFundBuyers, true, false, null)]
    public async Task GreenValueCard_OffersTheOtherQuestion_WhenItIsAvailable(
        DetectedIntent intent, bool fundsOn, bool holdersOn, string? expected)
    {
        var provider = new GreenValueBuyersFollowUpProvider(Registry, new GreenValueBuyersMatcher(Availability(fundsOn, holdersOn)));
        var context = new FollowUpSuggestionContext(
            new AiQueryRequest("x", Guid.NewGuid(), Guid.NewGuid(), "c"), intent, DialogueOutcome.Answered, "fa");

        Assert.True(provider.CanHandle(context));
        var actions = await provider.BuildAsync(context, CancellationToken.None);

        Assert.Equal(expected, actions.SingleOrDefault()?.Message);
        Assert.False(provider.CanHandle(context with { Outcome = DialogueOutcome.NoData }));
    }

    // ---- AC-9: prompt budgets ----

    [Fact]
    public void RewritePrompt_StaysWithinItsBudget_AndTheInterpretationSectionWithinItsOwn()
    {
        var all = Registry.GetRewriteTargets().Select(item => item.Code).ToArray();
        var rewrite = CapabilityPromptSection.Build(Registry) + CapabilityPromptSection.BuildRewriteTargets(Registry, all);

        Assert.True(CapabilityPromptSection.EstimateTokens(rewrite) <= CapabilityPromptSection.RewriteTokenBudget,
            $"About {CapabilityPromptSection.EstimateTokens(rewrite)} tokens; budget {CapabilityPromptSection.RewriteTokenBudget}.");
        Assert.True(CapabilityPromptSection.EstimateTokens(CapabilityPromptSection.Build(Registry)) <= CapabilityPromptSection.TokenBudget);
    }

    // ---- AC-10 (deterministic half): every paraphrase's expected answer is a rewrite target ----

    [Fact]
    public void ParaphraseSet_NamesOnlyRewriteTargets_AndHasFiveForEachAnswer()
    {
        var set = FreeFormParaphrases.Load();
        var targets = Registry.GetRewriteTargets().Select(item => item.Code).ToHashSet();

        Assert.All(set, item => Assert.Contains(item.Expected, targets));
        Assert.All(set.GroupBy(item => item.Expected), group => Assert.True(group.Count() >= 5, group.Key));
        Assert.Equal(6, set.Select(item => item.Expected).Distinct().Count());
    }

    // ---- Support ----

    private static ChatCapabilityAvailability Availability(bool fundsOn = true, bool holdersOn = true) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: true, greenValueFundBuyersEnabled: fundsOn, greenValueMajorHolderBuyersEnabled: holdersOn);

    private static HybridCapabilityInterpreter Hybrid(IQueryInterpretationProposalProvider provider) =>
        new(new DeterministicCapabilityInterpreter(Registry), Registry, new QueryInterpretationValidator(Registry), provider);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(
        string message, IQuestionRewriteProvider? rewrite, HybridCapabilityInterpreter? hybrid = null, bool holdersEnabled = true)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = Availability(true, holdersEnabled);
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
            understandingOptions: new QuestionUnderstandingOptions(),
            questionRewriteProvider: rewrite,
            capabilityAvailability: availability,
            fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases()),
            fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
            majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()),
            shareholderHoldingsMatcher: new ShareholderHoldingsMatcher(availability),
            greenValueBuyersMatcher: new GreenValueBuyersMatcher(availability));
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

    private sealed class FakeRewriter(Func<QuestionRewriteRequest, QuestionRewriteProposal?> rewrite) : IQuestionRewriteProvider
    {
        public List<QuestionRewriteRequest> Requests { get; } = [];
        public int Calls => Requests.Count;

        public Task<QuestionRewriteProposal?> RewriteAsync(QuestionRewriteRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(rewrite(request));
        }
    }

    private sealed class ProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
    {
        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult<QueryInterpretationProposal?>(proposal);
    }

    private sealed class ThrowingProposalProvider(AiExecutionStatus status, string code) : IQueryInterpretationProposalProvider
    {
        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken) =>
            throw new AiModelProviderException(status, code, code);
    }

    private sealed class Aliases : IFundAliasCatalog
    {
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
