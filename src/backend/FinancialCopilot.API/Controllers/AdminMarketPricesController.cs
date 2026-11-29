using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 169: operator-triggered syncs of the TSETMC price-adjustment history and of the daily price
/// band and trading status, the read-only diagnostics the owner runs on production before the
/// adjustment rule is coded (checkpoint 1.7), and the governed risk-free rate.
/// </summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminMarketPricesController(
    IPriceAdjustmentSyncService syncService,
    IPriceAdjustmentDiagnostics diagnostics,
    IInstrumentTradingStateSyncService tradingStateSync,
    IRiskFreeRateProvider riskFreeRates,
    SetRiskFreeRateUseCase setRiskFreeRate,
    ILogger<AdminMarketPricesController> logger) : ControllerBase
{
    /// <summary>Stores today's price band and trading status of option contracts and their underlyings.</summary>
    [HttpPost("tsetmc/instrument-states/sync")]
    public async Task<ActionResult<InstrumentTradingStateSyncResult>> SyncInstrumentStates(CancellationToken cancellationToken)
    {
        if (!tradingStateSync.IsOperational)
            return Conflict(new { error = "TsetmcWebService is not operational. Enable it and configure credentials." });

        var result = await tradingStateSync.SynchronizeAsync(cancellationToken);
        logger.LogInformation(
            "Admin {Actor} ran the TSETMC instrument state sync: {Updated} instruments, failed flows [{Failed}].",
            User.Identity?.Name ?? "unknown", result.InstrumentsUpdated, string.Join(", ", result.FailedFlows));
        return new JsonResult(result, ResponseJson)
        {
            StatusCode = result.FailedFlows.Count == 0 ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable
        };
    }

    /// <summary>The risk-free rate in force on a date (default: today in Tehran).</summary>
    [HttpGet("options/risk-free-rate")]
    public async Task<ActionResult> GetRiskFreeRate([FromQuery] DateOnly? date, CancellationToken cancellationToken)
    {
        var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3.5));
        var rate = await riskFreeRates.GetEffectiveRateAsync(day, cancellationToken);
        return rate is null
            ? NotFound(new { error = $"No risk-free rate is in force on {day:yyyy-MM-dd}." })
            : Ok(new { date = day, rate.AnnualEffectiveRate, rate.EffectiveFrom, rate.Source, rate.Note });
    }

    /// <summary>
    /// Sets the rate in force from a date. The history is append-only: a correction for the same date is
    /// a newer row, and every row records who set it.
    /// </summary>
    [HttpPut("options/risk-free-rate")]
    public async Task<ActionResult<StoredRiskFreeRate>> SetRiskFreeRate(
        [FromBody] SetRiskFreeRateRequest request,
        CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var (stored, rejection) = await setRiskFreeRate.ExecuteAsync(
            request.Rate, request.EffectiveFrom, request.Source, request.Note, actor, cancellationToken);
        if (stored is null)
            return BadRequest(new { error = rejection.ToString() });

        logger.LogInformation(
            "Admin {Actor} set the risk-free rate to {Rate} from {EffectiveFrom} (source {Source}).",
            actor, stored.AnnualEffectiveRate, stored.EffectiveFrom, stored.Source);
        return Ok(stored);
    }

    /// <summary>
    /// Reads AdjPrice for one flow (1 TSE, 2 IFB, 3 futures, 4 IFB base market) or every configured
    /// flow. 200 when every flow was applied; 503 with the same body when any flow failed (its stored
    /// events are unchanged).
    /// </summary>
    [HttpPost("tsetmc/adjprice/sync")]
    public async Task<ActionResult<PriceAdjustmentSyncResult>> Sync(
        [FromQuery] byte? flow,
        CancellationToken cancellationToken)
    {
        if (!syncService.IsOperational)
            return Conflict(new { error = "TsetmcWebService is not operational. Enable it and configure credentials." });

        PriceAdjustmentSyncResult result;
        try
        {
            result = await syncService.SynchronizeAsync(flow, cancellationToken);
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadRequest(new { error = "flow must be 1, 2, 3 or 4." });
        }

        logger.LogInformation(
            "Admin {Actor} ran the TSETMC AdjPrice sync: {Outcomes}.",
            User.Identity?.Name ?? "unknown",
            string.Join(", ", result.Flows.Select(item => $"{item.Flow}:{item.Outcome}")));
        return new JsonResult(result, ResponseJson)
        {
            StatusCode = result.AllSucceeded ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable
        };
    }

    /// <summary>Match counts of both readings of the adjustment date against stored daily trades.</summary>
    [HttpGet("market/price-adjustments/boundary-check")]
    public async Task<ActionResult<AdjustmentBoundaryCheckReport>> BoundaryCheck(CancellationToken cancellationToken) =>
        new JsonResult(await diagnostics.CheckBoundaryAsync(cancellationToken), ResponseJson);

    /// <summary>Stored price history of every underlying of an unexpired option contract.</summary>
    [HttpGet("market/price-history/coverage")]
    public async Task<ActionResult<PriceHistoryCoverageReport>> Coverage(CancellationToken cancellationToken) =>
        new JsonResult(await diagnostics.GetOptionUnderlyingCoverageAsync(cancellationToken), ResponseJson);

    // Outcomes, hypotheses and verdicts are read by an operator: names, not numbers.
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}

/// <param name="Rate">Annual effective rate as a fraction (0.415 is 41.5%); 0 to 2.</param>
/// <param name="EffectiveFrom">First day the rate applies.</param>
/// <param name="Source">Where the figure comes from (at most 128 characters).</param>
/// <param name="Note">Optional reason (at most 512 characters).</param>
public sealed record SetRiskFreeRateRequest(decimal Rate, DateOnly EffectiveFrom, string? Source, string? Note);
