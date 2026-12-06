using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>Feature 187: the admin's choice for one fund; a reason is required (audited).</summary>
public sealed record FundCategoryOverrideBody(string? Category, string? Reason);

/// <summary>
/// Feature 187 requirements 5–7: the «دسته‌بندی صندوق‌ها» admin tab. The dry run writes nothing; apply and override are
/// audited in the fund operations audit. Admin decisions are never overwritten by a later automatic run.
/// </summary>
[ApiController]
[Route("api/v1/admin/fund-categories")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminFundCategoriesController(
    IFundCategoryAdminUseCases useCases,
    ICurrentActorContext actor,
    ILogger<AdminFundCategoriesController> logger) : ControllerBase
{
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(120);

    [HttpGet]
    public async Task<ActionResult<FundCategoryAdminOverview>> Get(
        [FromQuery] string? category,
        [FromQuery] string? source,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        Ok(await useCases.GetAsync(category, source, page, pageSize, cancellationToken));

    [HttpPost("dry-run")]
    public Task<ActionResult<FundCategoryRunResult>> DryRun(CancellationToken cancellationToken) => RunAsync(false, cancellationToken);

    [HttpPost("apply")]
    public Task<ActionResult<FundCategoryRunResult>> Apply(CancellationToken cancellationToken) => RunAsync(true, cancellationToken);

    [HttpPut("{key}")]
    public async Task<ActionResult<FundCategoryAdminRow>> Override(string key, [FromBody] FundCategoryOverrideBody body,
        CancellationToken cancellationToken)
    {
        var result = await useCases.OverrideAsync(key, body.Category ?? string.Empty, body.Reason, ActorId,
            HttpContext.TraceIdentifier, cancellationToken);
        if (result.Failure == FundCategoryOverrideFailure.None && result.Row is not null)
        {
            logger.LogInformation("Fund category overridden: {Key} → {Category}. CorrelationId={CorrelationId}",
                key, result.Row.Category, HttpContext.TraceIdentifier);
            return Ok(result.Row);
        }

        var (status, code, message) = result.Failure switch
        {
            FundCategoryOverrideFailure.UnknownFund => (StatusCodes.Status404NotFound, "FUND_NOT_FOUND", "این صندوق در فهرست صندوق‌ها نیست."),
            FundCategoryOverrideFailure.InvalidCategory => (StatusCodes.Status400BadRequest, "INVALID_CATEGORY", "دستهٔ انتخاب‌شده معتبر نیست."),
            _ => (StatusCodes.Status400BadRequest, "REASON_REQUIRED", "دلیل تغییر را بنویسید.")
        };
        var problem = new ProblemDetails { Status = status, Title = message, Detail = message };
        problem.Extensions["code"] = code;
        return StatusCode(status, problem);
    }

    private async Task<ActionResult<FundCategoryRunResult>> RunAsync(bool apply, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RunTimeout);
        var started = TimeProvider.System.GetTimestamp();
        var result = await useCases.RunAsync(apply, ActorId, HttpContext.TraceIdentifier, timeout.Token);
        logger.LogInformation(
            "Fund category {Mode} finished in {ElapsedMs} ms: universe {Universe}, added {Added}, changed {Changed}, unchanged {Unchanged}, kept admin {Kept}. CorrelationId={CorrelationId}",
            apply ? "apply" : "dry-run", (long)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds,
            result.Universe, result.Added, result.Changed, result.Unchanged, result.KeptAdminDecisions, HttpContext.TraceIdentifier);
        return Ok(result);
    }

    private string ActorId => actor.Actor.ActorId.ToString("N");
}
