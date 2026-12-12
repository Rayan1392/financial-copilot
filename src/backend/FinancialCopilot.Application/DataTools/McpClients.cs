using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.DataTools;

/// <summary>Who an MCP Client is and what it may do (design §9). Tokens are stored only as SHA-256 hashes.</summary>
public sealed record McpClient(
    Guid Id,
    string Name,
    string Profile,
    string TokenPrefix,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt,
    string? RevokedBy,
    int RequestsPerMinute,
    int CallsPerDay,
    int MaxConcurrent,
    DateTimeOffset? LastUsedAt)
{
    public bool IsUsable(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}

public sealed record McpToolCall(
    long Id,
    Guid ClientId,
    string ClientName,
    string Tool,
    string ArgumentSummary,
    DateTimeOffset CalledAt,
    int DurationMs,
    int? Rows,
    string Outcome,
    string? ErrorCode,
    string CorrelationId);

public sealed record McpToolCallRecord(
    Guid ClientId,
    string Tool,
    string ArgumentSummary,
    DateTimeOffset CalledAt,
    int DurationMs,
    int? Rows,
    string Outcome,
    string? ErrorCode,
    string CorrelationId);

public sealed record McpCallQuery(
    Guid? ClientId,
    string? Tool,
    string? Outcome,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page,
    int PageSize);

public sealed record McpCallPage(IReadOnlyList<McpToolCall> Items, int Total, int Page, int PageSize);

/// <summary>Persistence port for MCP Clients (Infrastructure implements it in <c>DataToolsDbContext</c>).</summary>
public interface IMcpClientStore
{
    Task AddAsync(McpClient client, byte[] tokenHash, CancellationToken cancellationToken);

    Task<McpClient?> FindByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<McpClient>> ListAsync(CancellationToken cancellationToken);

    Task<bool> RevokeAsync(Guid id, string revokedBy, DateTimeOffset at, CancellationToken cancellationToken);

    Task TouchAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken);
}

/// <summary>Audit port: one row per tool call (design §9); retention purge; daily count for the quota.</summary>
public interface IMcpCallAudit
{
    Task WriteAsync(McpToolCallRecord record, CancellationToken cancellationToken);

    Task<int> CountSinceAsync(Guid clientId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<McpCallPage> ListAsync(McpCallQuery query, CancellationToken cancellationToken);

    Task<int> PurgeOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

public static class McpProfiles
{
    /// <summary>The Noavaran Amin pilot (OQ-514): every data class, private.</summary>
    public const string NoavaranDemo = "noavaran-demo";

    /// <summary>The owner's own testing.</summary>
    public const string InternalTest = "internal-test";

    public static IReadOnlyList<string> All { get; } = [NoavaranDemo, InternalTest];

    /// <summary>
    /// The data classes a profile may see (design §9). Both v1 profiles see every class: the Noavaran pilot because the
    /// licensed data is theirs, the owner's testing because it is the owner. A new profile starts here with fewer.
    /// </summary>
    public static bool Allows(string? profile, DataSourceClass dataSource) => profile switch
    {
        NoavaranDemo or InternalTest => true,
        _ => dataSource == DataSourceClass.PublicMarket
    };
}

public static class McpTokens
{
    public const string Prefix = "sapio_mcp_";

    public static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Prefix + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>What the admin list shows to tell tokens apart: the first characters after the prefix.</summary>
    public static string DisplayPrefix(string token) =>
        token.StartsWith(Prefix, StringComparison.Ordinal) && token.Length >= Prefix.Length + 6
            ? token.Substring(Prefix.Length, 6)
            : string.Empty;
}

public sealed record CreateMcpClientRequest(
    string Name,
    string Profile,
    int? ExpiryDays = null,
    int? RequestsPerMinute = null,
    int? CallsPerDay = null,
    int? MaxConcurrent = null);

public sealed record CreateMcpClientResult(McpClient? Client, string? Token, string? Error);

/// <summary>Admin use cases for MCP Clients. Defaults are OQ-518: 30 days, 30/min, 2,000/day, 2 concurrent.</summary>
public sealed class McpClientAdministration(IMcpClientStore store, TimeProvider timeProvider)
{
    public async Task<CreateMcpClientResult> CreateAsync(CreateMcpClientRequest request, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 100)
            return new CreateMcpClientResult(null, null, "name must be 1–100 characters.");
        var profile = request.Profile?.Trim() ?? string.Empty;
        if (!McpProfiles.All.Contains(profile, StringComparer.Ordinal))
            return new CreateMcpClientResult(null, null, $"profile must be one of: {string.Join(", ", McpProfiles.All)}.");
        var expiryDays = request.ExpiryDays ?? 30;
        if (expiryDays is < 1 or > 365)
            return new CreateMcpClientResult(null, null, "expiryDays must be 1–365.");
        var perMinute = request.RequestsPerMinute ?? 30;
        var perDay = request.CallsPerDay ?? 2_000;
        var concurrent = request.MaxConcurrent ?? 2;
        if (perMinute is < 1 or > 600 || perDay is < 1 or > 100_000 || concurrent is < 1 or > 16)
            return new CreateMcpClientResult(null, null, "limits out of range (per minute 1–600, per day 1–100000, concurrent 1–16).");

        var now = timeProvider.GetUtcNow();
        var token = McpTokens.NewToken();
        var client = new McpClient(Guid.NewGuid(), name, profile, McpTokens.DisplayPrefix(token), now, actor,
            now.AddDays(expiryDays), null, null, perMinute, perDay, concurrent, null);
        await store.AddAsync(client, McpTokens.Hash(token), cancellationToken);
        return new CreateMcpClientResult(client, token, null);
    }

    public Task<IReadOnlyList<McpClient>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    public Task<bool> RevokeAsync(Guid id, string actor, CancellationToken cancellationToken) =>
        store.RevokeAsync(id, actor, timeProvider.GetUtcNow(), cancellationToken);
}
