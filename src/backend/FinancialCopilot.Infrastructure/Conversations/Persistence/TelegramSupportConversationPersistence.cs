using FinancialCopilot.Domain.HelpAssistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>Feature 197: one Telegram support chat's hand-over state (<see cref="SupportConversation"/>).</summary>
public sealed class TelegramSupportConversationRow
{
    public Guid Id { get; set; }
    public string BusinessConnectionId { get; set; } = string.Empty;
    public long ChatId { get; set; }
    public string? DisplayName { get; set; }
    public string AiState { get; set; } = nameof(SupportAiState.Active);
    public DateTimeOffset? PausedUntil { get; set; }
    public bool NeedsHuman { get; set; }
    public DateTimeOffset? LastCustomerMessageAt { get; set; }
    public DateTimeOffset? LastHumanReplyAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? WaitingQuestion { get; set; }
    public long? WaitingSourceMessageId { get; set; }
    public DateTimeOffset? WaitingSince { get; set; }

    public SupportConversation ToDomain() =>
        new(Id, BusinessConnectionId, ChatId, DisplayName,
            Enum.TryParse<SupportAiState>(AiState, out var state) ? state : SupportAiState.Active,
            PausedUntil, NeedsHuman, LastCustomerMessageAt, LastHumanReplyAt, CreatedAt, UpdatedAt,
            WaitingQuestionOrNull());

    private SupportWaitingQuestion? WaitingQuestionOrNull() =>
        !string.IsNullOrWhiteSpace(WaitingQuestion) && WaitingSourceMessageId is > 0 && WaitingSince is { } since
            ? SupportWaitingQuestion.Create(WaitingQuestion, WaitingSourceMessageId.Value, since)
            : null;

    public void CopyFrom(SupportConversation conversation)
    {
        Id = conversation.Id;
        BusinessConnectionId = conversation.BusinessConnectionId;
        ChatId = conversation.ChatId;
        DisplayName = conversation.DisplayName;
        AiState = conversation.AiState.ToString();
        PausedUntil = conversation.PausedUntil;
        NeedsHuman = conversation.NeedsHuman;
        LastCustomerMessageAt = conversation.LastCustomerMessageAt;
        LastHumanReplyAt = conversation.LastHumanReplyAt;
        CreatedAt = conversation.CreatedAt;
        UpdatedAt = conversation.UpdatedAt;
        WaitingQuestion = conversation.WaitingQuestion?.Text;
        WaitingSourceMessageId = conversation.WaitingQuestion?.SourceMessageId;
        WaitingSince = conversation.WaitingQuestion?.Since;
    }
}

public sealed class TelegramSupportConversationRowConfiguration : IEntityTypeConfiguration<TelegramSupportConversationRow>
{
    public void Configure(EntityTypeBuilder<TelegramSupportConversationRow> builder)
    {
        builder.ToTable("TelegramSupportConversations");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.BusinessConnectionId).HasMaxLength(SupportConversation.MaximumConnectionIdLength).IsRequired();
        builder.Property(row => row.DisplayName).HasMaxLength(SupportConversation.MaximumDisplayNameLength);
        builder.Property(row => row.AiState).HasMaxLength(32).IsRequired();
        builder.Property(row => row.WaitingQuestion).HasMaxLength(SupportWaitingQuestion.MaximumLength);
        builder.HasIndex(row => new { row.BusinessConnectionId, row.ChatId }).IsUnique();
        builder.HasIndex(row => row.UpdatedAt);
    }
}

public sealed class EfCoreSupportConversationRepository(ConversationDbContext dbContext) : ISupportConversationRepository
{
    public async Task<SupportConversation?> FindAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken) =>
        (await dbContext.TelegramSupportConversations.AsNoTracking()
            .FirstOrDefaultAsync(row => row.BusinessConnectionId == businessConnectionId && row.ChatId == chatId, cancellationToken))
        ?.ToDomain();

    public async Task<SupportConversation?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        (await dbContext.TelegramSupportConversations.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == id, cancellationToken))
        ?.ToDomain();

    public async Task SaveAsync(SupportConversation conversation, CancellationToken cancellationToken)
    {
        var row = await dbContext.TelegramSupportConversations.FirstOrDefaultAsync(item => item.Id == conversation.Id, cancellationToken);
        if (row is null)
        {
            row = new TelegramSupportConversationRow();
            dbContext.TelegramSupportConversations.Add(row);
        }

        row.CopyFrom(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<int> DeleteIdleSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        dbContext.TelegramSupportConversations.Where(row => row.UpdatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}
