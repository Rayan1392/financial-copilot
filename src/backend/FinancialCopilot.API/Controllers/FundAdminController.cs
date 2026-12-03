using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

public sealed record FundIdentityBody(Guid? TradingInstrumentId, string? OfficialName, IReadOnlyList<string>? Aliases);

/// <summary>Feature 179: funds of the monthly disclosure import, their identity (symbol, names users type) and reports.</summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class FundAdminController(
    IFundAdminUseCases funds,
    ICurrentActorContext actor,
    ILogger<FundAdminController> logger) : ControllerBase
{
    [HttpGet("funds")]
    public async Task<ActionResult<IReadOnlyList<FundAdminSummary>>> List(CancellationToken cancellationToken) =>
        FundAdminProblems.Json(await funds.ListFundsAsync(cancellationToken));

    [HttpGet("funds/{fundId:guid}")]
    public async Task<ActionResult<FundAdminDetail>> Get(Guid fundId, CancellationToken cancellationToken)
    {
        var detail = await funds.GetFundAsync(fundId, cancellationToken);
        return detail is null ? FundAdminProblems.Refuse(this, FundImportFailure.FundNotFound, "صندوق پیدا نشد.") : FundAdminProblems.Json(detail);
    }

    [HttpPut("funds/{fundId:guid}")]
    public async Task<ActionResult<FundIdentity>> Update(Guid fundId, [FromBody] FundIdentityBody body, CancellationToken cancellationToken)
    {
        var result = await funds.UpdateIdentityAsync(new FundIdentityUpdate(fundId, body.TradingInstrumentId, body.OfficialName, body.Aliases ?? []), cancellationToken);
        return result.Failure == FundImportFailure.None ? FundAdminProblems.Json(result.Fund) : FundAdminProblems.Refuse(this, result.Failure, result.Message);
    }

    /// <summary>Change delete-report: deletes one stored monthly report of the fund and every row of it.</summary>
    [HttpDelete("funds/{fundId:guid}/reports/{reportId:guid}")]
    public async Task<IActionResult> DeleteReport(Guid fundId, Guid reportId, CancellationToken cancellationToken)
    {
        var actorId = actor.Actor.ActorId.ToString("N");
        var deleted = await funds.DeleteReportAsync(fundId, reportId, actorId, HttpContext.TraceIdentifier, cancellationToken);
        if (deleted is null) return FundAdminProblems.Refuse(this, FundImportFailure.ReportNotFound, "گزارش پیدا نشد.");

        logger.LogInformation(
            "Fund monthly report deleted: fund {FundId}, report {ReportId}, period {PeriodEnd}, revision {Revision}, active {WasActive}, lines {LineCount}, actor {ActorId}, correlation {CorrelationId}",
            deleted.FundId, deleted.ReportId, deleted.PeriodEndJalali, deleted.Revision, deleted.WasActive, deleted.LineCount, actorId, HttpContext.TraceIdentifier);
        return NoContent();
    }

    [HttpGet("fund-portfolio-instruments")]
    public async Task<ActionResult<IReadOnlyList<FundInstrumentRef>>> Search(
        [FromQuery] string? query,
        [FromQuery] string? kind,
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var searchKind = string.Equals(kind, "fund", StringComparison.OrdinalIgnoreCase) ? FundInstrumentSearchKind.Fund : FundInstrumentSearchKind.Security;
        return FundAdminProblems.Json(await funds.SearchInstrumentsAsync(query ?? string.Empty, searchKind, limit, cancellationToken));
    }
}
