using System.ComponentModel.DataAnnotations;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 200: humble adapter for signing in and linking from the Telegram Mini App. Maps the body to the use cases
/// and their outcomes to HTTP. Raw initData is never logged.
/// </summary>
[ApiController]
[Route("api/auth/v1/telegram-mini-app")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class TelegramMiniAppAuthController(
    TelegramMiniAppSignInUseCase signIn,
    TelegramMiniAppLinkUseCase link,
    ICurrentActorContext currentActor,
    TelegramMiniAppPolicy policy,
    IWebHostEnvironment environment,
    ILogger<TelegramMiniAppAuthController> logger) : ControllerBase
{
    private const string RefreshCookieName = "financial_copilot_refresh";

    /// <summary>Whether Mini App sign-in is on, so the web app shows Mini App hints only after rollout.</summary>
    [AllowAnonymous]
    [HttpGet("status")]
    public ActionResult<TelegramMiniAppStatusResponse> Status() => Ok(new TelegramMiniAppStatusResponse(policy.Enabled));

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicAuthentication)]
    [HttpPost("session")]
    public async Task<ActionResult<TelegramMiniAppSessionResponse>> CreateSession(
        TelegramMiniAppInitDataRequest request,
        CancellationToken cancellationToken)
    {
        var presentedRefreshToken = Request.Cookies.TryGetValue(RefreshCookieName, out var token) ? token : null;
        var result = await signIn.ExecuteAsync(
            new TelegramMiniAppSignInRequest(request.InitData, presentedRefreshToken, HttpContext.TraceIdentifier),
            cancellationToken);
        logger.LogInformation(
            "Telegram Mini App sign-in {Outcome} {Failure}. Correlation {CorrelationId}.",
            result.Outcome, result.Failure, HttpContext.TraceIdentifier);

        switch (result.Outcome)
        {
            case TelegramMiniAppSignInOutcome.Succeeded when result.Session is { } session:
                WriteRefreshCookie(session.RefreshToken, session.RefreshTokenExpiresAt);
                return Ok(new TelegramMiniAppSessionResponse(
                    session.AccessToken,
                    session.AccessTokenExpiresAt,
                    new OwnedIdentityProfileResponse(
                        session.UserId,
                        session.Email ?? string.Empty,
                        session.TenantId,
                        session.Roles,
                        session.Permissions),
                    result.StartParameter));
            case TelegramMiniAppSignInOutcome.Disabled:
                return NotFound();
            case TelegramMiniAppSignInOutcome.NotLinked:
                return MiniAppProblem("telegram-not-linked", "This Telegram account is not linked to a Sapio account.", StatusCodes.Status404NotFound);
            case TelegramMiniAppSignInOutcome.AccountDisabled:
                return MiniAppProblem("account-disabled", "The account is not available.", StatusCodes.Status403Forbidden);
            default:
                return MiniAppProblem("telegram-init-data-invalid", "The Telegram launch data is invalid or has expired.", StatusCodes.Status401Unauthorized);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.TelegramLinkManageSelf)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
    [HttpPost("link")]
    public async Task<ActionResult<TelegramMiniAppLinkResponse>> Link(
        TelegramMiniAppInitDataRequest request,
        CancellationToken cancellationToken)
    {
        var result = await link.ExecuteAsync(
            currentActor.Actor, request.InitData, HttpContext.TraceIdentifier, cancellationToken);
        logger.LogInformation(
            "Telegram Mini App link {Outcome}. Correlation {CorrelationId}.", result.Outcome, HttpContext.TraceIdentifier);

        return result.Outcome switch
        {
            TelegramMiniAppLinkOutcome.Linked or TelegramMiniAppLinkOutcome.AlreadyLinked when result.Link is not null =>
                Ok(new TelegramMiniAppLinkResponse(
                    result.Link.Username,
                    result.Link.LinkedAtUtc,
                    result.Outcome == TelegramMiniAppLinkOutcome.AlreadyLinked,
                    result.AllowsWriteToPrivateMessages)),
            TelegramMiniAppLinkOutcome.Disabled => NotFound(),
            TelegramMiniAppLinkOutcome.Conflict => MiniAppProblem(
                "telegram-link-conflict",
                "This account or this Telegram account is already linked to another one.",
                StatusCodes.Status409Conflict),
            _ => MiniAppProblem("telegram-init-data-invalid", "The Telegram launch data is invalid or has expired.", StatusCodes.Status401Unauthorized)
        };
    }

    private ObjectResult MiniAppProblem(string errorCode, string title, int statusCode) =>
        Problem(
            type: $"https://financialcopilot/errors/{errorCode}",
            title: title,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?> { ["correlationId"] = HttpContext.TraceIdentifier });

    private void WriteRefreshCookie(string refreshToken, DateTimeOffset expiresAt) =>
        Response.Cookies.Append(
            RefreshCookieName,
            refreshToken,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = !environment.IsDevelopment(),
                SameSite = SameSiteMode.Strict,
                Expires = expiresAt,
                Path = "/api/auth/v1"
            });
}

public sealed record TelegramMiniAppInitDataRequest([Required, MaxLength(4096)] string InitData);

/// <summary>The session as <c>/login</c> returns it, plus Telegram's <c>start_param</c> (the frontend allow-lists it).</summary>
public sealed record TelegramMiniAppSessionResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    OwnedIdentityProfileResponse User,
    string? StartParameter);

/// <summary>Result of linking from the Mini App. <c>BotCanWrite</c> false = the user must start the bot to get alerts.</summary>
public sealed record TelegramMiniAppLinkResponse(
    string? TelegramUsername,
    DateTimeOffset LinkedAtUtc,
    bool AlreadyLinked,
    bool? BotCanWrite);

public sealed record TelegramMiniAppStatusResponse(bool Enabled);
