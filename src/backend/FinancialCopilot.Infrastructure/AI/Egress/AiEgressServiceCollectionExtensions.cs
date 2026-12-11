using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.Egress;

public static class AiEgressServiceCollectionExtensions
{
    /// <summary>The AI HttpClients that call foreign providers (Feature 201 FR-3).</summary>
    public static readonly IReadOnlyList<string> AiHttpClientNames =
    [
        "OpenAiHostedAiModelTransport",
        FinancialCopilot.Infrastructure.ServiceCollectionExtensions.ResponsesGatewayHttpClientName,
        HelpAssistant.OpenAiCompatibleHelpAssistantModel.PrimaryClient,
        HelpAssistant.OpenAiCompatibleHelpAssistantModel.FallbackClient
    ];

    public static IServiceCollection AddAiEgress(this IServiceCollection services)
    {
        services.AddOptions<AiEgressOptions>()
            .BindConfiguration(AiEgressOptions.SectionName)
            .Validate(options => options.Validate() is null,
                "AiEgress settings are invalid: ProxyUrl must be socks5:// or http:// with host and port (or empty), " +
                "Hosts must not be empty when a proxy is set, ConnectTimeoutSeconds 1–60.")
            .ValidateOnStart();
        services.AddSingleton<AiEgressState>();

        foreach (var name in AiHttpClientNames)
        {
            services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(provider =>
                AiEgressHandlerFactory.Create(provider.GetRequiredService<IOptions<AiEgressOptions>>().Value));
        }

        return services;
    }

    /// <summary>API only: the probe that feeds <c>/health/ai-egress</c> and the state-change log lines.</summary>
    public static IServiceCollection AddAiEgressMonitor(this IServiceCollection services)
    {
        services.AddHostedService<AiEgressMonitor>();
        return services;
    }
}
