using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration.AnswerPictures;
using FinancialCopilot.Application.Conversations;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>
/// Change «card-v2»: reads the number of charged columns of a stored comparison card, only from a conversation of the
/// same tenant and actor. A payload that cannot be read counts as an ordinary answer (one credit).
/// </summary>
public sealed class EfCoreAnswerPictureSourceReader(ConversationDbContext dbContext) : IAnswerPictureSourceReader
{
    public async Task<int?> CountComparisonSymbolsAsync(
        Guid tenantId, Guid actorId, Guid messageId, CancellationToken cancellationToken)
    {
        var owned = dbContext.Conversations.AsNoTracking()
            .Where(conversation => conversation.TenantId == tenantId && conversation.ActorId == actorId)
            .Select(conversation => conversation.Id);
        var json = await dbContext.Messages.AsNoTracking()
            .Where(message => message.Id == messageId && owned.Contains(message.ConversationId))
            .Select(message => message.AssistantPayloadJson)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var card = JsonSerializer.Deserialize<AssistantMessagePayload>(json)?.SymbolComparisonCard;
            return card is { IsOverflow: false } && card.ChargedColumns() > 0 ? card.ChargedColumns() : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
