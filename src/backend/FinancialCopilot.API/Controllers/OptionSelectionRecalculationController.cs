using System.Diagnostics;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 196 task 8.1 (design §8.7, C4): the selection card's allocation and scenario, recomputed over the whole
/// snapshot stored with the answer. Free, rate-limited, owner only; the snapshot comes from the message, never from the
/// request. Not an assistant turn: nothing is written and no model or market data provider is called.
/// </summary>
[ApiController]
[Route("api/ai/v1")]
[Authorize(Policy = AuthorizationPolicies.AiFacade)]
[EnableRateLimiting(RateLimitPolicies.OptionSelectionRecalculate)]
public sealed class OptionSelectionRecalculationController(
    ICurrentActorContext actorContext,
    IOptionSelectionRecalculationUseCase recalculation,
    ILogger<OptionSelectionRecalculationController> logger) : ControllerBase
{
    /// <summary>
    /// 200 with the card; 404 when the caller has no such assistant message; 400 for inputs out of bounds; 409
    /// <c>no_selection_answer</c>; 410 <c>snapshot_expired</c> («این پاسخ قدیمی است؛ برای قیمت‌های فعلی دوباره بپرسید»);
    /// 503 while the selection switch is off.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/messages/{messageId:guid}/option-selection/recalculate")]
    public async Task<ActionResult<OptionSelectionRecalculateHttpResponse>> Recalculate(
        Guid conversationId,
        Guid messageId,
        [FromBody] OptionSelectionRecalculateHttpRequest body,
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var started = Stopwatch.GetTimestamp();
        var result = await recalculation.ExecuteAsync(
            new OptionSelectionRecalculationQuery(actor.TenantId, actor.ActorId, conversationId, messageId,
                body?.AllocationRial, body?.ScenarioMove, body?.ScenarioPrice),
            cancellationToken);

        // Outcome, executable flag, change count and duration only: no inputs, figures or symbols.
        logger.LogInformation(
            "Option selection recalculation: outcome {OptionSelectionRecalculationOutcome}, executable {Executable}, changes {Changes}, {ElapsedMilliseconds} ms",
            OutcomeCode(result.Failure), result.Selection?.Executable, result.Changes?.Count ?? 0,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        return result.Failure switch
        {
            OptionSelectionRecalculationFailure.None => Ok(new OptionSelectionRecalculateHttpResponse(result.Selection!, result.Changes ?? [])),
            OptionSelectionRecalculationFailure.NotFound => NotFound(),
            OptionSelectionRecalculationFailure.InvalidInput => Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "The allocation or scenario is out of bounds.", detail: OutcomeCode(result.Failure)),
            OptionSelectionRecalculationFailure.SnapshotExpired => Problem(statusCode: StatusCodes.Status410Gone,
                title: "This answer is old; ask again for current prices.", detail: OutcomeCode(result.Failure)),
            OptionSelectionRecalculationFailure.SwitchedOff => Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Option contract selection is turned off.", detail: OutcomeCode(result.Failure)),
            _ => Problem(statusCode: StatusCodes.Status409Conflict,
                title: "The message has no option selection answer.", detail: OutcomeCode(result.Failure))
        };
    }

    private static string OutcomeCode(OptionSelectionRecalculationFailure failure) => failure switch
    {
        OptionSelectionRecalculationFailure.None => "recalculated",
        OptionSelectionRecalculationFailure.NotFound => "not_found",
        OptionSelectionRecalculationFailure.NoSelectionAnswer => "no_selection_answer",
        OptionSelectionRecalculationFailure.SnapshotExpired => "snapshot_expired",
        OptionSelectionRecalculationFailure.InvalidInput => "invalid_input",
        OptionSelectionRecalculationFailure.SwitchedOff => "switched_off",
        _ => "unknown"
    };
}
