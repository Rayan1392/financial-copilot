using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 212: two or three bare tickers get one side-by-side card at three credits per column with data.</summary>
public sealed class SymbolComparison212Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static readonly Dictionary<string, EligibleSymbol> Eligible = new(StringComparer.Ordinal)
    {
        ["بجهرم"] = new("بجهرم", "نیروگاه جهرم", "فرابورس", "برق"),
        ["بپیوند"] = new("بپیوند", "گسترش انرژی پاسارگاد", "فرابورس", "برق"),
        ["بکهنوج"] = new("بکهنوج", "ماه تاب کهنوج", "فرابورس", "برق"),
        ["فولاد"] = new("فولاد", "فولاد مبارکه", "بورس", "فلزات"),
        ["فملی"] = new("فملی", "ملی مس", "بورس", "فلزات"),
        ["وبملت"] = new("وبملت", "بانک ملت", "بورس", "بانک"),
        ["نماد"] = new("نماد", "شرکت نماد", "بورس", "سایر")
    };

    // ---- Words of the message ----

    [Theory]
    [InlineData("نماد بجهرم و بپیوند", new[] { "بجهرم", "و", "بپیوند" })]
    [InlineData("نمادهای بجهرم، بپیوند", new[] { "بجهرم", "بپیوند" })]
    [InlineData("نماد‌های بجهرم بپیوند", new[] { "بجهرم", "بپیوند" })]
    [InlineData("سهم فولاد/فملی", new[] { "فولاد", "فملی" })]
    public void Words_DropsTheLeadingFillerAndPunctuation(string message, string[] expected) =>
        Assert.Equal(expected, SymbolComparisonIntentRules.Words(message));

    [Theory]
    [InlineData("بجهرم")]
    [InlineData("نماد بجهرم")]
    [InlineData("")]
    public void Words_NeedsAtLeastTwoWords(string message) =>
        Assert.Null(SymbolComparisonIntentRules.Words(message));

    [Fact]
    public void Words_RejectsLongMessages() =>
        Assert.Null(SymbolComparisonIntentRules.Words(string.Join(" و ", Enumerable.Repeat("بجهرم", 20))));

    // ---- Gate (no model call) ----

    [Theory]
    [InlineData("نماد بجهرم و بپیوند", "بجهرم|بپیوند")]
    [InlineData("بجهرم و بپیوند", "بجهرم|بپیوند")]
    [InlineData("بجهرم، بپیوند", "بجهرم|بپیوند")]
    [InlineData("بجهرم بپیوند", "بجهرم|بپیوند")]
    [InlineData("بجهرم با بپیوند", "بجهرم|بپیوند")]
    [InlineData("فولاد، فملی و بجهرم", "فولاد|فملی|بجهرم")]
    [InlineData("وب ملت و فولاد", "وبملت|فولاد")]
    [InlineData("بجهرم و بپیوند؟", "بجهرم|بپیوند")]
    // Change «comparison-wording»: the comparison wording around the list (owner, prod v2.1.0, 2026-12-16).
    [InlineData("مقایسه بجهرم و بپیوند", "بجهرم|بپیوند")]
    [InlineData("مقایسه بجهرم و بپیوند و بکهنوج", "بجهرم|بپیوند|بکهنوج")]
    [InlineData("مقایسه بجهرم و بپیوند؟", "بجهرم|بپیوند")]
    [InlineData("مقایسهٔ بجهرم با بپیوند", "بجهرم|بپیوند")]
    [InlineData("مقایسه‌ی بین بجهرم و بپیوند", "بجهرم|بپیوند")]
    [InlineData("مقایسه نمادهای بجهرم و بپیوند", "بجهرم|بپیوند")]
    [InlineData("بجهرم و بپیوند را مقایسه کن", "بجهرم|بپیوند")]
    [InlineData("بجهرم با بپیوند مقایسه کن", "بجهرم|بپیوند")]
    public async Task Gate_RoutesABareListToTheComparison(string message, string expected)
    {
        var (result, calls) = await PrepareAsync(message);

        Assert.Equal(SymbolComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(expected, result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(0, calls.Calls);
    }

    [Fact]
    public async Task Gate_PassesMoreThanThreeTickersForTheFreeReply()
    {
        var (result, _) = await PrepareAsync("بجهرم بپیوند بکهنوج فولاد فملی");

        Assert.Equal(SymbolComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(5, SymbolComparisonIntentRules.ParseSlot(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet)).Count);
    }

    [Theory]
    [InlineData("مقایسه بجهرم")]
    [InlineData("مقایسه بجهرم با صنعتش")]
    [InlineData("بجهرم مقایسه بپیوند")]
    [InlineData("مقایسه بجهرم و بپیوند را مقایسه کن")]
    [InlineData("بجهرم بهتره یا بپیوند")]
    [InlineData("بجهرم و سود")]
    [InlineData("بجهرم و")]
    [InlineData("و بجهرم بپیوند")]
    [InlineData("بجهرم و بجهرم")]
    [InlineData("بجهرم")]
    [InlineData("بجهرم بپیوند بکهنوج فولاد فملی وبملت نماد")]
    public async Task Gate_LeavesOtherMessagesOnTheirRoute(string message)
    {
        var (result, _) = await PrepareAsync(message);

        Assert.NotEqual(SymbolComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task Gate_LeavesAListThatAnswersAPendingQuestion()
    {
        var (result, _) = await PrepareAsync("بجهرم و بپیوند", pendingCapability: "monthly_activity_trend");

        Assert.NotEqual(SymbolComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task Gate_WithTheSwitchOff_LeavesTheListOnItsRoute()
    {
        var (result, _) = await PrepareAsync("بجهرم و بپیوند", comparisonEnabled: false);

        Assert.NotEqual(SymbolComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public void Registry_HidesTheCapabilityFromInterpreters()
    {
        Assert.DoesNotContain(Registry.GetEnabled(), definition => definition.Code == SymbolComparisonCapability.Code);
        Assert.NotNull(Registry.Find(SymbolComparisonCapability.Code));
    }

    [Fact]
    public void DetectedIntent_IsAppendedLast() =>
        Assert.Equal(DetectedIntent.SymbolComparison, Enum.GetValues<DetectedIntent>().Max());

    // ---- Executor and billing (3 credits per column with data) ----

    [Fact]
    public async Task Executor_TwoColumnsWithData_CostSixCredits()
    {
        var result = await ExecuteAsync("بجهرم|بپیوند", new FakeColumns());
        var card = Assert.IsType<SymbolComparisonCard>(result.Payload);

        Assert.Equal(["بجهرم", "بپیوند"], card.Symbols);
        Assert.Equal(CapabilityExecutionStatus.Executed, result.Status);
        Assert.Equal("SymbolComparisonAnswered.2", SemanticBillingCompletionStatus.For(result));
        Assert.Equal(6m, SymbolComparisonBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public async Task Executor_AColumnWithoutDataIsFree()
    {
        var result = await ExecuteAsync("بجهرم|بپیوند|بکهنوج", new FakeColumns(empty: "بکهنوج"));

        Assert.Equal(CapabilityExecutionStatus.Partial, result.Status);
        Assert.Equal(6m, SymbolComparisonBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public async Task Executor_NoColumnWithData_IsAFreeNoDataAnswer()
    {
        var result = await ExecuteAsync("بجهرم|بپیوند", new FakeColumns(empty: "*"));

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        Assert.Null(SymbolComparisonBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public async Task Executor_MoreThanThree_ReadsNothingAndIsFree()
    {
        var columns = new FakeColumns();
        var result = await ExecuteAsync("بجهرم|بپیوند|بکهنوج|فولاد", columns);
        var card = Assert.IsType<SymbolComparisonCard>(result.Payload);

        Assert.True(card.IsOverflow);
        Assert.Empty(card.Columns);
        Assert.Equal(0, columns.Reads);
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(result));
    }

    [Theory]
    [InlineData("بجهرم|بپیوند", 6)]
    [InlineData("بجهرم|بپیوند|بکهنوج", 9)]
    public void Billing_HoldsThreeCreditsPerListedSymbol(string slot, decimal expected) =>
        Assert.Equal(expected, SymbolComparisonBillingPolicy.RequiredCredits(Frame(slot)));

    [Fact]
    public void Billing_HoldsNothingExtraForTheFreeReplyOrOtherAnswers()
    {
        Assert.Null(SymbolComparisonBillingPolicy.RequiredCredits(Frame("بجهرم|بپیوند|بکهنوج|فولاد")));
        Assert.Null(SymbolComparisonBillingPolicy.RequiredCredits(Frame("بجهرم|بپیوند") with { CapabilityCode = SymbolSnapshotCapability.Code }));
        Assert.Null(SymbolComparisonBillingPolicy.FixedCredits("SymbolComparisonAnswered.4"));
    }

    // ---- Column reader (P/E isolated) ----

    [Fact]
    public async Task Column_ReadsTheStoredPe()
    {
        var reader = new SymbolComparisonColumnReader(new FakeSnapshots(), new SymbolSnapshotOptions(), new FakeGaugeCards());

        var column = await reader.ReadAsync("بجهرم", "c", CancellationToken.None);

        Assert.Equal(SymbolSnapshotSectionStatus.Available, column!.Pe.Status);
        Assert.Equal("5.9", column.Pe.Current);
        Assert.Equal("-18.0", column.Pe.DistanceToAveragePercent);
    }

    [Fact]
    public async Task Column_KeepsTheSnapshotWhenThePeReadFails()
    {
        var reader = new SymbolComparisonColumnReader(new FakeSnapshots(), new SymbolSnapshotOptions(), new FakeGaugeCards(fail: true));

        var column = await reader.ReadAsync("بجهرم", "c", CancellationToken.None);

        Assert.Equal(SymbolSnapshotSectionStatus.Unavailable, column!.Pe.Status);
        Assert.True(column.HasData());
    }

    [Fact]
    public async Task Column_IsNullForANoLongerEligibleSymbol() =>
        Assert.Null(await new SymbolComparisonColumnReader(new FakeSnapshots(), new SymbolSnapshotOptions())
            .ReadAsync("ناشناخته", "c", CancellationToken.None));

    // ---- Text (Telegram, Bale) and follow-ups ----

    [Fact]
    public async Task Text_HasOneBlockPerSymbolWithItsRows()
    {
        var card = (SymbolComparisonCard)(await ExecuteAsync("بجهرم|بپیوند", new FakeColumns())).Payload!;

        var text = SymbolComparisonTextComposer.Compose(card);

        Assert.StartsWith("مقایسهٔ آخرین داده‌های «بجهرم» و «بپیوند».", text, StringComparison.Ordinal);
        Assert.Contains("■ بجهرم — نیروگاه جهرم", text, StringComparison.Ordinal);
        Assert.Contains("■ بپیوند — گسترش انرژی پاسارگاد", text, StringComparison.Ordinal);
        Assert.Contains("تکنیکال روزانه: مثبت", text, StringComparison.Ordinal);
        Assert.Contains("P/E: ۵٫۹ (۱۸٪ زیر میانگین)", text, StringComparison.Ordinal);
        Assert.Contains("سود خالص فصل دوم ۱۴۰۵: ۱٬۴۳۰ میلیون ریال", text, StringComparison.Ordinal);
        Assert.Contains("EPS: ۱٬۶۰۰ ریال", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FollowUps_OpenEachCardThenEachTechnicalOverview()
    {
        var card = (SymbolComparisonCard)(await ExecuteAsync("بجهرم|بپیوند", new FakeColumns())).Payload!;

        var actions = new SymbolComparisonFollowUpProvider(Registry, new OpenAvailability()).Build(card);

        Assert.Equal(["بجهرم", "بپیوند", "تحلیل تکنیکال بجهرم", "تحلیل تکنیکال بپیوند"], actions.Select(action => action.Message));
    }

    [Fact]
    public async Task FollowUps_OfMoreThanThree_OfferTheFirstThreeAsABareList()
    {
        var card = (SymbolComparisonCard)(await ExecuteAsync("بجهرم|بپیوند|بکهنوج|فولاد", new FakeColumns())).Payload!;

        var actions = new SymbolComparisonFollowUpProvider(Registry, new OpenAvailability()).Build(card).ToArray();

        Assert.Equal("مقایسهٔ بجهرم، بپیوند و بکهنوج", actions[0].LocalizedLabel);
        Assert.Equal(["بجهرم، بپیوند و بکهنوج", "بجهرم", "بپیوند", "بکهنوج", "فولاد"], actions.Select(action => action.Message));
        var (routed, _) = await PrepareAsync(actions[0].Message);
        Assert.Equal("بجهرم|بپیوند|بکهنوج", routed.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
    }

    // ---- Helpers ----

    private static ValidatedQueryFrame Frame(string slot) => new(
        SymbolComparisonCapability.Code,
        Registry.Version,
        [new ResolvedQuerySlot(QuerySlotType.MetricSet, slot, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, SymbolComparisonCapability.Code)],
        SymbolComparisonIntentRules.BuildInterpretation(slot, Registry.Version));

    private static Task<CapabilityExecutionResult> ExecuteAsync(string slot, FakeColumns columns) =>
        new SymbolComparisonCapabilityExecutor(columns).ExecuteAsync(
            Frame(slot), new QueryExecutionContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "correlation", "fa"), CancellationToken.None);

    private static SymbolSnapshotResult Snapshot(string symbol, bool empty = false)
    {
        var company = Eligible[symbol];
        if (empty)
            return new SymbolSnapshotResult(symbol, company.CompanyName, company.MarketName, company.GroupName, "intro",
                new SymbolSnapshotPrice(SymbolSnapshotSectionStatus.NoData, "-"),
                new SymbolSnapshotMonthlySales(SymbolSnapshotSectionStatus.NoData, "-"),
                new SymbolSnapshotQuarterlyReport(SymbolSnapshotSectionStatus.NoData, "-"));
        var gauge = new TechnicalOverviewGauge(0.45, "Positive", true, 10, 10, 2, 3, 5);
        return new SymbolSnapshotResult(symbol, company.CompanyName, company.MarketName, company.GroupName, "intro",
            new SymbolSnapshotPrice(SymbolSnapshotSectionStatus.Available, null, 4820m, 1.24m, "1405/09/25"),
            new SymbolSnapshotMonthlySales(SymbolSnapshotSectionStatus.Available, null, "آبان 1405", "میلیارد تومان", 3412m, -4m, 62m),
            new SymbolSnapshotQuarterlyReport(SymbolSnapshotSectionStatus.Available, null, "فصل دوم 1405", false,
            [
                new SymbolSnapshotQuarterlyRow("فروش", "میلیون ریال", 150m, 10m, 15),
                new SymbolSnapshotQuarterlyRow("سود خالص", "میلیون ریال", 1430m, 41m, SymbolSnapshotUseCase.NetProfitItem),
                new SymbolSnapshotQuarterlyRow("سود هر سهم", "ریال", 1600m, null, SymbolSnapshotUseCase.EpsItem)
            ]),
            new SymbolSnapshotTechnical(SymbolSnapshotSectionStatus.Available, "1405/09/25", gauge, gauge, gauge));
    }

    private static async Task<(ConversationDialogueGateResult Result, CountingProposalProvider Calls)> PrepareAsync(
        string message, bool comparisonEnabled = true, string? pendingCapability = null)
    {
        var repository = new InMemoryTaskStates();
        var state = new ConversationTaskStateService(repository, TimeProvider.System, new ConversationTaskStateOptions());
        var conversationId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        if (pendingCapability is not null)
            await state.RecordPendingAsync(
                new ConversationTaskStateScope(conversationId, tenantId, actorId),
                pendingCapability,
                [],
                new PendingDialogueAction(PendingDialogueActionKind.Clarification, QuerySlotType.CompanyOrSymbol, [], "required_input_missing", Guid.NewGuid(), 0),
                "correlation",
                CancellationToken.None);

        var calls = new CountingProposalProvider();
        var interpreter = new DeterministicCapabilityInterpreter(Registry);
        var gate = new ConversationDialogueGate(
            state,
            interpreter,
            new FixedEntityResolver(),
            new CapabilitySlotValidator(Registry),
            new NoDirectMetrics(),
            new SemanticRoutingRolloutCoordinator(new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary), new NullSemanticRoutingTelemetrySink()),
            new NoMessages(),
            TimeProvider.System,
            hybridInterpreter: new HybridCapabilityInterpreter(interpreter, Registry, new QueryInterpretationValidator(Registry), calls),
            eligibleSymbolResolver: new FakeEligible(),
            symbolSnapshotOptions: new SymbolSnapshotOptions { Enabled = true, ComparisonEnabled = comparisonEnabled },
            capabilityRegistry: Registry);
        var request = new AiQueryRequest(message, tenantId, actorId, Guid.NewGuid().ToString("N"));
        return (await gate.PrepareAsync(request, conversationId, CancellationToken.None), calls);
    }

    private sealed class FakeColumns(string? empty = null) : ISymbolComparisonColumnReader
    {
        private int reads;
        public int Reads => reads;

        public Task<SymbolComparisonColumn?> ReadAsync(string symbol, string correlationId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref reads);
            var none = empty == "*" || empty == symbol;
            return Task.FromResult<SymbolComparisonColumn?>(new SymbolComparisonColumn(
                Snapshot(symbol, none),
                none
                    ? new SymbolComparisonPe(SymbolSnapshotSectionStatus.NoData)
                    : new SymbolComparisonPe(SymbolSnapshotSectionStatus.Available, "5.9", "-18.0", ValuationRatioPosition.MinToAverage)));
        }
    }

    private sealed class FakeSnapshots : ISymbolSnapshotUseCase
    {
        public Task<SymbolSnapshotResult?> ExecuteAsync(string symbol, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(Eligible.ContainsKey(symbol) ? Snapshot(symbol) : null);
    }

    private sealed class FakeGaugeCards(bool fail = false) : IValuationGaugeCardsUseCase
    {
        public Task<ValuationGaugeCardsResult> ExecuteAsync(ValuationGaugeCardsQuery query, CancellationToken cancellationToken)
        {
            if (fail) throw new InvalidOperationException("gauge store down");
            Assert.Equal([ValuationGaugeKind.Pe], query.Kinds);
            var card = new ValuationGaugeCard(ValuationGaugeKind.Pe, ValuationGaugeCardState.Available, "ok", "test", DateTimeOffset.UtcNow,
                Ratio: new ValuationRatioGaugeFacts("5.9", "0", "3", "7.2", "12", "15", [1, 2, 3, 4, 5, 6], null, null,
                    ValuationRatioPosition.MinToAverage, ValuationGaugeNeedleSide.Inside),
                Insights: new ValuationGaugeInsights(DistanceToAveragePercent: "-18.0"));
            return Task.FromResult(new ValuationGaugeCardsResult(1, query.Security.DisplaySymbol, null, null, query.Kinds, [card], DateTimeOffset.UtcNow, 48));
        }
    }

    private sealed class OpenAvailability : IChatCapabilityAvailability
    {
        public FinancialDataChatProvider Provider => FinancialDataChatProvider.NoavaranAmin;

        public FinancialDataChatProvider SourceFor(string executionRoute) => Provider;

        public ChatCapabilityAvailabilityOutcome Evaluate(string executionRoute) =>
            new(ChatCapabilityAvailabilityStatus.Available, null, null, null);
    }

    private sealed class FakeEligible : IEligibleSymbolResolver
    {
        public Task<EligibleSymbol?> ResolveAsync(string compactKey, CancellationToken cancellationToken) =>
            Task.FromResult(Eligible.GetValueOrDefault(compactKey));
    }

    private sealed class FixedEntityResolver : ICanonicalQueryEntityResolver
    {
        private static EntityResolutionResult Missing() => new EntityResolutionResult.Missing("CompanyOrSymbol");

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) => Task.FromResult(Missing());
        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) => Task.FromResult(Missing());
        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) => Task.FromResult(Missing());
        public Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EntityResolutionResult.Resolved>>([]);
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

    private sealed class InMemoryTaskStates : IConversationTaskStateRepository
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

    private sealed class NoMessages : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            Task.FromResult(Guid.NewGuid());

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>([]);
    }

    private sealed class NoDirectMetrics : IDirectMetricRoutingRegistry
    {
        public DirectMetricRoutingMatch? TryResolve(string userMessage, DateOnly asOf) => null;
        public IReadOnlyList<DirectMetricRoutingMatch> ResolveAll(string userMessage, DateOnly asOf) => [];
        public bool ContainsDirectMetricTerm(string userMessage, DateOnly asOf) => false;
        public SymbolLookupPeriodSelector? ResolvePeriodSelector(string userMessage, MetricCode metricCode) => null;
        public string ResolveDisplayLabel(MetricCode metricCode, SymbolLookupPeriodSelector? selector) => metricCode.Value;
        public string StripResolvedPhrase(string userMessage, DirectMetricRoutingMatch match) => userMessage;
    }
}
