using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace FinancialCopilot.McpServer;

/// <summary>Per-call facts a tool hands to the call filter (rows, error code), kept in <c>HttpContext.Items</c>.</summary>
public static class ToolCallFacts
{
    public const string RowsKey = "sapio.mcp.rows";
    public const string ErrorCodeKey = "sapio.mcp.error";

    public static void Rows(IHttpContextAccessor accessor, int rows)
    {
        if (accessor.HttpContext is { } context)
            context.Items[RowsKey] = rows;
    }

    /// <summary>Records the error code and throws: the SDK turns it into an <c>isError</c> tool result.</summary>
    public static Exception Fail(IHttpContextAccessor accessor, DataToolError error)
    {
        if (accessor.HttpContext is { } context)
            context.Items[ErrorCodeKey] = error.Code;
        var position = error.Position is { } at ? $" (position {at})" : string.Empty;
        return new McpException($"[{error.Code}] {error.Message}{position}");
    }
}

/// <summary>
/// MCP adapters of the Phase-1 Data Tools. Humble: parameters in, Application tool call, result or error out. Names and
/// descriptions come from <see cref="DataToolCatalog"/>.
/// </summary>
public static class SapioMcpTools
{
    /// <summary>
    /// One tool, bound to <paramref name="services"/> so that tool and accessor parameters are resolved from the
    /// request's services instead of being read from the call's arguments.
    /// </summary>
    public static McpServerTool Create(DataToolDescriptor descriptor, JsonSerializerOptions serializerOptions, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var method = typeof(SapioMcpTools).GetMethod(MethodName(descriptor.Name), BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"No MCP adapter for {descriptor.Name}.");
        return McpServerTool.Create(method, target: null, new McpServerToolCreateOptions
        {
            Name = descriptor.Name,
            Title = descriptor.Title,
            Description = descriptor.Description,
            ReadOnly = true,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false,
            SerializerOptions = serializerOptions,
            Services = services
        });
    }

    private static string MethodName(string toolName) => toolName switch
    {
        DataToolCatalog.ScreenMarket => nameof(ScreenMarketAsync),
        DataToolCatalog.GetDailyBars => nameof(GetDailyBarsAsync),
        DataToolCatalog.GetMarketDay => nameof(GetMarketDayAsync),
        DataToolCatalog.SearchSymbols => nameof(SearchSymbolsAsync),
        DataToolCatalog.DescribeFilterLanguage => nameof(DescribeFilterLanguage),
        DataToolCatalog.GetMajorShareholders => nameof(GetMajorShareholdersAsync),
        DataToolCatalog.GetHolderHoldings => nameof(GetHolderHoldingsAsync),
        DataToolCatalog.GetFundPortfolio => nameof(GetFundPortfolioAsync),
        DataToolCatalog.GetFundHolders => nameof(GetFundHoldersAsync),
        DataToolCatalog.GetFinancialStatement => nameof(GetFinancialStatementAsync),
        DataToolCatalog.GetMonthlyActivity => nameof(GetMonthlyActivityAsync),
        DataToolCatalog.ListFunds => nameof(ListFundsAsync),
        DataToolCatalog.ListDisclosures => nameof(ListDisclosuresAsync),
        DataToolCatalog.GetImeMonthlySales => nameof(GetImeMonthlySalesAsync),
        DataToolCatalog.GetImeProductPrices => nameof(GetImeProductPricesAsync),
        DataToolCatalog.GetImeCompanyProducts => nameof(GetImeCompanyProductsAsync),
        _ => throw new InvalidOperationException($"Unknown tool {toolName}.")
    };

    public static async Task<ScreenMarketResponse> ScreenMarketAsync(
        ScreenMarketTool tool,
        IHttpContextAccessor accessor,
        [Description("Market Filter Expression, e.g. volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9. Money in rials.")]
        string expression,
        [Description("Trading day to evaluate on: yyyy-MM-dd or Jalali yyyy/MM/dd. Omit for the latest day with stored end-of-day data.")]
        string? asOf = null,
        [Description("shares (default), etfs or all_traded.")]
        string? universe = null,
        [Description("Optional number expression to sort by, e.g. value or volume / avg(volume, 20). Default: value.")]
        string? sort = null,
        [Description("true (default) for descending order.")]
        bool sortDescending = true,
        [Description("Rows to return, 1–100 (default 50).")]
        int? limit = null,
        [Description("Rows to skip, for paging (use nextOffset of the previous answer).")]
        int? offset = null,
        [Description("raw (default): prices as published; instruments with a price adjustment between compared days are excluded. adjusted: prices adjusted for capital increases and dividends, the as-of day keeping its published prices.")]
        string? priceBasis = null,
        CancellationToken cancellationToken = default)
    {
        var response = await tool.ExecuteAsync(
            new ScreenMarketRequest(expression, asOf, universe, null, sort, sortDescending, limit, offset, priceBasis), cancellationToken);
        if (response.Error is { } error)
            throw ToolCallFacts.Fail(accessor, error);
        ToolCallFacts.Rows(accessor, response.Rows.Count);
        return response;
    }

    public static async Task<DailyBarsResponse> GetDailyBarsAsync(
        GetDailyBarsTool tool,
        IHttpContextAccessor accessor,
        [Description("Symbol in Persian (e.g. فولاد) or InsCode.")]
        string symbol,
        [Description("Start date, yyyy-MM-dd or Jalali yyyy/MM/dd. With from, at most 500 bars are returned (newest).")]
        string? from = null,
        [Description("End date (default today).")]
        string? to = null,
        [Description("Without from: the last n bars, 1–500 (default 60).")]
        int? last = null,
        CancellationToken cancellationToken = default)
    {
        var response = await tool.ExecuteAsync(new DailyBarsRequest(symbol, from, to, last), cancellationToken);
        if (response.Error is { } error)
            throw ToolCallFacts.Fail(accessor, error);
        ToolCallFacts.Rows(accessor, response.Bars.Count);
        return response;
    }

    public static async Task<MarketDayResponse> GetMarketDayAsync(
        GetMarketDayTool tool,
        IHttpContextAccessor accessor,
        [Description("Trading day, yyyy-MM-dd or Jalali yyyy/MM/dd. Omit for the latest stored day.")]
        string? date = null,
        [Description("shares (default), etfs or all_traded.")]
        string? universe = null,
        [Description("Rows to return, 1–100 (default 50).")]
        int? limit = null,
        [Description("Rows to skip, for paging.")]
        int? offset = null,
        CancellationToken cancellationToken = default)
    {
        var response = await tool.ExecuteAsync(new MarketDayRequest(date, universe, null, limit, offset), cancellationToken);
        if (response.Error is { } error)
            throw ToolCallFacts.Fail(accessor, error);
        ToolCallFacts.Rows(accessor, response.Rows.Count);
        return response;
    }

    public static async Task<SearchSymbolsResponse> SearchSymbolsAsync(
        SearchSymbolsTool tool,
        IHttpContextAccessor accessor,
        [Description("Symbol, company name or InsCode, e.g. فولاد or فولاد مبارکه.")]
        string query,
        [Description("Results to return, 1–20 (default 10).")]
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var response = await tool.ExecuteAsync(new SearchSymbolsRequest(query, limit), cancellationToken);
        if (response.Error is { } error)
            throw ToolCallFacts.Fail(accessor, error);
        ToolCallFacts.Rows(accessor, response.Matches.Count);
        return response;
    }

    public static FilterLanguageReference DescribeFilterLanguage(DescribeFilterLanguageTool tool) => tool.Execute();

    // ---------- Phase 2: Codal / Noavaran ----------

    public static async Task<CodalToolResponse<MajorShareholdersCard>> GetMajorShareholdersAsync(
        GetMajorShareholdersTool tool,
        IHttpContextAccessor accessor,
        [Description("Listed share symbol in Persian, e.g. فولاد.")]
        string symbol,
        [Description("Change window: latest (last session, default), d7, d30 or d90.")]
        string? window = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new MajorShareholdersToolRequest(symbol, window), cancellationToken),
            card => card.Holders.Count);

    public static async Task<CodalToolResponse<ShareholderHoldingsCard>> GetHolderHoldingsAsync(
        GetHolderHoldingsTool tool,
        IHttpContextAccessor accessor,
        [Description("The holder's name, in full or in part, e.g. صندوق بازنشستگی or شستا.")]
        string holder,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new HolderHoldingsToolRequest(holder), cancellationToken),
            card => card.Holders.Sum(item => item.Rows.Count));

    public static async Task<CodalToolResponse<FundPortfolioToolData>> GetFundPortfolioAsync(
        GetFundPortfolioTool tool,
        IHttpContextAccessor accessor,
        [Description("Fund symbol or name, e.g. اطلس or آگاس.")]
        string fund,
        [Description("Report month: Jalali 1405/08, or a month name like آبان (latest year on file). Omit for the latest month.")]
        string? month = null,
        [Description("Holdings to return, 1–100 (default 50), largest weight first.")]
        int? limit = null,
        [Description("Holdings to skip, for paging (nextOffset of the previous answer).")]
        int? offset = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FundPortfolioToolRequest(fund, month, limit, offset), cancellationToken),
            data => data.Card.Holdings.Count);

    public static async Task<CodalToolResponse<FundHoldersCard>> GetFundHoldersAsync(
        GetFundHoldersTool tool,
        IHttpContextAccessor accessor,
        [Description("Listed share symbol in Persian, e.g. شپنا.")]
        string symbol,
        [Description("holders (default), top_holders, entries, exits, buyers, sellers or overview.")]
        string? measure = null,
        [Description("Report months to read, 1–6 (default depends on measure).")]
        int? months = null,
        [Description("weight (default), value or quantity.")]
        string? order = null,
        [Description("Funds per list, 1–100 (default 20). counts gives the full totals.")]
        int? limit = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FundHoldersToolRequest(symbol, measure, months, order, limit), cancellationToken),
            card => card.Counts.Holders + card.Counts.Entries + card.Counts.Exits + card.Counts.Buyers + card.Counts.Sellers);

    public static async Task<CodalToolResponse<FinancialStatementToolData>> GetFinancialStatementAsync(
        GetFinancialStatementTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian, e.g. فولاد.")]
        string symbol,
        [Description("income (default, by quarter), balance or cashflow.")]
        string? statement = null,
        [Description("Quarters of the income statement, 1–8 (default 5). Ignored for balance and cashflow.")]
        int? quarters = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FinancialStatementToolRequest(symbol, statement, quarters), cancellationToken),
            data => data.Income?.Rows.Count ?? data.Balance?.Snapshots.Count ?? data.CashFlow?.Columns.Count ?? 0);

    public static async Task<CodalToolResponse<MonthlyActivityTrendResponse>> GetMonthlyActivityAsync(
        GetMonthlyActivityTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian, e.g. فولاد.")]
        string symbol,
        [Description("Last n reported months, 1–24. Omit for the latest month with this and last fiscal year.")]
        int? months = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new MonthlyActivityToolRequest(symbol, months), cancellationToken),
            data => data.ChartPoints.Count);

    public static async Task<CodalToolResponse<FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewCard>> GetImeMonthlySalesAsync(
        FinancialCopilot.Application.DataTools.Ime.GetImeMonthlySalesTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian, e.g. فولاد.")]
        string symbol,
        [Description("Jalali month, e.g. 1405/09. Omit for the current month so far (or the latest month with a sale).")]
        string? month = null,
        [Description("Past months listed with their Codal sales, 1–12 (default 6).")]
        int? months = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FinancialCopilot.Application.DataTools.Ime.ImeMonthlySalesToolRequest(symbol, months, month), cancellationToken),
            data => data.History.Count + 1);

    public static async Task<CodalToolResponse<FinancialCopilot.Application.FinancialData.Ime.ImeProductPriceResult>> GetImeProductPricesAsync(
        FinancialCopilot.Application.DataTools.Ime.GetImeProductPricesTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian, e.g. کگهر.")]
        string symbol,
        [Description("Product in Persian, e.g. گندله, or an exact goods name. Omit to list the company's products.")]
        string? product = null,
        [Description("Jalali start date, e.g. 1405/01/01. Default: 12 months before to.")]
        string? from = null,
        [Description("Jalali end date, e.g. 1405/09/24. Default: today.")]
        string? to = null,
        [Description("day (default) or month.")]
        string? granularity = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FinancialCopilot.Application.DataTools.Ime.ImeProductPricesToolRequest(symbol, product, from, to, granularity), cancellationToken),
            data => data.Series.Sum(series => series.Days.Count + series.Months.Count) + data.Products.Count);

    public static async Task<CodalToolResponse<FinancialCopilot.Application.FinancialData.Ime.ImeCompanyProductsView>> GetImeCompanyProductsAsync(
        FinancialCopilot.Application.DataTools.Ime.GetImeCompanyProductsTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian, e.g. شاراک.")]
        string symbol,
        [Description("Window ending today in days, 1–1830 (default 90; 30 and 365 are the card's other windows).")]
        int? days = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new FinancialCopilot.Application.DataTools.Ime.ImeCompanyProductsToolRequest(symbol, days), cancellationToken),
            data => data.Products.Count);

    public static async Task<CodalToolResponse<ListFundsToolData>> ListFundsAsync(
        ListFundsTool tool,
        IHttpContextAccessor accessor,
        [Description("Fund category code: equity-active, equity-index, equity-sector, leveraged, mixed, fixed-income, capital-protected, gold, silver, other-commodity, real-estate, venture-capital, private-equity, fund-of-funds or project.")]
        string category,
        [Description("Funds to return, 1–100 (default 50), largest market value first.")]
        int? limit = null,
        [Description("Funds to skip, for paging (nextOffset of the previous answer).")]
        int? offset = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new ListFundsToolRequest(category, limit, offset), cancellationToken),
            data => data.Card.Rows.Count);

    public static async Task<CodalToolResponse<DisclosureListingResult>> ListDisclosuresAsync(
        ListDisclosuresTool tool,
        IHttpContextAccessor accessor,
        [Description("Company symbol in Persian (optional; omit for all companies).")]
        string? symbol = null,
        [Description("Letter types: monthly, income, balance, cashflow (omit for all).")]
        string[]? types = null,
        [Description("Published on or after: yyyy-MM-dd or Jalali yyyy/MM/dd. Default: 30 days before 'to'.")]
        string? from = null,
        [Description("Published on or before: yyyy-MM-dd or Jalali yyyy/MM/dd. Default: today. At most 90 days after 'from'.")]
        string? to = null,
        [Description("Page number, from 1.")]
        int? page = null,
        [Description("Letters per page, 1–50 (default 20).")]
        int? pageSize = null,
        CancellationToken cancellationToken = default) =>
        Done(accessor, await tool.ExecuteAsync(new ListDisclosuresToolRequest(symbol, types, from, to, page, pageSize), cancellationToken),
            data => data.Items.Count);

    private static CodalToolResponse<T> Done<T>(IHttpContextAccessor accessor, CodalToolResponse<T> response, Func<T, int> rows)
        where T : class
    {
        if (response.Error is { } error)
        {
            var hint = response.Suggestions is { Count: > 0 } found
                ? " Suggestions: " + string.Join(", ", found.Select(match => $"{match.Symbol} ({match.Name})"))
                : string.Empty;
            throw ToolCallFacts.Fail(accessor, error with { Message = error.Message + hint });
        }

        ToolCallFacts.Rows(accessor, response.Data is null ? 0 : rows(response.Data));
        return response;
    }
}
