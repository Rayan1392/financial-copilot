using System.Text.Json.Serialization;

namespace FinancialCopilot.Application.Telegram;

/// <summary>Who wrote a business message in a support chat, as the gateway classified it (Feature 197 FR-13).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TelegramSupportAuthor>))]
public enum TelegramSupportAuthor
{
    /// <summary>The customer who writes to the support account.</summary>
    Customer,

    /// <summary>A human agent typing from the support account itself.</summary>
    HumanAgent,

    /// <summary>A message our bot sent for the account (<c>sender_business_bot</c>); never answered.</summary>
    Bot
}

/// <summary>
/// Feature 197 FR-5: one customer or agent message from the official support account, as the gateway forwards it.
/// <paramref name="MessageIds"/> holds every Telegram message joined into <paramref name="Text"/> (FR-15), oldest first.
/// <paramref name="HasNonText"/> is true for a photo, voice, file or sticker without text.
/// </summary>
public sealed record TelegramSupportMessageRequest(
    long TelegramUpdateId,
    string BusinessConnectionId,
    long ChatId,
    IReadOnlyList<long> MessageIds,
    TelegramSupportAuthor Author,
    string? Text,
    bool HasNonText,
    string? DisplayName,
    DateTimeOffset SentAt,
    string? CorrelationId);

/// <summary>What the API did with a support message.</summary>
public static class TelegramSupportStatuses
{
    public const string Answered = "answered";
    public const string Duplicate = "duplicate";
    public const string Ignored = "ignored";
    public const string Paused = "paused";
    public const string NeedsHuman = "needs_human";
    public const string Limited = "limited";
    public const string Disabled = "disabled";
    public const string Invalid = "invalid";
}

/// <summary>One Telegram message the gateway sends in the customer's chat through the business connection.</summary>
public sealed record TelegramSupportReply(int PartNumber, string Text, string ParseMode);

public sealed record TelegramSupportMessageResult(string Status, IReadOnlyList<TelegramSupportReply> Messages)
{
    public static TelegramSupportMessageResult Silent(string status) => new(status, []);
}

/// <summary>
/// Change answer-on-resume: the API's way to send one support reply in a customer's chat, through the gateway's support
/// bot and the business connection. <paramref name="idempotencyKey"/> is the same key the gateway's polling uses, so one
/// message is never answered twice.
/// </summary>
public interface ITelegramSupportSender
{
    Task<TelegramGatewayOperationResult> SendSupportMessageAsync(
        string businessConnectionId,
        long chatId,
        TelegramSupportReply reply,
        string idempotencyKey,
        CancellationToken cancellationToken);
}

/// <summary>The idempotency key of one support reply part; shared by the gateway's polling and the API's resume send.</summary>
public static class TelegramSupportReplyKeys
{
    public static string For(string businessConnectionId, long chatId, long sourceMessageId, int partNumber) =>
        $"support:{businessConnectionId}:{chatId}:{sourceMessageId}:part:{partNumber}";
}

/// <summary>Body of the gateway's <c>POST v1/gateway/telegram/support/send</c>.</summary>
public sealed record TelegramSupportSendRequest(
    string BusinessConnectionId,
    long ChatId,
    string Text,
    string ParseMode,
    string IdempotencyKey);
