using System.ComponentModel.DataAnnotations;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using FinancialCopilot.Domain.Identity.Telegram;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 200: humble adapter for signing in and linking from the Telegram Mini App. Maps the body to the use cases
/// and their outcomes to HTTP. Raw initData is never logged. Feature 202: the same endpoints serve the Bale Mini App
/// under <c>api/auth/v1/bale-mini-app</c> with Bale's own validator, links and switch (404 while off).
/// </summary>
[ApiController]
[Route("api/auth/v1/{messenger:regex(^(telegram|bale)$)}-mini-app")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class TelegramMiniAppAuthController(
    IMessengerServices<TelegramMiniAppSignInUseCase> signIns,
    IMessengerServices<TelegramMiniAppLinkUseCase> links,
    IMessengerServices<TelegramMiniAppPolicy> policies,
    ICurrentActorContext currentActor,
    IWebHostEnvironment environment,
    ILogger<TelegramMiniAppAuthController> logger) : ControllerBase
{
    private const string RefreshCookieName = "financial_copilot_refresh";

    /// <summary>Whether Mini App sign-in is on, so the web app shows Mini App hints only after rollout.</summary>
    [AllowAnonymous]
    [HttpGet("status")]
    public ActionResult<TelegramMiniAppStatusResponse> Status(string messenger) =>
        Ok(new TelegramMiniAppStatusResponse(policies.For(Platform(messenger)).Enabled));

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicAuthentication)]
    [HttpPost("session")]
    public async Task<ActionResult<TelegramMiniAppSessionResponse>> CreateSession(
        string messenger,
        TelegramMiniAppInitDataRequest request,
        CancellationToken cancellationToken)
    {
        var platform = Platform(messenger);
        var presentedRefreshToken = Request.Cookies.TryGetValue(RefreshCookieName, out var token) ? token : null;
        var result = await signIns.For(platform).ExecuteAsync(
            new TelegramMiniAppSignInRequest(request.InitData, presentedRefreshToken, HttpContext.TraceIdentifier),
            cancellationToken);
        logger.LogInformation(
            "{Messenger} Mini App sign-in {Outcome} {Failure}. Correlation {CorrelationId}.",
            platform, result.Outcome, result.Failure, HttpContext.TraceIdentifier);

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
                return MiniAppProblem($"{messenger}-not-linked", "This messenger account is not linked to a Sapio account.", StatusCodes.Status404NotFound);
            case TelegramMiniAppSignInOutcome.AccountDisabled:
                return MiniAppProblem("account-disabled", "The account is not available.", StatusCodes.Status403Forbidden);
            default:
                return MiniAppProblem($"{messenger}-init-data-invalid", "The Mini App launch data is invalid or has expired.", StatusCodes.Status401Unauthorized);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.TelegramLinkManageSelf)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
    [HttpPost("link")]
    public async Task<ActionResult<TelegramMiniAppLinkResponse>> Link(
        string messenger,
        TelegramMiniAppInitDataRequest request,
        CancellationToken cancellationToken)
    {
        var platform = Platform(messenger);
        var result = await links.For(platform).ExecuteAsync(
            currentActor.Actor, request.InitData, HttpContext.TraceIdentifier, cancellationToken);
        logger.LogInformation(
            "{Messenger} Mini App link {Outcome}. Correlation {CorrelationId}.", platform, result.Outcome, HttpContext.TraceIdentifier);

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
                $"{messenger}-link-conflict",
                "This account or this messenger account is already linked to another one.",
                StatusCodes.Status409Conflict),
            _ => MiniAppProblem($"{messenger}-init-data-invalid", "The Mini App launch data is invalid or has expired.", StatusCodes.Status401Unauthorized)
        };
    }

    /// <summary>The route constraint admits only <c>telegram</c> and <c>bale</c>.</summary>
    private static MessengerPlatform Platform(string messenger) =>
        MessengerPlatforms.TryParse(messenger, out var platform) ? platform : MessengerPlatform.Telegram;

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
