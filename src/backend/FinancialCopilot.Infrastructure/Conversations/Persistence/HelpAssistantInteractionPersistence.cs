using FinancialCopilot.Application.AI.HelpAssistant;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>Feature 194 FR-10: one stored exchange of the help assistant (kept <c>RetentionDays</c> days).</summary>
public sealed class HelpAssistantInteractionRow
{
    public Guid Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string UserKeyHash { get; set; } = string.Empty;
    public string Question { get; set; } = string.Empty;
    public int HistoryCount { get; set; }
    public string Answer { get; set; } = string.Empty;
    public string? Disposition { get; set; }
    public string Outcome { get; set; } = string.Empty;
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public bool UsedFallback { get; set; }
    public string CorpusHash { get; set; } = string.Empty;
    public int InputTokens { get; set; }
    public int CachedInputTokens { get; set; }
    public int OutputTokens { get; set; }
    public long LatencyMilliseconds { get; set; }

    /// <summary>Null = no feedback; true = 👍, false = 👎.</summary>
    public bool? Helpful { get; set; }

    /// <summary>The asking user (change admin-review); null on rows written before it.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Pages the answer linked to, joined by <see cref="PagePathSeparator"/>; null when none.</summary>
    public string? PagePaths { get; set; }

    /// <summary>Model calls made for the exchange (retries and fallback included); 0 when no call was made.</summary>
    public int Attempts { get; set; }

    /// <summary>Sanitized failure reason, e.g. <c>http_403:unsupported_country_region_territory</c>.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Feature 197: the channel conversation (Telegram support); null on website rows.</summary>
    public string? ConversationKey { get; set; }

    /// <summary>Feature 197: the channel's message id; one stored exchange per conversation and message.</summary>
    public long? SourceMessageId { get; set; }

    public const int ConversationKeyMaxLength = 260;
    public const char PagePathSeparator = '|';
    public const int PagePathsMaxLength = 500;
    public const int FailureReasonMaxLength = 100;

    public static string? JoinPagePaths(IReadOnlyList<string>? paths)
    {
        if (paths is null || paths.Count == 0) return null;
        var joined = string.Join(PagePathSeparator, paths.Distinct(StringComparer.Ordinal));
        if (joined.Length <= PagePathsMaxLength) return joined;
        var cut = joined.LastIndexOf(PagePathSeparator, PagePathsMaxLength);
        return cut > 0 ? joined[..cut] : null;
    }

    public static IReadOnlyList<string> SplitPagePaths(string? value) =>
        string.IsNullOrEmpty(value) ? [] : value.Split(PagePathSeparator, StringSplitOptions.RemoveEmptyEntries);
}

public sealed class HelpAssistantInteractionRowConfiguration : IEntityTypeConfiguration<HelpAssistantInteractionRow>
{
    public void Configure(EntityTypeBuilder<HelpAssistantInteractionRow> builder)
    {
        builder.ToTable("HelpAssistantInteractions");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.CreatedAt);
        builder.Property(row => row.Channel).HasMaxLength(20);
        builder.Property(row => row.UserKeyHash).HasMaxLength(64);
        builder.Property(row => row.Question).HasMaxLength(2000);
        builder.Property(row => row.Answer).HasMaxLength(2000);
        builder.Property(row => row.Disposition).HasMaxLength(20);
        builder.Property(row => row.Outcome).HasMaxLength(40);
        builder.Property(row => row.Provider).HasMaxLength(40);
        builder.Property(row => row.Model).HasMaxLength(100);
        builder.Property(row => row.CorpusHash).HasMaxLength(20);
        builder.Property(row => row.PagePaths).HasMaxLength(HelpAssistantInteractionRow.PagePathsMaxLength);
        builder.Property(row => row.FailureReason).HasMaxLength(HelpAssistantInteractionRow.FailureReasonMaxLength);
        builder.Property(row => row.Attempts).HasDefaultValue(0);
        builder.HasIndex(row => new { row.UserId, row.CreatedAt });
        builder.Property(row => row.ConversationKey).HasMaxLength(HelpAssistantInteractionRow.ConversationKeyMaxLength);
        builder.HasIndex(row => new { row.ConversationKey, row.CreatedAt });
        builder.HasIndex(row => new { row.ConversationKey, row.SourceMessageId })
            .IsUnique()
            .HasFilter("\"SourceMessageId\" IS NOT NULL")
            .HasDatabaseName("IX_HelpAssistantInteractions_ConversationKey_SourceMessageId_Unique");
    }
}

public sealed class EfCoreHelpAssistantInteractionLog(ConversationDbContext dbContext) : IHelpAssistantInteractionLog
{
    public async Task AddAsync(HelpAssistantInteraction interaction, CancellationToken cancellationToken)
    {
        dbContext.HelpAssistantInteractions.Add(new HelpAssistantInteractionRow
        {
            Id = interaction.Id,
            CreatedAt = interaction.CreatedAt,
            Channel = interaction.Channel,
            UserKeyHash = interaction.UserKeyHash,
            Question = Cap(interaction.Question),
            HistoryCount = interaction.HistoryCount,
            Answer = Cap(interaction.Answer),
            Disposition = interaction.Disposition?.ToString(),
            Outcome = interaction.Outcome,
            Provider = interaction.Provider,
            Model = interaction.Model is { Length: > 100 } model ? model[..100] : interaction.Model,
            UsedFallback = interaction.UsedFallback,
            CorpusHash = interaction.CorpusHash,
            InputTokens = interaction.InputTokens,
            CachedInputTokens = interaction.CachedInputTokens,
            OutputTokens = interaction.OutputTokens,
            LatencyMilliseconds = interaction.LatencyMilliseconds,
            UserId = interaction.UserId,
            PagePaths = HelpAssistantInteractionRow.JoinPagePaths(interaction.PagePaths),
            Attempts = interaction.Attempts,
            FailureReason = interaction.FailureReason is { Length: > HelpAssistantInteractionRow.FailureReasonMaxLength } reason
                ? reason[..HelpAssistantInteractionRow.FailureReasonMaxLength]
                : interaction.FailureReason,
            ConversationKey = interaction.ConversationKey,
            SourceMessageId = interaction.SourceMessageId
        });
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (interaction.SourceMessageId is not null && exception.InnerException is PostgresException
                   { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.ChangeTracker.Clear();
            throw new HelpInteractionDuplicateException(exception);
        }
    }

    public async Task<HelpAssistantInteraction?> FindBySourceAsync(
        string conversationKey, long sourceMessageId, CancellationToken cancellationToken)
    {
        var row = await dbContext.HelpAssistantInteractions.AsNoTracking()
            .Where(item => item.ConversationKey == conversationKey && item.SourceMessageId == sourceMessageId)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToInteraction(row);
    }

    public async Task<IReadOnlyList<HelpAssistantInteraction>> RecentAnsweredAsync(
        string conversationKey, DateTimeOffset since, int maxExchanges, CancellationToken cancellationToken)
    {
        if (maxExchanges <= 0)
            return [];
        var rows = await dbContext.HelpAssistantInteractions.AsNoTracking()
            .Where(item => item.ConversationKey == conversationKey && item.CreatedAt >= since && HelpOutcomes.Answers.Contains(item.Outcome))
            .OrderByDescending(item => item.CreatedAt)
            .Take(maxExchanges)
            .ToListAsync(cancellationToken);
        return rows.OrderBy(item => item.CreatedAt).Select(ToInteraction).ToArray();
    }

    private static HelpAssistantInteraction ToInteraction(HelpAssistantInteractionRow row) =>
        new(row.Id, row.CreatedAt, row.Channel, row.UserKeyHash, row.Question, row.HistoryCount, row.Answer,
            Enum.TryParse<HelpDisposition>(row.Disposition, out var disposition) ? disposition : null,
            row.Outcome, row.Provider, row.Model, row.UsedFallback, row.CorpusHash, row.InputTokens, row.CachedInputTokens,
            row.OutputTokens, row.LatencyMilliseconds, row.UserId, HelpAssistantInteractionRow.SplitPagePaths(row.PagePaths),
            row.Attempts, row.FailureReason, row.ConversationKey, row.SourceMessageId);

    public async Task<bool> SetFeedbackAsync(Guid interactionId, string userKeyHash, bool helpful, CancellationToken cancellationToken) =>
        await dbContext.HelpAssistantInteractions
            .Where(row => row.Id == interactionId && row.UserKeyHash == userKeyHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Helpful, helpful), cancellationToken) > 0;

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        dbContext.HelpAssistantInteractions.Where(row => row.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    private static string Cap(string value) => value.Length > 2000 ? value[..2000] : value;
}
