using FinancialCopilot.Application.AI.ModelProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

/// <summary>
/// Feature 195 (FR-10): one startup line that says where the OpenAI models go, the fallback, and which providers are
/// usable (enabled, with a key). Never logs a key.
/// </summary>
public sealed class AiModelRouteStartupLogger(
    IOptions<AiModelRoutesOptions> routes,
    IEnumerable<IAiModelClient> clients,
    ILogger<AiModelRouteStartupLogger> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var route = routes.Value;
            var order = route.ProvidersFor(AiModelRoutesOptions.OpenAiProviderKey);
            var usable = clients
                .Select(client => client.Descriptor)
                .Where(descriptor => order.Contains(descriptor.ProviderKey, StringComparer.OrdinalIgnoreCase))
                .Select(descriptor =>
                    $"{descriptor.ProviderKey}(enabled={descriptor.Enabled}, stateful={descriptor.StatefulContinuation}, " +
                    $"capabilities={descriptor.Capabilities})")
                .ToArray();
            logger.LogInformation(
                "AI model route: OpenAI models go to {RoutedProvider}; fallback {FallbackState} {FallbackProvider}. " +
                "Providers: {Providers}",
                route.RoutedProvider,
                route.FallbackEnabled ? "on" : "off",
                route.ResolvedFallbackProvider,
                string.Join("; ", usable));

            var routed = clients.FirstOrDefault(client =>
                string.Equals(client.Descriptor.ProviderKey, route.RoutedProvider, StringComparison.OrdinalIgnoreCase));
            if (routed is null || !routed.Descriptor.Enabled)
            {
                logger.LogWarning(
                    "AI model route provider {RoutedProvider} is not usable (missing registration or API key); " +
                    "OpenAI model calls use the next provider in the route.",
                    route.RoutedProvider);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "AI model route could not be described at startup.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
