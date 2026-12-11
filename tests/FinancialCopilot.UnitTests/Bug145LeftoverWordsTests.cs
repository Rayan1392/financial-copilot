using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SymbolGroundedFallback;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-145 (change «leftover-words-and-fund-menu», PR 1): a fixed rule keeps every unknown word next to the share
/// («اطلس نداره»), so the resolver tries the words of the mention against exact catalog keys (FR-1); the not-found
/// reply shows what the user typed (FR-4); the «تحلیل جامع X» chip gets the F163 offer (FR-5). The catalog is the
/// Feature 178 fixture of real symbols.
/// </summary>
public sealed class Bug145LeftoverWordsTests
{
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    public static TheoryData<string, string> ProductionExamples => new()
    {
        { "نماد اطلس چطور اختیار نداره؟", "اطلس" },
        { "گیج p/s شگل رو نشون بده", "شگل" },
        { "گیج تعادلی منجیل رو داری؟", "منجیل" },
        { "گزارش عملکرد ماهانه فباهنر", "فباهنر" },
        { "گزارش عملکرد آبان 1405 بپیوند رو نشان بده", "بپیوند" },
        { "پوشش ریسک نماد دبالک رو بررسی کن", "دبالک" },
        // Owner, 2026-12-11: «نماد «آگاساش» را … پیدا نکردم» on v1.92.0.
        { "4.5 میلیارد تومان آگاس دارم چطور بیمه اش کنم؟", "آگاس" },
    };

    [Theory] // AC-1, AC-2
    [MemberData(nameof(ProductionExamples))]
    public async Task FixedRuleQuestion_ResolvesTheShareInsideTheLeftoverWords(string message, string symbol)
    {
        var interpretation = Interpret(message);

        var result = await Resolver().ResolveFromInterpretationAsync(interpretation);

        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(result);
        Assert.Equal(symbol, resolved.Entity.DisplaySymbol);
    }

    [Theory]
    [InlineData("اطلس نداره", "اطلس")]
    [InlineData("شگل رو نشون", "شگل")]
    [InlineData("ماهانه فباهنر", "فباهنر")]
    public void LeftoverWords_ExactKeyInsideTheMention_IsResolved(string mention, string symbol)
    {
        var result = SymbolCatalogMatcher.MatchLeftoverWords(Catalog.Value, mention, new CanonicalEntityResolutionOptions(), tiered: false);

        Assert.Equal(symbol, Assert.IsType<EntityResolutionResult.Resolved>(result).Entity.DisplaySymbol);
    }

    [Theory] // a group or market mention is never narrowed to a share
    [InlineData("گروه خودرو")]
    [InlineData("صنعت فولاد")]
    [InlineData("شاخص بورس")]
    public void LeftoverWords_GroupMention_IsNotNarrowedToAShare(string mention) =>
        Assert.Null(SymbolCatalogMatcher.MatchLeftoverWords(Catalog.Value, mention, new CanonicalEntityResolutionOptions(), tiered: false));

    [Theory] // one word or more than four words: today's rules
    [InlineData("اطلس")]
    [InlineData("این یک جمله خیلی بلند است")]
    public void LeftoverWords_OutsideTwoToFourWords_IsNotTried(string mention) =>
        Assert.Null(SymbolCatalogMatcher.MatchLeftoverWords(Catalog.Value, mention, new CanonicalEntityResolutionOptions(), tiered: false));

    [Fact] // a hidden symbol inside a longer word never counts: whole words only
    public void LeftoverWords_SymbolInsideAWord_IsNotMatched() =>
        Assert.Null(SymbolCatalogMatcher.MatchLeftoverWords(Catalog.Value, "فولادینه ها", new CanonicalEntityResolutionOptions(), tiered: false));

    [Fact] // AC-3: a real one-word typo keeps the Feature 178 typo handling
    public async Task SingleWordTypo_StillGetsTheFeature178Correction()
    {
        var result = await Resolver().ResolveFromInterpretationAsync(Interpret("ترازنامه فولاذ"));

        // Several symbols are one slip from «فولاذ», so Feature 178 asks "did you mean"; the leftover-word rule
        // never runs on a one-word mention.
        var ambiguous = Assert.IsType<EntityResolutionResult.Ambiguous>(result);
        Assert.True(ambiguous.IsTypoCandidates);
        Assert.Contains(ambiguous.Candidates, candidate => candidate.Entity.DisplaySymbol == "فولاد");
    }

    [Fact] // AC-4: the not-found reply shows the words the user typed, not the glued identity key
    public void NotFound_DisplaysTheTypedWords()
    {
        var result = Assert.IsType<EntityResolutionResult.NotFound>(
            SymbolCatalogMatcher.Match(Catalog.Value, "زززز یییی", new CanonicalEntityResolutionOptions(), tiered: false));

        Assert.Equal("زززز یییی", result.DisplayMention);
        Assert.DoesNotContain(" ", result.NormalizedMention, StringComparison.Ordinal);
    }

    [Fact] // AC-5: the «تحلیل جامع X» chip with no recent TahlilApp analysis gets the offer
    public void ComprehensiveAnalysisChip_WithNoRecentAnalysis_IsEligible() =>
        Assert.Null(SymbolGroundedFallbackEligibility.IneligibleReason(
            ChipTurn(RelatedFollowUpActionFactory.ActionIdPrefix + "abc", DialogueOutcome.NoData,
                DialogueOutcomeReasonCodes.ComprehensiveAnalysisNotRecent),
            new SymbolGroundedFallbackOptions { Enabled = true }));

    [Theory] // AC-5: every other chip stays a structured action
    [InlineData("related:abc", DialogueOutcome.Unsupported, DialogueOutcomeReasonCodes.CapabilityNotRecognized)]
    [InlineData("offer:abc", DialogueOutcome.NoData, DialogueOutcomeReasonCodes.ComprehensiveAnalysisNotRecent)]
    public void OtherChips_StayStructuredActions(string actionId, DialogueOutcome outcome, string reasonCode) =>
        Assert.Equal("structured_action", SymbolGroundedFallbackEligibility.IneligibleReason(
            ChipTurn(actionId, outcome, reasonCode), new SymbolGroundedFallbackOptions { Enabled = true }));

    // ---- FR-3: one rewrite after a fixed rule whose share is not found ----------------------------------------

    [Fact]
    public async Task FixedRuleWithAKnownShare_IsNeverRewritten()
    {
        var rewriter = new FakeRewriter(_ => throw new InvalidOperationException("must not be called"));

        var result = await RunGateAsync("گیج p/s شگل رو نشون بده", rewriter);

        Assert.Equal(0, rewriter.Calls);
        Assert.Equal(ValuationGaugeCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Null(result.Request.SecondAttemptReason);
    }

    [Fact]
    public async Task FixedRuleWithAnUnknownShare_GetsOneRewrite_KeptWhenItNamesAShare()
    {
        var rewriter = new FakeRewriter(_ => new QuestionRewriteProposal("گیج p/s شگل", 0.9m, null));

        var result = await RunGateAsync("گیج p/s شگلل رو نشون بده", rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(SecondAttemptReasons.FixedRuleShareNotFound, result.Request.SecondAttemptReason);
        Assert.Equal(SecondAttemptOutcomes.Rewritten, result.Request.SecondAttemptOutcome);
        Assert.Equal("شگل", result.Request.SemanticFrame?.Value(QuerySlotType.CompanyOrSymbol));
    }

    [Fact]
    public async Task FixedRuleRewriteThatStillNamesNoShare_IsDiscarded()
    {
        var rewriter = new FakeRewriter(_ => new QuestionRewriteProposal("گیج p/s شگلل", 0.9m, null));

        var result = await RunGateAsync("گیج p/s شگلل رو نشون بده", rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(SecondAttemptOutcomes.Discarded("share_still_not_found"), result.Request.SecondAttemptOutcome);
        Assert.Equal("گیج p/s شگلل رو نشون بده", result.Request.Message);
    }

    // ---- Support ------------------------------------------------------------------------------------------

    private static SymbolGroundedFallbackRequest ChipTurn(string actionId, DialogueOutcome outcome, string reasonCode) =>
        new(new AiQueryRequest("تحلیل جامع فولاد", Guid.NewGuid(), Guid.NewGuid(), "c-1") { SuggestedActionId = actionId },
            outcome, reasonCode, "fa", false);

    /// <summary>The fixed rule that answers the question in production, as the dialogue gate tries them.</summary>
    private static QueryInterpretation Interpret(string message)
    {
        if (ValuationGaugeIntentRules.TryMatch(message) is { } gauge)
            return ValuationGaugeIntentRules.BuildInterpretation(message, gauge, Registry.Version);
        if (OptionHedgeIntentRules.TryMatch(message) is { } hedge)
            return OptionAnalyticsIntentRules.BuildInterpretation(
                message, OptionHedgeIntentRules.ToRequest(hedge.SymbolText, hedge.Spec), Registry.Version);
        if (OptionComparisonIntentRules.TryMatch(message) is { } option)
            return OptionComparisonIntentRules.BuildInterpretation(message, option, Registry.Version);
        if (ProductionSalesTrendIntentRules.TryMatch(message) is { } production)
            return ProductionSalesTrendIntentRules.BuildInterpretation(message, production, Registry.Version);
        return new DeterministicCapabilityInterpreter(Registry).Interpret(message);
    }

    private static CanonicalQueryEntityResolver Resolver() =>
        new(new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(new CanonicalEntityResolutionOptions()),
            null,
            new FixedCatalog(Catalog.Value));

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

    private static async Task<ConversationDialogueGateResult> RunGateAsync(string message, IQuestionRewriteProvider rewrite)
    {
        var availability = new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, valuationGaugeCardsEnabled: true);
        var gate = new ConversationDialogueGate(
            new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            new DeterministicCapabilityInterpreter(Registry),
            Resolver(),
            new CapabilitySlotValidator(Registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(Catalog.Value),
            entityResolutionOptions: new CanonicalEntityResolutionOptions(),
            understandingOptions: new QuestionUnderstandingOptions(),
            questionRewriteProvider: rewrite,
            capabilityAvailability: availability);
        var conversationId = Guid.NewGuid();
        var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
        return await gate.PrepareForV2Async(request, conversationId, CancellationToken.None);
    }

    private sealed class FakeRewriter(Func<QuestionRewriteRequest, QuestionRewriteProposal?> rewrite) : IQuestionRewriteProvider
    {
        public int Calls { get; private set; }

        public Task<QuestionRewriteProposal?> RewriteAsync(QuestionRewriteRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(rewrite(request));
        }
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

    private sealed class FixedCatalog(SymbolCatalogSnapshot snapshot) : ISymbolCatalog
    {
        public ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) => ValueTask.FromResult(snapshot);
    }
}
