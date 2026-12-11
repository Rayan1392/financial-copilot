using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Infrastructure.DataTools.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.DataTools;

public sealed class EfMcpClientStore(DataToolsDbContext dbContext) : IMcpClientStore
{
    public async Task AddAsync(McpClient client, byte[] tokenHash, CancellationToken cancellationToken)
    {
        dbContext.McpClients.Add(new McpClientRow
        {
            Id = client.Id,
            Name = client.Name,
            Profile = client.Profile,
            TokenHash = tokenHash,
            TokenPrefix = client.TokenPrefix,
            CreatedAt = client.CreatedAt,
            CreatedBy = client.CreatedBy,
            ExpiresAt = client.ExpiresAt,
            RequestsPerMinute = client.RequestsPerMinute,
            CallsPerDay = client.CallsPerDay,
            MaxConcurrent = client.MaxConcurrent
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<McpClient?> FindByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        var row = await dbContext.McpClients.AsNoTracking()
            .FirstOrDefaultAsync(client => client.TokenHash == tokenHash, cancellationToken);
        return row is null ? null : Map(row);
    }

    public async Task<IReadOnlyList<McpClient>> ListAsync(CancellationToken cancellationToken) =>
        (await dbContext.McpClients.AsNoTracking().OrderByDescending(client => client.CreatedAt).ToListAsync(cancellationToken))
        .Select(Map)
        .ToList();

    public async Task<bool> RevokeAsync(Guid id, string revokedBy, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = await dbContext.McpClients.FirstOrDefaultAsync(client => client.Id == id, cancellationToken);
        if (row is null)
            return false;
        if (row.RevokedAt is null)
        {
            row.RevokedAt = at.ToUniversalTime();
            row.RevokedBy = revokedBy;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public Task TouchAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
        dbContext.McpClients.Where(client => client.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(client => client.LastUsedAt, at.ToUniversalTime()), cancellationToken);

    private static McpClient Map(McpClientRow row) => new(
        row.Id, row.Name, row.Profile, row.TokenPrefix, row.CreatedAt, row.CreatedBy, row.ExpiresAt, row.RevokedAt,
        row.RevokedBy, row.RequestsPerMinute, row.CallsPerDay, row.MaxConcurrent, row.LastUsedAt);
}

public sealed class EfMcpCallAudit(DataToolsDbContext dbContext) : IMcpCallAudit
{
    public const int MaxPageSize = 100;

    public async Task WriteAsync(McpToolCallRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        dbContext.McpToolCalls.Add(new McpToolCallRow
        {
            ClientId = record.ClientId,
            Tool = Cut(record.Tool, 60),
            ArgumentSummary = Cut(record.ArgumentSummary, 1_000),
            CalledAt = record.CalledAt.ToUniversalTime(),
            DurationMs = record.DurationMs,
            Rows = record.Rows,
            Outcome = Cut(record.Outcome, 20),
            ErrorCode = record.ErrorCode is null ? null : Cut(record.ErrorCode, 60),
            CorrelationId = Cut(record.CorrelationId, 64)
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    public Task<int> CountSinceAsync(Guid clientId, DateTimeOffset since, CancellationToken cancellationToken) =>
        dbContext.McpToolCalls.AsNoTracking()
            .CountAsync(call => call.ClientId == clientId && call.CalledAt >= since.ToUniversalTime(), cancellationToken);

    public async Task<McpCallPage> ListAsync(McpCallQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var calls = dbContext.McpToolCalls.AsNoTracking();
        if (query.ClientId is { } clientId)
            calls = calls.Where(call => call.ClientId == clientId);
        if (!string.IsNullOrWhiteSpace(query.Tool))
            calls = calls.Where(call => call.Tool == query.Tool);
        if (!string.IsNullOrWhiteSpace(query.Outcome))
            calls = calls.Where(call => call.Outcome == query.Outcome);
        if (query.From is { } from)
            calls = calls.Where(call => call.CalledAt >= from.ToUniversalTime());
        if (query.To is { } to)
            calls = calls.Where(call => call.CalledAt < to.ToUniversalTime());

        var total = await calls.CountAsync(cancellationToken);
        var rows = await calls.OrderByDescending(call => call.CalledAt).ThenByDescending(call => call.Id)
            .Skip((page - 1) * size).Take(size)
            .ToListAsync(cancellationToken);
        var clientIds = rows.Select(row => row.ClientId).Distinct().ToList();
        var names = await dbContext.McpClients.AsNoTracking().Where(client => clientIds.Contains(client.Id))
            .ToDictionaryAsync(client => client.Id, client => client.Name, cancellationToken);
        return new McpCallPage(
            rows.Select(row => new McpToolCall(row.Id, row.ClientId, names.GetValueOrDefault(row.ClientId, "?"), row.Tool,
                row.ArgumentSummary, row.CalledAt, row.DurationMs, row.Rows, row.Outcome, row.ErrorCode, row.CorrelationId)).ToList(),
            total, page, size);
    }

    public Task<int> PurgeOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        dbContext.McpToolCalls.Where(call => call.CalledAt < cutoff.ToUniversalTime()).ExecuteDeleteAsync(cancellationToken);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
