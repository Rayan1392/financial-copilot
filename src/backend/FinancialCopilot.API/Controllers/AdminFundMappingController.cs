using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary><c>Kind</c>: Instrument | Unmapped | NoListedSymbol | Automatic (by name).</summary>
public sealed record FundSecurityDecisionBody(string? Name, string? Kind, Guid? TradingInstrumentId, long ExpectedVersion);

/// <summary>
/// Feature 206: «نگاشت صندوق‌ها» — funds and the security names inside their portfolios with their symbol mappings. A fund's
/// own link is changed with <c>PUT api/v1/admin/funds/{id}</c> (<see cref="FundAdminController"/>).
/// </summary>
[ApiController]
[Route("api/v1/admin/fund-mapping")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminFundMappingController(
    IFundMappingAdmin mapping,
    ICurrentActorContext actor,
    ILogger<AdminFundMappingController> logger) : ControllerBase
{
    [HttpGet("funds")]
    public async Task<IActionResult> Funds(
        [FromQuery] FundMappingStatus? status,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        FundAdminProblems.Json(await mapping.ListFundsAsync(new FundMappingFundsQuery(status, q, page, pageSize), cancellationToken));

    [HttpPost("funds/{fundId:guid}/unlink")]
    public async Task<IActionResult> Unlink(Guid fundId, CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var result = await mapping.UnlinkFundAsync(fundId, actorId, HttpContext.TraceIdentifier, cancellationToken);
        if (result.Failure != FundMappingFailure.None) return Problem(result.Failure, result.Message);
        logger.LogInformation("Fund unlinked from its instrument: fund {FundId}, actor {ActorId}, correlation {CorrelationId}",
            fundId, actorId, HttpContext.TraceIdentifier);
        return FundAdminProblems.Json(result.Value);
    }

    [HttpGet("securities")]
    public async Task<IActionResult> Securities(
        [FromQuery] FundSecuritySource? source,
        [FromQuery] bool multiple = false,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        FundAdminProblems.Json(await mapping.ListSecuritiesAsync(new FundSecuritiesQuery(source, multiple, q, page, pageSize), cancellationToken));

    [HttpGet("securities/detail")]
    public async Task<IActionResult> Security([FromQuery] string? name, CancellationToken cancellationToken)
    {
        var detail = await mapping.GetSecurityAsync(name ?? string.Empty, cancellationToken);
        return detail is null ? Problem(FundMappingFailure.NotFound, "این نام در گزارش‌های ذخیره‌شده نیست.") : FundAdminProblems.Json(detail);
    }

    [HttpPost("securities/preview")]
    public async Task<IActionResult> Preview([FromBody] FundSecurityDecisionBody body, CancellationToken cancellationToken)
    {
        if (KindOf(body) is null) return Problem(FundMappingFailure.Invalid, "نوع تصمیم معتبر نیست.");
        var result = await mapping.PreviewAsync(DecisionRequest(body), cancellationToken);
        return result.Failure == FundMappingFailure.None ? FundAdminProblems.Json(result.Value) : Problem(result.Failure, result.Message);
    }

    [HttpPost("securities/decision")]
    public async Task<IActionResult> Decide([FromBody] FundSecurityDecisionBody body, CancellationToken cancellationToken)
    {
        if (KindOf(body) is null) return Problem(FundMappingFailure.Invalid, "نوع تصمیم معتبر نیست.");
        var request = DecisionRequest(body);
        var result = await mapping.DecideAsync(request, cancellationToken);
        if (result.Failure != FundMappingFailure.None) return Problem(result.Failure, result.Message);
        logger.LogInformation(
            "Fund security mapping changed: kind {Kind}, names {NameCount}, lines {Lines}, snapshots {Snapshots}, reports {Reports}, funds {Funds}, actor {ActorId}, correlation {CorrelationId}",
            request.Kind, result.Value!.Names.Count, result.Value.Counts.Lines, result.Value.Counts.Snapshots, result.Value.Counts.Reports,
            result.Value.Counts.Funds, request.ActorId, request.CorrelationId);
        return FundAdminProblems.Json(result.Value);
    }

    private FundSecurityDecisionRequest DecisionRequest(FundSecurityDecisionBody body) =>
        new(body.Name ?? string.Empty, KindOf(body)!.Value, body.TradingInstrumentId, body.ExpectedVersion, ActorId(), HttpContext.TraceIdentifier);

    private static FundSecurityDecisionKind? KindOf(FundSecurityDecisionBody body) =>
        Enum.TryParse<FundSecurityDecisionKind>(body.Kind, ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : null;

    private string ActorId() => actor.Actor.ActorId.ToString("N");

    private ObjectResult Problem(FundMappingFailure failure, string? message)
    {
        var status = failure switch
        {
            FundMappingFailure.NotFound or FundMappingFailure.InstrumentNotFound => StatusCodes.Status404NotFound,
            FundMappingFailure.VersionConflict or FundMappingFailure.Busy or FundMappingFailure.NotLinked => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        var problem = new ProblemDetails { Status = status, Title = message ?? failure.ToString(), Detail = message };
        problem.Extensions["code"] = failure.ToString();
        return StatusCode(status, problem);
    }
}
