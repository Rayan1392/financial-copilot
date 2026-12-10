using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Domain.HelpAssistant;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Administration;

/// <summary>Feature 197 FR-18: the Telegram support chats for the admin tab.</summary>
public sealed class EfCoreAdminTelegramSupportQueries(ConversationDbContext conversations) : IAdminTelegramSupportQueries
{
    private static readonly string Active = nameof(SupportAiState.Active);
    private static readonly string PausedByHumanReply = nameof(SupportAiState.PausedByHumanReply);

    public async Task<SupportConversationPage> GetPageAsync(
        SupportConversationQuery query, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = conversations.TelegramSupportConversations.AsNoTracking();
        if (query.State == SupportConversationStateFilter.Active)
            rows = rows.Where(row => row.AiState == Active || (row.AiState == PausedByHumanReply && row.PausedUntil <= now));
        if (query.State == SupportConversationStateFilter.Paused)
            rows = rows.Where(row => !(row.AiState == Active || (row.AiState == PausedByHumanReply && row.PausedUntil <= now)));
        if (query.NeedsHuman is { } needsHuman)
            rows = rows.Where(row => row.NeedsHuman == needsHuman);

        var total = await rows.CountAsync(cancellationToken);
        var needsHumanCount = await conversations.TelegramSupportConversations.AsNoTracking().CountAsync(row => row.NeedsHuman, cancellationToken);
        var dayStart = SupportConversationRules.TehranDayStart(now);
        var page = await rows
            .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(row => new
            {
                Row = row,
                AnswersToday = conversations.HelpAssistantInteractions.Count(item =>
                    item.ConversationKey == "tg-support:" + row.BusinessConnectionId + ":" + row.ChatId.ToString()
                    && item.CreatedAt >= dayStart && HelpOutcomes.Answers.Contains(item.Outcome))
            })
            .ToArrayAsync(cancellationToken);

        var items = page.Select(item =>
        {
            var conversation = item.Row.ToDomain();
            var state = conversation.CanAutoReply(now) ? SupportAiState.Active : conversation.AiState;
            return new SupportConversationItem(conversation.Id, conversation.DisplayName, state,
                state == SupportAiState.PausedByHumanReply ? conversation.PausedUntil : null, conversation.NeedsHuman,
                conversation.LastCustomerMessageAt, conversation.LastHumanReplyAt, conversation.UpdatedAt, item.AnswersToday,
                conversation.WaitingQuestion is not null);
        }).ToArray();
        return new SupportConversationPage(items, query.Page, query.PageSize, total,
            total == 0 ? 0 : (int)Math.Ceiling(total / (double)query.PageSize), needsHumanCount);
    }
}
