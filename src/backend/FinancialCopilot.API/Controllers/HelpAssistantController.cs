using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 194 «دستیار راهنمای ساپیو»: questions about using Sapio, answered from the guides by the helper's own model.
/// Separate from the chat endpoints; signed-in users only (Gate A D3); free (no credits). Off → 404 problem.
/// </summary>
[ApiController]
[Authorize]
[Route("api/ai/v1/help")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HelpAssistantController(
    AskHelpAssistant helper,
    ICurrentActorContext actorContext,
    ILogger<HelpAssistantController> logger) : ControllerBase
{
    /// <summary>Public, so a guest's guide page knows whether to offer «وارد شوید» (FR-13); only a user gets a count.</summary>
    [HttpGet("status")]
    [AllowAnonymous]
    public ActionResult<HelpAssistantStatusHttpResponse> Status()
    {
        if (User.Identity?.IsAuthenticated != true || actorContext.Actor.UserId is not { } userId)
            return Ok(new HelpAssistantStatusHttpResponse(helper.Enabled, 0));
        var status = helper.Status(userId);
        return Ok(new HelpAssistantStatusHttpResponse(status.Enabled, status.RemainingToday));
    }

    [HttpPost("ask")]
    [EnableRateLimiting(RateLimitPolicies.HelpAssistant)]
    public async Task<ActionResult<HelpAssistantAskHttpResponse>> Ask(HelpAssistantAskHttpRequest request, CancellationToken ct)
    {
        if (!helper.Enabled)
            return Off();
        if (actorContext.Actor.UserId is not { } userId)
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Help assistant is for signed-in users.");
        try
        {
            var result = await helper.AskAsync(new HelpAskRequest(userId, request.Channel ?? HelpChannels.Web, request.Question, request.Turns()), ct);
            logger.LogInformation(
                "Help assistant {Outcome} disposition={Disposition} provider={Provider} model={Model} fallback={UsedFallback} " +
                "tokensIn={InputTokens} cached={CachedTokens} tokensOut={OutputTokens} latencyMs={LatencyMs} reason={Reason} interaction={InteractionId} correlation={CorrelationId}",
                result.Outcome, result.Disposition, result.Provider, result.Model, result.UsedFallback, result.Usage.InputTokens,
                result.Usage.CachedInputTokens, result.Usage.OutputTokens, result.LatencyMilliseconds, result.FailureReason,
                result.InteractionId, HttpContext.TraceIdentifier);
            return Ok(HelpAssistantAskHttpResponse.From(result));
        }
        catch (HelpQuestionRejectedException exception)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: exception.Message, detail: exception.Message);
        }
    }

    [HttpPost("feedback")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
    public async Task<IActionResult> Feedback(HelpAssistantFeedbackHttpRequest request, CancellationToken ct)
    {
        if (!helper.Enabled)
            return Off();
        if (actorContext.Actor.UserId is not { } userId)
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Help assistant is for signed-in users.");
        return await helper.FeedbackAsync(userId, request.InteractionId, request.Helpful, ct) ? NoContent() : NotFound();
    }

    private ObjectResult Off() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Help assistant is not enabled.");
}

/// <summary>Feature 194 FR-15: what the helper runs on, for data admins; never the key.</summary>
[ApiController]
[Route("api/admin/help-assistant")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminHelpAssistantController(
    HelpAssistantOptions options,
    HelpAssistantBreaker breaker,
    IHelpAssistantAllowance allowance,
    IHelpCorpus corpus) : ControllerBase
{
    [HttpGet("provider")]
    public ActionResult<HelpAssistantProviderHttpResponse> Provider()
    {
        var view = corpus.Read();
        var host = Uri.TryCreate(options.Primary.ResolvedBaseUrl, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
        return Ok(new HelpAssistantProviderHttpResponse(
            options.Enabled,
            options.Primary.Provider,
            host,
            options.Primary.Model,
            options.HasFallback ? options.Fallback.Provider : null,
            options.HasFallback ? options.Fallback.Model : null,
            breaker.State,
            allowance.GlobalUsedToday(),
            options.GlobalDailyLimit,
            view.Hash,
            view.Text.Length,
            FinancialCopilot.Application.AI.ProductGuide.ProductGuideAnswerModelSelector.UsesHelpEngine(options)));
    }
}
