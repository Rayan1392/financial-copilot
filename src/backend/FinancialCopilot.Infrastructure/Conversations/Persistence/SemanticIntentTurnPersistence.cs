using FinancialCopilot.Application.AI.SemanticIntent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using NpgsqlTypes;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>
/// Feature 196 task 10.1: one turn the Semantic Intent Layer took part in (design §11). Codes, counts and the question's
/// hash only; never the question text. Kept <see cref="SemanticIntentOptions.TurnLogRetentionDays"/> days.
/// </summary>
public sealed class SemanticIntentTurnRow
{
    public Guid Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset TurnStartedAt { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ConversationId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public string QueryHash { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public bool Shadow { get; set; }
    public string? PackCode { get; set; }
    public string Entry { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int LlmCalls { get; set; }
    public int FailedCalls { get; set; }
    public int Chunks { get; set; }
    public int? InputTokens { get; set; }
    public int? CachedInputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public decimal? EstimatedCostUsd { get; set; }
    public long LatencyMilliseconds { get; set; }
    public bool? SchemaValid { get; set; }
    public int HallucinatedFields { get; set; }
    public int IntentsAsked { get; set; }
    public int IntentsExecuted { get; set; }
    public string? PrimaryIntent { get; set; }
    public string? PrimaryCapability { get; set; }
    public string? FallbackReason { get; set; }
    public bool LowConfidence { get; set; }
}

public sealed class SemanticIntentTurnRowConfiguration : IEntityTypeConfiguration<SemanticIntentTurnRow>
{
    public void Configure(EntityTypeBuilder<SemanticIntentTurnRow> builder)
    {
        builder.ToTable("SemanticIntentTurns");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.TenantId, row.TurnStartedAt });
        builder.HasIndex(row => new { row.ConversationId, row.TurnStartedAt });
        builder.HasIndex(row => row.OccurredAt);
        builder.Property(row => row.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(row => row.QueryHash).HasMaxLength(32).IsRequired();
        foreach (var name in new[] { nameof(SemanticIntentTurnRow.Mode), nameof(SemanticIntentTurnRow.Entry), nameof(SemanticIntentTurnRow.Outcome), nameof(SemanticIntentTurnRow.Path) })
            builder.Property(name).HasMaxLength(32).IsRequired();
        foreach (var name in new[] { nameof(SemanticIntentTurnRow.PackCode), nameof(SemanticIntentTurnRow.PrimaryIntent), nameof(SemanticIntentTurnRow.PrimaryCapability), nameof(SemanticIntentTurnRow.FallbackReason) })
            builder.Property(name).HasMaxLength(64);
        builder.Property(row => row.EstimatedCostUsd).HasPrecision(18, 8);
    }
}

public sealed class EfCoreSemanticIntentTurnStore(ConversationDbContext dbContext) : ISemanticIntentTurnStore
{
    public async Task AddAsync(IReadOnlyList<SemanticIntentTurnEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0) return;
        dbContext.Set<SemanticIntentTurnRow>().AddRange(entries.Select(SemanticIntentTurnMapping.ToRow));
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        dbContext.Set<SemanticIntentTurnRow>().Where(row => row.OccurredAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}

internal static class SemanticIntentTurnMapping
{
    public static SemanticIntentTurnRow ToRow(SemanticIntentTurnEntry entry) => new()
    {
        Id = entry.Id,
        OccurredAt = entry.OccurredAt,
        TurnStartedAt = entry.TurnStartedAt,
        TenantId = entry.TenantId,
        ConversationId = entry.ConversationId,
        CorrelationId = entry.CorrelationId,
        QueryHash = entry.QueryHash,
        Mode = entry.Mode.ToString(),
        Shadow = entry.Shadow,
        PackCode = entry.PackCode,
        Entry = entry.Entry.ToString(),
        Outcome = entry.Outcome.ToString(),
        Path = entry.Path.ToString(),
        LlmCalls = entry.LlmCalls,
        FailedCalls = entry.FailedCalls,
        Chunks = entry.Chunks,
        InputTokens = entry.InputTokens,
        CachedInputTokens = entry.CachedInputTokens,
        OutputTokens = entry.OutputTokens,
        EstimatedCostUsd = entry.EstimatedCostUsd,
        LatencyMilliseconds = entry.LatencyMilliseconds,
        SchemaValid = entry.SchemaValid,
        HallucinatedFields = entry.HallucinatedFields,
        IntentsAsked = entry.IntentsAsked,
        IntentsExecuted = entry.IntentsExecuted,
        PrimaryIntent = entry.PrimaryIntent,
        PrimaryCapability = entry.PrimaryCapability,
        FallbackReason = entry.FallbackReason,
        LowConfidence = entry.LowConfidence
    };

    public static SemanticIntentTurnEntry ToEntry(SemanticIntentTurnRow row) => new(
        row.Id,
        row.OccurredAt,
        row.TurnStartedAt,
        row.TenantId,
        row.ConversationId,
        row.CorrelationId,
        row.QueryHash,
        Enum.TryParse<SemanticIntentMode>(row.Mode, out var mode) ? mode : SemanticIntentMode.Off,
        row.Shadow,
        row.PackCode,
        Enum.TryParse<IntentEntry>(row.Entry, out var entry) ? entry : IntentEntry.Detector,
        Enum.TryParse<SemanticIntentOutcome>(row.Outcome, out var outcome) ? outcome : SemanticIntentOutcome.Off,
        Enum.TryParse<IntentExtractionPath>(row.Path, out var path) ? path : IntentExtractionPath.None,
        row.LlmCalls,
        row.FailedCalls,
        row.Chunks,
        row.InputTokens,
        row.CachedInputTokens,
        row.OutputTokens,
        row.EstimatedCostUsd,
        row.LatencyMilliseconds,
        row.SchemaValid,
        row.HallucinatedFields,
        row.IntentsAsked,
        row.IntentsExecuted,
        row.PrimaryIntent,
        row.PrimaryCapability,
        row.FallbackReason,
        row.LowConfidence);
}

/// <summary>
/// The admin reads of the turn log. The daily summary groups by UTC day, entry, chunked (more than one model call
/// chunk) and shadow; latency percentiles cover turns the model read (path not None). PostgreSQL only.
/// </summary>
public sealed class EfCoreSemanticIntentTurnQueries(ConversationDbContext dbContext) : ISemanticIntentTurnQueries
{
    public async Task<IReadOnlyList<SemanticIntentDailySummaryRow>> GetDailySummaryAsync(
        Guid tenantId, SemanticIntentSummaryQuery query, CancellationToken cancellationToken)
    {
        var from = new DateTimeOffset(query.FromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(query.ToDay.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var parameters = new List<object>
        {
            new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId },
            new NpgsqlParameter("fromUtc", NpgsqlDbType.TimestampTz) { Value = from.UtcDateTime },
            new NpgsqlParameter("toUtc", NpgsqlDbType.TimestampTz) { Value = to.UtcDateTime }
        };
        var conditions = "\"TenantId\" = @tenantId AND \"TurnStartedAt\" >= @fromUtc AND \"TurnStartedAt\" < @toUtc";
        if (query.Entry is { } entry)
        {
            conditions += " AND \"Entry\" = @entry";
            parameters.Add(new NpgsqlParameter("entry", NpgsqlDbType.Varchar) { Value = entry.ToString() });
        }
        if (query.Shadow is { } shadow)
        {
            conditions += " AND \"Shadow\" = @shadow";
            parameters.Add(new NpgsqlParameter("shadow", NpgsqlDbType.Boolean) { Value = shadow });
        }

        // The SQL text is composed from constants only; every value is a parameter.
        var sql = $"""
            SELECT ("TurnStartedAt" AT TIME ZONE 'UTC')::date AS "Day",
                   "Entry",
                   ("Chunks" > 1) AS "Chunked",
                   "Shadow",
                   count(*)::int AS "Turns",
                   coalesce(sum("LlmCalls"), 0)::int AS "LlmCalls",
                   coalesce(sum("FailedCalls"), 0)::int AS "FailedCalls",
                   count(*) FILTER (WHERE "FallbackReason" IS NOT NULL)::int AS "Fallbacks",
                   count(*) FILTER (WHERE "Outcome" = 'FastPath')::int AS "FastPaths",
                   percentile_cont(0.5) WITHIN GROUP (ORDER BY "LatencyMilliseconds") FILTER (WHERE "Path" <> 'None') AS "LatencyP50",
                   percentile_cont(0.95) WITHIN GROUP (ORDER BY "LatencyMilliseconds") FILTER (WHERE "Path" <> 'None') AS "LatencyP95",
                   coalesce(sum("InputTokens"), 0)::bigint AS "InputTokens",
                   coalesce(sum("OutputTokens"), 0)::bigint AS "OutputTokens",
                   coalesce(sum("EstimatedCostUsd"), 0) AS "CostUsd",
                   count(*) FILTER (WHERE "EstimatedCostUsd" IS NULL)::int AS "TurnsWithoutCost",
                   coalesce(sum("HallucinatedFields"), 0)::int AS "HallucinatedFields"
            FROM "SemanticIntentTurns"
            WHERE {conditions}
            GROUP BY 1, 2, 3, 4
            ORDER BY 1 DESC, 2, 3, 4
            """;
        var rows = await dbContext.Database.SqlQueryRaw<SummaryRow>(sql, [.. parameters]).ToListAsync(cancellationToken);
        return rows.Select(row => new SemanticIntentDailySummaryRow(
            DateOnly.FromDateTime(row.Day),
            Enum.TryParse<IntentEntry>(row.Entry, out var parsed) ? parsed : IntentEntry.Detector,
            row.Chunked,
            row.Shadow,
            row.Turns,
            row.LlmCalls,
            row.FailedCalls,
            row.Fallbacks,
            row.FastPaths,
            row.LatencyP50,
            row.LatencyP95,
            row.InputTokens,
            row.OutputTokens,
            row.CostUsd,
            row.TurnsWithoutCost,
            row.HallucinatedFields)).ToArray();
    }

    public async Task<SemanticIntentTurnsPage> GetTurnsAsync(Guid tenantId, SemanticIntentTurnsQuery query, CancellationToken cancellationToken)
    {
        var rows = dbContext.Set<SemanticIntentTurnRow>().AsNoTracking().Where(row => row.TenantId == tenantId);
        if (query.FromUtc is { } from) rows = rows.Where(row => row.TurnStartedAt >= from);
        if (query.ToUtc is { } to) rows = rows.Where(row => row.TurnStartedAt < to);
        if (query.Entry is { } entry) rows = rows.Where(row => row.Entry == entry.ToString());
        if (query.Path is { } path) rows = rows.Where(row => row.Path == path.ToString());
        if (query.Outcome is { } outcome) rows = rows.Where(row => row.Outcome == outcome.ToString());
        if (query.Shadow is { } shadow) rows = rows.Where(row => row.Shadow == shadow);
        if (query.WithFallback is { } fallback) rows = rows.Where(row => (row.FallbackReason != null) == fallback);

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows.OrderByDescending(row => row.TurnStartedAt).ThenByDescending(row => row.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(cancellationToken);
        return new SemanticIntentTurnsPage(page.Select(SemanticIntentTurnMapping.ToEntry).ToArray(), query.Page, query.PageSize, total);
    }

    private sealed class SummaryRow
    {
        public DateTime Day { get; set; }
        public string Entry { get; set; } = string.Empty;
        public bool Chunked { get; set; }
        public bool Shadow { get; set; }
        public int Turns { get; set; }
        public int LlmCalls { get; set; }
        public int FailedCalls { get; set; }
        public int Fallbacks { get; set; }
        public int FastPaths { get; set; }
        public double? LatencyP50 { get; set; }
        public double? LatencyP95 { get; set; }
        public long InputTokens { get; set; }
        public long OutputTokens { get; set; }
        public decimal CostUsd { get; set; }
        public int TurnsWithoutCost { get; set; }
        public int HallucinatedFields { get; set; }
    }
}
