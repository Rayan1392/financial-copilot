using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

public sealed class AiModelProviderOptions
{
    public const string SectionName = "AiModelProviders";

    public List<AiModelProviderRegistration> Providers { get; init; } = [];
}

public sealed class AiProviderOptions
{
    public const string SectionName = "AiProvider";

    public string? DefaultProvider { get; init; }

    public OpenAiProviderOptions OpenAI { get; init; } = new();

    public DeepSeekProviderOptions DeepSeek { get; init; } = new();

    public AbravranProviderOptions Abravran { get; init; } = new();
}

public sealed class OpenAiProviderOptions
{
    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = "gpt-5";
}

public sealed class DeepSeekProviderOptions
{
    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = "deepseek-chat";

    public string BaseUrl { get; init; } = "https://api.deepseek.com";

    public bool ThinkingEnabled { get; init; }

    public string? ReasoningEffort { get; init; }
}

public sealed class AbravranProviderOptions
{
    public int MaxTokens { get; init; } = 3000;

    public double Temperature { get; init; } = 0.7;
}

public sealed class ConfiguredAiProviderRoutingPolicy(
    Microsoft.Extensions.Options.IOptions<AiProviderOptions> options,
    Microsoft.Extensions.Options.IOptions<AiModelRoutesOptions>? routes = null) : IAiModelProviderRoutingPolicy
{
    public string? DefaultProviderKey => options.Value.DefaultProvider;

    public IReadOnlyList<string> ProvidersFor(string providerKey) =>
        routes?.Value.ProvidersFor(providerKey) ?? [providerKey];
}

/// <summary>
/// Feature 195: which provider serves the logical OpenAI models (gpt-6-luna, gpt-6.2-sol). Features keep asking for
/// provider "OpenAI"; the route sends those calls to <see cref="Provider"/> first and, when
/// <see cref="FallbackEnabled"/>, to the other provider once on a route failure (D4).
/// </summary>
public sealed class AiModelRoutesOptions
{
    public const string SectionName = "AiModelRoutes";
    public const string OpenAiProviderKey = "OpenAI";
    public const string DefaultAlternateProviderKey = "Arvan";

    /// <summary>The provider for the OpenAI models: "OpenAI" (default, today's behaviour) or e.g. "Arvan".</summary>
    public string Provider { get; set; } = OpenAiProviderKey;

    /// <summary>The second provider; empty means OpenAI when routed elsewhere, else "Arvan".</summary>
    public string? FallbackProvider { get; set; }

    /// <summary>
    /// Change «claude-chat-fallback»: off unless switched on (AI_MODEL_ROUTE_FALLBACK_ENABLED), so setting a provider key
    /// alone never sends paid calls to that provider.
    /// </summary>
    public bool FallbackEnabled { get; set; }

    public string RoutedProvider => string.IsNullOrWhiteSpace(Provider) ? OpenAiProviderKey : Provider.Trim();

    public string ResolvedFallbackProvider =>
        !string.IsNullOrWhiteSpace(FallbackProvider)
            ? FallbackProvider.Trim()
            : string.Equals(RoutedProvider, OpenAiProviderKey, StringComparison.OrdinalIgnoreCase)
                ? DefaultAlternateProviderKey
                : OpenAiProviderKey;

    public IReadOnlyList<string> ProvidersFor(string providerKey)
    {
        if (!string.Equals(providerKey, OpenAiProviderKey, StringComparison.OrdinalIgnoreCase)) return [providerKey];
        return FallbackEnabled && !string.Equals(ResolvedFallbackProvider, RoutedProvider, StringComparison.OrdinalIgnoreCase)
            ? [RoutedProvider, ResolvedFallbackProvider]
            : [RoutedProvider];
    }
}

public sealed class AiModelProviderRegistration
{
    public string ProviderKey { get; init; } = string.Empty;

    public string ModelKey { get; init; } = string.Empty;

    public AiProviderHostingMode HostingMode { get; init; }

    public string Adapter { get; init; } = "Fake";

    public string? Endpoint { get; init; }

    public string? CredentialSecretReference { get; init; }

    // Development-only fallback. Production credentials must use CredentialSecretReference.
    public string? ApiKey { get; init; }

    public bool Enabled { get; init; }

    public int Priority { get; init; } = 100;

    public AiModelCapability Capabilities { get; init; }

    public List<Guid> AllowedTenantIds { get; init; } = [];

    public string? DataResidency { get; init; }

    public bool AllowSensitivePrompts { get; init; }

    public bool LogPromptContent { get; init; }

    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>Feature 195: "Bearer" (default) or "apikey" (ArvanCloud) for the Authorization header.</summary>
    public string AuthScheme { get; init; } = "Bearer";

    /// <summary>
    /// Feature 195 (FR-5): false when the provider does not keep responses, so tool-loop continuations replay the
    /// whole history instead of sending previous_response_id.
    /// </summary>
    public bool StatefulContinuation { get; init; } = true;

    /// <summary>Feature 195 (FR-2): logical model name → this provider's model name (e.g. gpt-6-luna → GPT-6-Luna).</summary>
    public Dictionary<string, string> ModelNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
