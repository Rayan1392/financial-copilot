using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 217 phase 0 (FR-9): offline eval of the semantic front door. Answers 404 unless
/// <c>SemanticFrontDoor:EvalEnabled</c> is on. It reads questions with the model only: it executes no tool, bills no
/// user and writes no conversation. Production chat never calls the reader.
/// </summary>
[ApiController]
[Route("api/v1/admin/front-door")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminFrontDoorEvalController(
    IFrontDoorEvalRunner runner,
    SemanticFrontDoorOptions options,
    ILogger<AdminFrontDoorEvalController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Starts a run: 202 with the run id, 409 while one runs, 400 on a bad request, 404 when the switch is off.</summary>
    [HttpPost("eval")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public ActionResult StartEval([FromBody] FrontDoorEvalRequest? request)
    {
        if (!options.EvalEnabled)
            return NotFound();
        var actor = User.Identity?.Name ?? "unknown";
        var tenantId = Guid.TryParse(User.FindFirst(FinancialCopilotClaimTypes.TenantId)?.Value, out var tenant) ? tenant : Guid.Empty;
        var (outcome, reason, runId) = runner.Start(request ?? new FrontDoorEvalRequest(), tenantId, actor);
        logger.LogInformation("Admin {Actor} asked for a front door eval: {Outcome} {RunId}.", actor, outcome, runId);
        return outcome switch
        {
            FrontDoorEvalStartOutcome.Started => Accepted(new { status = "started", runId, read = "GET api/v1/admin/front-door/eval" }),
            FrontDoorEvalStartOutcome.AlreadyRunning => Conflict(new { error = "A front door eval is already running." }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>The running or last run's report (partial while running); 404 when none has run since the API started.</summary>
    [HttpGet("eval")]
    public ActionResult GetEval()
    {
        if (!options.EvalEnabled)
            return NotFound();
        var status = runner.Status;
        if (status.Report is null && status.Error is null && !status.Running)
            return NotFound(new { error = "No front door eval has run since the API started." });
        return new JsonResult(status, ResponseJson);
    }

    /// <summary>Cancels the running eval; its partial report stays readable.</summary>
    [HttpDelete("eval")]
    public ActionResult CancelEval()
    {
        if (!options.EvalEnabled)
            return NotFound();
        return runner.Cancel() ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No front door eval is running." });
    }
}
