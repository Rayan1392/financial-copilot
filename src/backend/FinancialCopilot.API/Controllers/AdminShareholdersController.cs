using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 181: major shareholders from TSETMC for data admins. A run for all symbols is queued for the worker; a run for
/// one symbol is read inside the request. Every request is refused with 409 while <c>TsetmcShareholders:Enabled</c> is off,
/// except the reads of stored data.
/// </summary>
[ApiController]
[Route("api/v1/admin/tsetmc/shareholders")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminShareholdersController(
    MajorShareholdersSyncUseCase sync,
    ShareholdersQueries queries,
    ShareholderBackfillQueries backfills,
    ICurrentActorContext currentActor,
    ILogger<AdminShareholdersController> logger) : ControllerBase
{
    private const string SwitchedOff = "Major shareholders are switched off (TsetmcShareholders:Enabled).";

    [HttpPost("sync")]
    public async Task<IActionResult> Sync([FromBody] AdminShareholderSyncRequest? request, CancellationToken cancellationToken)
    {
        var actor = currentActor.Actor;
        var requestedBy = $"{actor.ActorType}:{actor.ActorId}";
        if (request?.InstrumentCode is not { } code)
        {
            var (outcome, run) = await queries.QueueAllSymbolsAsync(requestedBy, cancellationToken);
            logger.LogInformation("Admin {Actor} asked for a major shareholders run of all symbols: {Outcome}.", requestedBy, outcome);
            return outcome switch
            {
                QueueAllSymbolsOutcome.SwitchedOff => Conflict(new { error = SwitchedOff }),
                QueueAllSymbolsOutcome.Queued => Accepted(ToResponse(run!)),
                _ => run is null ? Conflict(new { error = "Another run is starting; try again." }) : Ok(ToResponse(run))
            };
        }

        if (code <= 0) return BadRequest(new { error = "instrumentCode must be a TSETMC instrument code." });
        var result = await sync.RunOneAsync(code, requestedBy, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} read the major shareholders of {InstrumentCode}: {Outcome} {Read}.",
            requestedBy, code, result.Outcome, result.Read);
        return result.Outcome switch
        {
            SingleSymbolSyncOutcome.SwitchedOff => Conflict(new { error = SwitchedOff }),
            SingleSymbolSyncOutcome.NotAnOrdinaryShare => NotFound(new { error = "Not an active ordinary share of the market catalog." }),
            _ => StatusCode(
                result.Read == ShareholderReadOutcome.Failed ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK,
                new AdminSingleShareholderSyncResponse(
                    result.Read!.Value.ToString(), result.Error, result.ObservedOn, ToResponse(result.Run!), ToResponse(result.View!)))
        };
    }

    /// <summary>
    /// Change «partial-publication» (BUG-126): queues a re-read of the given sessions for all shares. A dry run (the default)
    /// writes nothing and reports what would change; the result is on the run in the status.
    /// </summary>
    [HttpPost("repair-sessions")]
    public async Task<IActionResult> RepairSessions([FromBody] AdminShareholderRepairRequest? request, CancellationToken cancellationToken)
    {
        var (repair, error) = ShareholderRepairRequest.Create(request?.Sessions, request?.DryRun ?? true, request?.CheckInstrumentCodes);
        if (repair is null) return BadRequest(new { error });

        var actor = currentActor.Actor;
        var requestedBy = $"{actor.ActorType}:{actor.ActorId}";
        var (outcome, run) = await queries.QueueRepairAsync(requestedBy, repair, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} asked for a major shareholders repair of {Sessions} (dry run {DryRun}): {Outcome}.",
            requestedBy, string.Join(",", repair.Sessions), repair.DryRun, outcome);
        return outcome switch
        {
            QueueAllSymbolsOutcome.SwitchedOff => Conflict(new { error = SwitchedOff }),
            QueueAllSymbolsOutcome.Queued => Accepted(ToResponse(run!)),
            _ => Conflict(new { error = "An all-symbols run is queued or running; try again after it ends." })
        };
    }

    /// <summary>
    /// BUG-149: queues the rewrite of stored snapshots whose «شخص حقیقی» rows were summed into one. A dry run (the default)
    /// writes nothing; the counts (Replaced = rewritten, Mismatch = left as is) are on the run in the status.
    /// </summary>
    [HttpPost("repair-individuals")]
    public async Task<IActionResult> RepairIndividuals(
        [FromBody] AdminShareholderIndividualsRepairRequest? request, CancellationToken cancellationToken)
    {
        var (repair, error) = ShareholderRepairRequest.ForIndividuals(request?.DryRun ?? true, request?.CheckInstrumentCodes);
        if (repair is null) return BadRequest(new { error });

        var actor = currentActor.Actor;
        var requestedBy = $"{actor.ActorType}:{actor.ActorId}";
        var (outcome, run) = await queries.QueueRepairAsync(requestedBy, repair, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} asked for the major shareholders individuals repair (dry run {DryRun}): {Outcome}.",
            requestedBy, repair.DryRun, outcome);
        return outcome switch
        {
            QueueAllSymbolsOutcome.SwitchedOff => Conflict(new { error = SwitchedOff }),
            QueueAllSymbolsOutcome.Queued => Accepted(ToResponse(run!)),
            _ => Conflict(new { error = "An all-symbols run is queued or running; try again after it ends." })
        };
    }

    [HttpGet("status")]
    public async Task<ActionResult<AdminShareholderStatusResponse>> Status(CancellationToken cancellationToken)
    {
        var status = await queries.GetStatusAsync(cancellationToken);
        var backfill = await backfills.GetStatusAsync(cancellationToken);
        return Ok(new AdminShareholderStatusResponse(
            status.Enabled,
            status.ScheduleEnabled,
            status.ScheduleTehran,
            status.NextAttempt,
            status.LastPublication?.PublishedFor,
            status.LastPublication?.AfterSession,
            status.ActiveRun is null ? null : ToResponse(status.ActiveRun),
            status.RecentRuns.Select(ToResponse).ToArray(),
            backfill.Run is null ? null : ToResponse(backfill.Run),
            backfill.OrdinaryShares,
            (int)backfill.DelayBetweenRequests.TotalMilliseconds,
            backfill.MaxDays,
            status.FollowUpMinutes));
    }

    /// <summary>Change «history-backfill»: queues the read of the lists of earlier days, for all symbols or one.</summary>
    [HttpPost("backfill")]
    public async Task<IActionResult> StartBackfill([FromBody] AdminShareholderBackfillRequest? request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(new { error = "days is required." });
        if (request.InstrumentCode is <= 0) return BadRequest(new { error = "instrumentCode must be a TSETMC instrument code." });
        var requestedBy = RequestedBy();
        var (outcome, run) = await backfills.StartAsync(request.Days, request.InstrumentCode, requestedBy, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} asked for a major shareholders backfill of {Days} days ({InstrumentCode}): {Outcome}.",
            requestedBy, request.Days, request.InstrumentCode, outcome);
        return outcome switch
        {
            StartBackfillOutcome.SwitchedOff => Conflict(new { error = SwitchedOff }),
            StartBackfillOutcome.DaysOutOfRange => BadRequest(new { error = "days is out of range." }),
            StartBackfillOutcome.NotAnOrdinaryShare => NotFound(new { error = "Not an active ordinary share of the market catalog." }),
            StartBackfillOutcome.Queued => Accepted(ToResponse(run!)),
            _ => run is null ? Conflict(new { error = "Another backfill is starting; try again." }) : Ok(ToResponse(run))
        };
    }

    [HttpPost("backfill/{runId:guid}/stop")]
    public async Task<IActionResult> StopBackfill(Guid runId, CancellationToken cancellationToken)
    {
        var requestedBy = RequestedBy();
        var (outcome, run) = await backfills.StopAsync(runId, requestedBy, cancellationToken);
        logger.LogInformation("Admin {Actor} stopped major shareholders backfill {RunId}: {Outcome}.", requestedBy, runId, outcome);
        return outcome switch
        {
            StopBackfillOutcome.NotFound => NotFound(new { error = "No such backfill." }),
            StopBackfillOutcome.AlreadyFinished => Conflict(new { error = "The backfill has already ended." }),
            _ => Ok(ToResponse(run!))
        };
    }

    [HttpPost("backfill/{runId:guid}/resume")]
    public async Task<IActionResult> ResumeBackfill(Guid runId, CancellationToken cancellationToken)
    {
        var requestedBy = RequestedBy();
        var (outcome, run) = await backfills.ResumeAsync(runId, cancellationToken);
        logger.LogInformation("Admin {Actor} resumed major shareholders backfill {RunId}: {Outcome}.", requestedBy, runId, outcome);
        return outcome switch
        {
            ResumeBackfillOutcome.NotFound => NotFound(new { error = "No such backfill." }),
            ResumeBackfillOutcome.NotResumable => Conflict(new { error = "Only a stopped or abandoned backfill can be continued." }),
            ResumeBackfillOutcome.AnotherActive => Conflict(new { error = "Another backfill is queued or running." }),
            _ => Accepted(ToResponse(run!))
        };
    }

    private string RequestedBy()
    {
        var actor = currentActor.Actor;
        return $"{actor.ActorType}:{actor.ActorId}";
    }

    private static AdminShareholderBackfillResponse ToResponse(ShareholderBackfillRun run) =>
        new(ToResponse(run.Run), run.From, run.LastInstrumentCode, run.Attempts, run.SnapshotsStored);

    /// <summary>Active ordinary shares for the page's symbol search.</summary>
    [HttpGet("instruments")]
    public async Task<ActionResult<IReadOnlyList<AdminShareholderInstrumentResponse>>> Instruments(
        [FromQuery] string? query, [FromQuery] int limit = 8, CancellationToken cancellationToken = default)
    {
        var found = await queries.SearchInstrumentsAsync(query, limit, cancellationToken);
        return Ok(found.Select(item => new AdminShareholderInstrumentResponse(item.InstrumentCode, item.Symbol, item.Name, item.Isin)).ToArray());
    }

    [HttpGet("{instrumentCode:long}")]
    public async Task<ActionResult<AdminInstrumentShareholdersResponse>> Instrument(long instrumentCode, CancellationToken cancellationToken)
    {
        var view = await queries.GetInstrumentAsync(instrumentCode, cancellationToken);
        return view is null
            ? NotFound(new { error = "Not an active ordinary share of the market catalog." })
            : Ok(ToResponse(view));
    }

    private static AdminShareholderRunResponse ToResponse(ShareholderSyncRun run) => new(
        run.Id, run.Trigger.ToString(), run.Scope.ToString(), run.InstrumentCode, run.Slot, run.RequestedBy, run.Status.ToString(),
        run.Publication?.PublishedFor, run.Publication?.AfterSession,
        run.Counts.Planned, run.Counts.Processed, run.Counts.Changed, run.Counts.Unchanged, run.Counts.Empty, run.Counts.Refused,
        run.Counts.Failed, run.Counts.RowsDropped, run.Counts.Waiting, run.RequestedAt, run.StartedAt, run.CompletedAt, run.LastError,
        run.Repair is { } repair ? new AdminShareholderRepairResponse(repair.Sessions, repair.DryRun, run.RepairResults ?? [], repair.Individuals) : null);

    private static AdminInstrumentShareholdersResponse ToResponse(InstrumentShareholdersView view) => new(
        view.Instrument.InstrumentCode,
        view.Instrument.Symbol,
        view.Instrument.Name,
        view.Latest?.ObservedOn,
        view.Latest?.FetchedAt,
        view.Latest?.Holdings.Sum(holding => holding.Percent) ?? 0,
        view.Latest?.Holdings.Select(holding => new AdminShareholderHolderResponse(holding.Name.Display, holding.Shares, holding.Percent)).ToArray() ?? [],
        view.PreviousObservedOn,
        view.Changes.Select(change => new AdminShareholderChangeResponse(
            change.Name, change.Kind.ToString(), change.PreviousShares, change.CurrentShares, change.PreviousPercent, change.CurrentPercent)).ToArray(),
        view.SnapshotDates,
        view.AsOf?.Date,
        view.AsOf?.IsSession ?? false,
        view.ListSince?.Date,
        view.ChangedOnLatestSession);
}
