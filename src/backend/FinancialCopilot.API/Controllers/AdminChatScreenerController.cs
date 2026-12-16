using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Scanner.Evaluation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 204 phase 4 task 11: live eval of the chat screener's parser with Market Filter Expressions on. It works
/// with the chat switch off, calls only the scanner-parsing model (at most ChatScreener:LiveEvalLimit calls a run),
/// reads no market data and bills no user.
/// </summary>
[ApiController]
[Route("api/v1/admin/chat-screener")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminChatScreenerController(
    IChatScreenerEvalRunner runner,
    ILogger<AdminChatScreenerController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Starts an eval: body {questions:[{id, question, gold?}], asOf?}. 202 when started, 409 when one is running,
    /// 400 on a bad request (no questions, more than LiveEvalLimit, duplicate ids, a question over 500 characters).
    /// </summary>
    [HttpPost("eval")]
    public ActionResult StartEval([FromBody] ChatScreenerEvalRequest? request)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var tenantId = Guid.TryParse(User.FindFirst(FinancialCopilotClaimTypes.TenantId)?.Value, out var tenant) ? tenant : Guid.Empty;
        var (outcome, reason) = runner.Start(request ?? new ChatScreenerEvalRequest(), tenantId, actor);
        logger.LogInformation("Admin {Actor} asked for a chat screener eval: {Outcome}.", actor, outcome);
        return outcome switch
        {
            ChatScreenerEvalStartOutcome.Started => Accepted(new { status = "started", read = "GET api/v1/admin/chat-screener/eval" }),
            ChatScreenerEvalStartOutcome.AlreadyRunning => Conflict(new { error = "A chat screener eval is already running." }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>The running or last eval's report (partial while running). 404 when none has run since the API started.</summary>
    [HttpGet("eval")]
    public ActionResult GetEval()
    {
        var status = runner.Status;
        if (status.Report is null && status.Error is null && !status.Running)
            return NotFound(new { error = "No chat screener eval has run since the API started." });
        return new JsonResult(status, ResponseJson);
    }

    /// <summary>Cancels the running eval; its partial report stays readable.</summary>
    [HttpDelete("eval")]
    public ActionResult CancelEval() =>
        runner.Cancel() ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No chat screener eval is running." });
}
