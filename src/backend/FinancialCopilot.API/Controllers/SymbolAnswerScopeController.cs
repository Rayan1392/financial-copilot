using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// BUG-145 FR-6: which symbol-menu questions make sense per symbol (funds; shares with an industry comparison). Read-only,
/// not a chat turn, not charged, no model or provider call. The answer is cached server side for 15 minutes.
/// </summary>
[ApiController]
[Route("api/ai/v1/symbols")]
[Authorize(Policy = AuthorizationPolicies.AiFacade)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class SymbolAnswerScopeController(
    IGetSymbolAnswerScopeUseCase answerScope,
    ILogger<SymbolAnswerScopeController> logger) : ControllerBase
{
    /// <summary>Upper bound on the read; the menu falls back to today's items on 503.</summary>
    internal static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    [HttpGet("answer-scope")]
    [ProducesResponseType<SymbolAnswerScope>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<SymbolAnswerScope>> Get(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            return Ok(await answerScope.ExecuteAsync(timeout.Token));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Symbol answer scope read failed. FailureType={FailureType}", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Symbol answer scope is not available now.",
                detail: "symbol_answer_scope_unavailable");
        }
    }
}
