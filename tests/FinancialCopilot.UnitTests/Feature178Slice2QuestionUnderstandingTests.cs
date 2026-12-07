using System.Text;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 178 slice 2: the interpretation prompt (v3), the catalog facts given to the model, the model's corrected
/// symbols and the one question rewrite. The model is always a fake; the catalog is the slice 1 fixture of real symbols.
/// </summary>
public sealed class Feature178Slice2QuestionUnderstandingTests
{
    private static readonly CanonicalEntityResolutionOptions Options = new();
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);

    // A question no rule recognizes, and the canonical wording a rewrite gives it.
    private const string NotUnderstood = "فولاد چه خبر؟";
    private const string Canonical = "روند فروش فولاد";
    private const string AskedTypoQuestion = "تحلیل فولاذ";

    // ---- Capability section of the prompt (requirement 1, AC-01) ---------------------------------------

    [Fact]
    public void CapabilitySection_ListsEveryEnabledCapabilityWithItsPersianNameAndExamples()
    {
        var registry = Registry();

        var section = CapabilityPromptSection.Build(registry);

        foreach (var definition in registry.GetEnabled())
        {
            var line = section.Split('\n').Single(item => item.StartsWith($"- {definition.Code}:", StringComparison.Ordinal));
            if (definition.Aliases.FirstOrDefault(item => item.Language == "fa") is { } alias)
                Assert.Contains(alias.Value, line);
            if (definition.Examples.FirstOrDefault(item => item.Language == "fa") is { } persian)
                Assert.Contains($"«{persian.Text}»", line);
            if (definition.Examples.FirstOrDefault(item => item.Language == "en") is { } english)
                Assert.Contains($"\"{english.Text}\"", line);
        }
    }

    [Fact]
    public void CapabilitySection_IsIdenticalOnEveryCall_AndStaysWithinItsBudget()
    {
        var first = CapabilityPromptSection.Build(Registry());
        var second = CapabilityPromptSection.Build(Registry());

        Assert.Same(first, second);
        Assert.True(CapabilityPromptSection.EstimateTokens(first) <= CapabilityPromptSection.TokenBudget,
            $"The capability section is about {CapabilityPromptSection.EstimateTokens(first)} tokens; the budget is {CapabilityPromptSection.TokenBudget}.");
    }

    [Fact]
    public void PromptV3_AddsTheCapabilitySectionAndTheCorrectionRule_ToTheV2Rules()
    {
        var registry = Registry();

        var v2 = LlmQueryInterpretationProposalProvider.SystemPromptV2(registry);
        var v3 = LlmQueryInterpretationProposalProvider.SystemPromptV3(registry);

        Assert.DoesNotContain("correctedText", v2);
        Assert.DoesNotContain("Capabilities (code:", v2);
        Assert.Contains("text, entityType, scope, confidence, and correctedText", v3);
        Assert.Contains("«رو میخوام»", v3);
        Assert.EndsWith(CapabilityPromptSection.Build(registry), v3);
    }

    // ---- Catalog facts (requirement 3, AC-02) ------------------------------------------------------------

    [Fact]
    public void Facts_NameTheKnownSymbolOfTheMessage()
    {
        var facts = Facts("تحلیل فولاد");

        var known = Assert.Single(facts!.Known);
        Assert.Equal("فولاد", known.Symbol);
        Assert.Empty(facts.Typos);
        Assert.Contains("«فولاد» is the symbol فولاد", facts.ToPromptSection());
    }

    [Fact]
    public void Facts_ListAtMostThreeCloseSymbolsForAMistypedWord_TheAcceptedOneFirst()
    {
        var facts = Facts("روند فروش ثبهسار");

        var typo = Assert.Single(facts!.Typos);
        Assert.Equal("ثبهسار", typo.Word);
        Assert.Equal(SymbolCorrectionDecision.Accept, typo.Decision);
        Assert.InRange(typo.Candidates.Count, 1, SymbolPromptFacts.MaxCandidatesPerWord);
        Assert.Equal("ثبهساز", typo.Candidates[0].Symbol);
        Assert.Contains("«ثبهسار» is not a symbol; close symbols: ثبهساز", facts.ToPromptSection());
    }

    [Fact]
    public void Facts_AreNeverMoreThanSixLines_AndNeverTheWholeCatalog()
    {
        var facts = Facts("مقایسه فولاد فملی فخوز کگل شپنا شبندر وبملت خودرو");

        Assert.NotNull(facts);
        Assert.InRange(facts!.ToPromptLines().Count, 1, SymbolPromptFacts.MaxLines);
        Assert.True(facts.AllowedSymbols().Count <= SymbolPromptFacts.MaxLines * SymbolPromptFacts.MaxCandidatesPerWord);
    }

    [Fact]
    public void Facts_AreAbsentWhenTheMessageNamesNoCompany() =>
        Assert.Null(Facts("لطفا کمکم کن"));

    // ---- Proposal provider (requirements 2, 4) ------------------------------------------------------------

    [Fact]
    public async Task ProposalProvider_SendsContractV3WithTheFacts_AndReadsTheCorrectedSymbol()
    {
        var execution = new RecordingExecution(
            """{"capabilityCodes":["monthly_activity_trend"],"confidence":0.9,"entities":[{"text":"فولاذ","entityType":"company","scope":null,"confidence":0.8,"correctedText":"فولاد"}]}""");
        var provider = new LlmQueryInterpretationProposalProvider(execution, Registry(), null, new QuestionUnderstandingOptions());
        var facts = Facts("روند فروش فولاذ");

        var proposal = await provider.ProposeAsync("روند فروش فولاذ", Guid.NewGuid(), "c-178-s2", facts, CancellationToken.None);

        var request = Assert.Single(execution.Requests);
        Assert.Equal(LlmQueryInterpretationProposalProvider.ContractNameV3, request.StructuredOutput!.SchemaName);
        Assert.Equal(LlmQueryInterpretationProposalProvider.SystemPromptV3(Registry()), request.Messages.First().Content);
        Assert.EndsWith(facts!.ToPromptSection(), request.Messages.Last().Content);
        Assert.Equal("فولاد", Assert.Single(proposal!.Entities!).CorrectedText);
    }

    [Fact]
    public async Task ProposalProvider_WithPromptV3Off_SendsTheV2RequestUnchanged()
    {
        var execution = new RecordingExecution("""{"capabilityCodes":[],"confidence":0.2,"entities":[]}""");
        var provider = new LlmQueryInterpretationProposalProvider(
            execution, Registry(), null, new QuestionUnderstandingOptions { PromptV3Enabled = false });

        await provider.ProposeAsync("روند فروش فولاذ", Guid.NewGuid(), "c-178-s2", Facts("روند فروش فولاذ"), CancellationToken.None);

        var request = Assert.Single(execution.Requests);
        Assert.Equal(LlmQueryInterpretationProposalProvider.ContractNameV2, request.StructuredOutput!.SchemaName);
        Assert.Equal(LlmQueryInterpretationProposalProvider.SystemPromptV2(Registry()), request.Messages.First().Content);
        Assert.Equal("روند فروش فولاذ", request.Messages.Last().Content);
    }

    // ---- BUG-124: the output cap counts reasoning tokens ----------------------------------------------------

    [Fact]
    public async Task ProposalProvider_AsksForLowReasoning_WithRoomForTheAnswer()
    {
        var execution = new RecordingExecution("""{"capabilityCodes":[],"confidence":0.2,"entities":[]}""");
        var provider = new LlmQueryInterpretationProposalProvider(execution, Registry(), new SemanticRoutingOptions(), new QuestionUnderstandingOptions());

        await provider.ProposeAsync("روند فروش فولاذ", Guid.NewGuid(), "c-124", Facts("روند فروش فولاذ"), CancellationToken.None);

        var request = Assert.Single(execution.Requests);
        Assert.Equal(1200, request.MaxOutputTokens);
        Assert.Equal("low", request.ReasoningEffort);
    }

    [Fact]
    public async Task ProposalProvider_WithEmptyReasoningSetting_SendsNoReasoningEffort()
    {
        var execution = new RecordingExecution("""{"capabilityCodes":[],"confidence":0.2,"entities":[]}""");
        var provider = new LlmQueryInterpretationProposalProvider(execution, Registry(),
            new SemanticRoutingOptions(SemanticInterpretationMaxOutputTokens: 384, SemanticInterpretationReasoningEffort: ""), new QuestionUnderstandingOptions());

        await provider.ProposeAsync("روند فروش فولاذ", Guid.NewGuid(), "c-124", Facts("روند فروش فولاذ"), CancellationToken.None);

        var request = Assert.Single(execution.Requests);
        Assert.Equal(384, request.MaxOutputTokens);
        Assert.Null(request.ReasoningEffort);
    }

    [Fact]
    public async Task RewriteProvider_AsksForLowReasoning_WithRoomForTheAnswer()
    {
        var execution = new RecordingExecution("""{"rewrittenQuestion":"روند فروش فولاد","confidence":0.9,"reason":"x"}""");
        var provider = new LlmQuestionRewriteProvider(execution, Registry(), new QuestionUnderstandingOptions());

        await provider.RewriteAsync(new QuestionRewriteRequest("فولاد چه خبر؟", Guid.NewGuid(), "c-124", null), CancellationToken.None);

        var request = Assert.Single(execution.Requests);
        Assert.Equal(600, request.MaxOutputTokens);
        Assert.Equal("low", request.ReasoningEffort);
    }

    [Fact]
    public void RewriteOutputCap_OutsideItsRange_IsInvalid() =>
        Assert.False(new QuestionUnderstandingOptions { RewriteMaxOutputTokens = 50 }.IsValid(out _));

    // ---- The model's corrected symbol (requirement 6, AC-03, OQ-314) ---------------------------------------

    [Fact]
    public void ModelCorrection_ToACandidateOfAnAskedWord_PrefersThatButton()
    {
        var facts = Facts("روند فروش فولاذ")!;
        var typo = Assert.Single(facts.Typos);
        Assert.Equal(SymbolCorrectionDecision.Ask, typo.Decision);
        var chosen = typo.Candidates[^1].Symbol;

        var evidence = SymbolGroundingArbitration.ModelCorrectionEvidence(
            [new SemanticEntityProposal("فولاذ", "company", null, 0.8m, chosen)], facts).ToArray();

        var item = Assert.Single(evidence);
        Assert.Equal(SymbolGroundingArbitration.ModelCorrectionEvidenceCategory, item.Category);
        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret("روند فروش فولاذ") with { Evidence = evidence };
        Assert.Equal(SymbolCatalogSnapshot.NormalizeIdentity(chosen), SymbolGroundingArbitration.PreferredSymbol(interpretation, "فولاذ"));
    }

    [Fact]
    public void ModelCorrection_OfAnAcceptedWord_ChangesNothing()
    {
        var facts = Facts("روند فروش ثبهسار")!;

        var evidence = SymbolGroundingArbitration.ModelCorrectionEvidence(
            [new SemanticEntityProposal("ثبهسار", "company", null, 0.8m, "ثبهساز")], facts);

        Assert.Empty(evidence);
    }

    [Theory]
    [InlineData("روند فروش فولاذ", "فولاذ", "فغدیر", true, "not_a_candidate")]
    [InlineData("روند فروش فولاذ", "فولاذ", "فولاد", false, "switched_off")]
    [InlineData("تحلیل فولاد", "فولاد", "فملی", true, "span_not_a_typo")]
    public void ModelCorrection_OutsideTheFacts_IsIgnoredAndRecorded(string message, string span, string corrected, bool allow, string reason)
    {
        var facts = SymbolPromptFacts.Build(
            SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true), Catalog.Value, Options, true, allow);

        var item = Assert.Single(SymbolGroundingArbitration.ModelCorrectionEvidence(
            [new SemanticEntityProposal(span, "company", null, 0.8m, corrected)], facts));

        Assert.Equal(SymbolGroundingArbitration.IgnoredModelCorrectionEvidenceCategory, item.Category);
        Assert.EndsWith(":" + reason, item.Value);
    }

    // ---- Rewrite validation (requirement 8, AC-05) --------------------------------------------------------

    [Theory]
    [InlineData(NotUnderstood, Canonical, 0.9, null)]
    [InlineData(NotUnderstood, "", 0.9, "empty")]
    [InlineData(NotUnderstood, NotUnderstood, 0.9, "unchanged")]
    [InlineData(NotUnderstood, Canonical, 0.3, "low_confidence")]
    [InlineData(NotUnderstood, "روند فروش فغدیر", 0.9, "dropped_symbol")]
    [InlineData(NotUnderstood, "روند فروش فولاد و فغدیر", 0.9, "added_symbol")]
    [InlineData("ثبهسار چه خبر", "روند فروش ثبهساز", 0.9, null)]
    public void Rewrite_IsUsedOnlyWhenItKeepsTheQuestionsSymbols(string original, string rewritten, double confidence, string? expected)
    {
        var reason = QuestionRewriteValidator.Reject(
            original, new QuestionRewriteProposal(rewritten, (decimal)confidence, null), Facts(original),
            Catalog.Value, Options, tiered: true, minimumConfidence: 0.6m);

        Assert.Equal(expected, reason);
    }

    [Fact]
    public void Rewrite_LongerThanTheLimit_IsDiscarded() =>
        Assert.Equal("too_long", QuestionRewriteValidator.Reject(
            NotUnderstood, new QuestionRewriteProposal(Canonical + new string('ا', 200), 0.9m, null), Facts(NotUnderstood),
            Catalog.Value, Options, true, 0.6m));

    // ---- The second attempt in the gate (requirements 7–10, AC-04, AC-06, AC-07) ---------------------------

    [Fact]
    public async Task NotUnderstoodQuestion_IsAnsweredOnceThroughItsRewrite()
    {
        var baseline = await RunGateAsync(NotUnderstood, rewrite: null);
        Assert.Null(baseline.Result.Request.SemanticFrame?.CapabilityCode);
        var rewriter = new FakeRewriter((_, _) => Task.FromResult<QuestionRewriteProposal?>(new(Canonical, 0.9m, "trend")));

        var (result, _) = await RunGateAsync(NotUnderstood, rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal("monthly_activity_trend", result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(Canonical, result.Request.Message);
        Assert.Equal(NotUnderstood, result.Request.OriginalUserMessage);
        Assert.Equal(new QuestionRewrite(NotUnderstood, Canonical), result.Request.QuestionRewrite);
        Assert.Equal(SecondAttemptOutcomes.Rewritten, result.Request.SecondAttemptOutcome);
        Assert.Equal(NotUnderstood, Assert.Single(rewriter.Requests).Question);
    }

    [Fact]
    public async Task UnderstoodQuestion_IsNeverRewritten()
    {
        var rewriter = new FakeRewriter((_, _) => throw new InvalidOperationException("must not be called"));

        var (result, _) = await RunGateAsync(Canonical, rewriter);

        Assert.Equal(0, rewriter.Calls);
        Assert.Equal("monthly_activity_trend", result.Request.SemanticFrame?.CapabilityCode);
        Assert.Null(result.Request.QuestionRewrite);
        Assert.Null(result.Request.SecondAttemptOutcome);
    }

    [Fact]
    public async Task SecondAttempt_SwitchedOff_IsNeverTried()
    {
        var rewriter = new FakeRewriter((_, _) => throw new InvalidOperationException("must not be called"));

        await RunGateAsync(NotUnderstood, rewriter, new QuestionUnderstandingOptions { SecondAttemptEnabled = false });

        Assert.Equal(0, rewriter.Calls);
    }

    [Fact]
    public async Task RewriteThatIsStillNotUnderstood_IsNotRewrittenAgain()
    {
        var rewriter = new FakeRewriter((_, _) => Task.FromResult<QuestionRewriteProposal?>(new("خبر تازه فولاد چیست", 0.9m, null)));

        var (result, _) = await RunGateAsync(NotUnderstood, rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Null(result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal("خبر تازه فولاد چیست", result.Request.QuestionRewrite?.Rewritten);
    }

    [Fact]
    public async Task DiscardedRewrite_KeepsTheFirstInterpretation_AndRecordsWhy()
    {
        var rewriter = new FakeRewriter((_, _) => Task.FromResult<QuestionRewriteProposal?>(new("روند فروش فولاد و فغدیر", 0.9m, null)));

        var (result, _) = await RunGateAsync(NotUnderstood, rewriter);

        Assert.Equal(1, rewriter.Calls);
        Assert.Equal(NotUnderstood, result.Request.Message);
        Assert.Null(result.Request.QuestionRewrite);
        Assert.Equal(SecondAttemptOutcomes.Discarded("added_symbol"), result.Request.SecondAttemptOutcome);
    }

    [Fact]
    public async Task RewriteThatTakesTooLong_IsAbandonedWithinItsTimeLimit()
    {
        var rewriter = new FakeRewriter(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return null;
        });

        var (result, _) = await RunGateAsync(NotUnderstood, rewriter, new QuestionUnderstandingOptions { RewriteTimeoutMilliseconds = 500 });

        Assert.Equal(SecondAttemptOutcomes.TimedOut, result.Request.SecondAttemptOutcome);
        Assert.Null(result.Request.QuestionRewrite);
    }

    [Fact]
    public async Task RewriteProviderFailure_KeepsTheFirstInterpretation()
    {
        var rewriter = new FakeRewriter((_, _) => throw new AiModelProviderException(AiExecutionStatus.RuntimeUnavailable, "down", "down"));

        var (result, _) = await RunGateAsync(NotUnderstood, rewriter);

        Assert.Equal(SecondAttemptOutcomes.ProviderError, result.Request.SecondAttemptOutcome);
        Assert.Equal(NotUnderstood, result.Request.Message);
    }

    [Fact]
    public async Task FirstModelCallThatFailed_IsNotFollowedByASecondCall()
    {
        var rewriter = new FakeRewriter((_, _) => throw new InvalidOperationException("must not be called"));
        var registry = Registry();
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            new FailingProposalProvider());

        await RunGateAsync(NotUnderstood, rewriter, hybrid: hybrid);

        Assert.Equal(0, rewriter.Calls);
    }

    [Fact]
    public async Task AskedTypo_PutsTheModelsSymbolFirstAmongTheButtons()
    {
        var facts = Facts(AskedTypoQuestion)!;
        var chosen = Assert.Single(facts.Typos).Candidates[^1].Symbol;
        var registry = Registry();
        var proposal = new QueryInterpretationProposal(
            ["comprehensive_analysis"], [], null, 0.9m, ["analysis"],
            Entities: [new SemanticEntityProposal("فولاذ", "company", null, 0.8m, chosen)]);
        var proposalProvider = new FactsProposalProvider(proposal);
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            proposalProvider);

        var (result, resolver) = await RunGateAsync(AskedTypoQuestion, rewrite: null, hybrid: hybrid);

        // «روند فروش …» is an explicit sales-report request that early rules answer without the model; this
        // wording reaches the model.
        Assert.Equal(1, proposalProvider.Calls);
        var catalogOrder = Assert.IsType<EntityResolutionResult.Ambiguous>(resolver.LastEntity).Candidates;
        Assert.NotEqual(chosen, catalogOrder[0].Entity.DisplaySymbol);
        var buttons = result.Request.SemanticFrame?.EntityCandidates;
        Assert.NotNull(buttons);
        Assert.Equal(chosen, buttons![0].Entity.DisplaySymbol);
        Assert.Equal(catalogOrder.Count, buttons.Count);
    }

    // ---- Notices (requirement 11, AC-08) ------------------------------------------------------------------

    [Theory]
    [InlineData(DialogueOutcome.Answered, true)]
    [InlineData(DialogueOutcome.NoData, true)]
    [InlineData(DialogueOutcome.ClarificationNeeded, false)]
    [InlineData(DialogueOutcome.DisambiguationNeeded, false)]
    [InlineData(DialogueOutcome.Unsupported, false)]
    public void RewriteNotice_IsShownOnlyWithAnAnswer(DialogueOutcome outcome, bool shown) =>
        Assert.Equal(shown, QuestionRewrite.IsShownFor(outcome));

    [Fact]
    public void RewriteNotice_SaysHowTheQuestionWasUnderstood()
    {
        var rewrite = new QuestionRewrite(NotUnderstood, Canonical);

        Assert.Equal("پرسش را این‌طور فهمیدم: «روند فروش فولاد»", AiDialogueOutcomePolicy.ComposeQuestionRewriteNotice(rewrite, "fa"));
        Assert.Equal("I understood the question as: \"روند فروش فولاد\"", AiDialogueOutcomePolicy.ComposeQuestionRewriteNotice(rewrite, "en"));
    }

    [Fact]
    public void Telegram_ShowsTheCorrectionThenTheRewrite_BeforeTheAnswer()
    {
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, "پاسخ آزمایشی", false, null, null,
            Outcome: DialogueOutcome.Answered, ReplyLanguage: "fa",
            EntityCorrection: new EntityCorrection("ثبهسار", "ثبهساز", "بهساز کاشانه تهران"),
            QuestionRewrite: new QuestionRewrite("ثبهسار چه خبر", "روند فروش ثبهساز"));
        var renderer = new TelegramAssistantResponseRenderer(new UnusedChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance);

        var text = renderer.Render(response, "fa-IR")[0].Text;
        var plain = renderer.Render(response with { EntityCorrection = null, QuestionRewrite = null }, "fa-IR")[0].Text;

        Assert.StartsWith("«ثبهسار» را «ثبهساز» در نظر گرفتم", text);
        var rewriteAt = text.IndexOf("پرسش را این‌طور فهمیدم: «روند فروش ثبهساز»", StringComparison.Ordinal);
        Assert.True(rewriteAt > 0);
        Assert.EndsWith(plain, text);
    }

    // ---- Settings (requirement 14) ------------------------------------------------------------------------

    [Theory]
    [InlineData(4000, 0.6, true)]
    [InlineData(499, 0.6, false)]
    [InlineData(15001, 0.6, false)]
    [InlineData(4000, 1.1, false)]
    [InlineData(4000, -0.1, false)]
    public void Options_AreValidatedBeforeUse(int timeout, double confidence, bool valid) =>
        Assert.Equal(valid, new QuestionUnderstandingOptions
        {
            RewriteTimeoutMilliseconds = timeout,
            RewriteMinimumConfidence = (decimal)confidence
        }.IsValid(out _));

    // ---- Support ------------------------------------------------------------------------------------------

    private static ConversationalCapabilityRegistry Registry() => new(InitialConversationalCapabilityCatalog.Create());

    private static SymbolPromptFacts? Facts(string message) =>
        SymbolPromptFacts.Build(
            SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true), Catalog.Value, Options, true, true);

    private static async Task<(ConversationDialogueGateResult Result, RecordingEntityResolver Gate)> RunGateAsync(
        string message,
        IQuestionRewriteProvider? rewrite,
        QuestionUnderstandingOptions? options = null,
        HybridCapabilityInterpreter? hybrid = null)
    {
        var registry = Registry();
        var resolver = new RecordingEntityResolver(new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(Options),
            null,
            new FixedCatalog(Catalog.Value)));
        var gate = new ConversationDialogueGate(
            new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            new DeterministicCapabilityInterpreter(registry),
            resolver,
            new CapabilitySlotValidator(registry),
            new EmptyDirectMetricRoutingRegistry(),
            new SemanticRoutingRolloutCoordinator(
                new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                new NullSemanticRoutingTelemetrySink()),
            new EmptyMessageRepository(),
            TimeProvider.System,
            hybridInterpreter: hybrid,
            symbolCatalog: new FixedCatalog(Catalog.Value),
            entityResolutionOptions: Options,
            understandingOptions: options ?? new QuestionUnderstandingOptions(),
            questionRewriteProvider: rewrite);
        var conversationId = Guid.NewGuid();
        var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
        return (await gate.PrepareForV2Async(request, conversationId, CancellationToken.None), resolver);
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

    private sealed class FakeRewriter(Func<QuestionRewriteRequest, CancellationToken, Task<QuestionRewriteProposal?>> rewrite) : IQuestionRewriteProvider
    {
        public List<QuestionRewriteRequest> Requests { get; } = [];
        public int Calls => Requests.Count;

        public Task<QuestionRewriteProposal?> RewriteAsync(QuestionRewriteRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return rewrite(request, cancellationToken);
        }
    }

    /// <summary>Records the last company resolution of the turn, which is what the "did you mean" buttons show.</summary>
    private sealed class RecordingEntityResolver(ICanonicalQueryEntityResolver inner) : ICanonicalQueryEntityResolver
    {
        public EntityResolutionResult? LastEntity { get; private set; }

        public async Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            LastEntity = await inner.ResolveFromInterpretationAsync(interpretation, cancellationToken);

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) =>
            inner.ResolveMentionAsync(mention, cancellationToken);

        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) =>
            inner.ResolveExactTickerFromTextAsync(text, cancellationToken);

        public Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            inner.ResolveAllFromInterpretationAsync(interpretation, cancellationToken);
    }

    private sealed class RecordingExecution(string structuredJson) : IAiModelExecutionService
    {
        public List<AiModelRequest> Requests { get; } = [];

        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new AiModelResult(null, structuredJson, [],
                new AiExecutionUsageFacts(request.CorrelationId, "test", "test-model", AiExecutionStatus.Completed, TimeSpan.FromMilliseconds(2), 1, 12, 20)));
        }
    }

    private sealed class FactsProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<QueryInterpretationProposal?>(proposal);
        }
    }

    private sealed class FailingProposalProvider : IQueryInterpretationProposalProvider
    {
        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken) =>
            throw new AiModelProviderException(AiExecutionStatus.TimedOut, "semantic_interpretation_timeout", "timed out");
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

    private sealed class UnusedChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }
}
