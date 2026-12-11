using System.Net;

namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>
/// Sends only the listed hosts through the tunnel; every other host (e.g. ArvanCloud, an Iranian host on the same
/// gateway HttpClient) is bypassed and goes direct.
/// </summary>
public sealed class AiEgressProxy(Uri proxy, IEnumerable<string> hosts) : IWebProxy
{
    private readonly HashSet<string> _hosts = new(hosts, StringComparer.OrdinalIgnoreCase);

    public ICredentials? Credentials { get; set; }

    public Uri? GetProxy(Uri destination) => IsBypassed(destination) ? null : proxy;

    public bool IsBypassed(Uri host) => !_hosts.Contains(host.IdnHost);
}
