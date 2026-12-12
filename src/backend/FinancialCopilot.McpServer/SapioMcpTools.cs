using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using FinancialCopilot.Application.DataTools;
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
        CancellationToken cancellationToken = default)
    {
        var response = await tool.ExecuteAsync(
            new ScreenMarketRequest(expression, asOf, universe, null, sort, sortDescending, limit, offset), cancellationToken);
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
}
