using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-145 PR 2: a company-only question about a fund gets one honest reply that points at the fund's portfolio (FR-2),
/// and a share without P/E, P/S and equilibrium price says why it cannot be compared with its peers (FR-8).
/// </summary>
public sealed class Bug145FundAwareAnswersTests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly CompanyOnlyQuestionPolicy Policy = new(new FakeFunds(
        new FundAliasEntry(Guid.NewGuid(), "اطلس", "اطلس", ["اطلس"]),
        new FundAliasEntry(Guid.NewGuid(), "صندوق بی‌نماد", null, ["صندوق بی‌نماد"])));

    [Theory] // FR-2: every company-only route
    [InlineData(CapabilityExecutionRoutes.MonthlyActivityTrend)]
    [InlineData(CapabilityExecutionRoutes.ProductionSalesTrend)]
    [InlineData(CapabilityExecutionRoutes.FinancialStatementTable)]
    [InlineData(CapabilityExecutionRoutes.ValuationGauges)]
    [InlineData(CapabilityExecutionRoutes.PsGaugeVisualization)]
    public async Task CompanyOnlyQuestion_AboutAFund_PointsAtTheFundPortfolio(string route)
    {
        var result = await Policy.CheckAsync(Frame("monthly_activity_trend", "اطلس"), route, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(CapabilityExecutionStatus.NoData, result!.Status);
        Assert.Equal(DialogueOutcomeReasonCodes.SubjectIsFund, result.ReasonCode);
        var text = Assert.IsType<string>(result.Payload);
        Assert.Contains("صندوق سرمایه‌گذاری است", text);
        Assert.Contains("«پرتفوی اطلس»", text);
    }

    [Fact] // FR-2 / FR-8: the industry comparison of a fund names P/E, P/S and equilibrium price
    public async Task IndustryComparison_AboutAFund_SaysItIsForCompanies()
    {
        var result = await Policy.CheckAsync(
            Frame("symbol_vs_industry_relative_valuation", "اطلس"), CapabilityExecutionRoutes.IndustryRelativeValuation, CancellationToken.None);

        Assert.Contains("مقایسه با هم‌گروه‌ها", Assert.IsType<string>(result!.Payload));
    }

    [Fact]
    public async Task CompanyOnlyQuestion_AboutAShare_IsNotTouched() =>
        Assert.Null(await Policy.CheckAsync(Frame("monthly_activity_trend", "فولاد"), CapabilityExecutionRoutes.MonthlyActivityTrend, CancellationToken.None));

    [Theory] // option, portfolio and shareholder questions keep their own routes for a fund
    [InlineData(CapabilityExecutionRoutes.FundPortfolio)]
    [InlineData(CapabilityExecutionRoutes.OptionHedge)]
    [InlineData(CapabilityExecutionRoutes.MajorShareholders)]
    [InlineData(CapabilityExecutionRoutes.ComprehensiveAnalysis)]
    public async Task OtherRoutes_AboutAFund_AreNotTouched(string route) =>
        Assert.Null(await Policy.CheckAsync(Frame("fund_portfolio", "اطلس"), route, CancellationToken.None));

    [Fact] // the company-only list is checked before any data read
    public async Task Dispatcher_AnswersTheFundReplyWithoutRunningTheExecutor()
    {
        var executor = new ThrowingExecutor("monthly_activity_trend");
        var dispatcher = new SemanticCapabilityDispatcher(Registry, [executor], companyOnlyQuestions: Policy);

        var result = await dispatcher.DispatchAsync(Frame("monthly_activity_trend", "اطلس"), Context(), CancellationToken.None);

        Assert.Equal(DialogueOutcomeReasonCodes.SubjectIsFund, result.ReasonCode);
    }

    [Fact] // FR-8: a share with no comparable row
    public async Task IndustryComparison_ShareWithoutGauges_SaysWhy()
    {
        var executor = new IndustryRelativeValuationCapabilityExecutor(new EmptyIndustryRepository(), "symbol_vs_industry_relative_valuation");

        var result = await executor.ExecuteAsync(Frame("symbol_vs_industry_relative_valuation", "منجیل"), Context(), CancellationToken.None);

        Assert.Equal(CapabilityExecutionStatus.NoData, result.Status);
        Assert.Equal(DialogueOutcomeReasonCodes.IndustryComparisonNotApplicable, result.ReasonCode);
        Assert.Contains("P/E، P/S و قیمت تعادلی کامل نیست", Assert.IsType<string>(result.Payload));
    }

    // ---- FR-6: answer scope ----------------------------------------------------------------------------------

    [Fact]
    public async Task AnswerScope_ListsListedFunds_AndComparableSharesThatAreNotFunds()
    {
        var useCase = new GetSymbolAnswerScopeUseCase(
            new FakeFunds(
                new FundAliasEntry(Guid.NewGuid(), "اطلس", "اطلس", ["اطلس"]),
                new FundAliasEntry(Guid.NewGuid(), "صندوق بی‌نماد", null, ["صندوق بی‌نماد"])),
            new FakeComparable("شگل", "اطلس", "فولاد", "شگل"));

        var scope = await useCase.ExecuteAsync(CancellationToken.None);

        Assert.Equal([new SymbolAnswerScopeFund("اطلس", true)], scope.Funds);
        Assert.Equal(["شگل", "فولاد"], scope.IndustryComparable);
    }

    // ---- Support ------------------------------------------------------------------------------------------

    private sealed class FakeComparable(params string[] symbols) : IIndustryComparableSymbolsReader
    {
        public Task<IReadOnlyList<string>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>(symbols);
    }


    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "c-1", "fa");

    private static ValidatedQueryFrame Frame(string capability, string symbol)
    {
        var id = Guid.NewGuid();
        var entity = new CanonicalQueryEntity(id, symbol, symbol, "company", "test");
        var slot = new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, id.ToString(), QueryValueProvenance.UserExplicit, 1m,
            QuerySlotValidationState.Valid, capability, CanonicalEntity: entity);
        var interpretation = new DeterministicCapabilityInterpreter(Registry).Interpret($"روند فروش ماهانه {symbol}");
        return new ValidatedQueryFrame(capability, Registry.Version, [slot], interpretation);
    }

    private sealed class FakeFunds(params FundAliasEntry[] entries) : IFundAliasCatalog
    {
        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundAliasEntry>>(entries);
    }

    private sealed class EmptyIndustryRepository : IIndustryRelativeValuationReadRepository
    {
        public Task<IndustryRelativeValuationReadModel?> ReadAsync(IndustryRelativeValuationReadRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult<IndustryRelativeValuationReadModel?>(null);
    }

    private sealed class ThrowingExecutor(string code) : IConversationalCapabilityExecutor
    {
        public string CapabilityCode => code;

        public Task<CapabilityExecutionResult> ExecuteAsync(ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("must not run for a fund");
    }
}
