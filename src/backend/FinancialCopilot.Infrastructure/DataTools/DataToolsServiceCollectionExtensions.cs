using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Infrastructure.DataTools.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.DataTools;

public static class DataToolsServiceCollectionExtensions
{
    /// <summary>
    /// Feature 204 Data Tools: options, market tools, readers and MCP client stores. Expects
    /// <see cref="FinancialIngestionDbContext"/> and <see cref="DataToolsDbContext"/> to be registered by the host
    /// (the API registers them with the main connection; the MCP host with its own, see <see cref="AddSapioDataToolsDatabases"/>).
    /// </summary>
    public static IServiceCollection AddSapioDataTools(this IServiceCollection services)
    {
        services.AddOptions<DataToolsOptions>()
            .BindConfiguration(DataToolsOptions.SectionName)
            .Validate(options => options.MinimumRowsForTradingDay > 0 && options.MaxRows is > 0 and <= 500 &&
                options.MaxBars is > 0 and <= 2_000 && options.MaxLookbackBars is > 0 and <= 1_000 &&
                options.MaxWindow > 0 && options.MaxLag >= 0 && options.MaxNodes > 0 && options.MaxLength > 0,
                "DataTools options must be positive and bounded.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(provider => provider.GetRequiredService<IOptions<DataToolsOptions>>().Value);
        services.TryAddSingleton(new DataToolsReadSettings(new TsetmcWebServiceOptions().ProviderName));
        services.TryAddSingleton<MarketCalendarCache>();
        services.TryAddScoped<IMarketDataReader, EfMarketDataReader>();
        services.TryAddScoped<MarketAsOfResolver>();
        services.TryAddScoped<ScreenMarketTool>();
        services.TryAddScoped<GetMarketDayTool>();
        services.TryAddScoped<SearchSymbolsTool>();
        services.TryAddScoped<GetDailyBarsTool>();
        services.TryAddSingleton<DescribeFilterLanguageTool>();
        services.TryAddScoped<IMcpClientStore, EfMcpClientStore>();
        services.TryAddScoped<IMcpCallAudit, EfMcpCallAudit>();
        services.TryAddScoped<McpClientAdministration>();
        return services;
    }

    /// <summary>
    /// The MCP host's own databases: market reads through <paramref name="readConnectionString"/> (a read-only role in
    /// production), the client store and audit through <paramref name="writeConnectionString"/>.
    /// </summary>
    public static IServiceCollection AddSapioDataToolsDatabases(
        this IServiceCollection services,
        string readConnectionString,
        string writeConnectionString)
    {
        services.AddDbContext<FinancialIngestionDbContext>(options => options
            .UseNpgsql(readConnectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddDbContext<DataToolsDbContext>(options => options.UseNpgsql(writeConnectionString));
        return services;
    }

    /// <summary>Reads <c>ConnectionStrings:FinancialCopilot</c> style keys the same way for every host.</summary>
    public static string? MainConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString("FinancialCopilot");
}
