using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;
using FinancialCopilot.Application.Telegram;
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
    int AnswersToday,
    bool HasWaitingQuestion = false);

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

/// <summary>What «ادامهٔ پاسخ خودکار» did with the question that waited while the chat was paused (change answer-on-resume).</summary>
public enum SupportResumeOutcome
{
    NotFound,

    /// <summary>The waiting question was answered and the answer sent in the chat.</summary>
    Answered,

    NothingWaiting,

    /// <summary>The question is older than the history window (60 minutes); the colleague decides.</summary>
    TooOld,

    /// <summary>The chat's daily allowance, the global budget or the flood guard said no; nothing was sent.</summary>
    Limited,

    /// <summary>The support switch is off; nothing was sent.</summary>
    Disabled,

    /// <summary>The customer wrote again (or the chat was paused again) while the answer was prepared; nothing was sent.</summary>
    Superseded,

    SendFailed
}

/// <summary>Feature 197 FR-18: an admin stops or restarts AI in one support chat.</summary>
public sealed class ManageSupportConversation(
    ISupportConversationRepository conversations,
    AnswerTelegramSupportMessage answer,
    ITelegramSupportSender sender,
    HelpAssistantOptions options,
    TimeProvider? timeProvider = null)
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

    /// <summary>
    /// The chat is resumed in every case. Then the question that waited during the pause, if it is fresh, is answered
    /// through the same help path as a live message and sent through the gateway (FR-3..FR-6).
    /// </summary>
    public async Task<SupportResumeOutcome> ResumeAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.FindAsync(id, cancellationToken);
        if (conversation is null)
            return SupportResumeOutcome.NotFound;

        var now = time.GetUtcNow();
        conversation.Resume(now);
        var waiting = conversation.TakeWaitingQuestion(now);
        await conversations.SaveAsync(conversation, cancellationToken);

        return await AnswerWaitingAsync(conversation, waiting, now, cancellationToken);
    }

    private async Task<SupportResumeOutcome> AnswerWaitingAsync(
        SupportConversation conversation, SupportWaitingQuestion? waiting, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (waiting is null)
            return SupportResumeOutcome.NothingWaiting;
        if (!answer.Enabled)
            return SupportResumeOutcome.Disabled;
        if (!waiting.IsFresh(now, options.TelegramSupport.HistoryWindow))
            return SupportResumeOutcome.TooOld;

        var lastCustomerMessageAt = conversation.LastCustomerMessageAt;
        var result = await answer.AnswerWaitingAsync(conversation, waiting, cancellationToken);
        switch (result.Status)
        {
            case TelegramSupportStatuses.Disabled:
                return SupportResumeOutcome.Disabled;
            case TelegramSupportStatuses.Limited:
                return SupportResumeOutcome.Limited;
            case TelegramSupportStatuses.Answered when result.Messages.Count > 0:
                break;
            default:
                // Invalid, or already answered by a concurrent request: nothing to send from here.
                return SupportResumeOutcome.NothingWaiting;
        }

        // Order and races: a newer customer message is answered by the live path (its history holds this one); a new
        // pause means a colleague took over. Either way this answer is not sent.
        var fresh = await conversations.FindAsync(conversation.Id, cancellationToken);
        if (fresh is null
            || fresh.LastCustomerMessageAt > lastCustomerMessageAt
            || !fresh.CanAutoReply(time.GetUtcNow()))
            return SupportResumeOutcome.Superseded;

        foreach (var reply in result.Messages.OrderBy(item => item.PartNumber))
        {
            var key = TelegramSupportReplyKeys.For(conversation.BusinessConnectionId, conversation.ChatId, waiting.SourceMessageId, reply.PartNumber);
            var sent = await sender.SendSupportMessageAsync(conversation.BusinessConnectionId, conversation.ChatId, reply, key, cancellationToken);
            if (!sent.Succeeded)
                return SupportResumeOutcome.SendFailed;
        }

        return SupportResumeOutcome.Answered;
    }
}
