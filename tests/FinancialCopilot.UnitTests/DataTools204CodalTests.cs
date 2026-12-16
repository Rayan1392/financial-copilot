using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 2: Codal tool adapters map the chat use cases' results and refuse with typed codes.</summary>
public sealed class DataTools204CodalTests
{
    [Fact]
    public void Catalog_ListsCodalToolsAsLicensed_AndProfilesAllowThem()
    {
        // 14 since Feature 205 FR-13 added get_ime_monthly_sales (public IME statistics, not licensed); 15 with Feature 208 get_ime_product_prices; 16 with Feature 214 get_ime_company_products.
        Assert.Equal(16, DataToolCatalog.All.Count);
        Assert.All(DataToolCatalog.CommodityExchange, tool => Assert.Equal(DataSourceClass.PublicMarket, tool.DataSource));
        Assert.All(DataToolCatalog.Phase2Codal, tool => Assert.Equal(DataSourceClass.LicensedNoavaran, tool.DataSource));
        Assert.Equal(DataToolCatalog.All.Count, DataToolCatalog.All.Select(tool => tool.Name).Distinct().Count());
        Assert.True(McpProfiles.Allows(McpProfiles.NoavaranDemo, DataSourceClass.LicensedNoavaran));
        Assert.True(McpProfiles.Allows(McpProfiles.InternalTest, DataSourceClass.LicensedNoavaran));
        Assert.False(McpProfiles.Allows("other", DataSourceClass.LicensedNoavaran));
        Assert.True(McpProfiles.Allows("other", DataSourceClass.PublicMarket));
    }

    [Fact]
    public async Task MajorShareholders_PassesWindow_AndMapsFailures()
    {
        var useCase = new FakeShareholders();
        var tool = new GetMajorShareholdersTool(useCase, Suggestions());

        var bad = await tool.ExecuteAsync(new MajorShareholdersToolRequest("فولاد", "d5"), CancellationToken.None);
        Assert.Equal("bad_window", bad.Error!.Code);
        Assert.Null(useCase.Request);

        useCase.Failure = MajorShareholdersFailure.NoSnapshot;
        var none = await tool.ExecuteAsync(new MajorShareholdersToolRequest("فولاد", "d30"), CancellationToken.None);
        Assert.Equal("no_data", none.Error!.Code);
        Assert.Equal(ShareholdingWindow.Days30, useCase.Request!.Window);
        Assert.Equal(MajorShareholdersView.Changes, useCase.Request.View);
        Assert.Equal(CodalToolText.Tomans, none.MoneyUnit);
        Assert.Equal(CodalToolText.LicensedNoavaran, none.DataSourceClass);

        useCase.Failure = MajorShareholdersFailure.NotAListedShare;
        var missing = await tool.ExecuteAsync(new MajorShareholdersToolRequest("فولاك"), CancellationToken.None);
        Assert.Equal("not_found", missing.Error!.Code);
        Assert.Equal("فولاک", useCase.Symbol);
    }

    [Theory]
    [InlineData("1405/08", 8, 1405)]
    [InlineData("۱۴۰۵/۰۸", 8, 1405)]
    [InlineData("آبان", 8, null)]
    [InlineData("آبان ۱۴۰۵", 8, 1405)]
    public void FundMonth_Parses(string text, int month, int? year)
    {
        var parsed = FundMonthText.Parse(text);
        Assert.Equal(new FundPortfolioMonthQuery(month, year), parsed);
    }

    [Theory]
    [InlineData("1405/13")]
    [InlineData("ماه")]
    [InlineData("آبان پارسال")]
    public void FundMonth_RejectsOtherText(string text) => Assert.Null(FundMonthText.Parse(text));

    [Fact]
    public async Task FundResolver_ExactSymbol_Partial_Ambiguous_None()
    {
        var a = Guid.NewGuid();
        var catalog = new FakeFunds(
        [
            new FundAliasEntry(a, "صندوق اطلس", "اطلس", ["اطلس", "صندوق اطلس مفید"]),
            new FundAliasEntry(Guid.NewGuid(), "صندوق آگاه", "آگاس", ["آگاس", "صندوق آگاه سهام"]),
            new FundAliasEntry(Guid.NewGuid(), "صندوق آگاه دو", "آگاه۲", ["آگاه۲", "صندوق آگاه دو"])
        ]);

        Assert.Equal(a, (await FundResolver.ResolveAsync(catalog, "اطلس", CancellationToken.None)).Fund!.FundId);
        Assert.Equal(a, (await FundResolver.ResolveAsync(catalog, "اطلس مفيد", CancellationToken.None)).Fund!.FundId);
        Assert.Equal("ambiguous", (await FundResolver.ResolveAsync(catalog, "آگاه", CancellationToken.None)).Error!.Code);
        Assert.Equal("not_found", (await FundResolver.ResolveAsync(catalog, "کاردان", CancellationToken.None)).Error!.Code);
        Assert.Equal("empty_fund", (await FundResolver.ResolveAsync(catalog, " ", CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task FundHolders_ValidatesMeasureMonthsAndOrder_AndPassesThem()
    {
        var useCase = new FakeFundHolders();
        var tool = new GetFundHoldersTool(useCase, Suggestions());

        Assert.Equal("bad_measure", (await tool.ExecuteAsync(new FundHoldersToolRequest("شپنا", "owners"), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_months", (await tool.ExecuteAsync(new FundHoldersToolRequest("شپنا", Months: 7), CancellationToken.None)).Error!.Code);
        Assert.Equal("bad_order", (await tool.ExecuteAsync(new FundHoldersToolRequest("شپنا", Order: "size"), CancellationToken.None)).Error!.Code);
        Assert.Null(useCase.Request);

        var response = await tool.ExecuteAsync(new FundHoldersToolRequest("شپنا", "buyers", 3, "value"), CancellationToken.None);
        Assert.Equal("no_fund_holds", response.Error!.Code);
        Assert.Equal(new FundHoldersRequest(FundHoldersMeasure.Buyers, 3, FundHoldersOrder.Value), useCase.Request);
        Assert.Equal(CodalToolText.Rials, response.MoneyUnit);
    }

    [Fact]
    public async Task HolderHoldings_MapsFailures()
    {
        var tool = new GetHolderHoldingsTool(new FakeHolderHoldings(ShareholderHoldingsFailure.QueryTooShort));
        Assert.Equal("query_too_short", (await tool.ExecuteAsync(new HolderHoldingsToolRequest("ص"), CancellationToken.None)).Error!.Code);
        tool = new GetHolderHoldingsTool(new FakeHolderHoldings(ShareholderHoldingsFailure.NoHolder));
        Assert.Equal("not_found", (await tool.ExecuteAsync(new HolderHoldingsToolRequest("ناشناس"), CancellationToken.None)).Error!.Code);
    }

    private static SymbolSuggestions Suggestions() => new(new SearchSymbolsTool(new EmptyMarket()));

    private sealed class FakeShareholders : IGetMajorShareholdersCardUseCase
    {
        public MajorShareholdersFailure Failure { get; set; } = MajorShareholdersFailure.NoSnapshot;
        public MajorShareholdersRequest? Request { get; private set; }
        public string? Symbol { get; private set; }

        public Task<MajorShareholdersResult> ExecuteAsync(Guid? companyId, string symbol, MajorShareholdersRequest request, CancellationToken cancellationToken)
        {
            Symbol = symbol;
            Request = request;
            return Task.FromResult(new MajorShareholdersResult(null, Failure));
        }
    }

    private sealed class FakeHolderHoldings(ShareholderHoldingsFailure failure) : IGetShareholderHoldingsCardUseCase
    {
        public Task<ShareholderHoldingsResult> ExecuteAsync(string holderText, CancellationToken cancellationToken) =>
            Task.FromResult(new ShareholderHoldingsResult(null, failure));
    }

    private sealed class FakeFundHolders : IGetFundHoldersCardUseCase
    {
        public FundHoldersRequest? Request { get; private set; }

        public Task<FundHoldersResult> ExecuteAsync(Guid? companyId, string symbol, FundHoldersRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new FundHoldersResult(null, FundHoldersFailure.NoFundHolds, request.Window));
        }
    }

    private sealed class FakeFunds(IReadOnlyList<FundAliasEntry> entries) : IFundAliasCatalog
    {
        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(entries);
    }

    internal sealed class EmptyMarket : IMarketDataReader
    {
        public Task<IReadOnlyList<DateOnly>> GetTradingDaysAsync(DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>([]);

        public Task<IReadOnlyList<DateOnly>> GetTradingDaysBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>([]);

        public Task<IReadOnlyList<MarketInstrument>> GetInstrumentsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MarketInstrument>>([]);

        public Task<IReadOnlyList<DailyBar>> GetBarsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyBar>>([]);

        public Task<IReadOnlyList<DailyBar>> GetLatestBarsAsync(Guid instrumentId, DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyBar>>([]);

        public Task<IReadOnlyList<AdjustmentFactorMark>> GetAdjustmentFactorsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<long>? insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdjustmentFactorMark>>([]);

        public Task<IReadOnlyList<PriceAdjustmentMark>> GetAdjustmentsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceAdjustmentMark>>([]);

        public Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(new Dictionary<Guid, DateOnly>());
    }
}
