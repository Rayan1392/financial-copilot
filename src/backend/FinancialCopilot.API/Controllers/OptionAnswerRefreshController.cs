using System.Diagnostics;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.OptionAnswerRefresh;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Change 168 «option-answer-refresh»: the saved option answer of one message, computed again from the data stored now.
/// Not charged and not an assistant turn: it writes nothing and calls no model or market data provider.
/// </summary>
[ApiController]
[Route("api/ai/v1")]
[Authorize(Policy = AuthorizationPolicies.AiFacade)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class OptionAnswerRefreshController(
    ICurrentActorContext actorContext,
    IOptionAnswerRefreshUseCase refresh,
    ILogger<OptionAnswerRefreshController> logger) : ControllerBase
{
    /// <summary>
    /// 200 with the payload; 404 when the caller has no such assistant message; 409 with a code in <c>detail</c>
    /// (<c>no_option_answer</c>, <c>no_option_contracts</c>, <c>expiry_not_listed</c>, <c>no_underlying_price</c>);
    /// 503 while the refresh or the answer's capability is switched off.
    /// </summary>
    [HttpGet("conversations/{conversationId:guid}/messages/{messageId:guid}/option-refresh")]
    public async Task<ActionResult<OptionAnswerRefreshHttpResponse>> Refresh(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var started = Stopwatch.GetTimestamp();
        var result = await refresh.ExecuteAsync(
            new OptionAnswerRefreshQuery(actor.TenantId, actor.ActorId, conversationId, messageId), cancellationToken);

        // Kind, outcome and duration only: no figures, no symbol and no question text.
        logger.LogInformation(
            "Option answer refresh: kind {OptionAnswerKind}, outcome {OptionAnswerRefreshOutcome}, {ElapsedMilliseconds} ms",
            result.Kind ?? "none", OutcomeCode(result.Failure), (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        return result.Failure switch
        {
            OptionAnswerRefreshFailure.None => Ok(new OptionAnswerRefreshHttpResponse(result.OptionComparison, result.OptionAnalytics)),
            OptionAnswerRefreshFailure.NotFound => NotFound(),
            OptionAnswerRefreshFailure.SwitchedOff => Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The refresh of option answers is turned off.",
                detail: OutcomeCode(result.Failure)),
            _ => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "The option answer cannot be refreshed.",
                detail: OutcomeCode(result.Failure))
        };
    }

    private static string OutcomeCode(OptionAnswerRefreshFailure failure) => failure switch
    {
        OptionAnswerRefreshFailure.None => "refreshed",
        OptionAnswerRefreshFailure.NotFound => "not_found",
        OptionAnswerRefreshFailure.NoOptionAnswer => "no_option_answer",
        OptionAnswerRefreshFailure.NoOptionContracts => "no_option_contracts",
        OptionAnswerRefreshFailure.ExpiryNotListed => "expiry_not_listed",
        OptionAnswerRefreshFailure.NoUnderlyingPrice => "no_underlying_price",
        OptionAnswerRefreshFailure.SwitchedOff => "switched_off",
        _ => "unknown"
    };
}
