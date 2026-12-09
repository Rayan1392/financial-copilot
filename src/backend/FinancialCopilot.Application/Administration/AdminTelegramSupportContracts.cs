using FinancialCopilot.Domain.HelpAssistant;

namespace FinancialCopilot.Application.Administration;

/// <summary>Feature 197 FR-18: the admin tab «پشتیبانی تلگرام» — which chats AI answers, which need a human.</summary>
public enum SupportConversationStateFilter
{
    Active,
    Paused
}

public sealed record SupportConversationQuery(
    int Page,
    int PageSize,
    SupportConversationStateFilter? State = null,
    bool? NeedsHuman = null);

public sealed record SupportConversationItem(
    Guid Id,
    string? DisplayName,
    SupportAiState State,
    DateTimeOffset? PausedUntil,
    bool NeedsHuman,
    DateTimeOffset? LastCustomerMessageAt,
    DateTimeOffset? LastHumanReplyAt,
    DateTimeOffset UpdatedAt,
    int AnswersToday);

public sealed record SupportConversationPage(
    IReadOnlyList<SupportConversationItem> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int NeedsHumanCount);

public interface IAdminTelegramSupportQueries
{
    /// <summary>Newest activity first. A human pause that has ended counts as active.</summary>
    Task<SupportConversationPage> GetPageAsync(SupportConversationQuery query, DateTimeOffset now, CancellationToken cancellationToken);
}

public static class SupportConversationRules
{
    public static readonly int[] AllowedPageSizes = [20, 50];

    public static IReadOnlyList<KeyValuePair<string, string>> Validate(SupportConversationQuery query)
    {
        var errors = new List<KeyValuePair<string, string>>();
        if (query.Page is < 1 or > 100_000)
            errors.Add(new("page", "Page must be between 1 and 100000."));
        if (!AllowedPageSizes.Contains(query.PageSize))
            errors.Add(new("pageSize", "Page size must be 20 or 50."));
        return errors;
    }

    /// <summary>Start of today in Tehran (UTC+3:30, no daylight saving), as the allowance counts days.</summary>
    public static DateTimeOffset TehranDayStart(DateTimeOffset now)
    {
        var tehran = now.ToOffset(TimeSpan.FromHours(3.5));
        return new DateTimeOffset(tehran.Date, TimeSpan.FromHours(3.5)).ToUniversalTime();
    }
}

/// <summary>Feature 197 FR-18: an admin stops or restarts AI in one support chat.</summary>
public sealed class ManageSupportConversation(ISupportConversationRepository conversations, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;

    /// <summary>False when the conversation does not exist.</summary>
    public async Task<bool> PauseAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.FindAsync(id, cancellationToken);
        if (conversation is null)
            return false;
        conversation.Pause(time.GetUtcNow());
        await conversations.SaveAsync(conversation, cancellationToken);
        return true;
    }

    public async Task<bool> ResumeAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.FindAsync(id, cancellationToken);
        if (conversation is null)
            return false;
        conversation.Resume(time.GetUtcNow());
        await conversations.SaveAsync(conversation, cancellationToken);
        return true;
    }
}
