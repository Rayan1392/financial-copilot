using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.TelegramGateway;

/// <summary>
/// Change answer-on-resume (Feature 197): sends one support reply the API started, with the support bot through the
/// business connection. The same switch, connection rule and idempotency store as polling, so a message is never
/// answered twice and nothing is sent while support is off or the connection may not reply.
/// </summary>
public sealed class SupportReplySender(
    ISupportBotTelegram telegram,
    TelegramSupportSettings settings,
    SupportConnectionGuard connections,
    GatewayIdempotencyStore idempotency,
    ILogger<SupportReplySender> logger)
{
    /// <summary>DI key of the support bot's idempotency store (not the main bot's).</summary>
    public const string IdempotencyKey = "telegram-support";

    /// <summary>Telegram's limit for one message.</summary>
    public const int MaximumTextLength = 4096;

    public async Task<TelegramGatewayOperationResult> SendAsync(TelegramSupportSendRequest request, CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
            return new(false, ErrorCode: "SupportDisabled", RedactedError: "The support bot is off.");
        if (!IsWellFormed(request))
            return new(false, ErrorCode: "InvalidRequest", RedactedError: "The support reply is incomplete.");
        if (idempotency.TryGet(request.IdempotencyKey, out var existing))
            return existing;

        try
        {
            var (check, refusal) = await connections.CheckAsync(request.BusinessConnectionId, cancellationToken);
            if (check == SupportConnectionCheck.Transient)
                return new(false, ErrorCode: "GatewayUnavailable", RedactedError: "The business connection could not be read.");
            if (check == SupportConnectionCheck.Refused)
            {
                logger.LogWarning("Telegram support resume send refused: business connection {BusinessConnectionId} ({RefusalReason}).",
                    request.BusinessConnectionId, refusal);
                return new(false, ErrorCode: "ConnectionRefused", RedactedError: "The business connection may not reply.");
            }

            var sent = await telegram.SendAsync(request.BusinessConnectionId, request.ChatId,
                new TelegramSupportReply(1, request.Text, request.ParseMode), cancellationToken);
            if (!sent.Succeeded)
            {
                logger.LogWarning("Telegram refused the support resume reply ({ErrorCode}).", sent.ErrorCode ?? "TelegramError");
                return sent;
            }

            try
            {
                await idempotency.SetAsync(request.IdempotencyKey, sent, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Telegram already accepted it; remember it for this process so it is not sent again.
                logger.LogWarning("Telegram support reply persistence failed ({ExceptionType}).", exception.GetType().Name);
                idempotency.Remember(request.IdempotencyKey, sent);
            }

            return sent;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, ErrorCode: "Timeout", RedactedError: "Telegram Gateway timed out.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Telegram support resume send failed ({ExceptionType}).", exception.GetType().Name);
            return new(false, ErrorCode: "GatewayUnavailable", RedactedError: "Telegram Gateway operation failed.");
        }
    }

    /// <summary>Only keys of the support reply shape, so this endpoint cannot write the main bot's keys.</summary>
    private static bool IsWellFormed(TelegramSupportSendRequest request) =>
        !string.IsNullOrWhiteSpace(request.BusinessConnectionId)
        && request.ChatId != 0
        && !string.IsNullOrWhiteSpace(request.Text)
        && request.Text.Length <= MaximumTextLength
        && request.ParseMode is "HTML" or ""
        && request.IdempotencyKey is { Length: > 0 } key
        && key.StartsWith($"support:{request.BusinessConnectionId}:{request.ChatId}:", StringComparison.Ordinal)
        && key.Length <= 300;
}
