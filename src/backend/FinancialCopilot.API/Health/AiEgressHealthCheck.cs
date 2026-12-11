using FinancialCopilot.Infrastructure.AI.Egress;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.API.Health;

/// <summary>
/// Feature 201 FR-6: tunnel state for <c>/health/ai-egress</c>. Kept out of <c>/health</c>, which the deploy script
/// requires to be exactly <c>Healthy</c>: a tunnel outage must never fail or roll back a deploy.
/// </summary>
public sealed class AiEgressHealthCheck(IOptions<AiEgressOptions> options, AiEgressState state) : IHealthCheck
{
    public const string Name = "ai-egress";
    public const string Tag = "ai-egress";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!options.Value.ProxyEnabled)
            return Task.FromResult(HealthCheckResult.Healthy("disabled: AI calls go direct"));

        var snapshot = state.Current;
        return Task.FromResult(snapshot.Reachable switch
        {
            true => HealthCheckResult.Healthy("tunnel reachable"),
            false => HealthCheckResult.Degraded($"tunnel unreachable: {snapshot.Error}"),
            null => HealthCheckResult.Degraded("tunnel not probed yet")
        });
    }
}
