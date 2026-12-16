using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.Bands;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Coverage;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Application.FinancialData.Technical.Universe;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 199 phase 0 technical data administration.
/// Step A: the read-only TSETMC history-depth probe (OQ-476); it runs in the API process and writes nothing.
/// Step B2: the historical daily backfill; POST queues a run (dry run by default), the Worker processes it outside
/// market hours, GET reads its counters, DELETE asks it to stop. One active run at a time.
/// Adjusted bars (B5): summary of the stored generations, one instrument's current bars, and an on-demand rebuild of one
/// instrument (the Worker refreshes all of them nightly once enabled).
/// Book probe: read-only sampling of TSETMC's per-day order book and price limits (public CDN) before B8; runs in the
/// API process and writes nothing.
/// Instrument kinds (B11 groundwork): read-only census of the catalogue by raw TSETMC codes, so the universe rules are
/// written from production facts.
/// InsCode links (B10): a scan proposes codes that continue one another (same symbol, disjoint dates, price
/// continuity); an administrator confirms or rejects each one, and every decision is logged with actor and time.
/// Universe (B11): the technical universe classification (owner's rules, 2026-12-14) and eligibility on a day.
/// Band sampling (B13): samples TSETMC's published limits per market to find the historical band percents; the
/// administrator reviews the periods and applies them (stored, used by the adjusted-bar build for limit flags).
/// Coverage (C1): the phase-0 coverage report (OQ-493), built in the background of the API process; GET reads it.
/// Snapshots (phase 1 C3): the stored runs of the technical snapshot job, a run started in the background of the API
/// process, and one instrument's current snapshots with an on-demand rebuild.
/// </summary>
[ApiController]
[Route("api/v1/admin/technical-data")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminTechnicalDataController(
    ITechnicalHistoryProbeRunner probeRunner,
    IBookHistoryProbeRunner bookProbeRunner,
    IAdjustedBarStore adjustedBars,
    AdjustedBarRefresher adjustedBarRefresher,
    IAdjustedBarInputs adjustedBarInputs,
    TimeProvider timeProvider,
    IHistoricalBackfillRuns backfillRuns,
    IInstrumentKindCensusSource instrumentCensus,
    InsCodeContinuityService insCodeLinks,
    ITechnicalCoverageRunner coverageRunner,
    TechnicalUniverseService universe,
    IBandSamplingRunner bandSampling,
    IBandPeriodStore bandPeriods,
    ITechnicalSnapshotRunner snapshotRunner,
    ITechnicalSnapshotStore snapshotStore,
    TechnicalSnapshotService snapshots,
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

    /// <summary>Stored adjusted-bar generations: instruments, current bars, superseded generations and flag counts.</summary>
    [HttpGet("adjusted-bars")]
    public async Task<ActionResult> AdjustedBarSummary(CancellationToken cancellationToken) =>
        new JsonResult(await adjustedBars.SummaryAsync(cancellationToken), ResponseJson);

    /// <summary>The newest <paramref name="days"/> current adjusted bars of one instrument, with raw values and flags.</summary>
    [HttpGet("adjusted-bars/{insCode:long}")]
    public async Task<ActionResult> AdjustedBarsOf(long insCode, [FromQuery] int days = 30, CancellationToken cancellationToken = default)
    {
        var bars = await adjustedBars.ReadCurrentAsync(insCode, days, cancellationToken);
        return bars.Count == 0 ? NotFound(new { error = "No adjusted bars stored for this instrument." }) : new JsonResult(bars, ResponseJson);
    }

    /// <summary>
    /// BUG-158, read-only: one instrument's adjustment under today's rule (AdjPrice events + 10-day provisional) and under
    /// the base-price chain, whatever <c>TechnicalBars:DerivedAdjustments</c> says, with the published events the
    /// stored base prices contradict.
    /// </summary>
    [HttpGet("adjusted-bars/{insCode:long}/adjustments")]
    public async Task<ActionResult> AdjustmentsOf(long insCode, CancellationToken cancellationToken = default)
    {
        var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var input = await adjustedBarInputs.LoadAsync(insCode, asOf, cancellationToken);
        if (input.Bars.Count == 0)
            return NotFound(new { error = "No stored daily trades for this instrument." });
        if (input.Source is not null)
            return BadRequest(new { error = "Index bars are built from index values and are never adjusted." });
        return new JsonResult(AdjustmentComparison.Compare(input, asOf), ResponseJson);
    }

    /// <summary>
    /// Builds one instrument now (as of today, Tehran). <paramref name="force"/> makes a new generation even when nothing
    /// changed (re-evaluates flags). Writes only the adjusted-bar tables.
    /// </summary>
    [HttpPost("adjusted-bars/{insCode:long}/rebuild")]
    public async Task<ActionResult> RebuildAdjustedBars(long insCode, [FromQuery] bool force = false, CancellationToken cancellationToken = default)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var result = await adjustedBarRefresher.RefreshAsync(insCode, asOf, force, cancellationToken);
        logger.LogInformation("Admin {Actor} rebuilt adjusted bars of {InsCode}: {Outcome} generation {Generation}.",
            actor, insCode, result.Outcome, result.Generation);
        return result.Outcome == AdjustedBarRefreshOutcome.NoBars
            ? NotFound(new { error = "No stored daily trades for this instrument." })
            : new JsonResult(result, ResponseJson);
    }

    /// <summary>
    /// Census of stored instruments grouped by market code, instrument kind and ISIN prefix, with counts (active, with
    /// bars, with at least <paramref name="minimumBars"/> trading days, traded in the last <paramref name="recentDays"/>
    /// calendar days) and the largest examples. Read-only; classifies nothing.
    /// </summary>
    [HttpGet("instrument-kinds")]
    public async Task<ActionResult> InstrumentKinds(
        [FromQuery] int minimumBars = 200,
        [FromQuery] int examples = 5,
        [FromQuery] int recentDays = 30,
        CancellationToken cancellationToken = default)
    {
        var request = new InstrumentKindCensusRequest(minimumBars, examples, recentDays);
        if (request.Validate() is { } error)
            return BadRequest(new { error });

        var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var rows = await instrumentCensus.ListInstrumentsAsync(cancellationToken);
        var stats = await instrumentCensus.ListBarStatsAsync(cancellationToken);
        var census = InstrumentKindCensusBuilder.Build(rows, stats, request, asOf, asOf.AddDays(-recentDays));
        return new JsonResult(census, ResponseJson);
    }

    /// <summary>
    /// The technical universe on <paramref name="asOf"/> (today, Tehran, when omitted): counts per class, eligibility
    /// reasons, median daily value percentiles (to pick the value floor) and exclusion reasons. Read-only.
    /// <paramref name="includeInstruments"/> lists every non-excluded instrument.
    /// </summary>
    [HttpGet("universe")]
    public async Task<ActionResult> Universe([FromQuery] DateOnly? asOf = null, [FromQuery] bool includeInstruments = false,
        CancellationToken cancellationToken = default)
    {
        var day = asOf ?? HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var report = await universe.ReportAsync(new TechnicalUniverseRequest(day, includeInstruments), cancellationToken);
        return new JsonResult(report, ResponseJson);
    }

    /// <summary>Starts a band sampling run in the background (public TSETMC CDN, paced, call-limited). 202, 409 when one runs.</summary>
    [HttpPost("band-sampling")]
    public ActionResult StartBandSampling([FromBody] BandSamplingRequest? request)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (outcome, reason) = bandSampling.Start(request ?? new BandSamplingRequest(), actor);
        logger.LogInformation("Admin {Actor} asked for a band sampling run: {Outcome}.", actor, outcome);
        return outcome switch
        {
            BandSamplingStartOutcome.Started => Accepted(new { status = "started", read = "GET api/v1/admin/technical-data/band-sampling" }),
            BandSamplingStartOutcome.AlreadyRunning => Conflict(new { error = "A band sampling run is already running." }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>The latest band sampling report (progress while running). 404 when none ran since the API started.</summary>
    [HttpGet("band-sampling")]
    public ActionResult GetBandSampling()
    {
        var status = bandSampling.Status;
        return status is { Running: false, Report: null, Error: null }
            ? NotFound(new { error = "No band sampling ran since the API started. POST it first." })
            : new JsonResult(status, ResponseJson);
    }

    [HttpDelete("band-sampling")]
    public ActionResult CancelBandSampling() =>
        bandSampling.Cancel() ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No band sampling is running." });

    /// <summary>The applied band periods per market.</summary>
    [HttpGet("band-periods")]
    public async Task<ActionResult> BandPeriods(CancellationToken cancellationToken) =>
        new JsonResult(await bandPeriods.ListCurrentAsync(cancellationToken), ResponseJson);

    /// <summary>
    /// Applies the periods of the latest finished, not cancelled sampling for the given markets (all sampled markets
    /// when omitted). The previous periods of those markets are kept, superseded. The nightly build then makes one new
    /// generation per instrument of those markets (the periods are part of its data version).
    /// </summary>
    [HttpPost("band-periods/apply")]
    public async Task<ActionResult> ApplyBandPeriods([FromBody] BandPeriodApplyRequest? request, CancellationToken cancellationToken)
    {
        var status = bandSampling.Status;
        if (status.Running || status.Report is not { FinishedAt: not null, Cancelled: false } report)
            return Conflict(new { error = "Apply needs a finished, not cancelled band sampling report." });

        var actor = User.Identity?.Name ?? "unknown";
        var wanted = request?.Markets is { Count: > 0 } markets ? markets.ToHashSet(StringComparer.Ordinal) : null;
        var applied = new List<object>();
        foreach (var market in report.Markets.Where(item => wanted is null || wanted.Contains(item.Market)))
        {
            if (market.Periods.Count == 0)
                continue;
            var periods = market.Periods.Select(period => new FinancialCopilot.Domain.Financial.MarketPrices.Technical.PriceBandPeriod(period.From, period.To, period.Percent)).ToList();
            await bandPeriods.ReplaceAsync(market.Market, periods, actor, $"band-sampling {report.StartedAt:O}", cancellationToken);
            applied.Add(new { market.Market, periods = periods.Count });
        }

        logger.LogInformation("Admin {Actor} applied band periods: {Applied}.", actor, JsonSerializer.Serialize(applied));
        return new JsonResult(new { applied }, ResponseJson);
    }

    /// <summary>Starts a snapshot run of the whole analysed universe. 202 when started, 409 when one is running here.</summary>
    /// <param name="historyDays">C2 history: also build the daily snapshots of this many earlier trading days (0–260).</param>
    /// <param name="refresh">Full refresh: re-read TSETMC daily trades and rebuild each instrument's adjusted bars first.</param>
    [HttpPost("snapshots/run")]
    public ActionResult StartSnapshots([FromQuery] int historyDays = 0, [FromQuery] bool refresh = false)
    {
        if (historyDays is < 0 or > 260)
            return BadRequest(new { error = "historyDays must be between 0 and 260." });
        var actor = User.Identity?.Name ?? "unknown";
        var trigger = $"admin:{actor}" + (historyDays == 0 ? "" : $":history{historyDays}") + (refresh ? ":refresh" : "");
        var outcome = snapshotRunner.Start(trigger, historyDays, refresh);
        logger.LogInformation("Admin {Actor} asked for a technical snapshot run: {Outcome}.", actor, outcome);
        return outcome == TechnicalSnapshotStartOutcome.Started
            ? Accepted(new { status = "started", read = "GET api/v1/admin/technical-data/snapshots/runs" })
            : Conflict(new { error = "A snapshot run is already in progress." });
    }

    /// <summary>The newest snapshot runs (nightly and admin), with counters and up to 50 failures each.</summary>
    [HttpGet("snapshots/runs")]
    public async Task<ActionResult> SnapshotRuns([FromQuery] int take = 20, CancellationToken cancellationToken = default) =>
        new JsonResult(new { running = snapshotRunner.Running, runs = await snapshotStore.ListRunsAsync(take, cancellationToken) }, ResponseJson);

    /// <summary>An instrument's current snapshot rows, newest first, with their stored payload.</summary>
    [HttpGet("snapshots/{insCode:long}")]
    public async Task<ActionResult> GetSnapshots(long insCode, [FromQuery] int take = 10, CancellationToken cancellationToken = default)
    {
        var rows = await snapshotStore.ListCurrentAsync(insCode, take, cancellationToken);
        if (rows.Count == 0)
            return NotFound(new { error = "No snapshot is stored for this instrument." });
        return new JsonResult(rows.Select(ToResponse), ResponseJson);
    }

    /// <summary>
    /// Builds one instrument's snapshots now (unchanged input writes nothing). 404 when the instrument is not in the
    /// analysed universe or has no adjusted bars.
    /// </summary>
    [HttpPost("snapshots/{insCode:long}/rebuild")]
    public async Task<ActionResult> RebuildSnapshots(long insCode, CancellationToken cancellationToken = default)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var instrument = (await universe.EvaluateAsync(asOf, cancellationToken)).FirstOrDefault(item => item.InsCode == insCode);
        if (instrument is null || instrument.Class == FinancialCopilot.Domain.Financial.MarketPrices.Technical.TechnicalUniverseClass.Excluded)
            return NotFound(new { error = "This instrument is not in the analysed universe." });
        var (outcome, signals) = await snapshots.RunOneAsync(instrument, cancellationToken);
        logger.LogInformation("Admin {Actor} rebuilt technical snapshots of {InsCode}: {Outcome}, {Signals} signal rows.",
            actor, insCode, outcome?.ToString() ?? "NoBars", signals);
        if (outcome is null)
            return NotFound(new { error = "No adjusted bars are stored for this instrument." });
        var rows = await snapshotStore.ListCurrentAsync(insCode, 2, cancellationToken);
        return new JsonResult(new { outcome, signals, snapshots = rows.Select(ToResponse) }, ResponseJson);
    }

    private static object ToResponse(StoredTechnicalSnapshotView row)
    {
        using var payload = JsonDocument.Parse(row.PayloadJson);
        return new
        {
            row.TradingDate, row.Timeframe, row.Basis, row.AlgorithmVersion, row.DataVersion, row.Generation, row.Summary,
            row.SummaryLabel, row.SummaryNeedle, row.OscillatorsPresent, row.OscillatorsApplicable, row.MovingAveragesPresent,
            row.MovingAveragesApplicable, row.Eligible, row.HaltMarketDays, row.CreatedAt,
            Payload = payload.RootElement.Clone()
        };
    }

    /// <summary>Starts building the coverage report. 202 when started, 409 when one is being built.</summary>
    [HttpPost("coverage")]
    public ActionResult StartCoverage([FromBody] TechnicalCoverageRequest? request)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (outcome, reason) = coverageRunner.Start(request ?? new TechnicalCoverageRequest(), actor);
        logger.LogInformation("Admin {Actor} asked for the technical coverage report: {Outcome}.", actor, outcome);
        return outcome switch
        {
            TechnicalCoverageStartOutcome.Started => Accepted(new { status = "started", read = "GET api/v1/admin/technical-data/coverage" }),
            TechnicalCoverageStartOutcome.AlreadyRunning => Conflict(new { error = "The coverage report is already being built." }),
            _ => BadRequest(new { error = reason })
        };
    }

    /// <summary>
    /// The last coverage report (progress while building). <paramref name="includeInstruments"/> = false drops the
    /// per-instrument rows. 404 when none was built since the API started.
    /// </summary>
    [HttpGet("coverage")]
    public ActionResult GetCoverage([FromQuery] bool includeInstruments = false)
    {
        var status = coverageRunner.Status;
        if (status is { Running: false, Report: null, Error: null })
            return NotFound(new { error = "No coverage report was built since the API started. POST it first." });

        var report = status.Report is { } value && !includeInstruments ? value with { Instruments = [] } : status.Report;
        return new JsonResult(status with { Report = report }, ResponseJson);
    }

    /// <summary>Runs the continuity check and stores new proposals; decided links are never changed by a scan.</summary>
    [HttpPost("inscode-links/scan")]
    public async Task<ActionResult> ScanInsCodeLinks(CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var result = await insCodeLinks.ScanAsync(cancellationToken);
        logger.LogInformation("Admin {Actor} scanned InsCode links: {Proposals} proposals, {Added} new.",
            actor, result.Proposals, result.Saved.Added);
        return new JsonResult(result, ResponseJson);
    }

    /// <summary>Stored links; <paramref name="status"/> = Proposed, Confirmed or Rejected (all when omitted).</summary>
    [HttpGet("inscode-links")]
    public async Task<ActionResult> InsCodeLinks([FromQuery] InsCodeLinkStatus? status, [FromServices] IInsCodeLinkStore store, CancellationToken cancellationToken) =>
        new JsonResult(await store.ListAsync(status, cancellationToken), ResponseJson);

    /// <summary>One link with its decision log.</summary>
    [HttpGet("inscode-links/{id:guid}")]
    public async Task<ActionResult> InsCodeLinkOf(Guid id, [FromServices] IInsCodeLinkStore store, CancellationToken cancellationToken) =>
        await store.GetAsync(id, cancellationToken) is { } detail
            ? new JsonResult(detail, ResponseJson)
            : NotFound(new { error = "No such link." });

    /// <summary>Confirms a link. 409 when one of its codes already has a confirmed link on that side.</summary>
    [HttpPost("inscode-links/{id:guid}/confirm")]
    public Task<ActionResult> ConfirmInsCodeLink(Guid id, [FromBody] InsCodeLinkDecisionRequest? request, CancellationToken cancellationToken) =>
        DecideInsCodeLinkAsync(id, true, request?.Note, cancellationToken);

    /// <summary>Rejects a link (also allowed for a confirmed one, which un-links it).</summary>
    [HttpPost("inscode-links/{id:guid}/reject")]
    public Task<ActionResult> RejectInsCodeLink(Guid id, [FromBody] InsCodeLinkDecisionRequest? request, CancellationToken cancellationToken) =>
        DecideInsCodeLinkAsync(id, false, request?.Note, cancellationToken);

    private async Task<ActionResult> DecideInsCodeLinkAsync(Guid id, bool confirm, string? note, CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (outcome, reason) = await insCodeLinks.DecideAsync(id, confirm, actor, note, cancellationToken);
        logger.LogInformation("Admin {Actor} {Decision} InsCode link {Id}: {Outcome}.", actor, confirm ? "confirmed" : "rejected", id, outcome);
        return outcome switch
        {
            InsCodeLinkDecisionOutcome.Saved => Ok(new { status = confirm ? "confirmed" : "rejected" }),
            InsCodeLinkDecisionOutcome.NotFound => NotFound(new { error = "No such link." }),
            InsCodeLinkDecisionOutcome.Conflict => Conflict(new { error = reason }),
            _ => BadRequest(new { error = reason })
        };
    }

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

/// <summary>Body of a link decision; the note is optional (at most 500 characters).</summary>
public sealed record InsCodeLinkDecisionRequest(string? Note);

public sealed record BandPeriodApplyRequest(IReadOnlyList<string>? Markets = null);
