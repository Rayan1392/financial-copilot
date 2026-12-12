using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.Infrastructure.Notifications;

public sealed class TelegramNotificationTransport(
    IMessengerServices<ITelegramGatewayClient> gatewayClients) : ITelegramNotificationTransport
{
    public async Task<NotificationTransportResult> SendAsync(
        MessengerPlatform platform,
        long chatId,
        string text,
        string deliveryPartIdempotencyKey,
        CancellationToken cancellationToken)
    {
        try
        {
            // Alert texts are plain; on Bale, characters that would start its Markdown are neutralised.
            var body = platform == MessengerPlatform.Bale ? BaleMarkdown.FromPlain(text) : text;
            var result = await gatewayClients.For(platform).SendMessageAsync(chatId, body, null, deliveryPartIdempotencyKey, null, cancellationToken);
            return result.Succeeded
                ? new NotificationTransportResult(NotificationTransportOutcome.Delivered, result.ProviderMessageId, null, null)
                : new NotificationTransportResult(result.ErrorCode is "RateLimited" or "Timeout" or "GatewayUnavailable" ? NotificationTransportOutcome.RetryableFailure : NotificationTransportOutcome.PermanentFailure,
                    null, result.ErrorCode, result.RedactedError, result.RetryAfter);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new NotificationTransportResult(NotificationTransportOutcome.RetryableFailure,
                null, "Timeout", "Telegram delivery timed out.");
        }
        catch (HttpRequestException)
        {
            return new NotificationTransportResult(NotificationTransportOutcome.RetryableFailure,
                null, "Network", "Telegram delivery failed because of a transient network error.");
        }
    }

}
