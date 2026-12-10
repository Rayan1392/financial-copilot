namespace FinancialCopilot.TelegramGateway;

/// <summary>Whether the support bot may answer through a business connection (Feature 197).</summary>
public enum SupportConnectionCheck
{
    Accepted,
    Refused,
    Transient
}

/// <summary>
/// Feature 197: one rule for "this business connection is the official support account's and may reply" — the owner
/// matches, the connection is enabled and the reply right is granted. Shared by polling and by the API's resume send
/// (change answer-on-resume). Connections are cached for <see cref="TelegramSupportSettings.ConnectionCacheMinutes"/>.
/// </summary>
public sealed class SupportConnectionGuard(ISupportBotTelegram telegram, TelegramSupportSettings settings, TimeProvider time)
{
    private readonly Dictionary<string, (TelegramBusinessConnection Connection, DateTimeOffset ReadAt)> connections = new(StringComparer.Ordinal);
    private readonly Lock gate = new();

    public async Task<(SupportConnectionCheck Check, string? Refusal)> CheckAsync(string connectionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        TelegramBusinessConnection? connection;
        lock (gate)
            connection = connections.TryGetValue(connectionId, out var cached)
                && now - cached.ReadAt <= TimeSpan.FromMinutes(settings.ConnectionCacheMinutes)
                    ? cached.Connection
                    : null;

        if (connection is null)
        {
            var read = await telegram.GetBusinessConnectionAsync(connectionId, cancellationToken);
            if (read.Connection is null)
                return read.Transient
                    ? (SupportConnectionCheck.Transient, null)
                    : (SupportConnectionCheck.Refused, $"getBusinessConnection failed: {read.Error ?? "unknown"}");
            Remember(read.Connection);
            connection = read.Connection;
        }

        var refusal = connection.RefusalFor(settings.OwnerTelegramUserId);
        return refusal is null ? (SupportConnectionCheck.Accepted, null) : (SupportConnectionCheck.Refused, refusal);
    }

    /// <summary>A <c>business_connection</c> update carries the current state; it replaces the cached one.</summary>
    public void Remember(TelegramBusinessConnection connection)
    {
        lock (gate)
        {
            if (connections.Count > 100)
                connections.Clear();
            connections[connection.Id] = (connection, time.GetUtcNow());
        }
    }
}
