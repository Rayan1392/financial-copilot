using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-100: a mistyped symbol in a fund holders (Feature 180) or major shareholders (Feature 182) question is corrected
/// or offered as "did you mean" by the dialogue gate, before the model, instead of ending in the generic unsupported
/// reply. The catalog is the Feature 178 fixture of real symbols; the model is a fake that counts its calls and, where
/// it matters, proposes a wrong answer as production did.
/// </summary>
public sealed class SymbolTypoFixedRules100Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);

    // ---- The acceptance rule ----------------------------------------------------------------------------------

    [Theory]
    [InlineData("شکل")]    // ک for گ in «شگل» (three letters)
    [InlineData("فنلی")]   // ن for م in «فملی» (neighbouring keys)
    [InlineData("ککهر")]   // ک for گ in «کگهر»
    [InlineData("فولد")]   // a missing letter of «فولاد», the only symbol that close
    public async Task AWordCloseToOneSymbol_IsAMistypedSymbol(string word) =>
        Assert.True(MistypedShareMention.IsMistypedSymbol(word, await Resolver().ResolveMentionAsync(word)));

    [Theory]
    [InlineData("بانکی")]      // one edit from «بانکا», «بانکو», «بانکیا» and a slip of none: an ordinary word
    [InlineData("سیمانی")]
    [InlineData("خودرویی")]    // no symbol that close
    [InlineData("شگل")]        // an exact symbol is not a typo
    [InlineData("فولد مبارکه")] // two words
    public async Task OrdinaryWordsExactSymbolsAndPhrases_AreNotMistypedSymbols(string words) =>
        Assert.False(MistypedShareMention.IsMistypedSymbol(words, await Resolver().ResolveMentionAsync(words)));

    // ---- Fund holders (Feature 180) ---------------------------------------------------------------------------

    [Theory]
    [InlineData("کدام صندوق ها شکل دارند؟", "شکل", "شگل")]
    [InlineData("کدام صندوق‌ها فنلی دارند", "فنلی", "فملی")]
    [InlineData("کدام صندوق‌ها ککهر دارند", "ککهر", "کگهر")]
    [InlineData("کدام صندوق‌ها فولد دارند؟", "فولد", "فولاد")]
    public async Task FundHolders_WithAMistypedSymbol_IsCorrectedOrAsked_BeforeTheModel(string message, string typed, string symbol)
    {
        var conversation = new Conversation(WrongProposal(typed));

        var turn = await conversation.AskAsync(message);

        var frame = AssertCapability(turn, FundHoldersCapability.Code);
        AssertCorrectedOrOffered(frame, typed, symbol);
        Assert.Equal(0, turn.ModelCalls);
        Assert.Equal("measure=holders;order=weight", frame.Value(QuerySlotType.MetricSet));
    }

    [Theory]
    [InlineData("کدام صندوق‌ها فنلی دارند", "فملی", true)]   // one slip, no other symbol one edit away: corrected
    [InlineData("کدام صندوق‌ها ککهر دارند", "کگهر", true)]
    [InlineData("کدام صندوق ها شکل دارند؟", "شگل", false)]  // three letters are never corrected: asked
    [InlineData("کدام صندوق‌ها فولد دارند؟", "فولاد", false)] // a missing letter is not a slip: asked
    public async Task FundHolders_TheFixtureCatalog_DecidesCorrectionOrQuestion(string message, string symbol, bool corrected)
    {
        var frame = AssertCapability(await new Conversation().AskAsync(message), FundHoldersCapability.Code);

        Assert.Equal(corrected, frame.EntityCorrection?.Symbol == symbol);
        Assert.Equal(!corrected, frame.EntityCandidates?.Any(candidate => candidate.Entity.DisplaySymbol == symbol) == true);
    }

    [Fact]
    public async Task FundHolders_WithAnExactSymbol_KeepsTheModelFirst()
    {
        var proposal = new QueryInterpretationProposal(
            [FundHoldersCapability.Code], [], null, 0.9m, ["fund holders"],
            Entities: [new SemanticEntityProposal("شگل", "company", null, 0.9m)], Operations: ["holders"]);
        var conversation = new Conversation(proposal);

        var turn = await conversation.AskAsync("کدام صندوق ها شگل دارند؟");

        var frame = AssertCapability(turn, FundHoldersCapability.Code);
        Assert.Equal(1, turn.ModelCalls);
        Assert.Equal("شگل", frame.Value(QuerySlotType.CompanyOrSymbol));
        Assert.Null(frame.EntityCorrection);
    }

    [Fact]
    public async Task FundHolders_WithAnExactSymbol_AndNoProposal_UsesTheFixedRulesFallback()
    {
        var turn = await new Conversation().AskAsync("کدام صندوق‌ها فملی دارند");

        var frame = AssertCapability(turn, FundHoldersCapability.Code);
        Assert.Equal(1, turn.ModelCalls);
        Assert.Equal("فملی", frame.Value(QuerySlotType.CompanyOrSymbol));
    }

    [Fact]
    public async Task FundHolders_FreeWordingWithoutACloseSymbol_StillGoesToTheModel()
    {
        const string message = "کدام صندوق‌ها سهام بانکی دارند؟";
        var resolver = Resolver();

        Assert.Null(await new FundHoldersMatcher(Availability(), resolver, new Aliases()).MatchMistypedShareAsync(Request(message), default));
        var turn = await new Conversation().AskAsync(message);

        Assert.Equal(1, turn.ModelCalls);
    }

    [Fact]
    public async Task FundHolders_PickingASuggestion_KeepsTheFundHoldersQuestion()
    {
        var conversation = new Conversation();
        var asked = await conversation.AskAsync("کدام صندوق‌ها فولد دارند؟");
        var askedFrame = AssertCapability(asked, FundHoldersCapability.Code);
        Assert.Equal(QuerySlotValidationState.Ambiguous, CompanySlot(askedFrame).ValidationState);

        // The workflow records the "did you mean" as the pending question of the turn.
        await conversation.RecordClarificationAsync(asked.Result.Request, DialogueOutcomeReasonCodes.EntityAmbiguous);
        Assert.Equal(FundHoldersCapability.Code, (await conversation.ActiveAsync())?.ActiveCapability);

        var reply = await conversation.AskAsync("فولاد");

        var frame = AssertCapability(reply, FundHoldersCapability.Code);
        Assert.Equal("فولاد", frame.Value(QuerySlotType.CompanyOrSymbol));
    }

    // ---- Major shareholders (Feature 182) ---------------------------------------------------------------------

    [Theory]
    [InlineData("سهامداران عمده فولد", "فولد", "فولاد")]
    [InlineData("سهامداران عمده شکل", "شکل", "شگل")]
    public async Task MajorShareholders_WithAMistypedSymbol_IsCorrectedOrAsked_WithoutTheModel(string message, string typed, string symbol)
    {
        var turn = await new Conversation(WrongProposal(typed)).AskAsync(message);

        var frame = AssertCapability(turn, MajorShareholdersCapability.Code);
        AssertCorrectedOrOffered(frame, typed, symbol);
        Assert.Equal(0, turn.ModelCalls);
    }

    [Fact]
    public async Task MajorShareholders_WithAnExactSymbol_StillWorks()
    {
        var turn = await new Conversation().AskAsync("سهامداران عمده فولاد");

        var frame = AssertCapability(turn, MajorShareholdersCapability.Code);
        Assert.Equal("فولاد", frame.Value(QuerySlotType.CompanyOrSymbol));
        Assert.Equal(0, turn.ModelCalls);
    }

    [Fact]
    public async Task MajorShareholders_FreeWordingWithoutACloseSymbol_IsNotTaken()
    {
        Assert.Null(await new MajorShareholdersMatcher(Availability(), Resolver(), new Aliases())
            .MatchAsync(Request("سهامداران عمده بانکی"), default));
    }

    [Fact]
    public async Task MajorShareholders_PickingASuggestion_KeepsTheMajorShareholdersQuestion()
    {
        var conversation = new Conversation();
        var asked = await conversation.AskAsync("سهامداران عمده فولد");
        AssertCapability(asked, MajorShareholdersCapability.Code);

        await conversation.RecordClarificationAsync(asked.Result.Request, DialogueOutcomeReasonCodes.EntityAmbiguous);

        Assert.Equal(MajorShareholdersCapability.Code, (await conversation.ActiveAsync())?.ActiveCapability);
    }

    // ---- Fund portfolio (Feature 179): a mistyped fund name ------------------------------------------------------

    [Fact]
    public async Task FundPortfolio_WithAMistypedFundName_IsCorrectedOrAsked_WithoutTheModel()
    {
        var turn = await new Conversation(WrongProposal("اهرن")).AskAsync("پرتفوی صندوق اهرن");

        var frame = AssertCapability(turn, FundPortfolioCapability.Code);
        Assert.Equal(0, turn.ModelCalls);
        if (frame.EntityCorrection is { } correction)
        {
            Assert.Equal("اهرن", correction.Typed);
            Assert.Equal("اهرم", correction.Symbol);
        }
        else
        {
            Assert.Equal("اهرن", frame.TypedEntityMention);
            Assert.Contains(frame.EntityCandidates!, candidate => candidate.Entity.DisplaySymbol == "اهرم");
        }
    }

    // ---- The executors never answer "not a listed share" for a word with close symbols -------------------------

    [Fact]
    public async Task FundHoldersExecutor_WithATypoInTheSlot_AsksInsteadOfAnswering()
    {
        var useCase = new FundHoldersUseCase();
        var executor = new FundHoldersCapabilityExecutor(useCase, Resolver());

        var result = await executor.ExecuteAsync(Frame(FundHoldersCapability.Code, "شکل"), Context(), default);

        Assert.Equal((CapabilityExecutionStatus.DisambiguationRequired, DialogueOutcomeReasonCodes.EntityAmbiguous), (result.Status, result.ReasonCode));
        Assert.Equal(0, useCase.Calls);
        // The question is free (Feature 178 requirement 16), like the gate's own "did you mean".
        Assert.Equal("ClarificationRequired", SemanticBillingCompletionStatus.For(result));
    }

    [Fact]
    public async Task MajorShareholdersExecutor_WithATypoInTheSlot_AsksInsteadOfAnswering()
    {
        var useCase = new MajorShareholdersUseCase();
        var executor = new MajorShareholdersCapabilityExecutor(useCase, Resolver());

        var result = await executor.ExecuteAsync(Frame(MajorShareholdersCapability.Code, "فولد"), Context(), default);

        Assert.Equal((CapabilityExecutionStatus.DisambiguationRequired, DialogueOutcomeReasonCodes.EntityAmbiguous), (result.Status, result.ReasonCode));
        Assert.Equal(0, useCase.Calls);
        // The question is free (Feature 178 requirement 16), like the gate's own "did you mean".
        Assert.Equal("ClarificationRequired", SemanticBillingCompletionStatus.For(result));
    }

    // ---- Support ----------------------------------------------------------------------------------------------

    /// <summary>What production's model did with the typo: another answer for the typed word.</summary>
    private static QueryInterpretationProposal WrongProposal(string typed) =>
        new(["comprehensive_analysis"], [], null, 0.9m, ["analysis"],
            Entities: [new SemanticEntityProposal(typed, "company", null, 0.9m)]);

    private static ValidatedQueryFrame AssertCapability(Turn turn, string capability)
    {
        var frame = turn.Result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(capability, frame!.CapabilityCode);
        return frame;
    }

    /// <summary>Either one clear slip corrected with the notice, or "did you mean" offering the symbol; never the typed word.</summary>
    private static void AssertCorrectedOrOffered(ValidatedQueryFrame frame, string typed, string symbol)
    {
        var slot = CompanySlot(frame);
        if (slot.ValidationState == QuerySlotValidationState.Valid)
        {
            Assert.Equal(symbol, slot.Value);
            Assert.Equal(typed, frame.EntityCorrection?.Typed);
            Assert.Equal(symbol, frame.EntityCorrection?.Symbol);
            return;
        }

        Assert.Equal(QuerySlotValidationState.Ambiguous, slot.ValidationState);
        Assert.Equal(typed, frame.TypedEntityMention);
        Assert.NotNull(frame.EntityCandidates);
        Assert.Contains(frame.EntityCandidates!, candidate => candidate.Entity.DisplaySymbol == symbol);
    }

    private static ResolvedQuerySlot CompanySlot(ValidatedQueryFrame frame) =>
        frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol);

    private static ValidatedQueryFrame Frame(string capability, string typed) =>
        new(capability, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, typed, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, capability)],
            new QueryInterpretation(typed, QueryNormalization.Normalize(typed), "fa",
                [new CapabilityCandidate(capability, Registry.Version, 0.9m, [])],
                [], [], null, null, null, [], [], 0.9m, [], Registry.Version, InterpretationConfidenceBand.High, []));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "099", "fa");

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "099");

    private static ChatCapabilityAvailability Availability() =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true, fundHoldersEnabled: true,
            majorShareholdersEnabled: true);

    private static CanonicalQueryEntityResolver Resolver() =>
        new(new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(Catalog.Value));

    private sealed record Turn(ConversationDialogueGateResult Result, int ModelCalls);

    /// <summary>One conversation: the gate with the fund holders and major shareholders rules, its task state and a fake model.</summary>
    private sealed class Conversation
    {
        private readonly ConversationTaskStateService _state =
            new(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions());
        private readonly CountingProposalProvider _model;
        private readonly ConversationDialogueGate _gate;
        private readonly Guid _conversationId = Guid.NewGuid();
        private readonly Guid _tenantId = Guid.NewGuid();
        private readonly Guid _actorId = Guid.NewGuid();

        public Conversation(QueryInterpretationProposal? proposal = null)
        {
            _model = new CountingProposalProvider(proposal);
            var interpreter = new DeterministicCapabilityInterpreter(Registry);
            var resolver = Resolver();
            var availability = Availability();
            _gate = new ConversationDialogueGate(
                _state,
                interpreter,
                resolver,
                new CapabilitySlotValidator(Registry),
                new EmptyDirectMetricRoutingRegistry(),
                new SemanticRoutingRolloutCoordinator(
                    new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                    new NullSemanticRoutingTelemetrySink()),
                new EmptyMessageRepository(),
                TimeProvider.System,
                hybridInterpreter: new HybridCapabilityInterpreter(interpreter, Registry, new QueryInterpretationValidator(Registry), _model),
                capabilityRegistry: Registry,
                symbolCatalog: new FixedCatalog(Catalog.Value),
                entityResolutionOptions: ResolutionOptions,
                fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases(), ResolutionOptions),
                fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
                majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()));
        }

        public async Task<Turn> AskAsync(string message)
        {
            var before = _model.Calls;
            var request = new AiQueryRequest(message, _tenantId, _actorId, Guid.NewGuid().ToString("N"), ConversationId: _conversationId);
            var result = await _gate.PrepareForV2Async(request, _conversationId, CancellationToken.None);
            return new Turn(result, _model.Calls - before);
        }

        public Task RecordClarificationAsync(AiQueryRequest request, string reasonCode) =>
            _gate.RecordOutcomeAsync(request, _conversationId, true, reasonCode, CancellationToken.None);

        public Task<ConversationTaskState?> ActiveAsync() =>
            _state.GetActiveAsync(new ConversationTaskStateScope(_conversationId, _tenantId, _actorId), CancellationToken.None);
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

    private sealed class FundHoldersUseCase : IGetFundHoldersCardUseCase
    {
        public int Calls { get; private set; }

        public Task<FundHoldersResult> ExecuteAsync(Guid? companyId, string symbol, FundHoldersRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("The executor must not read data for a mistyped symbol.");
        }
    }

    private sealed class MajorShareholdersUseCase : IGetMajorShareholdersCardUseCase
    {
        public int Calls { get; private set; }

        public Task<MajorShareholdersResult> ExecuteAsync(Guid? companyId, string symbol, MajorShareholdersRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("The executor must not read data for a mistyped symbol.");
        }
    }

    private sealed class Aliases : IFundAliasCatalog
    {
        private static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Funds);
    }

    private sealed class CountingProposalProvider(QueryInterpretationProposal? proposal) : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(proposal);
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
