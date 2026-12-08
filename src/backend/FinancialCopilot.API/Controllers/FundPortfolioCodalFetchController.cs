using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

public sealed record CodalFetchStartBody(Guid? FundId, int MonthsBack = 1);

public sealed record CodalSymbolBody(string? CodalSymbol);

public sealed record CodalScheduleBody(bool Enabled, int FirstDay, int LastDay, int HourTehran);

public sealed record CodalFundBody(Guid FundId, string? Symbol, string? CodalSymbol, string? EffectiveCodalSymbol);

public sealed record CodalAssignBody(Guid FundId);

/// <summary>
/// Change 179 «codal-fetch»: «دریافت از کدال» on <c>/admin/fund-portfolio</c>. The API only queues a run and reads its rows;
/// the worker executes it (one run at a time).
/// </summary>
[ApiController]
[Route("api/v1/admin/fund-portfolio-codal")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class FundPortfolioCodalFetchController(
    CodalFetchAdminUseCases codal,
    ICurrentActorContext actor,
    ILogger<FundPortfolioCodalFetchController> logger) : ControllerBase
{
    /// <summary>Queues a run; 202 with the run, or 200 with the run already queued or running.</summary>
    [HttpPost("runs")]
    public async Task<ActionResult<CodalFetchRun>> Start([FromBody] CodalFetchStartBody body, CancellationToken cancellationToken)
    {
        var result = await codal.StartAsync(body.FundId, body.MonthsBack, actor.Actor.ActorId.ToString("N"), cancellationToken);
        if (result.Run is { } run)
        {
            var json = FundAdminProblems.Json(run);
            json.StatusCode = result.AlreadyRunning ? StatusCodes.Status200OK : StatusCodes.Status202Accepted;
            return json;
        }

        var status = result.Failure switch
        {
            CodalFetchStartFailure.Disabled => StatusCodes.Status503ServiceUnavailable,
            CodalFetchStartFailure.FundNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };
        return Problem(result.Failure, status, result.Message);
    }

    [HttpGet("runs/latest")]
    public async Task<ActionResult<CodalFetchRunView>> Latest(CancellationToken cancellationToken) =>
        await codal.GetLatestRunAsync(cancellationToken) is { } view ? FundAdminProblems.Json(view) : NoContent();

    [HttpGet("runs/{runId:guid}")]
    public async Task<ActionResult<CodalFetchRunView>> Get(Guid runId, CancellationToken cancellationToken) =>
        await codal.GetRunAsync(runId, cancellationToken) is { } view
            ? FundAdminProblems.Json(view)
            : Problem(CodalFetchStartFailure.FundNotFound, StatusCodes.Status404NotFound, "اجرا پیدا نشد.", "RUN_NOT_FOUND");

    /// <summary>Change «codal-fetch-schedule»: the automatic daily run, shown under the button (off when fetching is off).</summary>
    [HttpGet("schedule")]
    public ActionResult<CodalScheduleBody> Schedule()
    {
        var schedule = codal.GetSchedule();
        return FundAdminProblems.Json(new CodalScheduleBody(schedule.Enabled, schedule.FirstDay, schedule.LastDay, schedule.HourTehran));
    }

    [HttpGet("funds")]
    public async Task<ActionResult<IReadOnlyList<CodalFundBody>>> Funds(CancellationToken cancellationToken) =>
        FundAdminProblems.Json((await codal.GetFundsAsync(cancellationToken))
            .Select(fund => new CodalFundBody(fund.Fund.FundId, fund.Fund.Symbol, fund.CodalSymbol, fund.EffectiveCodalSymbol)).ToArray());

    /// <summary>Sets the Codal symbol the fund's letters are published under (blank: the fund's own symbol).</summary>
    [HttpPut("funds/{fundId:guid}/codal-symbol")]
    public async Task<IActionResult> SetCodalSymbol(Guid fundId, [FromBody] CodalSymbolBody body, CancellationToken cancellationToken)
    {
        var (found, error) = await codal.SetCodalSymbolAsync(fundId, body.CodalSymbol, cancellationToken);
        if (error is not null) return Problem(CodalFetchStartFailure.InvalidRange, StatusCodes.Status400BadRequest, error, "INVALID_CODAL_SYMBOL");
        return found ? NoContent() : Problem(CodalFetchStartFailure.FundNotFound, StatusCodes.Status404NotFound, "صندوق پیدا نشد.");
    }

    /// <summary>
    /// BUG-127: the admin's fund for a review row («نیازمند بررسی»): downloads that workbook again and imports it for the fund.
    /// 200 with the updated row; 404 row or fund; 409 not a review row or settled; 502 Codal did not give the file.
    /// </summary>
    [HttpPost("items/{itemId:guid}/assign")]
    public async Task<ActionResult<CodalFetchItem>> Assign(
        Guid itemId,
        [FromBody] CodalAssignBody body,
        [FromServices] CodalFetchAssignUseCase assign,
        CancellationToken cancellationToken)
    {
        var actorId = actor.Actor.ActorId.ToString("N");
        var result = await assign.AssignAsync(itemId, body.FundId, actorId, cancellationToken);
        logger.LogInformation(
            "Codal fetch item {ItemId} assigned by {ActorId} to fund {FundId}: {Failure} {Outcome} report {ReportId}",
            itemId, actorId, body.FundId, result.Failure, result.Item?.Outcome, result.Item?.ReportId);
        if (result.Failure == CodalAssignFailure.None) return FundAdminProblems.Json(result.Item!);
        var (status, code) = result.Failure switch
        {
            CodalAssignFailure.ItemNotFound => (StatusCodes.Status404NotFound, "ITEM_NOT_FOUND"),
            CodalAssignFailure.FundNotFound => (StatusCodes.Status404NotFound, "FUND_NOT_FOUND"),
            CodalAssignFailure.NotAssignable => (StatusCodes.Status409Conflict, "ITEM_NOT_ASSIGNABLE"),
            _ => (StatusCodes.Status502BadGateway, "CODAL_UNAVAILABLE")
        };
        return Problem(CodalFetchStartFailure.None, status, result.Message, code);
    }

    private ObjectResult Problem(CodalFetchStartFailure failure, int status, string? message, string? code = null)
    {
        var problem = new ProblemDetails { Status = status, Title = message ?? failure.ToString(), Detail = message };
        problem.Extensions["code"] = code ?? failure switch
        {
            CodalFetchStartFailure.Disabled => "CODAL_FETCH_DISABLED",
            CodalFetchStartFailure.InvalidRange => "INVALID_RANGE",
            CodalFetchStartFailure.FundNotFound => "FUND_NOT_FOUND",
            CodalFetchStartFailure.NoCodalSymbol => "NO_CODAL_SYMBOL",
            _ => "BAD_REQUEST"
        };
        return StatusCode(status, problem);
    }
}
