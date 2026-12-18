namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>Last tunnel probe result, written by <see cref="AiEgressMonitor"/> and read by the health check.</summary>
public sealed class AiEgressState
{
    private volatile Snapshot _current = new(null, null, null, null);

    public Snapshot Current => _current;

    /// <summary>Stores the result; returns true when the reachability changed (or is first known).</summary>
    public bool Record(bool reachable, string? error, DateTimeOffset at, TimeSpan? latency = null)
    {
        var previous = _current;
        _current = new Snapshot(reachable, error, at, latency);
        return previous.Reachable != reachable;
    }

    /// <summary><see cref="Error"/> starts with the failing probe step (BUG-171), e.g. <c>socks_connect: timed out</c>.</summary>
    public sealed record Snapshot(bool? Reachable, string? Error, DateTimeOffset? CheckedAt, TimeSpan? Latency);
}
