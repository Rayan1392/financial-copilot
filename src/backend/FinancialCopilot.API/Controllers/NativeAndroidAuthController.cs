using System.ComponentModel.DataAnnotations;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/auth/mobile/v1")]
[EnableRateLimiting(RateLimitPolicies.PublicAuthentication)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class NativeAndroidAuthController(
    INativeAndroidIdentityService identityService,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("login")]
    public Task<ActionResult<NativeAndroidSessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken) =>
        IssueSessionAsync(() => identityService.LoginNativeAsync(request.Email, request.Password, cancellationToken));

    [HttpPost("refresh")]
    public Task<ActionResult<NativeAndroidSessionResponse>> Refresh(NativeAndroidRefreshRequest request, CancellationToken cancellationToken) =>
        IssueSessionAsync(() => identityService.RefreshNativeAsync(request.RefreshToken, cancellationToken));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(NativeAndroidRefreshRequest request, CancellationToken cancellationToken)
    {
        if (!IsEnabled())
        {
            return NotFound();
        }

        await identityService.RevokeNativeAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    private bool IsEnabled() => configuration.GetValue<bool>("Authentication:NativeAndroid:Enabled");

    private async Task<ActionResult<NativeAndroidSessionResponse>> IssueSessionAsync(Func<Task<OwnedIdentitySession>> issue)
    {
        if (!IsEnabled())
        {
            return NotFound();
        }

        try
        {
            var session = await issue();
            return Ok(new NativeAndroidSessionResponse(
                session.AccessToken, session.AccessTokenExpiresAt, session.RefreshToken, session.RefreshTokenExpiresAt,
                new OwnedIdentityProfileResponse(
                    session.Profile.UserId, session.Profile.Email ?? string.Empty, session.Profile.TenantId,
                    session.Profile.Roles, session.Profile.Permissions)));
        }
        catch (OwnedIdentityException exception)
        {
            return Problem(
                type: $"https://financialcopilot/errors/{exception.ErrorCode}",
                title: exception.Message,
                statusCode: exception.StatusCode,
                extensions: new Dictionary<string, object?> { ["correlationId"] = HttpContext.TraceIdentifier });
        }
    }
}

public sealed record NativeAndroidRefreshRequest([Required, MaxLength(128)] string RefreshToken);

public sealed record NativeAndroidSessionResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    OwnedIdentityProfileResponse User);
