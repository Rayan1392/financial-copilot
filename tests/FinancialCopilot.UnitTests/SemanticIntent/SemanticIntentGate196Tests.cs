using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using static FinancialCopilot.UnitTests.SemanticIntent.SemanticIntentTestKit;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>
/// Feature 196 task 4.3: the routing regression through the real dialogue gate. Off and Shadow keep today's routes for
/// every option question of the corpus; Primary replaces a route only with an executable primary step, and a step
/// slice 1 cannot run (contract selection) keeps today's route.
/// </summary>
public sealed class SemanticIntentGate196Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);

    private const string OwnersQuestion =
        "با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟";

    private const string HedgeQuestion =
        "۲۰۰ هزار سهم وبملت دارم، نگران ریزش بازارم؛ با بودجه ۳۰ میلیون تومان و حداکثر زیان ۱۰ درصد چطور با اختیار فروش از سرمایه‌ام محافظت کنم؟";

    public static TheoryData<string> CorpusQuestions()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature196", "option-intent-corpus.tsv");
        var data = new TheoryData<string>();
        foreach (var cells in File.ReadAllLines(path).Skip(1).Where(line => line.Length > 0).Select(line => line.Split('\t'))
                     .Where(cells => cells[2] == "-").Where((_, index) => index % 6 == 0))
            data.Add(cells[3]);
        return data;
    }

    [Theory]
    [MemberData(nameof(CorpusQuestions))]
    public async Task Off_KeepsTodaysRoute(string question)
    {
        var today = await RunGateAsync(question, coordinator: null);
        var off = await RunGateAsync(question, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Off }, new ScriptedExtractor(), out _, out _));

        Assert.Equal(today.Request.SemanticFrame?.CapabilityCode, off.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(today.Request.Message, off.Request.Message);
    }

    [Theory]
    [MemberData(nameof(CorpusQuestions))]
    public async Task Shadow_KeepsTodaysRoute_AndCallsNoModelInTheTurn(string question)
    {
        var extractor = new ScriptedExtractor();
        var today = await RunGateAsync(question, coordinator: null);
        var shadow = await RunGateAsync(question, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Shadow }, extractor, out _, out _));

        Assert.Equal(today.Request.SemanticFrame?.CapabilityCode, shadow.Request.SemanticFrame?.CapabilityCode);
        Assert.Empty(extractor.Requests);
    }

    [Fact]
    public async Task Shadow_QueuesTheOwnersQuestion()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Shadow }, new ScriptedExtractor(), out _, out var queue);

        await RunGateAsync(OwnersQuestion, coordinator);

        Assert.True(queue.Reader.TryRead(out var work));
        Assert.Equal(OwnersQuestion, work!.Turn.Message);
    }

    [Fact]
    public async Task Primary_ContractSelection_WithTheSelectionSwitchOff_KeepsTodaysRoute()
    {
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("option_side", value: "call", evidence: "اختیار"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital"),
                Field("expiry", text: "برج ۹")
            ])
        ]));
        var today = await RunGateAsync(OwnersQuestion, coordinator: null);
        var primary = await RunGateAsync(OwnersQuestion, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _));

        Assert.Single(extractor.Requests);
        Assert.Equal(today.Request.SemanticFrame?.CapabilityCode, primary.Request.SemanticFrame?.CapabilityCode);
        var record = Assert.Single(telemetry.Records);
        Assert.Equal("contract_selection", record.PrimaryIntent);
    }

    [Fact]
    public async Task Primary_ContractSelection_WithTheSelectionSwitchOn_RoutesToTheSelectionAnswer()
    {
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("option_side", value: "call", evidence: "اختیار"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital"),
                Field("expiry", text: "برج ۹")
            ])
        ]));

        var result = await RunGateAsync(OwnersQuestion, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out _, out _),
            selectionEnabled: true);

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(10_000_000_000m, spec.CapitalRial);
        Assert.Null(spec.AllocationRial);
        Assert.Equal([9], spec.ExpiryMonths);
    }

    [Fact]
    public async Task Primary_HedgeReading_RoutesToTheHedgeAnswer()
    {
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("hedge", parameters:
            [
                Field("underlying", text: "وبملت"),
                Field("shares_held", text: "۲۰۰ هزار سهم"),
                Field("money", text: "۳۰ میلیون تومان", role: "option_budget"),
                Field("money", text: "۱۰ درصد", role: "max_loss")
            ])
        ]));

        var result = await RunGateAsync(HedgeQuestion, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out _, out _));

        Assert.Single(extractor.Requests);
        Assert.Equal(OptionAnalyticsCapability.HedgeCode, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task Primary_ModelFailure_FallsBackWithoutBreakingTheTurn()
    {
        var extractor = new ScriptedExtractor(new IntentExtractionException("ProviderUnavailable", null));

        var result = await RunGateAsync(HedgeQuestion, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _));

        Assert.NotNull(result.Request);
        var record = Assert.Single(telemetry.Records);
        Assert.Equal(IntentExtractionPath.Deterministic, record.Path);
        Assert.NotNull(record.FallbackReason);
    }

    /// <summary>BUG-140: «وبملت» is listed under its Latin TSE symbol («BMLT»); the plan still routes to the selection.</summary>
    [Fact]
    public async Task Primary_ContractSelection_OnAnUnderlyingListedUnderItsLatinSymbol_RoutesToTheSelectionAnswer()
    {
        const string question = "۲۰۰ میلیون تومان برای اختیار خرید وبملت کنار گذاشتم؛ اگر تا سررسید بعدی ۱۵ درصد رشد کند کدام بهتر است؟";
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "وبملت"),
                Field("option_side", value: "call", evidence: "اختیار خرید"),
                Field("money", text: "۲۰۰ میلیون تومان", role: "option_budget"),
                Field("expected_move", text: "۱۵ درصد رشد")
            ]),
            Intent("scenario_analysis", role: "secondary", parameters: [Field("underlying", text: "وبملت"), Field("expected_move", text: "۱۵ درصد رشد")])
        ]));

        var result = await RunGateAsync(question, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out _, out _),
            selectionEnabled: true, market: new FakeMarket(["اهرم", "BMLT"], new Dictionary<string, string> { ["وبملت"] = "BMLT" }));

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(2_000_000_000m, spec.AllocationRial);
    }

    /// <summary>
    /// BUG-140: a turn the general interpretation hands to the options pack keeps the selection inputs (capital, month)
    /// in the frame, as the detector path does.
    /// </summary>
    [Fact]
    public async Task Handover_ContractSelection_KeepsTheSelectionInputsInTheFrame()
    {
        const string question = "با سرمایه یک میلیارد تومان کدام قرارداد اهرم برج ۹ را بخرم";
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital"),
                Field("expiry", text: "برج ۹")
            ])
        ]));

        var result = await RunGateAsync(question, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _),
            selectionEnabled: true, handover: true);

        Assert.Contains(telemetry.Records, record => record.Entry == IntentEntry.Handover);
        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(10_000_000_000m, spec.CapitalRial);
        Assert.Equal([9], spec.ExpiryMonths);
    }

    /// <summary>BUG-140 (OQ-464): the handover reuses the reading the detector entry already made in the same turn.</summary>
    [Fact]
    public async Task Handover_AfterTheDetectorRead_CallsTheModelOnce()
    {
        var extractor = new ScriptedExtractor(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("option_side", value: "call", evidence: "اختیار"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital"),
                Field("expiry", text: "برج ۹")
            ])
        ]));

        await RunGateAsync(OwnersQuestion, Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _),
            selectionEnabled: false, handover: true);

        Assert.Single(extractor.Requests);
        Assert.Equal(IntentEntry.Detector, Assert.Single(telemetry.Records).Entry);
    }

    /// <summary>
    /// BUG-140: a follow-up of a selection answer keeps the months and money of that answer, with the model and with the
    /// fixed-rule reading when the model fails.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FollowUp_OfASelection_KeepsItsMonthsAndMoney(bool modelReads)
    {
        var first = Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("option_side", value: "call", evidence: "اختیار"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital"),
                Field("expiry", text: "برج ۹")
            ])
        ]);
        object second = modelReads
            ? Envelope([Intent("scenario_analysis", parameters: [Field("expected_move", text: "۲۰۰ درصد رشد")])], followUp: true)
            : new IntentExtractionException("Timeout", null);
        var extractor = new ScriptedExtractor(first, second);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _);
        var conversation = Guid.NewGuid();
        var states = new InMemoryTaskStateRepository();
        await RunGateAsync(OwnersQuestion, coordinator, selectionEnabled: true, conversationId: conversation, states: states);

        var result = await RunGateAsync("اگر ۲۰۰ درصد رشد کند چطور؟", coordinator, selectionEnabled: true, conversationId: conversation, states: states);

        Assert.Equal(IntentEntry.FollowUp, telemetry.Records[^1].Entry);
        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal([9], spec.ExpiryMonths);
        Assert.Equal(10_000_000_000m, spec.CapitalRial);
        Assert.Equal(2m, spec.ExpectedMove);
    }

    private const string ProdBudgetQuestion = "۲۰۰ میلیون تومان دارم و فکر میکنم وبملت ۱۵٪ رشد کند، کدام اختیار خرید؟";

    [Theory] // BUG-142 (owner, prod v1.87.0): the model reading timed out and the fixed-rule reading found no symbol.
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProdQuestion_WithoutACueWord_IsASelection_OnTheModelAndOnTheFallback(bool modelReads)
    {
        object reading = modelReads
            ? Envelope([Intent("contract_selection", parameters:
              [
                  Field("underlying", text: "وبملت"),
                  Field("option_side", value: "call", evidence: "اختیار خرید"),
                  Field("money", text: "۲۰۰ میلیون تومان", role: "total_capital"),
                  Field("expected_move", text: "۱۵٪ رشد")
              ])])
            : new IntentExtractionException("Timeout", null);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, new ScriptedExtractor(reading), out _, out _);

        var result = await RunGateAsync(ProdBudgetQuestion, coordinator, selectionEnabled: true);

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal("وبملت", result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol));
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(2_000_000_000m, spec.CapitalRial);
        Assert.Equal(0.15m, spec.ExpectedMove);
    }

    [Fact] // BUG-142: a listed underlying wins over a cue word that is not one.
    public async Task Fallback_PrefersAListedUnderlying_OverAnUnlistedCueWord()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(new IntentExtractionException("Timeout", null)), out _, out _);

        var result = await RunGateAsync("با سهم بانکی مثل وبملت کدام اختیار خرید مناسب‌تر است؟", coordinator, selectionEnabled: true);

        Assert.Equal("وبملت", result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol));
    }

    [Fact] // BUG-142 (G5): a selection without its symbol asks for it, and the bare symbol completes it with the kept values.
    public async Task Selection_WithoutASymbol_AsksForIt_AndTheSymbolCompletesIt()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(new IntentExtractionException("Timeout", null)), out _, out _);
        var conversation = Guid.NewGuid();
        var states = new InMemoryTaskStateRepository();

        var first = await RunGateAsync("۲۰۰ میلیون تومان دارم، کدام اختیار خرید سررسید آذر؟", coordinator, selectionEnabled: true,
            conversationId: conversation, states: states);

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, first.Request.SemanticFrame?.CapabilityCode);
        Assert.True(string.IsNullOrEmpty(first.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol)));

        var second = await RunGateAsync("وبملت", coordinator, selectionEnabled: true, conversationId: conversation, states: states);

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, second.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal("وبملت", second.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol));
        var spec = OptionSelectionSpec.Parse(second.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(2_000_000_000m, spec.CapitalRial);
        Assert.Equal([9], spec.ExpiryMonths);
    }

    // ── BUG-151 ──────────────────────────────────────────────────────────────────────────────────────────────

    private const string OwnersVerbQuestion = "میخوام اختیار خرید بگیرم";
    private const string ReelPutQuestion = "با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟";

    [Fact] // BUG-151 (owner, prod v1.105.0): «بگیرم» was the symbol; the fast path never let the model read the question.
    public async Task VerbQuestion_IsReadByTheModel_AndAsksForTheShare()
    {
        var reading = Envelope([Intent("contract_selection", parameters:
            [Field("option_side", value: "call", evidence: "اختیار خرید")])]);
        var extractor = new ScriptedExtractor(reading);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _);

        var result = await RunGateAsync(OwnersVerbQuestion, coordinator, selectionEnabled: true);

        Assert.Single(extractor.Requests);
        Assert.DoesNotContain(telemetry.Records, record => record.Outcome == SemanticIntentOutcome.FastPath);
        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        Assert.True(string.IsNullOrEmpty(result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol)));
    }

    [Fact] // BUG-151: when the model reading fails, the fixed rules ask for the share; «بگیرم» is never looked up.
    public async Task VerbQuestion_OnTheFallback_HasNoSymbol()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(new IntentExtractionException("Timeout", null)), out _, out _);

        var result = await RunGateAsync(OwnersVerbQuestion, coordinator, selectionEnabled: true);

        Assert.Equal(OptionComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.True(string.IsNullOrEmpty(result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol)));
        Assert.DoesNotContain("بگیرم", result.Request.SemanticFrame!.Slots.Select(slot => slot.Value ?? string.Empty));
    }

    [Theory] // BUG-151 (owner card 2026-12-14): the reel question is a selection, also after a hedge answer.
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReelPutQuestion_AfterATimeout_IsASelection_EvenInsideAHedgeTask(bool afterHedge)
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(new IntentExtractionException("Timeout", null)), out _, out _);
        var conversation = Guid.NewGuid();
        var states = new InMemoryTaskStateRepository();
        if (afterHedge)
        {
            var hedge = await RunGateAsync("۲۰۰ هزار سهم وبملت دارم، پوشش ریسک", coordinator, selectionEnabled: true,
                conversationId: conversation, states: states);
            Assert.Equal(OptionAnalyticsCapability.HedgeCode, hedge.Request.SemanticFrame?.CapabilityCode);
        }

        var result = await RunGateAsync(ReelPutQuestion, coordinator, selectionEnabled: true, conversationId: conversation, states: states);

        Assert.Equal(OptionAnalyticsCapability.SelectionCode, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal("وبملت", result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol));
        var spec = OptionSelectionSpec.Parse(result.Request.SemanticFrame!.Value(QuerySlotType.MetricSet));
        Assert.Equal(FinancialCopilot.Domain.Financial.Options.Pricing.OptionRight.Put, spec.Right);
        // G3: the fixed-rule reading leaves «با ۳۵ میلیون تومان» without a firm role (the model reading may give one).
        Assert.Null(spec.AllocationRial);
    }

    [Theory] // BUG-151: a holding or a hedge word keeps the hedge.
    [InlineData("۱۰۰ هزار سهم وبملت دارم، کدام اختیار فروش را بگیرم؟")]
    [InlineData("پوشش ریسک وبملت با ۳۵ میلیون تومان")]
    public async Task PutQuestion_WithAHolding_StaysAHedge(string message)
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(new IntentExtractionException("Timeout", null)), out _, out _);

        var result = await RunGateAsync(message, coordinator, selectionEnabled: true);

        Assert.Equal(OptionAnalyticsCapability.HedgeCode, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ── helpers ─────────────────────────────────────────────────────────────────────────────────────────────

    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static ChatCapabilityAvailability Availability(bool selectionEnabled = false) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, optionAnswersEnabled: true,
            optionContractAnalysisEnabled: true, optionVolatilityEnabled: true, optionScenarioEnabled: true,
            optionScreenEnabled: true, optionUnderlyingsEnabled: true, optionHedgeEnabled: true, optionSelectionEnabled: selectionEnabled);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(
        string message, SemanticIntentCoordinator? coordinator, bool selectionEnabled = false, FakeMarket? market = null, bool handover = false, Guid? conversationId = null,
        InMemoryTaskStateRepository? states = null)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var gate = new ConversationDialogueGate(
            new ConversationTaskStateService(states ?? new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
            handover ? new HandoverInterpreter(new DeterministicCapabilityInterpreter(Registry)) : new DeterministicCapabilityInterpreter(Registry),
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
            capabilityAvailability: Availability(selectionEnabled),
            optionMarket: market ?? new FakeMarket(["اهرم", "وبملت", "شستا"]),
            semanticIntent: coordinator);
        var conversation = conversationId ?? Guid.NewGuid();
        var request = new AiQueryRequest(message, Tenant, Actor, Guid.NewGuid().ToString("N"), ConversationId: conversation);
        return await gate.PrepareForV2Async(request, conversation, CancellationToken.None);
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

    /// <summary>The general interpretation handing every turn to the options pack (OQ-461).</summary>
    private sealed class HandoverInterpreter(ICapabilityInterpreter inner) : ICapabilityInterpreter
    {
        private bool _handed;

        /// <summary>Hands over once, like the model; the fixed-rule reading after a failed handover is the inner one.</summary>
        public QueryInterpretation Interpret(string message)
        {
            var interpretation = inner.Interpret(message);
            if (_handed) return interpretation;
            _handed = true;
            return interpretation with
            {
                CapabilityCandidates = [new(OptionsDomainHandover.Code, interpretation.RegistryVersion, 0.9m, [])]
            };
        }
    }

    private sealed class FakeMarket(IReadOnlyList<string> symbols, IReadOnlyDictionary<string, string>? otherNames = null) : IOptionMarketSnapshotReader
    {
        public Task<bool> IsListedUnderlyingAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult(symbols.Contains(name) || otherNames?.GetValueOrDefault(name) is { } other && symbols.Contains(other));

        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult<OptionMarketSnapshot?>(null);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) => Task.FromResult(symbols);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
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
