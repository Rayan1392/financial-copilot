using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.Infrastructure;

/// <summary>
/// Composition of the Feature 144 change «market-share-count-eps-basis». The switch is off by default; when off the
/// reader is not registered, so the quarterly use case reads no share count.
/// </summary>
public static class MarketShareBasisServiceCollectionExtensions
{
    public static IServiceCollection AddQuarterlyMarketShareBasis(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var enabled = configuration.GetValue<bool>(MarketShareBasisConfiguration.EnabledKey);
        var nominalValue = configuration.GetValue(MarketShareBasisConfiguration.ShareNominalValueKey,
            MarketShareBasisConfiguration.DefaultShareNominalValueRials);
        if (nominalValue <= 0m)
        {
            throw new InvalidOperationException(
                $"{MarketShareBasisConfiguration.ShareNominalValueKey} must be greater than zero.");
        }

        services.AddSingleton(new MarketShareBasisConfiguration(enabled, nominalValue));
        if (!enabled)
        {
            return services;
        }

        services.AddScoped<IIssuedShareCountReader, EfCoreIssuedShareCountReader>();
        services.AddSingleton<IMarketShareBasisObserver, MarketShareBasisLogObserver>();
        return services;
    }
}
