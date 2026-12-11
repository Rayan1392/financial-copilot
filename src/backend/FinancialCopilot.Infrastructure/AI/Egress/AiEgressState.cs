namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>Last tunnel probe result, written by <see cref="AiEgressMonitor"/> and read by the health check.</summary>
public sealed class AiEgressState
{
    private volatile Snapshot _current = new(null, null, null);

    public Snapshot Current => _current;

    /// <summary>Stores the result; returns true when the reachability changed (or is first known).</summary>
    public bool Record(bool reachable, string? error, DateTimeOffset at)
    {
        var previous = _current;
        _current = new Snapshot(reachable, error, at);
        return previous.Reachable != reachable;
    }

    public sealed record Snapshot(bool? Reachable, string? Error, DateTimeOffset? CheckedAt);
}
