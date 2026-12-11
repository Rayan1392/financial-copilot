namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>Primary handler for the AI HttpClients (Feature 201 FR-1..FR-4).</summary>
public static class AiEgressHandlerFactory
{
    public static SocketsHttpHandler Create(AiEgressOptions options)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(options.ConnectTimeoutSeconds),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };

        if (options.ProxyUri is { } proxy)
        {
            handler.Proxy = new AiEgressProxy(proxy, options.HostList);
            handler.UseProxy = true;
        }
        else
        {
            // Same as before Feature 201: no proxy from the environment either.
            handler.UseProxy = false;
        }

        return handler;
    }
}
