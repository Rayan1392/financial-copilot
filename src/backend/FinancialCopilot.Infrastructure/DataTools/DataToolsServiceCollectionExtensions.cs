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
        services.TryAddScoped<FinancialCopilot.Application.Scanner.ScannerExpressionEvaluator>();
        services.TryAddScoped<GetMarketDayTool>();
        services.TryAddScoped<SearchSymbolsTool>();
        services.TryAddScoped<GetDailyBarsTool>();
        services.TryAddSingleton<DescribeFilterLanguageTool>();
        services.TryAddScoped<IMcpClientStore, EfMcpClientStore>();
        services.TryAddScoped<IMcpCallAudit, EfMcpCallAudit>();
        services.TryAddScoped<McpClientAdministration>();
        // Phase 2: Codal / Noavaran tools; their use cases come from the host (API: main registration; MCP host:
        // AddSapioCodalReaders).
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.SymbolSuggestions>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetMajorShareholdersTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetHolderHoldingsTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetFundPortfolioTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetFundHoldersTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetFinancialStatementTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.GetMonthlyActivityTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.ListFundsTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Codal.ListDisclosuresTool>();
        // Feature 205 FR-13: the commodity exchange preview (API: AddImeTrades; MCP host: AddSapioCodalReaders).
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Ime.GetImeMonthlySalesTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Ime.GetImeProductPricesTool>();
        services.TryAddScoped<FinancialCopilot.Application.DataTools.Ime.GetImeCompanyProductsTool>();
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

    /// <summary>
    /// Feature 204 phase 2, MCP host only: the read use cases the Codal tools wrap, with their EF readers on the read
    /// connection. Only readers: nothing here writes (the read-only role test proves it). The API does not call this;
    /// its main infrastructure registration already has them.
    /// </summary>
    public static IServiceCollection AddSapioCodalReaders(
        this IServiceCollection services,
        string readConnectionString,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContext<FinancialCopilot.Infrastructure.Financial.Providers.Persistence.FinancialProviderDbContext>(options => options
            .UseNpgsql(readConnectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

        // Feature 182: major shareholders and the holder → shares reverse lookup.
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.MarketPrices.IRawDailyPriceReader,
            FinancialCopilot.Infrastructure.Financial.MarketPrices.EfCoreRawDailyPriceReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IMajorShareholdersReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreMajorShareholdersReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IGetMajorShareholdersCardUseCase,
            FinancialCopilot.Application.FinancialData.Shareholders.Answers.GetMajorShareholdersCardUseCase>();
        services.TryAddSingleton<FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.ShareholderHoldingsCache>();
        services.TryAddScoped<FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.EfCoreShareholderHoldingsReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IShareholderHoldingsReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders.CachedShareholderHoldingsReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Shareholders.Answers.IGetShareholderHoldingsCardUseCase,
            FinancialCopilot.Application.FinancialData.Shareholders.Answers.GetShareholderHoldingsCardUseCase>();

        // Features 179/180: fund card and the funds holding a share.
        services.TryAddScoped<FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure.EfCoreFundPortfolioImportStore>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.IFundPortfolioCardStore>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure.EfCoreFundPortfolioImportStore>());
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.IFundSecurityCatalog,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure.EfCoreFundSecurityCatalog>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.IFundAliasCatalog,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure.EfCoreFundAliasCatalog>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.IGetFundPortfolioCardUseCase,
            FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.GetFundPortfolioCardUseCase>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IFundShareInstruments,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.EfCoreFundShareInstruments>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IFundHoldersQuery,
            FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders.EfCoreFundHoldersQuery>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.IGetFundHoldersCardUseCase,
            FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.GetFundHoldersCardUseCase>();

        // PR 2. Company resolution shared by statements and monthly reports (Feature 144).
        services.TryAddScoped<FinancialCopilot.Infrastructure.Financial.Ingestion.CompanyResolverService>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.ICompanyResolverService>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Ingestion.CompanyResolverService>());
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.ICompanyResolutionOutcomeService>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.Ingestion.CompanyResolverService>());

        // Features 144/154/161: quarterly income table, balance-sheet and cash-flow reports. Same configuration keys
        // as the API (banking group, market share basis), so both hosts answer alike.
        services.AddOptions<FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi.NadpcoApiProviderOptions>();
        var bankingGroupId = configuration.GetValue<Guid>(
            FinancialCopilot.Application.FinancialData.Ingestion.BankingFinancialReportsConfiguration.ConfigurationKey);
        services.TryAddSingleton(new FinancialCopilot.Application.FinancialData.Ingestion.BankingFinancialReportsConfiguration(
            bankingGroupId == Guid.Empty ? DefaultBankingIndustryGroupId : bankingGroupId));
        services.AddQuarterlyMarketShareBasis(configuration);
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.IFinancialStatementTableRepository,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.EfCoreFinancialStatementTableRepository>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.IQuarterlyFinancialReportsRepository>(provider =>
            (FinancialCopilot.Application.FinancialData.Ingestion.IQuarterlyFinancialReportsRepository)provider
                .GetRequiredService<FinancialCopilot.Application.FinancialData.Ingestion.IFinancialStatementTableRepository>());
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.IQuarterlyFinancialReportsQueryUseCase,
            FinancialCopilot.Application.FinancialData.Ingestion.QuarterlyFinancialReportsQueryUseCase>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.BalanceSheetReport.IBalanceSheetStatementReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.EfCoreBalanceSheetStatementReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.BalanceSheetReport.IBalanceSheetReportQueryUseCase,
            FinancialCopilot.Application.FinancialData.BalanceSheetReport.BalanceSheetReportQueryUseCase>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.CashFlowReport.ICashFlowStatementReader,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.EfCoreCashFlowStatementReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.CashFlowReport.ICashFlowReportQueryUseCase,
            FinancialCopilot.Application.FinancialData.CashFlowReport.CashFlowReportQueryUseCase>();

        // Feature 076: monthly sales trend snapshots.
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.ICompanyMonthlyActivityTrendSnapshotRepository,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.EfCoreCompanyMonthlyActivityTrendSnapshotRepository>();
        services.TryAddScoped<FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.ICanonicalMonthlyCompanyResolver,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.CanonicalMonthlyCompanyResolver>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.IMonthlyActivityTrendQueryUseCase,
            FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.MonthlyActivityTrendQueryUseCase>();

        // Spec 112: the disclosure feed.
        services.TryAddSingleton<FinancialCopilot.Infrastructure.Financial.Ingestion.CompanyDisclosureFeedCache>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.ICompanyDisclosureFeedRepository,
            FinancialCopilot.Infrastructure.Financial.Ingestion.CompanyDisclosureFeedRepository>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ingestion.IDisclosureListingUseCase,
            FinancialCopilot.Infrastructure.Financial.Ingestion.DisclosureListingUseCase>();

        // Feature 187: fund categories.
        services.AddOptions<FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoriesOptions>()
            .BindConfiguration(FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoriesOptions.SectionName);
        services.TryAddScoped<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IFundCategoryCatalogReader>(provider =>
            provider.GetRequiredService<FinancialCopilot.Infrastructure.Financial.FundCatalog.EfCoreFundCatalogReader>());
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.FundCatalog.IGetFundCategoryListCardUseCase,
            FinancialCopilot.Application.FinancialData.FundCatalog.GetFundCategoryListCardUseCase>();

        // Feature 205 FR-13: the commodity exchange preview, same thresholds section as the API (ImeSalesPreview).
        services.TryAddSingleton(configuration.GetSection(FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions.SectionName)
            .Get<FinancialCopilot.Infrastructure.Financial.Ime.ImeSalesPreviewOptions>()?.ToThresholds()
            ?? new FinancialCopilot.Domain.Financial.Ime.ImeSalesPreviewThresholds());
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeSalesPreviewReader,
            FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeSalesPreviewReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.ImeSalesPreviewQuery>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.IGetImeSalesPreviewCardUseCase,
            FinancialCopilot.Application.FinancialData.Ime.GetImeSalesPreviewCardUseCase>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.IImeProductPriceReader,
            FinancialCopilot.Infrastructure.Financial.Ime.EfCoreImeProductPriceReader>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.GetImeProductPriceTrendUseCase>();
        services.TryAddScoped<FinancialCopilot.Application.FinancialData.Ime.GetImeCompanyProductsUseCase>();
        return services;
    }

    /// <summary>The default of <c>QuarterlyFinancialReports:BankingIndustryGroupId</c> in docker-compose.yml.</summary>
    private static readonly Guid DefaultBankingIndustryGroupId = Guid.Parse("c96520f9-1d2e-444a-ab46-5bdffd3797d2");

    /// <summary>Reads <c>ConnectionStrings:FinancialCopilot</c> style keys the same way for every host.</summary>
    public static string? MainConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString("FinancialCopilot");
}
