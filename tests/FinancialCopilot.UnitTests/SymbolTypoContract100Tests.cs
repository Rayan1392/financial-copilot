using System.Text;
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
/// BUG-100 contract (change «typo-path-for-fixed-rule-capabilities», FR-7, AC-07; rule in
/// specs/FEATURE_DEVELOPMENT_WORKFLOW.md, Phase 2): every chat capability whose question names a symbol, a company or a
/// fund has a typo example here, run through the dialogue gate with the Feature 178 fixture catalog, or an exemption that
/// names its specs/backlog.md row. A typo example must end in the Feature 178 outcome: the correction notice with the
/// right symbol, or "did you mean" candidates that include it; never the typed word as a valid symbol and never another
/// capability. The model is a fake: for a capability the model chooses it proposes that capability with the typed word
/// (as a good model does); for a capability the gate's fixed rules choose it proposes a wrong answer and must not be asked.
/// </summary>
public sealed class SymbolTypoContract100Tests
{
    private const string WorkflowRule = "specs/FEATURE_DEVELOPMENT_WORKFLOW.md, Phase 2, «Chat capabilities with a symbol, company, or fund»";

    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);

    /// <summary>Who picks the capability: the model, or the gate's fixed rules before the model.</summary>
    public enum Router { Model, FixedRules }

    /// <summary>
    /// What the turn must end in. <see cref="Symbol"/>: the correction notice or "did you mean" with the symbol.
    /// <see cref="OwnReply"/>: the capability's own reply, which does not read the symbol (the unavailable-topic refusal).
    /// </summary>
    public enum Outcome { Symbol, OwnReply }

    /// <param name="Typed">The mistyped word as it appears in <paramref name="Message"/>.</param>
    /// <param name="Expected">The symbol (or fund name) the correction or a "did you mean" option must name.</param>
    public sealed record TypoExample(
        string Code, Router Router, string Message, string Typed, string Expected,
        FinancialDataChatProvider Provider = FinancialDataChatProvider.NoavaranAmin,
        Outcome Outcome = Outcome.Symbol);

    /// <summary>One example per capability. «فولاذ» is one confusable letter from «فولاد»; «فولد» misses a letter.</summary>
    private static readonly TypoExample[] Examples =
    [
        new("symbol_metric_lookup", Router.Model, "P/E فولاذ چقدر است؟", "فولاذ", "فولاد"),
        new("comprehensive_analysis", Router.Model, "فولاذ را بررسی کن", "فولاذ", "فولاد"),
        new("monthly_activity_trend", Router.Model, "چارت روند فروش فولاذ", "فولاذ", "فولاد"),
        new("monthly_product_comparison", Router.Model, "فروش محصولات فولاذ را بین دو ماه مقایسه کن", "فولاذ", "فولاد"),
        new("product_revenue_mix", Router.Model, "ترکیب فروش محصولات فولاذ", "فولاذ", "فولاد"),
        new("product_sales_value", Router.Model, "فولاذ محصولات گرمش چقدر فروخته؟", "فولاذ", "فولاد"),
        new("product_sales_trend", Router.Model, "روند فروش محصولات گرم فولاذ", "فولاذ", "فولاد"),
        new("financial_statement_table", Router.Model, "جدول صورت سود و زیان فولاذ", "فولاذ", "فولاد"),
        new("financial_statement_period_analysis", Router.Model, "تحلیل صورت مالی فولاذ", "فولاذ", "فولاد"),
        // Not «… را پیدا کن»: «پیدا» is read as a company name (specs/backlog.md row 12).
        new("registered_financial_source", Router.Model, "قلم ثبت‌شده صورت مالی فولاذ", "فولاذ", "فولاد"),
        new("disclosure_listing", Router.Model, "آخرین اطلاعیه‌های فولاذ", "فولاذ", "فولاد"),
        new("symbol_vs_industry_relative_valuation", Router.Model, "نماد شکل را با صنعت خودش مقایسه کن", "شکل", "شگل"),
        new(SymbolSnapshotCapability.Code, Router.FixedRules, "ثبهسار", "ثبهسار", "ثبهساز"),
        new(ValuationGaugeCapability.Code, Router.FixedRules, "گیج‌های ارزش‌گذاری فولاذ", "فولاذ", "فولاد", FinancialDataChatProvider.CyclicalWaves),
        new(OptionComparisonCapability.Code, Router.FixedRules, "اختیار خرید فولاذ", "فولاذ", "فولاد"),
        new(ProductionSalesTrendCapability.Code, Router.FixedRules, "روند تولید و فروش فولاذ", "فولاذ", "فولاد"),
        new(FundPortfolioCapability.Code, Router.FixedRules, "پرتفوی صندوق اهرن", "اهرن", "اهرم"),
        new(FundHoldersCapability.Code, Router.FixedRules, "کدام صندوق ها شکل دارند؟", "شکل", "شگل"),
        new(MajorShareholdersCapability.Code, Router.FixedRules, "سهامداران عمده فولد", "فولد", "فولاد"),
        new(UnavailableTopicCapability.Code, Router.FixedRules, "تکنیکال فولاذ", "فولاذ", "فولاد", Outcome: Outcome.OwnReply)
    ];

    /// <summary>Capabilities without the behaviour yet; each names the specs/backlog.md row that tracks it.</summary>
    private const string OptionRulesRow =
        "Feature 178: the early matchers of the dialogue gate (valuation gauges, options, production and sales, symbol snapshot, technical analysis)";
    private const string IndustryRelativeValuationRow =
        "BUG-100 contract exemption: the industry relative valuation answers (Feature 125)";

    private static readonly IReadOnlyDictionary<string, string> Exemptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The option analytics rules need a listed contract or an underlying with listed options before the word reaches
        // the entity resolver, so a mistyped one falls through to the model.
        [OptionAnalyticsCapability.ContractAnalysisCode] = OptionRulesRow,
        [OptionAnalyticsCapability.VolatilityCode] = OptionRulesRow,
        [OptionAnalyticsCapability.ScenarioCode] = OptionRulesRow,
        [OptionAnalyticsCapability.ScreenCode] = OptionRulesRow,
        [OptionAnalyticsCapability.UnderlyingsCode] = OptionRulesRow,
        [OptionAnalyticsCapability.HedgeCode] = OptionRulesRow,
        // Feature 196 S2: reached only through the options pack, whose detector and corpus own the symbol reading.
        [OptionAnalyticsCapability.SelectionCode] = OptionRulesRow,
        // Feature 205 Slice C: the IME preview matcher takes only an exact share; a mistyped one keeps the sales route.
        [ImeSalesPreviewCapability.Code] = OptionRulesRow,
        // Feature 208 Slice B: the product price matcher takes only an exact share.
        [ImeProductPriceCapability.Code] = OptionRulesRow,
        // Feature 199 phase 1 D4: the overview is reached only through the dialogue gate's technical topic and an exact share.
        [TechnicalOverviewCapability.Code] = OptionRulesRow,
        // The industry adapter's ambiguity reaches the frame without candidates (a pair), and «ارزش» of «ارزش گذاری» is
        // read as a company (the summary).
        ["symbol_pair_within_industry"] = IndustryRelativeValuationRow,
        ["industry_relative_valuation_summary"] = IndustryRelativeValuationRow
    };

    public static TheoryData<string> ExampleCodes()
    {
        var data = new TheoryData<string>();
        foreach (var example in Examples) data.Add(example.Code);
        return data;
    }

    [Fact]
    public void EveryCapabilityWithASymbolCompanyOrFund_HasATypoExampleOrAnExemption()
    {
        var covered = Examples.Select(example => example.Code).ToHashSet(StringComparer.Ordinal);
        var missing = Registry.GetAll()
            // BUG-170: a disabled (retired) capability is never routed to, so it needs no typo example.
            .Where(definition => definition.Enabled && NamesASymbolCompanyOrFund(definition) &&
                                 !covered.Contains(definition.Code) && !Exemptions.ContainsKey(definition.Code))
            .Select(definition => $"add a typo example for {definition.Code} — see {WorkflowRule}")
            .ToArray();

        Assert.True(missing.Length == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void Exemptions_NameARowOfTheBacklog_AndAreNotAlsoExamples()
    {
        var backlog = File.ReadAllText(Path.Combine(RepositoryRoot(), "specs", "backlog.md"), Encoding.UTF8);

        Assert.All(Exemptions, exemption =>
        {
            Assert.True(backlog.Contains(exemption.Value, StringComparison.Ordinal),
                $"The exemption of {exemption.Key} must quote a row of specs/backlog.md: «{exemption.Value}».");
            Assert.DoesNotContain(Examples, example => example.Code == exemption.Key);
            Assert.NotNull(Registry.Find(exemption.Key));
        });
        Assert.Equal(Examples.Length, Examples.Select(example => example.Code).Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [MemberData(nameof(ExampleCodes))]
    public async Task TheTypoExample_IsCorrectedOrOffered_ThroughTheGate(string code)
    {
        var example = Examples.Single(item => item.Code == code);
        var gate = new Gate(example);

        var (result, modelCalls) = await gate.AskAsync(example.Message);

        var frame = result.Request.SemanticFrame;
        Assert.True(frame is not null, $"{code}: «{example.Message}» produced no frame (the generic unsupported reply).");
        Assert.True(frame!.CapabilityCode == code, $"{code}: «{example.Message}» was routed to {frame.CapabilityCode}.");
        if (example.Router == Router.FixedRules)
            Assert.True(modelCalls == 0, $"{code}: the model was asked {modelCalls} time(s); its wrong proposal could win.");

        if (example.Outcome == Outcome.OwnReply)
        {
            Assert.DoesNotContain(frame.Slots, slot => slot.ValidationState == QuerySlotValidationState.Valid && slot.Value == example.Typed);
            return;
        }

        // Never the typed word as a valid symbol: the executor would run with it.

        Assert.DoesNotContain(frame.Slots, slot =>
            slot.Type is QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols &&
            slot.ValidationState == QuerySlotValidationState.Valid &&
            string.Equals(slot.Value, example.Typed, StringComparison.Ordinal));
        var corrected = frame.EntityCorrection is { } correction &&
                        correction.Typed == example.Typed && correction.Symbol == example.Expected;
        var offered = frame.EntityCandidates is { Count: > 0 } candidates &&
                      candidates.Any(candidate => candidate.Entity.DisplaySymbol == example.Expected);
        Assert.True(corrected || offered,
            $"{code}: «{example.Message}» has neither the correction to {example.Expected} nor a \"did you mean\" with it. {Describe(frame)}");
    }

    // ---- Support ----------------------------------------------------------------------------------------------

    private static string Describe(ValidatedQueryFrame frame) =>
        "Slots: " + string.Join("; ", frame.Slots.Select(slot => $"{slot.Type}={slot.Value}/{slot.ValidationState}/{slot.Detail}")) +
        $". Candidates: {string.Join(",", frame.EntityCandidates?.Select(candidate => candidate.Entity.DisplaySymbol) ?? [])}" +
        $". Correction: {frame.EntityCorrection}. Mentions: {string.Join(",", frame.Interpretation.EntityMentions.Select(mention => mention.Text))}.";

    /// <summary>A symbol or company slot, required or optional; or the fund of the fund portfolio card (its metricSet).</summary>
    private static bool NamesASymbolCompanyOrFund(CapabilityDefinition definition) =>
        definition.Code == FundPortfolioCapability.Code ||
        definition.RequiredSlots.Concat(definition.OptionalSlots).Any(slot => slot.Name is "symbol" or "symbols");

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "specs", "backlog.md")))
                return directory.FullName;
        throw new InvalidOperationException("specs/backlog.md was not found above the test output folder.");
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

    /// <summary>The dialogue gate with every switch on, the fixture catalog, and a fake model.</summary>
    private sealed class Gate
    {
        private readonly ConversationDialogueGate _gate;
        private readonly CountingProposalProvider _model;

        public Gate(TypoExample example)
        {
            _model = new CountingProposalProvider(example.Router == Router.Model
                ? new QueryInterpretationProposal([example.Code], [], null, 0.9m, ["typo contract"],
                    Entities: [new SemanticEntityProposal(example.Typed, "company", null, 0.9m)])
                : new QueryInterpretationProposal(["comprehensive_analysis"], [], null, 0.9m, ["wrong answer"],
                    Entities: [new SemanticEntityProposal(example.Typed, "company", null, 0.9m)]));
            var db = new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            var resolver = new CanonicalQueryEntityResolver(db, Microsoft.Extensions.Options.Options.Create(ResolutionOptions), null,
                new FixedCatalog(Catalog.Value));
            var availability = new ChatCapabilityAvailability(example.Provider, ChatCapabilitySourceMap.Empty,
                cyclicalWavesV2RelativeValuationEnabled: true, valuationGaugeCardsEnabled: true, optionAnswersEnabled: true,
                optionContractAnalysisEnabled: true, optionVolatilityEnabled: true, optionScenarioEnabled: true,
                optionScreenEnabled: true, productionSalesTrendEnabled: true, fundPortfolioEnabled: true,
                fundHoldersEnabled: true, majorShareholdersEnabled: true);
            var interpreter = new DeterministicCapabilityInterpreter(Registry);
            _gate = new ConversationDialogueGate(
                new ConversationTaskStateService(new InMemoryTaskStateRepository(), TimeProvider.System, new ConversationTaskStateOptions()),
                interpreter,
                resolver,
                new CapabilitySlotValidator(Registry),
                new EmptyDirectMetricRoutingRegistry(),
                new SemanticRoutingRolloutCoordinator(
                    new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary),
                    new NullSemanticRoutingTelemetrySink()),
                new EmptyMessageRepository(),
                TimeProvider.System,
                industryRelativeValuationResolver: new IndustryRelativeValuationSemanticAdapter(resolver, resolver, db),
                hybridInterpreter: new HybridCapabilityInterpreter(interpreter, Registry, new QueryInterpretationValidator(Registry), _model),
                eligibleSymbolResolver: new EveryTicker(Catalog.Value),
                symbolSnapshotOptions: new SymbolSnapshotOptions { Enabled = true },
                capabilityRegistry: Registry,
                capabilityAvailability: availability,
                productionSalesMatcher: new ProductionSalesTrendMatcher(availability, resolver),
                symbolCatalog: new FixedCatalog(Catalog.Value),
                entityResolutionOptions: ResolutionOptions,
                fundPortfolioMatcher: new FundPortfolioMatcher(availability, new Aliases(), ResolutionOptions),
                fundHoldersMatcher: new FundHoldersMatcher(availability, resolver, new Aliases()),
                majorShareholdersMatcher: new MajorShareholdersMatcher(availability, resolver, new Aliases()));
        }

        public async Task<(ConversationDialogueGateResult Result, int ModelCalls)> AskAsync(string message)
        {
            var conversationId = Guid.NewGuid();
            var request = new AiQueryRequest(message, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), ConversationId: conversationId);
            var result = await _gate.PrepareForV2Async(request, conversationId, CancellationToken.None);
            return (result, _model.Calls);
        }
    }

    /// <summary>Every ticker of the catalog has a card.</summary>
    private sealed class EveryTicker(SymbolCatalogSnapshot snapshot) : IEligibleSymbolResolver
    {
        private readonly HashSet<string> _tickers = snapshot.TradingSymbols.Select(symbol => symbol.Normalized).ToHashSet(StringComparer.Ordinal);

        public Task<EligibleSymbol?> ResolveAsync(string compactKey, CancellationToken cancellationToken) =>
            Task.FromResult(_tickers.Contains(compactKey) ? new EligibleSymbol(compactKey, compactKey, null, null) : null);
    }

    private sealed class Aliases : IFundAliasCatalog
    {
        private static readonly IReadOnlyList<FundAliasEntry> Funds =
            [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Funds);
    }

    private sealed class CountingProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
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
