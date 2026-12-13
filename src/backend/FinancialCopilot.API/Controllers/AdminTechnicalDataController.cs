using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 199 phase 0 technical data administration.
/// Step A: the read-only TSETMC history-depth probe (OQ-476); it runs in the API process and writes nothing.
/// Step B2: the historical daily backfill; POST queues a run (dry run by default), the Worker processes it outside
/// market hours, GET reads its counters, DELETE asks it to stop. One active run at a time.
/// Book probe: read-only sampling of TSETMC's per-day order book and price limits (public CDN) before B8; runs in the
/// API process and writes nothing.
/// </summary>
[ApiController]
[Route("api/v1/admin/technical-data")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminTechnicalDataController(
    ITechnicalHistoryProbeRunner probeRunner,
    IBookHistoryProbeRunner bookProbeRunner,
    IHistoricalBackfillRuns backfillRuns,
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

    /// <summary>
    /// Starts an order-book history probe. Body fields are optional: instrumentCodes (default فولاد, فملی, شستا), daysBack
    /// (default 0 to 3650), maxCalls (400), delayBetweenCallsMs (400). 202 when started, 409 when one is running, 400 on a
    /// bad request.
    /// </summary>
    [HttpPost("book-probe")]
    public ActionResult StartBookProbe([FromBody] BookHistoryProbeRequest? request)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (outcome, reason) = bookProbeRunner.Start(request ?? new BookHistoryProbeRequest(), actor);
        logger.LogInformation("Admin {Actor} asked for a book history probe: {Outcome}.", actor, outcome);
        return outcome switch
        {
            BookHistoryProbeStartOutcome.Started => Accepted(new { status = "started", read = "GET api/v1/admin/technical-data/book-probe" }),
            BookHistoryProbeStartOutcome.AlreadyRunning => Conflict(new { error = "A book probe is already running." }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>The running or last book probe's report (partial while running). 404 when none has run since the API started.</summary>
    [HttpGet("book-probe")]
    public ActionResult GetBookProbe([FromQuery] bool includeSamples = true)
    {
        var status = bookProbeRunner.Status;
        if (status.Report is null && status.Error is null && !status.Running)
            return NotFound(new { error = "No book probe has run since the API started." });

        var report = status.Report is { } value && !includeSamples ? value with { Samples = [] } : status.Report;
        return new JsonResult(status with { Report = report }, ResponseJson);
    }

    /// <summary>Cancels the running book probe; its partial report stays readable.</summary>
    [HttpDelete("book-probe")]
    public ActionResult CancelBookProbe() =>
        bookProbeRunner.Cancel() ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No book probe is running." });

    /// <summary>
    /// Queues a backfill run. Body fields are optional: from (default 2016-03-20, 1395/01/01), to (default the day
    /// before the direct feed's first day), dryRun (default true), fillMissingOhlc (default false: fill empty
    /// open/high/low on stored direct-feed rows), replaceIndexValues (default false, BUG-147: replace stored index
    /// values that differ from IndexB2). 202 when queued, 409 when a run is active or TSETMC is not configured, 400 on
    /// a bad range.
    /// </summary>
    [HttpPost("backfill")]
    public async Task<ActionResult> StartBackfill(
        [FromBody] HistoricalBackfillRequest? request,
        CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var result = await backfillRuns.StartAsync(request ?? new HistoricalBackfillRequest(), actor, cancellationToken);
        logger.LogInformation("Admin {Actor} asked for a technical backfill run: {Outcome}.", actor, result.Outcome);
        return result.Outcome switch
        {
            HistoricalBackfillStartOutcome.Started => new JsonResult(result.Run, ResponseJson) { StatusCode = StatusCodes.Status202Accepted },
            HistoricalBackfillStartOutcome.AlreadyRunning => new JsonResult(
                new { error = "A backfill run is already active.", run = result.Run }, ResponseJson) { StatusCode = StatusCodes.Status409Conflict },
            HistoricalBackfillStartOutcome.NotOperational => Conflict(new { error = result.Reason }),
            _ => BadRequest(new { error = result.Reason })
        };
    }

    /// <summary>Latest runs, newest first.</summary>
    [HttpGet("backfill")]
    public async Task<ActionResult> ListBackfill([FromQuery] int limit = 20, CancellationToken cancellationToken = default) =>
        new JsonResult(await backfillRuns.ListAsync(limit, cancellationToken), ResponseJson);

    /// <summary>One run with up to <paramref name="discrepancies"/> stored discrepancies.</summary>
    [HttpGet("backfill/{id:guid}")]
    public async Task<ActionResult> GetBackfill(
        Guid id,
        [FromQuery] int discrepancies = 50,
        CancellationToken cancellationToken = default)
    {
        var run = await backfillRuns.GetAsync(id, cancellationToken);
        if (run is null)
            return NotFound(new { error = "No such backfill run." });
        var rows = await backfillRuns.DiscrepanciesAsync(id, discrepancies, cancellationToken);
        return new JsonResult(new { run, discrepancies = rows }, ResponseJson);
    }

    /// <summary>Asks an active run to stop before its next date. 202 when asked, 404 when the run is not active.</summary>
    [HttpDelete("backfill/{id:guid}")]
    public async Task<ActionResult> CancelBackfill(Guid id, CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        return await backfillRuns.CancelAsync(id, actor, cancellationToken)
            ? Accepted(new { status = "cancelling" })
            : NotFound(new { error = "No active backfill run with this id." });
    }
}
