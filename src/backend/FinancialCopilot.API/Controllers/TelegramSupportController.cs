using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;
using FinancialCopilot.Application.Telegram;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 197 «پشتیبان هوشمند تلگرام»: the gateway forwards business messages of the official support account here and
/// sends back what this returns. Humble: the use case decides; only the gateway's API client may call it. Off → 200 with
/// no messages, so the gateway simply stays quiet and a human answers.
/// </summary>
[ApiController]
[Route("api/v1/telegram/support")]
[Authorize(Policy = AuthorizationPolicies.ApiClientOnly)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class TelegramSupportController(
    AnswerTelegramSupportMessage answer,
    ILogger<TelegramSupportController> logger) : ControllerBase
{
    [HttpPost("messages")]
    public async Task<ActionResult<TelegramSupportMessageResult>> HandleMessage(
        TelegramSupportMessageRequest request,
        CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await answer.HandleAsync(request, cancellationToken);
        // No message text and no raw chat id in logs; the hashed chat is enough to follow one conversation.
        logger.LogInformation(
            "Telegram support message {Status} author={Author} chat={ChatHash} messages={MessageCount} parts={Parts} " +
            "latencyMs={LatencyMs} update={TelegramUpdateId} correlation={CorrelationId}",
            result.Status, request.Author, ChatHash(request.BusinessConnectionId, request.ChatId), request.MessageIds?.Count ?? 0,
            result.Messages.Count, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            request.TelegramUpdateId, request.CorrelationId ?? HttpContext.TraceIdentifier);
        return result.Status == TelegramSupportStatuses.Invalid ? BadRequest(result) : Ok(result);
    }

    private static string ChatHash(string? connectionId, long chatId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{connectionId}:{chatId}")))[..12];
}
