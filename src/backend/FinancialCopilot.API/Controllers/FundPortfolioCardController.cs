using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 179 (requirement 20): another month of a fund card, for the month chips inside the card. It is not a chat
/// turn: it is not charged, writes nothing and calls no model or provider.
/// </summary>
[ApiController]
[Route("api/ai/v1")]
[Authorize(Policy = AuthorizationPolicies.AiFacade)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class FundPortfolioCardController(
    IGetFundPortfolioCardUseCase cards,
    IChatCapabilityAvailability availability,
    ILogger<FundPortfolioCardController> logger) : ControllerBase
{
    /// <summary>
    /// 200 with the card; 404 with <c>detail</c> <c>fund_not_found</c>, <c>no_report</c> or <c>month_not_on_file</c>;
    /// 503 while <c>FundPortfolioAnswers:Enabled</c> is off.
    /// </summary>
    [HttpGet("funds/{fundId:guid}/portfolio")]
    public async Task<ActionResult<FundPortfolioCard>> Get(
        Guid fundId,
        [FromQuery] DateOnly? periodEnd,
        CancellationToken cancellationToken)
    {
        if (!availability.EvaluateForV2(CapabilityExecutionRoutes.FundPortfolio, FundPortfolioCapability.Code).IsAvailable)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Fund portfolio answers are turned off.",
                detail: ChatCapabilityAvailability.FundPortfolioUnavailableReasonCode);

        // Feature 185 (OQ-385): month chips stay free and outside the fund fair-use count; the log shows how often
        // each user reads them, so Shadow mode can tell whether they are used to read many funds for free.
        logger.LogInformation("Fund card month chip read. Actor={Actor} FundId={FundId} PeriodEnd={PeriodEnd}",
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value,
            fundId, periodEnd);
        var result = await cards.ExecuteAsync(fundId, periodEnd, null, cancellationToken);
        return result.Card is { } card
            ? Ok(card)
            : Problem(statusCode: StatusCodes.Status404NotFound, title: "No fund portfolio report for this request.",
                detail: result.Failure switch
                {
                    FundPortfolioCardFailure.FundNotFound => "fund_not_found",
                    FundPortfolioCardFailure.MonthNotOnFile => "month_not_on_file",
                    _ => "no_report"
                });
    }
}
