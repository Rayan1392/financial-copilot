namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>
/// Feature 201: optional proxy (the <c>ai-egress</c> SSH tunnel) for calls to foreign AI providers. Empty
/// <see cref="ProxyUrl"/> means no proxy, which is the behaviour before Feature 201 and the rollback.
/// </summary>
public sealed class AiEgressOptions
{
    public const string SectionName = "AiEgress";

    /// <summary><c>socks5://host:port</c> or <c>http://host:port</c>; empty = direct.</summary>
    public string? ProxyUrl { get; set; }

    /// <summary>Comma-separated host names that use the proxy; every other host stays direct.</summary>
    public string Hosts { get; set; } = "api.openai.com,api.anthropic.com";

    /// <summary>TCP connect limit for AI HttpClients, so a dead tunnel fails fast as a transport failure.</summary>
    public int ConnectTimeoutSeconds { get; set; } = 5;

    public bool ProxyEnabled => !string.IsNullOrWhiteSpace(ProxyUrl);

    public IReadOnlyList<string> HostList => Hosts
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToArray();

    public Uri? ProxyUri => ProxyEnabled ? new Uri(ProxyUrl!.Trim(), UriKind.Absolute) : null;

    /// <summary>Null when valid; otherwise the startup error message.</summary>
    public string? Validate()
    {
        if (ConnectTimeoutSeconds is < 1 or > 60)
            return "AiEgress:ConnectTimeoutSeconds must be between 1 and 60.";
        if (!ProxyEnabled)
            return null;
        if (!Uri.TryCreate(ProxyUrl!.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("socks5" or "http") || string.IsNullOrEmpty(uri.Host) || uri.Port <= 0)
            return "AiEgress:ProxyUrl must be an absolute socks5:// or http:// URL with host and port, or empty.";
        if (HostList.Count == 0)
            return "AiEgress:Hosts must name at least one host when AiEgress:ProxyUrl is set.";
        return null;
    }
}
