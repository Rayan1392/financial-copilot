using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 199 phase 0 (step A): the read-only TSETMC history-depth probe the owner runs on production before the
/// backfill depth is fixed (OQ-476). Start returns at once; the run continues in the background and its report is
/// read with GET. Nothing is written to the database.
/// </summary>
[ApiController]
[Route("api/v1/admin/technical-data")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminTechnicalDataController(
    ITechnicalHistoryProbeRunner probeRunner,
    ILogger<AdminTechnicalDataController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Starts a probe. 202 when started, 409 when one is running or TSETMC is not configured, 400 on a bad request.</summary>
    [HttpPost("probe")]
    public ActionResult StartProbe([FromBody] TechnicalHistoryProbeRequest? request)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (outcome, reason) = probeRunner.Start(request ?? new TechnicalHistoryProbeRequest(), actor);
        logger.LogInformation("Admin {Actor} asked for a technical history probe: {Outcome}.", actor, outcome);
        return outcome switch
        {
            TechnicalHistoryProbeStartOutcome.Started => Accepted(new { status = "started", read = "GET api/v1/admin/technical-data/probe" }),
            TechnicalHistoryProbeStartOutcome.AlreadyRunning => Conflict(new { error = "A probe is already running." }),
            TechnicalHistoryProbeStartOutcome.NotOperational => Conflict(new { error = reason }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>The running or last probe's report (partial while running). 404 when none has run since the API started.</summary>
    [HttpGet("probe")]
    public ActionResult GetProbe([FromQuery] bool includeDates = true)
    {
        var status = probeRunner.Status;
        if (status.Report is null && status.Error is null && !status.Running)
            return NotFound(new { error = "No probe has run since the API started." });

        var report = status.Report is { } value && !includeDates ? value with { Dates = [] } : status.Report;
        return new JsonResult(status with { Report = report }, ResponseJson);
    }

    /// <summary>Cancels the running probe; its partial report stays readable.</summary>
    [HttpDelete("probe")]
    public ActionResult CancelProbe() =>
        probeRunner.Cancel() ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No probe is running." });
}
