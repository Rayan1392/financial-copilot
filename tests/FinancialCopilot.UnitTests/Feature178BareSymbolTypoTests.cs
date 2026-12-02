using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 178 change «bare-symbol-typo» (BUG-088, BUG-089): a mistyped symbol sent on its own gets the symbol card
/// of Feature 156, and a "did you mean" of the card is answered with the card. The catalog is the slice 1 fixture of
/// real symbols; the model is a fake that counts its calls.
/// </summary>
public sealed class Feature178BareSymbolTypoTests
{
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);
    private static readonly string[] EligibleSymbols = ["ثبهساز", "سبهان", "فولاد", "کچاد"];

    // ---- AC-01: one clear slip → the card, with the correction notice ----------------------------------

    [Fact]
    public async Task BareSymbolOneSlipAway_GetsTheCardOfTheCorrectedSymbol_WithoutAModelCall()
    {
        var turn = await new Conversation().AskAsync("ثبهسار");

        var frame = AssertCard(turn.Result);
        Assert.Equal("ثبهساز", frame.Value(QuerySlotType.CompanyOrSymbol));
        Assert.Equal(new EntityCorrection("ثبهسار", "ثبهساز", "بهساز کاشانه تهران"), frame.EntityCorrection);
        Assert.Equal(0, turn.ModelCalls);
    }

    [Fact]
    public async Task BareSymbolWithALeadingFillerWord_GetsTheCardToo()
    {
        var turn = await new Conversation().AskAsync("نماد ثبهسار");

        Assert.Equal("ثبهساز", AssertCard(turn.Result).Value(QuerySlotType.CompanyOrSymbol));
    }

    // ---- AC-02: an unclear typo → "did you mean" of the card; its button → the card ----------------------

    [Fact]
    public async Task UnclearBareTypo_AsksDidYouMeanWithEligibleSymbols_AndTheButtonOpensTheCard()
    {
        var conversation = new Conversation();

        var asked = await conversation.AskAsync("سبهساز");

        var frame = AssertCard(asked.Result);
        Assert.Equal(QuerySlotValidationState.Ambiguous, frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol).ValidationState);
        Assert.Null(frame.EntityCorrection);
        Assert.Equal("سبهساز", frame.TypedEntityMention);
        Assert.NotNull(frame.EntityCandidates);
        Assert.Contains(frame.EntityCandidates!, candidate => candidate.Entity.DisplaySymbol == "ثبهساز");
        Assert.All(frame.EntityCandidates!, candidate => Assert.Contains(candidate.Entity.DisplaySymbol, EligibleSymbols));
        Assert.Equal(0, asked.ModelCalls);

        // The workflow records the "did you mean" as the pending question of the turn.
        await conversation.RecordClarificationAsync(asked.Result.Request, DialogueOutcomeReasonCodes.EntityAmbiguous);
        Assert.Equal(SymbolSnapshotCapability.Code, (await conversation.ActiveAsync())?.ActiveCapability);

        var button = await conversation.AskAsync("ثبهساز");

        var card = AssertCard(button.Result);
        Assert.Equal("ثبهساز", card.Value(QuerySlotType.CompanyOrSymbol));
        Assert.Null(card.EntityCorrection);
    }

    // ---- AC-03: another pending question keeps answering its own question -------------------------------

    [Theory]
    [InlineData("ثبهساز")]
    [InlineData("ثبهسار")]
    public async Task SymbolAnsweringAnotherPendingQuestion_KeepsThatQuestion(string reply)
    {
        var conversation = new Conversation();
        await conversation.RecordPendingAsync("monthly_activity_trend");

        var turn = await conversation.AskAsync(reply);

        Assert.Equal("monthly_activity_trend", turn.Result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- AC-04: without auto-correction the card is never opened silently -------------------------------

    [Fact]
    public async Task AutoCorrectionOff_AsksDidYouMeanInsteadOfOpeningTheCard()
    {
        var turn = await new Conversation(autoCorrect: false).AskAsync("ثبهسار");

        var frame = AssertCard(turn.Result);
        Assert.Null(frame.EntityCorrection);
        Assert.Equal(QuerySlotValidationState.Ambiguous, frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol).ValidationState);
        Assert.Contains(frame.EntityCandidates!, candidate => candidate.Entity.DisplaySymbol == "ثبهساز");
    }

    // ---- AC-05: exact symbols unchanged; words that are not a symbol slip keep today's route ------------

    [Fact]
    public async Task ExactBareSymbol_GetsTheCardWithoutCorrection()
    {
        var turn = await new Conversation().AskAsync("ثبهساز");

        var frame = AssertCard(turn.Result);
        Assert.Equal("ثبهساز", frame.Value(QuerySlotType.CompanyOrSymbol));
        Assert.Null(frame.EntityCorrection);
        Assert.Null(frame.EntityCandidates);
    }

    [Theory]
    [InlineData("ثبهسار چه خبر")]   // a question, not a bare symbol: the model's and the rewrite's to understand
    [InlineData("فروش")]            // a request word
    public async Task MessageThatIsNotABareSymbolSlip_DoesNotGetTheCard(string message)
    {
        var turn = await new Conversation().AskAsync(message);

        Assert.NotEqual(SymbolSnapshotCapability.Code, turn.Result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SlipOfASymbolWithoutACard_KeepsTodaysRoute()
    {
        var turn = await new Conversation(eligible: ["فولاد"]).AskAsync("ثبهسار");

        Assert.NotEqual(SymbolSnapshotCapability.Code, turn.Result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task CardSwitchedOff_KeepsTodaysRoute()
    {
        var turn = await new Conversation(cardEnabled: false).AskAsync("ثبهسار");

        Assert.NotEqual(SymbolSnapshotCapability.Code, turn.Result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- Support ------------------------------------------------------------------------------------------

    private static ValidatedQueryFrame AssertCard(ConversationDialogueGateResult result)
    {
        var frame = result.Request.SemanticFrame;
        Assert.NotNull(frame);
        Assert.Equal(SymbolSnapshotCapability.Code, frame!.CapabilityCode);
        return frame;
    }

    private sealed record Turn(ConversationDialogueGateResult Result, int ModelCalls);

    /// <summary>One conversation: the gate, its task state and the fakes it talks to.</summary>
    private sealed class Conversation
    {
        private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
        private readonly ConversationTaskStateService _state =
            new(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions());
        private readonly CountingProposalProvider _model = new();
        private readonly ConversationDialogueGate _gate;
        private readonly Guid _conversationId = Guid.NewGuid();
        private readonly Guid _tenantId = Guid.NewGuid();
        private readonly Guid _actorId = Guid.NewGuid();

        public Conversation(bool autoCorrect = true, string[]? eligible = null, bool cardEnabled = true)
        {
            var options = new CanonicalEntityResolutionOptions { AutoCorrectEnabled = autoCorrect };
            var interpreter = new DeterministicCapabilityInterpreter(Registry);
            _gate = new ConversationDialogueGate(
                _state,
                interpreter,
                new CanonicalQueryEntityResolver(
                    new FinancialIngestionDbContext(
                        new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
                    Microsoft.Extensions.Options.Options.Create(options),
                    null,
                    new FixedCatalog(Catalog.Value)),
                new CapabilitySlotValidator(Registry),
                new EmptyDirectMetricRoutingRegistry(),
                new SemanticRoutingRolloutCoordinator(
                    new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                    new NullSemanticRoutingTelemetrySink()),
                new EmptyMessageRepository(),
                TimeProvider.System,
                hybridInterpreter: new HybridCapabilityInterpreter(interpreter, Registry, new QueryInterpretationValidator(Registry), _model),
                eligibleSymbolResolver: new FakeEligible(eligible ?? EligibleSymbols),
                symbolSnapshotOptions: new SymbolSnapshotOptions { Enabled = cardEnabled },
                capabilityRegistry: Registry,
                symbolCatalog: new FixedCatalog(Catalog.Value),
                entityResolutionOptions: options);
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

        public Task RecordPendingAsync(string capability) =>
            _state.RecordPendingAsync(
                Scope,
                capability,
                [],
                new PendingDialogueAction(PendingDialogueActionKind.Clarification, QuerySlotType.CompanyOrSymbol, [],
                    DialogueOutcomeReasonCodes.RequiredInputMissing, Guid.NewGuid(), 0),
                "correlation",
                CancellationToken.None);

        public Task<ConversationTaskState?> ActiveAsync() => _state.GetActiveAsync(Scope, CancellationToken.None);

        private ConversationTaskStateScope Scope => new(_conversationId, _tenantId, _actorId);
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

    private sealed class FakeEligible(IReadOnlyCollection<string> symbols) : IEligibleSymbolResolver
    {
        public Task<EligibleSymbol?> ResolveAsync(string compactKey, CancellationToken cancellationToken) =>
            Task.FromResult(symbols.Contains(compactKey) ? new EligibleSymbol(compactKey, compactKey, null, null) : null);
    }

    private sealed class CountingProposalProvider : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<QueryInterpretationProposal?>(null);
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
