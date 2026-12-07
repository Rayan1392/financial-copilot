using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 188 part A: the underlyings that have listed options (AC-A01, A02, A05; OQ-400 free).</summary>
public sealed class OptionUnderlyings188Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CanonicalEntityResolutionOptions ResolutionOptions = new();
    private static readonly Lazy<SymbolCatalogSnapshot> SymbolCatalog = new(LoadFixtureCatalog);
    private static readonly DateOnly Session = new(2026, 12, 7);
    private static readonly DateTimeOffset CurrentBook = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly string[] BannedWords = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

    private static OptionUnderlyingFacts Facts(string symbol, int calls, int puts, long putOi, int withAsk,
        string isin = "IRO1XXXX0001", DateOnly? session = null) =>
        new(symbol, isin, session ?? Session, calls, puts, new DateOnly(2026, 12, 24), new DateOnly(2027, 3, 17), putOi, withAsk);

    private static OptionUnderlyingFactsList Market(DateTimeOffset? book = null) => new(
    [
        Facts("اخابر", 20, 18, 5_000, 6),
        Facts("شستا", 12, 0, 0, 0),
        Facts("اهرم", 8, 6, 9_000, 4, isin: "IRT1AHRM0001"),
        Facts("فملی", 10, 4, 5_000, 2)
    ], book ?? CurrentBook);

    // ── AC-A01: one row per underlying, counts as stored, ordered by put open interest ─────────────────────

    [Fact]
    public void TheList_HasOneRowPerUnderlying_OrderedByPutOpenInterestThenSymbol()
    {
        var analysis = OptionUnderlyingsUseCase.Build(Market(), new OptionUnderlyingsQuery());

        Assert.Equal(["اهرم", "اخابر", "فملی", "شستا"], analysis.Rows.Select(row => row.Symbol));
        Assert.Equal(4, analysis.TotalUnderlyings);
        var akhaber = analysis.Rows.Single(row => row.Symbol == "اخابر");
        Assert.Equal((20, 18, 5_000L, 6), (akhaber.ActiveCalls, akhaber.ActivePuts, akhaber.PutOpenInterest, akhaber.PutsWithAsk));
        Assert.Equal(OptionUnderlyingClass.FundUnit, analysis.Rows[0].UnderlyingClass);
        Assert.Equal(OptionUnderlyingClass.Share, akhaber.UnderlyingClass);
    }

    [Fact]
    public void ThePutList_LeavesOutUnderlyingsWithoutPuts_AndKeepsTheMarketTotal()
    {
        var analysis = OptionUnderlyingsUseCase.Build(Market(), new OptionUnderlyingsQuery(OptionUnderlyingsSide.Puts));

        Assert.DoesNotContain(analysis.Rows, row => row.Symbol == "شستا");
        Assert.Equal(3, analysis.Rows.Count);
        Assert.Equal(4, analysis.TotalUnderlyings);
    }

    [Fact]
    public void AStaleBook_NeverCountsPutsWithAnAsk()
    {
        var stale = OptionUnderlyingsUseCase.Build(Market(CurrentBook.AddDays(-2)), new OptionUnderlyingsQuery());

        Assert.All(stale.Rows, row => Assert.Null(row.PutsWithAsk));
        Assert.Contains(OptionUnderlyingsWording.BookNotCurrent,
            OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Underlyings, Underlyings: stale)));
    }

    [Fact]
    public async Task OneSymbol_IsFoundAfterLetterFolding_AndKeepsItsRowWhateverTheSide()
    {
        var useCase = new OptionUnderlyingsUseCase(new FakeFacts(Market()));

        var outcome = await useCase.ExecuteAsync(new OptionUnderlyingsQuery(OptionUnderlyingsSide.Puts, "شستا"), default);

        var row = Assert.Single(outcome.Analysis!.Rows);
        Assert.Equal("شستا", outcome.Analysis.RequestedSymbol);
        Assert.Equal(0, row.ActivePuts);
        var text = OptionAnalyticsTextComposer.Compose(
            new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Underlyings, Underlyings: outcome.Analysis));
        Assert.StartsWith("شستا اکنون اختیار فروش سررسیدنشده‌ای ندارد؛ 12 اختیار خرید دارد.", text);
    }

    [Fact]
    public async Task ArabicLetterForms_MatchTheTypedSymbol()
    {
        var useCase = new OptionUnderlyingsUseCase(new FakeFacts(new([Facts("كاوه", 3, 2, 10, 1)], CurrentBook)));

        var outcome = await useCase.ExecuteAsync(new OptionUnderlyingsQuery(Symbol: "کاوه"), default);

        Assert.Equal("كاوه", Assert.Single(outcome.Analysis!.Rows).Symbol);
    }

    // ── AC-A02: a symbol without contracts gets the no-options sentence and is not charged ─────────────────

    [Fact]
    public async Task ASymbolWithoutOptions_GetsTheNoOptionsSentence_AndIsFree()
    {
        var executor = new OptionUnderlyingsCapabilityExecutor(
            new OptionUnderlyingsUseCase(new FakeFacts(Market())), Resolver());

        var result = await executor.ExecuteAsync(Frame("شگل", "kind=underlyings;side=put"), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        var unavailable = Assert.IsType<OptionAnalyticsUnavailable>(result.Payload);
        Assert.Equal("شگل اختیار معامله ندارد؛ هیچ قرارداد اختیار سررسیدنشده‌ای برای این نماد ثبت نشده است.",
            OptionAnalyticsTextComposer.Unavailable(unavailable));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(result));
    }

    [Fact]
    public async Task TheList_IsAnsweredFree_AsAnInformationalReply()
    {
        var executor = new OptionUnderlyingsCapabilityExecutor(
            new OptionUnderlyingsUseCase(new FakeFacts(Market())), Resolver());

        var result = await executor.ExecuteAsync(Frame(null, "kind=underlyings;side=put"), Context(), default);

        var payload = Assert.IsType<OptionAnalytics>(result.Payload);
        Assert.Equal(OptionAnalyticsKind.Underlyings, payload.Kind);
        Assert.Equal(OptionUnderlyingsSide.Puts, payload.Underlyings!.Side);
        Assert.True(payload.HasFigures());
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(result));
        Assert.Null(OptionAnalyticsBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    [Fact]
    public async Task AnEmptyMarket_SaysNoContractIsListed()
    {
        var executor = new OptionUnderlyingsCapabilityExecutor(
            new OptionUnderlyingsUseCase(new FakeFacts(new([], null))), Resolver());

        var result = await executor.ExecuteAsync(Frame(null, "kind=underlyings"), Context(), default);

        Assert.Equal(OptionUnderlyingsWording.NoneListed,
            OptionAnalyticsTextComposer.Unavailable(Assert.IsType<OptionAnalyticsUnavailable>(result.Payload)));
    }

    // ── Wording rules ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheText_ListsEveryRowWithItsFacts_AndNoRankingWord()
    {
        var analysis = OptionUnderlyingsUseCase.Build(Market(), new OptionUnderlyingsQuery(OptionUnderlyingsSide.Puts));
        var text = OptionAnalyticsTextComposer.Compose(
            new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Underlyings, Underlyings: analysis));

        Assert.StartsWith("نمادهای دارای اختیار فروش: 3 نماد (از 4 نماد دارای اختیار معامله)", text);
        Assert.Contains("1. اهرم (واحد صندوق)", text);
        Assert.Contains("موقعیت باز اختیار فروش 9,000", text);
        Assert.Contains("اختیار فروش با سفارش فروش در دفتر جاری 4", text);
        Assert.DoesNotContain(OptionAnalyticsWording.Disclaimer, text);
        Assert.All(OptionUnderlyingsWording.All.Append(text),
            line => Assert.DoesNotContain(BannedWords, word => line.Contains(word, StringComparison.Ordinal)));
    }

    [Fact]
    public void TheGuideLine_OpensTheComparisonSection()
    {
        Assert.Equal(OptionGuideLine.ComparisonAnchor, OptionGuideLine.AnchorFor(OptionAnalyticsKind.Underlyings));
    }

    // ── Intent rules ────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("نمادهای دارای اختیار فروش", OptionUnderlyingsSide.Puts)]
    [InlineData("کدام سهم‌ها اختیار معامله دارند؟", OptionUnderlyingsSide.Any)]
    [InlineData("فهرست نمادهای آپشن‌دار", OptionUnderlyingsSide.Any)]
    [InlineData("چه نمادهایی اختیار خرید دارند", OptionUnderlyingsSide.Calls)]
    [InlineData("لیست سهام دارای اختیار فروش را بده", OptionUnderlyingsSide.Puts)]
    public void TheListWordings_AskForTheWholeMarket(string message, OptionUnderlyingsSide side)
    {
        var match = OptionUnderlyingsIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Null(match.SymbolText);
        Assert.Equal(side, match.Side);
        Assert.Equal(OptionAnalyticsCapability.UnderlyingsCode, OptionUnderlyingsIntentRules.ToRequest(match).CapabilityCode);
    }

    [Theory]
    [InlineData("آیا شگل اختیار فروش دارد؟", "شگل", OptionUnderlyingsSide.Puts)]
    [InlineData("اخابر آپشن داره؟", "اخابر", OptionUnderlyingsSide.Any)]
    [InlineData("سهم فولاد اختیار معامله دارد", "فولاد", OptionUnderlyingsSide.Any)]
    public void OneSymbolWithAPossessionVerb_AsksAboutThatSymbol(string message, string symbol, OptionUnderlyingsSide side)
    {
        var match = OptionUnderlyingsIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(symbol, match.SymbolText);
        Assert.Equal(side, match.Side);
    }

    [Theory]
    [InlineData("اختیار فروش اخابر")]
    [InlineData("اختیار خرید شگل")]
    [InlineData("بهترین اختیار فروش برای اخابر چیست")]
    [InlineData("کدام اختیار فروش اخابر را بخرم")]
    [InlineData("اختیار خریدهای اخابر با اسپرد کمتر از ۵٪")]
    [InlineData("تحلیل ضمخا9021")]
    [InlineData("پوشش ریسک اخابر با اختیار فروش")]
    [InlineData("نمادهای دارای بیشترین رشد")]
    [InlineData("آیا ضمخا9021 اختیار دارد")]
    public void OtherWordings_KeepTheirRoutes(string message)
    {
        Assert.Null(OptionUnderlyingsIntentRules.TryMatch(message));
    }

    [Fact]
    public void TheSlot_CarriesTheSide()
    {
        var request = OptionUnderlyingsIntentRules.ToRequest(new OptionUnderlyingsMatch(OptionUnderlyingsSide.Puts, null));

        Assert.Equal("kind=underlyings;qty=1;side=put", request.SlotValue);
        Assert.Equal(OptionUnderlyingsSide.Puts, OptionAnalyticsRequest.ParseUnderlyingsSide(request.SlotValue));
        Assert.Equal(OptionUnderlyingsSide.Any, OptionAnalyticsRequest.ParseUnderlyingsSide("kind=underlyings;qty=1"));
    }

    // ── AC-A05: switch off → the question keeps today's route ─────────────────────────────────────────────

    [Fact]
    public void Availability_FollowsItsOwnSwitch()
    {
        Assert.True(Availability(underlyings: true).EvaluateForV2(
            CapabilityExecutionRoutes.OptionUnderlyings, OptionAnalyticsCapability.UnderlyingsCode).IsAvailable);
        Assert.False(Availability(underlyings: false).EvaluateForV2(
            CapabilityExecutionRoutes.OptionUnderlyings, OptionAnalyticsCapability.UnderlyingsCode).IsAvailable);
    }

    [Theory]
    [InlineData("آیا شگل اختیار فروش دارد؟")]
    [InlineData("نمادهای دارای اختیار فروش")]
    public async Task SwitchOn_RoutesToTheUnderlyingsList(string message)
    {
        var result = await RunGateAsync(message, underlyings: true);

        Assert.Equal(OptionAnalyticsCapability.UnderlyingsCode, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchOff_TheSymbolQuestionKeepsTheFeature168PutView()
    {
        var result = await RunGateAsync("آیا شگل اختیار فروش دارد؟", underlyings: false);

        Assert.Equal(OptionComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchOff_TheListQuestionIsNotTheUnderlyingsList()
    {
        var result = await RunGateAsync("نمادهای دارای اختیار فروش", underlyings: false);

        Assert.NotEqual(OptionAnalyticsCapability.UnderlyingsCode, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task SwitchOn_TheComparisonWordingKeepsItsRoute()
    {
        var result = await RunGateAsync("اختیار فروش شگل", underlyings: true);

        Assert.Equal(OptionComparisonCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public void Billing_SelectsTheDefaultOperation_WhichSettlesAtZero()
    {
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(OptionAnalyticsCapability.UnderlyingsCode, "نمادهای دارای اختیار فروش"));
    }

    // ── helpers ─────────────────────────────────────────────────────────────────────────────────────────────

    private static ValidatedQueryFrame Frame(string? symbol, string slot)
    {
        var slots = new List<ResolvedQuerySlot>
        {
            new(QuerySlotType.MetricSet, slot, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid,
                OptionAnalyticsCapability.UnderlyingsCode)
        };
        if (symbol is not null)
            slots.Add(new(QuerySlotType.CompanyOrSymbol, symbol, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid,
                OptionAnalyticsCapability.UnderlyingsCode));
        var request = new OptionAnalyticsRequest(OptionAnalyticsKind.Underlyings, symbol ?? string.Empty);
        return new ValidatedQueryFrame(
            OptionAnalyticsCapability.UnderlyingsCode, 1, slots,
            OptionAnalyticsIntentRules.BuildInterpretation("نمادهای دارای اختیار فروش", request, 1));
    }

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test", "fa");

    private static CanonicalQueryEntityResolver Resolver() => new(
        new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
        Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
        null,
        new FixedCatalog(SymbolCatalog.Value));

    private static ChatCapabilityAvailability Availability(bool underlyings) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, optionAnswersEnabled: true,
            optionUnderlyingsEnabled: underlyings);

    private static async Task<ConversationDialogueGateResult> RunGateAsync(string message, bool underlyings)
    {
        var resolver = new CanonicalQueryEntityResolver(
            new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(ResolutionOptions),
            null,
            new FixedCatalog(SymbolCatalog.Value));
        var availability = Availability(underlyings);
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
            capabilityRegistry: Registry,
            symbolCatalog: new FixedCatalog(SymbolCatalog.Value),
            entityResolutionOptions: ResolutionOptions,
            capabilityAvailability: availability,
            optionMarket: new FakeMarket(["اخابر", "شستا"]));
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

    private sealed class FakeFacts(OptionUnderlyingFactsList facts) : IOptionUnderlyingFactsReader
    {
        public Task<OptionUnderlyingFactsList> ListUnderlyingFactsAsync(CancellationToken cancellationToken) => Task.FromResult(facts);
    }

    private sealed class FakeMarket(IReadOnlyList<string> symbols) : IOptionMarketSnapshotReader
    {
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
