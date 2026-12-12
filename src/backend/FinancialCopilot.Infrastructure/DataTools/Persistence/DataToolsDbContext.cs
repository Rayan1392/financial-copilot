using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.DataTools.Persistence;

/// <summary>
/// Feature 204: MCP Clients and their call audit. Separate from market data so the MCP host can write its audit while
/// reading market data through a read-only connection.
/// </summary>
public sealed class DataToolsDbContext(DbContextOptions<DataToolsDbContext> options) : DbContext(options)
{
    public DbSet<McpClientRow> McpClients => Set<McpClientRow>();

    public DbSet<McpToolCallRow> McpToolCalls => Set<McpToolCallRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(DataToolsDbContext).Assembly,
            type => type.Namespace == typeof(DataToolsDbContext).Namespace);
}

public sealed class McpClientRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Profile { get; set; } = string.Empty;

    /// <summary>SHA-256 of the token; the token itself is never stored.</summary>
    public byte[] TokenHash { get; set; } = [];

    public string TokenPrefix { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public int RequestsPerMinute { get; set; }
    public int CallsPerDay { get; set; }
    public int MaxConcurrent { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

public sealed class McpToolCallRow
{
    public long Id { get; set; }
    public Guid ClientId { get; set; }
    public string Tool { get; set; } = string.Empty;
    public string ArgumentSummary { get; set; } = string.Empty;
    public DateTimeOffset CalledAt { get; set; }
    public int DurationMs { get; set; }
    public int? Rows { get; set; }
    public string Outcome { get; set; } = string.Empty;
    public string? ErrorCode { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class McpClientRowConfiguration : IEntityTypeConfiguration<McpClientRow>
{
    public void Configure(EntityTypeBuilder<McpClientRow> builder)
    {
        builder.ToTable("McpClients");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Name).HasMaxLength(100).IsRequired();
        builder.Property(row => row.Profile).HasMaxLength(40).IsRequired();
        builder.Property(row => row.TokenHash).HasMaxLength(32).IsRequired();
        builder.Property(row => row.TokenPrefix).HasMaxLength(16).IsRequired();
        builder.Property(row => row.CreatedBy).HasMaxLength(200).IsRequired();
        builder.Property(row => row.RevokedBy).HasMaxLength(200);
        builder.HasIndex(row => row.TokenHash).IsUnique();
    }
}

public sealed class McpToolCallRowConfiguration : IEntityTypeConfiguration<McpToolCallRow>
{
    public void Configure(EntityTypeBuilder<McpToolCallRow> builder)
    {
        builder.ToTable("McpToolCalls");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).UseIdentityByDefaultColumn();
        builder.Property(row => row.Tool).HasMaxLength(60).IsRequired();
        builder.Property(row => row.ArgumentSummary).HasMaxLength(1_000).IsRequired();
        builder.Property(row => row.Outcome).HasMaxLength(20).IsRequired();
        builder.Property(row => row.ErrorCode).HasMaxLength(60);
        builder.Property(row => row.CorrelationId).HasMaxLength(64).IsRequired();
        builder.HasIndex(row => new { row.ClientId, row.CalledAt });
        builder.HasIndex(row => row.CalledAt);
    }
}

public sealed class DataToolsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<DataToolsDbContext>
{
    public DataToolsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("FINANCIAL_COPILOT_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "FINANCIAL_COPILOT_CONNECTION_STRING must be set for DataToolsDbContext design-time operations.");
        return new DataToolsDbContext(new DbContextOptionsBuilder<DataToolsDbContext>().UseNpgsql(connectionString).Options);
    }
}
