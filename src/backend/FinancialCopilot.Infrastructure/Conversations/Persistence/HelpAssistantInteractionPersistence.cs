using FinancialCopilot.Application.AI.HelpAssistant;
using Microsoft.EntityFrameworkCore;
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
            LatencyMilliseconds = interaction.LatencyMilliseconds
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SetFeedbackAsync(Guid interactionId, string userKeyHash, bool helpful, CancellationToken cancellationToken) =>
        await dbContext.HelpAssistantInteractions
            .Where(row => row.Id == interactionId && row.UserKeyHash == userKeyHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Helpful, helpful), cancellationToken) > 0;

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        dbContext.HelpAssistantInteractions.Where(row => row.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    private static string Cap(string value) => value.Length > 2000 ? value[..2000] : value;
}
