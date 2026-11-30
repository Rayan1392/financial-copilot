using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 172: operator-triggered daily option analytics snapshot and its backfill from stored closing prices. Both
/// read stored market data only (no provider call). The backfill is bounded per call and returns the cursor of the
/// next call; it defaults to a dry run, which writes nothing.
/// </summary>
[ApiController]
[Route("api/v1/admin/options/analytics")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminOptionAnalyticsController(
    IOptionDailyAnalyticsSnapshotUseCase snapshot,
    IOptionDailyAnalyticsBackfillUseCase backfill,
    ILogger<AdminOptionAnalyticsController> logger) : ControllerBase
{
    /// <summary>The snapshot of <paramref name="date"/>, or of the latest trading date. A rerun changes nothing.</summary>
    [HttpPost("snapshot")]
    public async Task<ActionResult<OptionSnapshotRunResult>> RunSnapshot(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        var result = await snapshot.ExecuteAsync(date, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} ran the option analytics snapshot of {TradingDate}: {Inserted} inserted, {Updated} updated, {Unchanged} unchanged, {Failed} underlyings failed.",
            User.Identity?.Name ?? "unknown", result.TradingDate, result.Inserted, result.Updated, result.Unchanged, result.UnderlyingsFailed);
        return Ok(result);
    }

    /// <summary>
    /// Backfills missing rows from closing prices for at most <c>maxDates</c> trading dates (1–60, default 10) from
    /// <c>from</c>; call again with <c>from = nextFrom</c> until it is null. Never replaces end-of-day rows.
    /// </summary>
    [HttpPost("backfill")]
    public async Task<ActionResult<OptionSnapshotBackfillResult>> RunBackfill(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? underlying,
        [FromQuery] bool dryRun = true,
        [FromQuery] int maxDates = OptionSnapshotBackfillRequest.DefaultMaximumDates,
        CancellationToken cancellationToken = default)
    {
        if (maxDates is < 1 or > OptionSnapshotBackfillRequest.MaximumDatesLimit)
            ModelState.AddModelError(nameof(maxDates), $"maxDates must be between 1 and {OptionSnapshotBackfillRequest.MaximumDatesLimit}.");
        if (from is { } first && to is { } last && first > last)
            ModelState.AddModelError(nameof(from), "from must not be after to.");
        if (underlying is { Length: > 40 })
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is too long.");
        if (!ModelState.IsValid)
            return ValidationProblem(statusCode: StatusCodes.Status422UnprocessableEntity, modelStateDictionary: ModelState);

        var result = await backfill.ExecuteAsync(
            new OptionSnapshotBackfillRequest(from, to, string.IsNullOrWhiteSpace(underlying) ? null : underlying.Trim(), dryRun, maxDates),
            cancellationToken);
        logger.LogInformation(
            "Admin {Actor} ran the option analytics backfill (dry run {DryRun}) {From}..{To}: {Dates} dates, {Computed} rows computed, {Missing} missing, {Inserted} inserted, next {NextFrom}.",
            User.Identity?.Name ?? "unknown", result.DryRun, result.From, result.To, result.DatesHandled,
            result.RowsComputed, result.RowsMissing, result.Inserted, result.NextFrom);
        return Ok(result);
    }
}
