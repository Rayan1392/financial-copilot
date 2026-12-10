namespace FinancialCopilot.Domain.HelpAssistant;

/// <summary>Whether AI may answer in a Telegram support chat (Feature 197).</summary>
public enum SupportAiState
{
    Active,

    /// <summary>A human agent wrote in the chat; AI is quiet until <see cref="SupportConversation.PausedUntil"/>.</summary>
    PausedByHumanReply,

    /// <summary>An admin stopped AI in the chat; only an admin resumes it.</summary>
    PausedByAdmin
}

/// <summary>
/// One customer's chat with the official support account through a Telegram Business connection (Feature 197). It owns
/// the hand-over rule: AI answers only while <see cref="CanAutoReply"/>; a human agent's message pauses AI for a while,
/// an admin can pause and resume. The conversation key scopes history, allowance and dedupe, so chats never mix.
/// </summary>
public sealed class SupportConversation
{
    public const int MaximumConnectionIdLength = 200;
    public const int MaximumDisplayNameLength = 200;

    public SupportConversation(
        Guid id,
        string businessConnectionId,
        long chatId,
        string? displayName,
        SupportAiState aiState,
        DateTimeOffset? pausedUntil,
        bool needsHuman,
        DateTimeOffset? lastCustomerMessageAt,
        DateTimeOffset? lastHumanReplyAt,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        SupportWaitingQuestion? waitingQuestion = null)
    {
        if (string.IsNullOrWhiteSpace(businessConnectionId) || businessConnectionId.Length > MaximumConnectionIdLength)
            throw new ArgumentException("A business connection id is required.", nameof(businessConnectionId));
        if (chatId == 0)
            throw new ArgumentException("A chat id is required.", nameof(chatId));
        Id = id;
        BusinessConnectionId = businessConnectionId;
        ChatId = chatId;
        DisplayName = Trim(displayName);
        AiState = aiState;
        PausedUntil = aiState == SupportAiState.PausedByHumanReply ? pausedUntil : null;
        NeedsHuman = needsHuman;
        LastCustomerMessageAt = lastCustomerMessageAt;
        LastHumanReplyAt = lastHumanReplyAt;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        WaitingQuestion = waitingQuestion;
    }

    public Guid Id { get; }
    public string BusinessConnectionId { get; }
    public long ChatId { get; }
    public string? DisplayName { get; private set; }
    public SupportAiState AiState { get; private set; }
    public DateTimeOffset? PausedUntil { get; private set; }
    public bool NeedsHuman { get; private set; }
    public DateTimeOffset? LastCustomerMessageAt { get; private set; }
    public DateTimeOffset? LastHumanReplyAt { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The customer's last text that got no answer because the chat was paused (change answer-on-resume).</summary>
    public SupportWaitingQuestion? WaitingQuestion { get; private set; }

    /// <summary>The key that scopes history, allowance and dedupe: one connection, one customer chat.</summary>
    public string ConversationKey => KeyOf(BusinessConnectionId, ChatId);

    public static string KeyOf(string businessConnectionId, long chatId) => $"tg-support:{businessConnectionId}:{chatId}";

    public static SupportConversation Start(string businessConnectionId, long chatId, string? displayName, DateTimeOffset now) =>
        new(Guid.NewGuid(), businessConnectionId, chatId, displayName, SupportAiState.Active, null, false, null, null, now, now);

    /// <summary>A human pause ends by itself; an admin pause does not.</summary>
    public bool CanAutoReply(DateTimeOffset now) => AiState switch
    {
        SupportAiState.Active => true,
        SupportAiState.PausedByHumanReply => PausedUntil is { } until && now >= until,
        _ => false
    };

    public void RecordCustomerMessage(string? displayName, DateTimeOffset now)
    {
        if (Trim(displayName) is { } name)
            DisplayName = name;
        if (AiState == SupportAiState.PausedByHumanReply && CanAutoReply(now))
        {
            AiState = SupportAiState.Active;
            PausedUntil = null;
        }

        LastCustomerMessageAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// A human agent answered from the support account: AI is quiet for <paramref name="pause"/>, renewed by each message.
    /// An admin pause stays an admin pause. The human is now handling it, so «needs human» clears.
    /// </summary>
    public void RecordHumanReply(TimeSpan pause, DateTimeOffset now)
    {
        if (pause <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(pause));
        if (AiState != SupportAiState.PausedByAdmin)
        {
            AiState = SupportAiState.PausedByHumanReply;
            PausedUntil = now + pause;
        }

        NeedsHuman = false;
        WaitingQuestion = null; // the human is answering it
        LastHumanReplyAt = now;
        UpdatedAt = now;
    }

    /// <summary>A customer text arrived while AI was paused; the newest one replaces an older one.</summary>
    public void RememberWaitingQuestion(string text, long sourceMessageId, DateTimeOffset now)
    {
        WaitingQuestion = SupportWaitingQuestion.Create(text, sourceMessageId, now);
        UpdatedAt = now;
    }

    /// <summary>AI handles a newer message in this chat (its history covers the older one), so nothing waits any more.</summary>
    public void ClearWaitingQuestion(DateTimeOffset now)
    {
        if (WaitingQuestion is null)
            return;
        WaitingQuestion = null;
        UpdatedAt = now;
    }

    /// <summary>Hands over the waiting question once (it is cleared whatever happens next).</summary>
    public SupportWaitingQuestion? TakeWaitingQuestion(DateTimeOffset now)
    {
        var waiting = WaitingQuestion;
        if (waiting is not null)
        {
            WaitingQuestion = null;
            UpdatedAt = now;
        }

        return waiting;
    }

    public void MarkNeedsHuman(DateTimeOffset now)
    {
        NeedsHuman = true;
        UpdatedAt = now;
    }

    public void Pause(DateTimeOffset now)
    {
        AiState = SupportAiState.PausedByAdmin;
        PausedUntil = null;
        UpdatedAt = now;
    }

    /// <summary>AI answers again in this chat; the admin has looked at it, so «needs human» clears too.</summary>
    public void Resume(DateTimeOffset now)
    {
        AiState = SupportAiState.Active;
        PausedUntil = null;
        NeedsHuman = false;
        UpdatedAt = now;
    }

    private static string? Trim(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var text = value.Trim();
        return text.Length > MaximumDisplayNameLength ? text[..MaximumDisplayNameLength] : text;
    }
}

/// <summary>
/// A customer's question that AI did not answer because the chat was paused (Feature 197 change answer-on-resume).
/// Customer text, so it is short and kept only until someone handles it.
/// </summary>
public sealed record SupportWaitingQuestion
{
    public const int MaximumLength = 500;

    private SupportWaitingQuestion(string text, long sourceMessageId, DateTimeOffset since)
    {
        Text = text;
        SourceMessageId = sourceMessageId;
        Since = since;
    }

    public string Text { get; }
    public long SourceMessageId { get; }
    public DateTimeOffset Since { get; }

    /// <summary>Joined text keeps its newest part when longer than <see cref="MaximumLength"/>.</summary>
    public static SupportWaitingQuestion Create(string text, long sourceMessageId, DateTimeOffset since)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("A waiting question needs text.", nameof(text));
        if (sourceMessageId <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceMessageId));
        var trimmed = text.Trim();
        if (trimmed.Length > MaximumLength)
            trimmed = trimmed[^MaximumLength..].Trim();
        return new SupportWaitingQuestion(trimmed, sourceMessageId, since);
    }

    /// <summary>Gate A Q1: only a question at most <paramref name="maximumAge"/> old is answered on resume.</summary>
    public bool IsFresh(DateTimeOffset now, TimeSpan maximumAge) => now - Since <= maximumAge;
}

/// <summary>Repository of <see cref="SupportConversation"/> (Feature 197).</summary>
public interface ISupportConversationRepository
{
    Task<SupportConversation?> FindAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken);

    Task<SupportConversation?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Inserts a new conversation or saves the changes of a loaded one.</summary>
    Task SaveAsync(SupportConversation conversation, CancellationToken cancellationToken);

    /// <summary>Deletes conversations with no change since <paramref name="cutoff"/>.</summary>
    Task<int> DeleteIdleSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
