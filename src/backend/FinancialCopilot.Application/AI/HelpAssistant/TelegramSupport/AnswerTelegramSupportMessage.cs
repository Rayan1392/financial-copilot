using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.HelpAssistant;

namespace FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;

/// <summary>
/// Feature 197 use case «پاسخ به پیام پشتیبانی تلگرام»: the Telegram support channel's adapter logic in front of the one
/// shared help assistant. It decides whether AI may answer in the chat (hand-over, non-text, duplicates, flood guard),
/// gives the shared <see cref="AskHelpAssistant"/> the chat's own recent exchanges as context and renders its answer for
/// Telegram. It has no prompt, corpus, model or answer logic of its own (zero duplication) and touches no credits.
/// </summary>
public sealed class AnswerTelegramSupportMessage(
    HelpAssistantOptions options,
    AskHelpAssistant helper,
    IHelpCorpus corpus,
    IHelpAssistantInteractionLog log,
    ISupportConversationRepository conversations,
    TelegramSupportBurstGuard burst,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private HelpAssistantTelegramSupportOptions Support => options.TelegramSupport;

    public bool Enabled => Support.Enabled;

    public async Task<TelegramSupportMessageResult> HandleAsync(TelegramSupportMessageRequest request, CancellationToken cancellationToken)
    {
        if (!Support.Enabled)
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Disabled);
        if (!IsWellFormed(request))
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Invalid);
        // FR-6 / loop prevention: what our bot sent for the account is never answered.
        if (request.Author == TelegramSupportAuthor.Bot)
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Ignored);

        var now = time.GetUtcNow();
        var conversation = await conversations.FindAsync(request.BusinessConnectionId, request.ChatId, cancellationToken)
            ?? SupportConversation.Start(request.BusinessConnectionId, request.ChatId, null, now);

        if (request.Author == TelegramSupportAuthor.HumanAgent)
        {
            conversation.RecordHumanReply(Support.HumanReplyPause, now);
            await conversations.SaveAsync(conversation, cancellationToken);
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Paused);
        }

        conversation.RecordCustomerMessage(request.DisplayName, now);
        if (!conversation.CanAutoReply(now))
        {
            // Change answer-on-resume: keep the newest unanswered text so «ادامهٔ پاسخ خودکار» can answer it;
            // a photo, voice, file or sticker is for a human, and the older text no longer is the customer's last word.
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                conversation.ClearWaitingQuestion(now);
                conversation.MarkNeedsHuman(now);
            }
            else
            {
                conversation.RememberWaitingQuestion(request.Text, request.MessageIds.Max(), now);
            }

            return await SilentAsync(conversation, TelegramSupportStatuses.Paused, cancellationToken);
        }

        // AI handles this newer message; its 60-minute history covers anything that waited.
        conversation.ClearWaitingQuestion(now);

        // Gate A Q4: a photo, voice, file or sticker is for a human; no AI reply.
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            conversation.MarkNeedsHuman(now);
            return await SilentAsync(conversation, TelegramSupportStatuses.NeedsHuman, cancellationToken);
        }

        var step = await AnswerStepAsync(conversation.ConversationKey, request.Text, request.MessageIds.Max(), now, cancellationToken);
        if (step.NeedsHuman)
            conversation.MarkNeedsHuman(now);
        await conversations.SaveAsync(conversation, cancellationToken);
        return step.Result;
    }

    /// <summary>
    /// Change answer-on-resume: answers a question that waited while the chat was paused, through the same step as a
    /// live message (same helper, history, limits and dedupe). The caller has already resumed the chat and taken the
    /// question. Only the «needs human» mark is written back, on a fresh copy, so a message that arrived meanwhile is
    /// not overwritten.
    /// </summary>
    public async Task<TelegramSupportMessageResult> AnswerWaitingAsync(
        SupportConversation conversation, SupportWaitingQuestion waiting, CancellationToken cancellationToken)
    {
        if (!Support.Enabled)
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Disabled);
        var now = time.GetUtcNow();
        var step = await AnswerStepAsync(conversation.ConversationKey, waiting.Text, waiting.SourceMessageId, now, cancellationToken);
        if (step.NeedsHuman && await conversations.FindAsync(conversation.Id, cancellationToken) is { } fresh)
        {
            fresh.MarkNeedsHuman(now);
            await conversations.SaveAsync(fresh, cancellationToken);
        }

        return step.Result;
    }

    /// <summary>The one answer step shared by a live message and a resumed waiting question.</summary>
    private async Task<(TelegramSupportMessageResult Result, bool NeedsHuman)> AnswerStepAsync(
        string key, string text, long sourceMessageId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await log.FindBySourceAsync(key, sourceMessageId, cancellationToken) is { } stored)
            return (Rendered(TelegramSupportStatuses.Duplicate, stored.Answer, stored.PagePaths), false);

        if (!burst.TryTake(key, Support.BurstPerMinute, now))
            return (TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Limited), false);

        var history = await HistoryAsync(key, now, cancellationToken);
        HelpAskResult result;
        try
        {
            result = await helper.AskAsync(
                new HelpAskRequest(HelpAsker.Conversation(key), HelpChannels.TelegramSupport, Newest(text), history, sourceMessageId),
                cancellationToken);
        }
        catch (HelpQuestionRejectedException)
        {
            return (TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Invalid), false);
        }
        catch (HelpInteractionDuplicateException)
        {
            // A concurrent request stored the same message first; send nothing twice.
            return (TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Duplicate), false);
        }

        // FR-6/FR-10: no guide answer, a limit or a failure leaves the question for a human; AI keeps answering later ones.
        var needsHuman = result.Disposition is null or HelpDisposition.NotInGuide;
        var status = result.Limit is not null ? TelegramSupportStatuses.Limited : TelegramSupportStatuses.Answered;
        return (new TelegramSupportMessageResult(status, Render(result.Answer, result.Links)), needsHuman);
    }

    private async Task<TelegramSupportMessageResult> SilentAsync(
        SupportConversation conversation, string status, CancellationToken cancellationToken)
    {
        await conversations.SaveAsync(conversation, cancellationToken);
        return TelegramSupportMessageResult.Silent(status);
    }

    /// <summary>FR-8: this chat's answered exchanges inside the window; never another chat's.</summary>
    private async Task<IReadOnlyList<HelpTurn>> HistoryAsync(string key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var exchanges = Math.Max(0, options.MaxHistoryMessages / 2);
        if (exchanges == 0)
            return [];
        var rows = await log.RecentAnsweredAsync(key, now - Support.HistoryWindow, exchanges, cancellationToken);
        return rows
            .SelectMany(row => new[] { new HelpTurn(HelpRole.User, row.Question), new HelpTurn(HelpRole.Assistant, row.Answer) })
            .ToArray();
    }

    /// <summary>FR-15: joined messages longer than the question limit keep their newest part.</summary>
    private string Newest(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= options.MaxQuestionLength ? trimmed : trimmed[^options.MaxQuestionLength..].Trim();
    }

    private TelegramSupportMessageResult Rendered(string status, string answer, IReadOnlyList<string>? paths)
    {
        var view = corpus.Read();
        var links = (paths ?? [])
            .Where(view.IsKnownRoute)
            .Select(path => new HelpLink(view.RouteLabels[path], path))
            .ToArray();
        return new TelegramSupportMessageResult(status, Render(answer, links));
    }

    private IReadOnlyList<TelegramSupportReply> Render(string answer, IReadOnlyList<HelpLink> links)
    {
        var view = corpus.Read();
        return TelegramHelpAnswerRenderer.Render(answer, links, view.IsKnownRoute, Support.PublicSiteUrl);
    }

    private static bool IsWellFormed(TelegramSupportMessageRequest request) =>
        !string.IsNullOrWhiteSpace(request.BusinessConnectionId)
        && request.BusinessConnectionId.Length <= SupportConversation.MaximumConnectionIdLength
        && request.ChatId != 0
        && request.MessageIds is { Count: > 0 }
        && request.MessageIds.All(id => id > 0);
}

/// <summary>
/// Feature 197 FR-17: at most N AI answers per chat per minute, a guard against loops and floods. In process memory like
/// the helper's other counters; empty entries are dropped so the map stays small.
/// </summary>
public sealed class TelegramSupportBurstGuard
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly Dictionary<string, Queue<DateTimeOffset>> calls = new(StringComparer.Ordinal);
    private readonly object gate = new();

    public bool TryTake(string key, int perMinute, DateTimeOffset now)
    {
        lock (gate)
        {
            if (calls.Count > 10_000)
                Prune(now);
            if (!calls.TryGetValue(key, out var queue))
                calls[key] = queue = new Queue<DateTimeOffset>();
            while (queue.Count > 0 && now - queue.Peek() >= Window)
                queue.Dequeue();
            if (queue.Count >= perMinute)
                return false;
            queue.Enqueue(now);
            return true;
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var key in calls.Where(pair => pair.Value.Count == 0 || now - pair.Value.Last() >= Window).Select(pair => pair.Key).ToArray())
            calls.Remove(key);
    }
}
