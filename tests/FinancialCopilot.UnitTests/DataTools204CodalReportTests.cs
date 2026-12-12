using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 2, PR 2: statement, monthly, fund-list and disclosure tools over the chat use cases.</summary>
public sealed class DataTools204CodalReportTests
{
    private static SymbolSuggestions Suggestions() =>
        new(new SearchSymbolsTool(new DataTools204CodalTests.EmptyMarket()));

    [Fact]
    public async Task FinancialStatement_ValidatesInput_BeforeAnyRead()
    {
        var (tool, quarterly, _, _) = Statement();
        Assert.Equal("empty_symbol", (await tool.ExecuteAsync(new("  "), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_statement", (await tool.ExecuteAsync(new("فولاد", "equity"), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_quarters", (await tool.ExecuteAsync(new("فولاد", "income", 9), CancellationToken.None)).Error!.Code);
        Assert.Null(quarterly.Query);
    }

    [Fact]
    public async Task FinancialStatement_Income_PassesQuarters_AndMapsOutcomes()
    {
        var (tool, quarterly, _, _) = Statement();
        quarterly.Outcome = QuarterlyFinancialReportOutcome.PartialTable;
        var ok = await tool.ExecuteAsync(new("فولاد", null, 3), CancellationToken.None);
        Assert.Null(ok.Error);
        Assert.Equal(GetFinancialStatementTool.Income, ok.Data!.Statement);
        Assert.NotNull(ok.Data.Income);
        Assert.Equal(3, quarterly.Query!.QuarterCount);
        Assert.Equal("فولاد", quarterly.Query.CompanySymbol);
        Assert.Equal(CodalToolText.MillionRials, ok.MoneyUnit);
        Assert.Equal(CodalToolText.LicensedNoavaran, ok.DataSourceClass);

        quarterly.Outcome = QuarterlyFinancialReportOutcome.CompanyNotFound;
        Assert.Equal("not_found", (await tool.ExecuteAsync(new("ناموجود"), CancellationToken.None)).Error!.Code);
        Assert.Equal(GetFinancialStatementTool.DefaultQuarters, quarterly.Query!.QuarterCount);
        quarterly.Outcome = QuarterlyFinancialReportOutcome.CompanyFoundNoPersistedReports;
        Assert.Equal("no_data", (await tool.ExecuteAsync(new("فولاد"), CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task FinancialStatement_BalanceAndCashFlow_MapReportOutcomes()
    {
        var (tool, _, balance, cashFlow) = Statement();
        balance.Outcome = BalanceSheetOutcomes.CompanyAmbiguous;
        Assert.Equal("ambiguous", (await tool.ExecuteAsync(new("فولاد", "balance"), CancellationToken.None)).Error!.Code);
        balance.Outcome = BalanceSheetOutcomes.NoStandaloneBalanceSheet;
        var none = await tool.ExecuteAsync(new("فولاد", "BALANCE"), CancellationToken.None);
        Assert.Equal("no_data", none.Error!.Code);
        Assert.Contains(BalanceSheetOutcomes.NoStandaloneBalanceSheet, none.Error.Message, StringComparison.Ordinal);
        balance.Outcome = BalanceSheetOutcomes.Available;
        Assert.NotNull((await tool.ExecuteAsync(new("فولاد", "balance"), CancellationToken.None)).Data!.Balance);

        cashFlow.Outcome = "company_unresolved";
        Assert.Equal("not_found", (await tool.ExecuteAsync(new("ناموجود", "cashflow"), CancellationToken.None)).Error!.Code);
        cashFlow.Outcome = "available";
        var ok = await tool.ExecuteAsync(new("فولاد", "cashflow"), CancellationToken.None);
        Assert.NotNull(ok.Data!.CashFlow);
        Assert.Equal("فولاد", cashFlow.Request!.CompanyQuery);
    }

    [Fact]
    public async Task MonthlyActivity_PassesMonths_AndSplitsNotFoundFromNoData()
    {
        var useCase = new FakeMonthly();
        var tool = new GetMonthlyActivityTool(useCase, Suggestions());
        Assert.Equal("bad_months", (await tool.ExecuteAsync(new("فولاد", 25), CancellationToken.None)).Error!.Code);
        Assert.Null(useCase.Query);

        var missing = await tool.ExecuteAsync(new("ناموجود", 12), CancellationToken.None);
        Assert.Equal("not_found", missing.Error!.Code);
        Assert.Equal(12, useCase.Query!.LastAvailableMonths);

        useCase.Response = Monthly();
        var ok = await tool.ExecuteAsync(new("فولاد"), CancellationToken.None);
        Assert.Null(ok.Error);
        Assert.Equal(CodalToolText.BillionTomans, ok.MoneyUnit);
        Assert.Null(useCase.Query!.LastAvailableMonths);
    }

    [Fact]
    public async Task ListFunds_ValidatesCategory_AndPagesRows()
    {
        var useCase = new FakeFundList();
        var tool = new ListFundsTool(useCase);
        Assert.Equal("bad_category", (await tool.ExecuteAsync(new("stocks"), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_category", (await tool.ExecuteAsync(new("unknown"), CancellationToken.None)).Error!.Code);

        useCase.Result = new FundCategoryListResult(null, CatalogEmpty: true);
        Assert.Equal("no_data", (await tool.ExecuteAsync(new("gold"), CancellationToken.None)).Error!.Code);

        var rows = Enumerable.Range(1, 5).Select(i => new FundCategoryListRow($"ص{i}", $"صندوق {i}", 1000, 1, 1e12m - i, true)).ToList();
        useCase.Result = new FundCategoryListResult(
            new FundCategoryListCard(1, "gold", "طلا", "Commodity", rows.Count, rows, [], null, 30, "/funds-guide#gold"), false);
        var first = await tool.ExecuteAsync(new("GOLD", 2), CancellationToken.None);
        Assert.Equal(FundCategory.Gold, useCase.Category);
        Assert.Equal(["ص1", "ص2"], first.Data!.Card.Rows.Select(row => row.Symbol));
        Assert.Equal(2, first.Data.NextOffset);
        Assert.Equal(5, first.Data.Card.Total);
        var last = await tool.ExecuteAsync(new("gold", 2, 4), CancellationToken.None);
        Assert.Single(last.Data!.Card.Rows);
        Assert.Null(last.Data.NextOffset);
        Assert.Equal(CodalToolText.Rials, last.MoneyUnit);
    }

    [Fact]
    public async Task ListDisclosures_DefaultsToLast30TehranDays_AndRefusesBadInput()
    {
        var useCase = new FakeDisclosures();
        // 2026-12-11 22:00 UTC is already 2026-12-12 in Tehran.
        var tool = new ListDisclosuresTool(useCase, new FixedTime(new DateTimeOffset(2026, 12, 11, 22, 0, 0, TimeSpan.Zero)));

        var ok = await tool.ExecuteAsync(new(Symbol: "فولاد", Types: ["monthly", "Income"]), CancellationToken.None);
        Assert.Null(ok.Error);
        Assert.Equal(new DateOnly(2026, 12, 12), useCase.Query!.PublishedTo);
        Assert.Equal(new DateOnly(2026, 11, 13), useCase.Query.PublishedFrom);
        Assert.Equal([CompanyDisclosureType.MonthlyProductionSales, CompanyDisclosureType.IncomeStatement], useCase.Query.Types);
        Assert.Equal(ListDisclosuresTool.Channel, useCase.Query.Channel);
        Assert.Equal(CodalToolText.NoMoney, ok.MoneyUnit);

        await tool.ExecuteAsync(new(From: "1405/09/01", To: "1405/09/21"), CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 11, 22), useCase.Query.PublishedFrom);
        Assert.Null(useCase.Query.Types);

        Assert.Equal("bad_type", (await tool.ExecuteAsync(new(Types: ["letters"]), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_date", (await tool.ExecuteAsync(new(From: "yesterday"), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_range", (await tool.ExecuteAsync(new(From: "2026-12-10", To: "2026-12-01"), CancellationToken.None)).Error!.Code);
        Assert.Equal("range_too_long", (await tool.ExecuteAsync(new(From: "2026-01-01", To: "2026-12-01"), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_page_size", (await tool.ExecuteAsync(new(PageSize: 51), CancellationToken.None)).Error!.Code);

        useCase.Throw = true;
        Assert.Equal("bad_request", (await tool.ExecuteAsync(new(), CancellationToken.None)).Error!.Code);
    }

    private static (GetFinancialStatementTool, FakeQuarterly, FakeBalance, FakeCashFlow) Statement()
    {
        var quarterly = new FakeQuarterly();
        var balance = new FakeBalance();
        var cashFlow = new FakeCashFlow();
        return (new GetFinancialStatementTool(quarterly, balance, cashFlow, Suggestions()), quarterly, balance, cashFlow);
    }

    private static MonthlyActivityTrendResponse Monthly() =>
        new("فولاد", "فولاد مبارکه", 1405, 8, "میلیارد تومان", 10, 8, 9, 25, 11, 70, 60, [], [], [], "Noavaran", DateTimeOffset.UnixEpoch);

    private sealed class FakeQuarterly : IQuarterlyFinancialReportsQueryUseCase
    {
        public QuarterlyFinancialReportOutcome Outcome { get; set; } = QuarterlyFinancialReportOutcome.SuccessfulTable;
        public QuarterlyFinancialReportTableQuery? Query { get; private set; }

        public Task<QuarterlyFinancialReportTableResult> ExecuteAsync(QuarterlyFinancialReportTableQuery query, CancellationToken cancellationToken = default)
        {
            Query = query;
            return Task.FromResult(new QuarterlyFinancialReportTableResult(query.CompanySymbol, null, "1", "NoavaranCurrentApi",
                "IncomeStatement", null, query.QuarterCount, [], [], [], null, "Available", null, DateTimeOffset.UnixEpoch,
                Outcome: Outcome));
        }
    }

    private sealed class FakeBalance : IBalanceSheetReportQueryUseCase
    {
        public string Outcome { get; set; } = BalanceSheetOutcomes.Available;

        public Task<BalanceSheetReportResult> ExecuteAsync(BalanceSheetReportRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BalanceSheetReportResult("154.3", Outcome, Outcome == BalanceSheetOutcomes.Available ? null : Outcome,
                null, null, null, null, null, false, null, "ترازنامه", new BalanceSheetCompany(request.CompanyQuery, null, "p", null),
                null, new Dictionary<string, BalanceSheetSnapshot>(), null, request.View, null, null!, DateTimeOffset.UnixEpoch));
    }

    private sealed class FakeCashFlow : ICashFlowReportQueryUseCase
    {
        public string Outcome { get; set; } = "available";
        public CashFlowReportRequest? Request { get; private set; }

        public Task<CashFlowReportResult> ExecuteAsync(CashFlowReportRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            return Task.FromResult(new CashFlowReportResult("161.2", DateTimeOffset.UnixEpoch, Outcome, null, null, [], false, null,
                new CashFlowReportCompany(request.CompanyQuery, null, "p", null), request, new Dictionary<Guid, CashFlowReportStatement>(),
                null, [], [], null, [], null, null!, [], [], null));
        }
    }

    private sealed class FakeMonthly : IMonthlyActivityTrendQueryUseCase
    {
        public MonthlyActivityTrendResponse? Response { get; set; }
        public MonthlyActivityTrendQuery? Query { get; private set; }

        public Task<MonthlyActivityTrendResponse?> ExecuteAsync(MonthlyActivityTrendQuery query, CancellationToken ct = default)
        {
            Query = query;
            return Task.FromResult(Response);
        }
    }

    private sealed class FakeFundList : IGetFundCategoryListCardUseCase
    {
        public FundCategoryListResult Result { get; set; } = new(null, false);
        public FundCategory? Category { get; private set; }

        public Task<FundCategoryListResult> ExecuteAsync(FundCategory category, CancellationToken cancellationToken)
        {
            Category = category;
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeDisclosures : IDisclosureListingUseCase
    {
        public bool Throw { get; set; }
        public DisclosureListingQuery? Query { get; private set; }

        public Task<DisclosureListingResult> ExecuteAsync(DisclosureListingQuery query, CancellationToken cancellationToken = default)
        {
            if (Throw) throw new DisclosureListingValidationException("Page must be at least 1.");
            Query = query;
            return Task.FromResult(new DisclosureListingResult([], new DisclosureListingAppliedFilters([], query.SymbolOrCompany, [],
                query.PublishedFrom, query.PublishedTo, null, null, query.ConsolidationScope), 1, query.PageSize, false, false, 0, 0,
                DateTimeOffset.UnixEpoch, DisclosureCoverageStatus.Complete, "PersistedNormalizedData"));
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
