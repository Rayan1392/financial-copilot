using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 140/205 Slice A: IME (بورس کالا) physical and export trades administration. Import a range now (same importer as the
/// schedule), start/read/cancel the monthly backfill (processed by the Worker), list producers, map one to a company
/// row, disable a mapping, review a name conflict, and read the coverage tab. Every write is logged with its actor.
/// </summary>
[ApiController]
[Route("api/v1/admin/ime")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminImeController(
    ImportImeTradesUseCase importer,
    ImeBackfillService backfill,
    IImeBackfillStore backfillStore,
    ImeProducerAdministration administration,
    IImeAdminQueries queries,
    IImeCompanyDirectory companies,
    ImeSalesPreviewQuery preview,
    GetImeProductPriceTrendUseCase productPrices,
    IImeMonthlySalesProjector monthlySales,
    IOptions<ImeTradesOptions> options,
    ILogger<AdminImeController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private string Actor => User.Identity?.Name ?? "unknown";

    /// <summary>Imports a Shamsi range (yyyy/MM/dd, at most 31 days, not in the future) now and returns its counters.</summary>
    [HttpPost("import")]
    public async Task<ActionResult> Import([FromBody] ImeImportRequestBody body, CancellationToken cancellationToken)
    {
        if (!ImeShamsiDate.TryParse(body.FromShamsi, out var from) || !ImeShamsiDate.TryParse(body.ToShamsi ?? body.FromShamsi, out var to))
            return BadRequest(new { error = "fromShamsi and toShamsi must be Shamsi dates yyyy/MM/dd, e.g. 1405/09/22." });
        if (to < from)
            return BadRequest(new { error = "toShamsi is before fromShamsi." });
        var today = ImeSchedule.TehranDate(DateTimeOffset.UtcNow);
        if (to > today)
            return BadRequest(new { error = "The range may not end after today (Tehran)." });
        var range = new ImeDateRange(from, to);
        if (range.Days > ImportImeTradesUseCase.MaxRangeDays)
            return BadRequest(new { error = $"At most {ImportImeTradesUseCase.MaxRangeDays} days per import." });

        var market = body.Market ?? ImeMarket.Physical;
        var result = await importer.ExecuteAsync(market, range, ImeImportKind.Admin, Actor, cancellationToken);
        logger.LogInformation("Admin {Actor} imported IME {Market} trades {From}..{To}: {Status}, {Inserted} new rows.",
            Actor, market, body.FromShamsi, body.ToShamsi ?? body.FromShamsi, result.Status, result.Counts.RowsInserted);
        return new JsonResult(result, ResponseJson) { StatusCode = result.Status == ImeImportStatus.Succeeded ? 200 : 502 };
    }

    [HttpGet("import/{id:guid}")]
    public async Task<ActionResult> GetImport(Guid id, CancellationToken cancellationToken) =>
        await queries.GetRequestAsync(id, cancellationToken) is { } view
            ? new JsonResult(view, ResponseJson)
            : NotFound(new { error = "Import request not found." });

    /// <summary>Starts the monthly backfill from <c>fromYearMonth</c> (yyyyMM, default last month) down to the configured earliest month.</summary>
    [HttpPost("backfill")]
    public async Task<ActionResult> StartBackfill([FromBody] ImeBackfillRequestBody? body, CancellationToken cancellationToken)
    {
        var market = body?.Market ?? ImeMarket.Physical;
        var result = await backfill.StartAsync(market, body?.FromYearMonth, Actor, cancellationToken);
        logger.LogInformation("Admin {Actor} asked for an IME {Market} backfill from {From}: {Outcome}.", Actor, market, body?.FromYearMonth, result.Outcome);
        return result.Outcome switch
        {
            ImeBackfillStartOutcome.Started => new JsonResult(new
            {
                run = result.Run,
                workerEnabled = options.Value.BackfillEnabled,
                note = options.Value.BackfillEnabled ? null : "ImeTrades:BackfillEnabled is false: the Worker will not process this run until it is turned on."
            }, ResponseJson) { StatusCode = 202 },
            ImeBackfillStartOutcome.AlreadyRunning => Conflict(new { error = "A backfill run is already active.", run = result.Run }),
            _ => BadRequest(new { error = result.Error })
        };
    }

    [HttpGet("backfill")]
    public async Task<ActionResult> GetBackfill(CancellationToken cancellationToken)
    {
        var runs = await backfillStore.ListRunsAsync(10, cancellationToken);
        var months = (await backfillStore.MonthsAsync(ImeMarket.Physical, 999912, options.Value.BackfillEarliestYearMonth, cancellationToken))
            .Concat(await backfillStore.MonthsAsync(ImeMarket.Export, 999912, options.Value.BackfillEarliestYearMonth, cancellationToken))
            .ToList();
        return new JsonResult(new { workerEnabled = options.Value.BackfillEnabled, runs, months }, ResponseJson);
    }

    [HttpDelete("backfill/{id:guid}")]
    public async Task<ActionResult> CancelBackfill(Guid id, CancellationToken cancellationToken)
    {
        var cancelled = await backfillStore.RequestCancelAsync(id, cancellationToken);
        logger.LogInformation("Admin {Actor} asked to cancel IME backfill {RunId}: {Cancelled}.", Actor, id, cancelled);
        return cancelled ? Accepted(new { status = "cancelling" }) : NotFound(new { error = "No running backfill with this id." });
    }

    [HttpGet("producers")]
    public async Task<ActionResult> Producers(
        [FromQuery] ImeProducerStatus? status, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        new JsonResult(await queries.ListProducersAsync(new ImeProducerFilter(status, search, page, pageSize), cancellationToken), ResponseJson);

    [HttpGet("producers/{id:guid}")]
    public async Task<ActionResult> Producer(Guid id, CancellationToken cancellationToken) =>
        await queries.GetProducerAsync(id, cancellationToken) is { } detail
            ? new JsonResult(detail, ResponseJson)
            : NotFound(new { error = "Producer not found." });

    /// <summary>Company rows (Name, CompanySymbol, ProviderName, ExternalCompanyId) matching a name or symbol.</summary>
    [HttpGet("company-candidates")]
    public async Task<ActionResult> CompanyCandidates([FromQuery] string q, CancellationToken cancellationToken) =>
        new JsonResult(await companies.SearchAsync(q ?? string.Empty, 30, cancellationToken), ResponseJson);

    [HttpPut("producers/{id:guid}/mapping")]
    public async Task<ActionResult> Map(Guid id, [FromBody] ImeMappingRequestBody body, CancellationToken cancellationToken)
    {
        var result = await administration.MapAsync(id, body.CompanyId, Actor, cancellationToken);
        logger.LogInformation("Admin {Actor} mapped IME producer {ProducerId} to company row {CompanyId}: {Outcome}, {Trades} trades re-resolved.",
            Actor, id, body.CompanyId, result.Outcome, result.ReResolvedTrades);
        return ToAction(result);
    }

    /// <summary>Unmapped producers with exactly one suggested company row, for the bulk confirmation list.</summary>
    [HttpGet("bulk-suggestions")]
    public async Task<ActionResult> BulkSuggestions([FromQuery] int limit = 200, CancellationToken cancellationToken = default) =>
        new JsonResult(await queries.BulkSuggestionsAsync(limit, cancellationToken), ResponseJson);

    /// <summary>Confirms the ticked suggestions as manual mappings (at most 100); returns one outcome per producer.</summary>
    [HttpPost("bulk-mapping")]
    public async Task<ActionResult> BulkMapping([FromBody] ImeBulkMappingRequestBody body, CancellationToken cancellationToken)
    {
        if (body.Items is not { Count: > 0 })
            return BadRequest(new { error = "items is empty." });
        if (body.Items.Count > ImeProducerAdministration.MaxBulkMappings)
            return BadRequest(new { error = $"At most {ImeProducerAdministration.MaxBulkMappings} mappings per request." });

        var results = await administration.MapManyAsync(body.Items.Select(item => (item.ProducerId, item.CompanyId)).ToList(), Actor, cancellationToken);
        var done = results.Count(result => result.Result.Outcome == ImeAdminOutcome.Done);
        logger.LogInformation("Admin {Actor} bulk-mapped IME producers: {Done} of {Count} done, {Trades} trades re-resolved.",
            Actor, done, results.Count, results.Sum(result => result.Result.ReResolvedTrades));
        return new JsonResult(new
        {
            done,
            failed = results.Count - done,
            results = results.Select(result => new
            {
                producerId = result.ProducerId,
                outcome = result.Result.Outcome,
                error = result.Result.Error,
                reResolvedTrades = result.Result.ReResolvedTrades
            })
        }, ResponseJson);
    }

    [HttpDelete("producers/{id:guid}/mapping")]
    public async Task<ActionResult> DisableMapping(Guid id, CancellationToken cancellationToken)
    {
        var result = await administration.DisableMappingAsync(id, Actor, cancellationToken);
        logger.LogInformation("Admin {Actor} disabled the mapping of IME producer {ProducerId}: {Outcome}, {Trades} trades re-resolved.",
            Actor, id, result.Outcome, result.ReResolvedTrades);
        return ToAction(result);
    }

    [HttpPost("producers/{id:guid}/conflict-review")]
    public async Task<ActionResult> ReviewConflict(Guid id, [FromBody] ImeConflictReviewBody body, CancellationToken cancellationToken)
    {
        var result = await administration.ReviewConflictAsync(id, body.Decision, body.Note, Actor, cancellationToken);
        logger.LogInformation("Admin {Actor} reviewed the name conflict of IME producer {ProducerId} as {Decision}: {Outcome}.",
            Actor, id, body.Decision, result.Outcome);
        return ToAction(result);
    }

    [HttpGet("coverage")]
    public async Task<ActionResult> Coverage(CancellationToken cancellationToken)
    {
        var coverage = await queries.CoverageAsync(options.Value.BackfillEarliestYearMonth, cancellationToken);
        return new JsonResult(new
        {
            coverage,
            scheduleEnabled = options.Value.Enabled,
            exportScheduleEnabled = options.Value.Enabled && options.Value.ExportEnabled,
            backfillEnabled = options.Value.BackfillEnabled,
            afternoonRead = options.Value.AfternoonReadTehran,
            morningRead = options.Value.MorningReadTehran,
            rawBodyRetentionDays = options.Value.RawBodyRetentionDays
        }, ResponseJson);
    }

    /// <summary>
    /// Slice B admin check (B4): every mapped company's IME value for a Shamsi month (yyyyMM, default this month), the
    /// estimate of its Codal sales and, once published, the Codal figure. Money in thousand rial.
    /// </summary>
    [HttpGet("preview")]
    public async Task<ActionResult> Preview([FromQuery] int? yearMonth, CancellationToken cancellationToken)
    {
        var month = yearMonth ?? ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(DateTimeOffset.UtcNow));
        if (!ImeShamsiDate.IsValidYearMonth(month))
            return BadRequest(new { error = "yearMonth must be a Shamsi yyyyMM month, e.g. 140509." });
        return new JsonResult(await preview.ListAsync(month, cancellationToken), ResponseJson);
    }

    /// <summary>One company's preview with its calibration months and month-to-date comparisons.</summary>
    [HttpGet("preview/{companyId:guid}")]
    public async Task<ActionResult> PreviewOfCompany(Guid companyId, [FromQuery] int? yearMonth, CancellationToken cancellationToken)
    {
        var month = yearMonth ?? ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(DateTimeOffset.UtcNow));
        if (!ImeShamsiDate.IsValidYearMonth(month))
            return BadRequest(new { error = "yearMonth must be a Shamsi yyyyMM month, e.g. 140509." });
        return await preview.GetAsync(companyId, month, cancellationToken) is { } detail
            ? new JsonResult(detail, ResponseJson)
            : NotFound(new { error = "No IME sales for this company in the month, or the company row does not exist." });
    }

    /// <summary>
    /// Feature 208 A5: a company's products and, with <paramref name="product"/>, its price series per day and month.
    /// The company is the row id or a symbol (through the active producer mapping); dates are Shamsi yyyy/MM/dd.
    /// </summary>
    [HttpGet("product-prices")]
    public async Task<ActionResult> ProductPrices(
        [FromQuery] Guid? companyId,
        [FromQuery] string? symbol,
        [FromQuery] string? product,
        [FromQuery] string? fromShamsi,
        [FromQuery] string? toShamsi,
        CancellationToken cancellationToken)
    {
        if (companyId is null && string.IsNullOrWhiteSpace(symbol))
            return BadRequest(new { error = "Give companyId or symbol." });
        DateOnly? from = null, to = null;
        if (!string.IsNullOrWhiteSpace(fromShamsi))
        {
            if (!ImeShamsiDate.TryParse(fromShamsi, out var parsed)) return BadRequest(new { error = "fromShamsi must be yyyy/MM/dd." });
            from = parsed;
        }

        if (!string.IsNullOrWhiteSpace(toShamsi))
        {
            if (!ImeShamsiDate.TryParse(toShamsi, out var parsed)) return BadRequest(new { error = "toShamsi must be yyyy/MM/dd." });
            to = parsed;
        }

        var result = await productPrices.ExecuteAsync(new ImeProductPriceRequest(companyId, symbol, product, from, to), cancellationToken);
        return result.Status == ImeProductPriceStatus.CompanyNotFound
            ? NotFound(new { error = "No company row, or the symbol is not mapped to an IME producer." })
            : new JsonResult(result, ResponseJson);
    }

    /// <summary>Recomputes the stored monthly aggregate from every trade (first fill after deploy, or repair).</summary>
    [HttpPost("monthly-sales/rebuild")]
    public async Task<ActionResult> RebuildMonthlySales(CancellationToken cancellationToken)
    {
        var months = await monthlySales.RebuildAllAsync(cancellationToken);
        logger.LogInformation("Admin {Actor} rebuilt the IME monthly sales aggregate: {Months} month(s).", Actor, months);
        return new JsonResult(new { months }, ResponseJson);
    }

    private ActionResult ToAction(ImeAdminResult result) => result.Outcome switch
    {
        ImeAdminOutcome.Done => new JsonResult(new { status = "done", reResolvedTrades = result.ReResolvedTrades }, ResponseJson),
        ImeAdminOutcome.NotFound or ImeAdminOutcome.CompanyNotFound => NotFound(new { error = result.Error }),
        _ => Conflict(new { error = result.Error })
    };
}

public sealed record ImeImportRequestBody(
    string FromShamsi,
    string? ToShamsi,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ImeMarket? Market = null);

public sealed record ImeBackfillRequestBody(
    int? FromYearMonth,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ImeMarket? Market = null);

public sealed record ImeMappingRequestBody(Guid CompanyId);

public sealed record ImeBulkMappingItem(Guid ProducerId, Guid CompanyId);

public sealed record ImeBulkMappingRequestBody(IReadOnlyList<ImeBulkMappingItem>? Items);

public sealed record ImeConflictReviewBody(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ImeConflictDecision Decision,
    string? Note);
