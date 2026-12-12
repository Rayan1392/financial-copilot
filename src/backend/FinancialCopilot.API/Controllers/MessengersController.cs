using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>Feature 202: the «اتصال به پیام‌رسان‌ها» page: both messenger links and their alert switches.</summary>
[ApiController]
[Route("api/v1/messengers")]
[Authorize(Policy = AuthorizationPolicies.TelegramLinkManageSelf)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class MessengersController(
    IMessengerConnections connections,
    MessengerAvailability messengers,
    ICurrentActorContext currentActor) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<MessengerConnectionsView>> GetMine(CancellationToken cancellationToken) =>
        Ok(await connections.GetMineAsync(currentActor.Actor, cancellationToken));

    [HttpPut("{messenger:regex(^(telegram|bale)$)}/notifications")]
    public async Task<IActionResult> SetNotifications(
        string messenger,
        MessengerNotificationsRequest request,
        CancellationToken cancellationToken)
    {
        if (!messengers.TryResolve(messenger, out var platform)) return NotFound();
        var outcome = await connections.SetNotificationsAsync(currentActor.Actor, platform, request.Enabled, cancellationToken);
        return outcome == MessengerNotificationsUpdateOutcome.Updated ? NoContent() : NotFound();
    }
}

public sealed record MessengerNotificationsRequest(bool Enabled);
