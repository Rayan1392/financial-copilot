using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

public sealed class ConversationDbContext(DbContextOptions<ConversationDbContext> options) : DbContext(options)
{
    public DbSet<ChartLayoutRow> ChartLayouts => Set<ChartLayoutRow>();
    public DbSet<ConversationRow> Conversations => Set<ConversationRow>();

    public DbSet<MessageRow> Messages => Set<MessageRow>();
    public DbSet<ConversationTaskStateRow> ConversationTaskStates => Set<ConversationTaskStateRow>();

    /// <summary>Feature 194: the help assistant's stored exchanges.</summary>
    public DbSet<HelpAssistantInteractionRow> HelpAssistantInteractions => Set<HelpAssistantInteractionRow>();

    /// <summary>Feature 196: stored inputs of option selection answers, for recalculation (design §8.7).</summary>
    public DbSet<OptionSelectionSnapshotRow> OptionSelectionSnapshots => Set<OptionSelectionSnapshotRow>();

    /// <summary>Feature 196 task 10.1: the Semantic Intent Layer's turn log behind the admin tab.</summary>
    public DbSet<SemanticIntentTurnRow> SemanticIntentTurns => Set<SemanticIntentTurnRow>();
    /// <summary>Feature 197: hand-over state of the Telegram support chats.</summary>
    public DbSet<TelegramSupportConversationRow> TelegramSupportConversations => Set<TelegramSupportConversationRow>();

    /// <summary>Feature 210: how many pages of each filter answer its owner opened.</summary>
    public DbSet<ScreenResultSnapshotRow> ScreenResultSnapshots => Set<ScreenResultSnapshotRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ConversationDbContext).Assembly,
            type => type.Namespace == typeof(ConversationDbContext).Namespace);
}
