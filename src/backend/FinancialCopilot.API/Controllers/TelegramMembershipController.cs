using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

[ApiController]
// Feature 202: api/v1/telegram/... and api/v1/bale/... (404 while Bale is off).
[Route("api/v1/{messenger:regex(^(telegram|bale)$)}")]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class TelegramMembershipController(
    IMessengerServices<ITelegramMembershipService> membershipServices,
    MessengerAvailability messengers,
    ICurrentActorContext currentActor) : ControllerBase
{
    [Authorize(Policy = AuthorizationPolicies.TelegramMembershipReadSelf)]
    [HttpPost("membership/verify")]
    public async Task<ActionResult<TelegramMembershipVerificationResult>> Verify(string messenger, CancellationToken cancellationToken)
    {
        if (!messengers.TryResolve(messenger, out var platform)) return NotFound();
        try
        {
            return Ok(await membershipServices.For(platform).VerifyRequiredChannelMembershipAsync(
                currentActor.Actor,
                HttpContext.TraceIdentifier,
                cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://financialcopilot/errors/telegram-membership-unavailable",
                Title = exception.Message,
                Status = StatusCodes.Status400BadRequest,
                Extensions = { ["correlationId"] = HttpContext.TraceIdentifier }
            });
        }
    }

    [Authorize(Policy = AuthorizationPolicies.TelegramMembershipReadSelf)]
    [HttpGet("entitlement/me")]
    public async Task<ActionResult<TelegramEntitlementView>> GetMyEntitlement(string messenger, CancellationToken cancellationToken)
    {
        if (!messengers.TryResolve(messenger, out var platform)) return NotFound();
        return Ok(await membershipServices.For(platform).GetMyTelegramEntitlementAsync(
            currentActor.Actor,
            HttpContext.TraceIdentifier,
            cancellationToken));
    }
}
