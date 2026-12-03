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

    [HttpGet("status")]
    public async Task<ActionResult<AdminShareholderStatusResponse>> Status(CancellationToken cancellationToken)
    {
        var status = await queries.GetStatusAsync(cancellationToken);
        return Ok(new AdminShareholderStatusResponse(
            status.Enabled,
            status.ScheduleEnabled,
            status.ScheduleTehran,
            status.NextAttempt,
            status.LastPublication?.PublishedFor,
            status.LastPublication?.AfterSession,
            status.ActiveRun is null ? null : ToResponse(status.ActiveRun),
            status.RecentRuns.Select(ToResponse).ToArray()));
    }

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
        run.Counts.Failed, run.Counts.RowsDropped, run.RequestedAt, run.StartedAt, run.CompletedAt, run.LastError);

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
        view.SnapshotDates);
}
