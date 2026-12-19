using FinancialCopilot.Infrastructure.Conversations;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 215 phase C1: the interactive chart's data. Signed-in users only (OQ-616), free bars and explicit paid structure activation (OQ-611), behind
/// <c>TechnicalChart:Audience</c>: when the caller is not in the audience every action answers 404, so the chart does
/// not exist for them.
/// </summary>
[ApiController]
[Route("api/v1/charts")]
[Authorize(Policy = AuthorizationPolicies.MarketSummaryRead)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class ChartsController(
    ChartSettings settings,
    IAuthorizationService authorization,
    ILogger<ChartsController> logger, IConfiguration? configuration = null) : ControllerBase
{
    private static readonly JsonSerializerOptions ResponseJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Whether the chart is shown to the caller (the frontend hides every entry point otherwise).</summary>
    [HttpGet("status")]
    public async Task<ActionResult<ChartStatusResponse>> GetStatus(CancellationToken cancellationToken) =>
        Ok(new ChartStatusResponse(await IsOpenAsync())
        {
            AdvancedDrawings = configuration?.GetValue<bool>("TechnicalChart:AdvancedDrawingsEnabled") == true
        });

    /// <param name="tf">D (daily, default), W (Saturday–Wednesday weeks) or M (Shamsi months).</param>
    /// <param name="priceSource">Close (default) or Last.</param>
    /// <param name="basis">adjusted (default) or raw.</param>
    /// <param name="before">yyyy-MM-dd: bars strictly before this date (older page).</param>
    [HttpGet("bars")]
    public async Task<IActionResult> GetBars(
        [FromServices] ChartBarsQuery query,
        [FromQuery] string? symbol,
        [FromQuery] long? insCode,
        [FromQuery] string? tf,
        [FromQuery] string? basis,
        [FromQuery] DateOnly? before,
        [FromQuery] int? limit,
        [FromQuery] string? priceSource,
        CancellationToken cancellationToken)
    {
        if (!await IsOpenAsync())
            return NotFound();
        if (ParseTimeframe(tf) is not { } timeframe)
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: "tf must be D, W or M");
        if (ParseBasis(basis) is not { } priceBasis)
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: "basis must be adjusted or raw");

        var started = Stopwatch.GetTimestamp();
        if (priceSource is not (null or "Close" or "Last")) return BadRequest();
        var source = priceSource == "Last" ? PriceBasis.Last : PriceBasis.Close;
        var result = await query.GetAsync(new ChartBarsRequest(symbol, insCode, timeframe, priceBasis, before, limit, source), cancellationToken);
        logger.LogInformation(
            "Chart bars {Symbol} {InsCode} {Timeframe} {Basis} before {Before}: {Status}, {Bars} bars in {ElapsedMs} ms",
            symbol, insCode, timeframe, priceBasis, before, result.Status, result.Page?.Bars.Count ?? 0,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        switch (result.Status)
        {
            case ChartBarsStatus.InvalidRequest:
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: result.Error);
            case ChartBarsStatus.UnknownSymbol:
                return Problem(statusCode: StatusCodes.Status404NotFound, detail: "unknown symbol", title: "UnknownSymbol");
            case ChartBarsStatus.NoBars:
                return Problem(statusCode: StatusCodes.Status404NotFound, detail: "no chart data for this symbol", title: "NoBars");
        }

        var page = result.Page!;
        // The live line changes during the session, so it is part of the tag; a page without it changes only with the series.
        var etag = $"\"{page.Version}-{timeframe}-{page.Bars.Count}-{page.Bars.FirstOrDefault()?.Date:yyyyMMdd}-{page.Live?.Price}-{page.Live?.AsOf.ToUnixTimeSeconds()}\"";
        Response.Headers.CacheControl = "private, max-age=60";
        Response.Headers.ETag = etag;
        if (Request.Headers.IfNoneMatch.Contains(etag))
            return StatusCode(StatusCodes.Status304NotModified);
        return new JsonResult(page, ResponseJson);
    }

    private HashSet<string> Detectors() =>
        configuration?.GetValue<bool>("TechnicalChart:Divergences:Enabled") == true
            ? FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure.DivergenceEngine.Names
                .Where(n => configuration.GetValue<bool>($"TechnicalChart:Divergences:{n}")).ToHashSet()
            : [];

    [HttpGet("divergences/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> DivergenceStatus([FromServices] StructureAccess access)
    {
        var detectors = Detectors();
        return Ok(new { enabled = detectors.Count > 0 && await CanReadStructureAsync(access),
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("divergences")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Divergences([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var detectors = Detectors();
        if (detectors.Count == 0 || !await CanReadStructureAsync(access)) return NotFound();
        if (request.PriceSource is not ("Close" or "Last") || string.IsNullOrWhiteSpace(request.Symbol) || request.Symbol.Length > 40 ||
            request.Version is not { Length: 16 } || !request.Version.All(Uri.IsHexDigit) ||
            request.Basis != "Adjusted" || request.Timeframe is not ("Daily" or "Weekly" or "Monthly"))
            return BadRequest();
        return new JsonResult(await query.ScanAsync(request, actor.Actor, detectors, HttpContext.TraceIdentifier, ct), ResponseJson);
    }

    private (bool Tops, bool Bottoms) PatternAccess() =>
        (configuration?.GetValue<bool>("TechnicalChart:Patterns:DoubleTop") == true,
         configuration?.GetValue<bool>("TechnicalChart:Patterns:DoubleBottom") == true);

    private HashSet<string> TriangleAccess() =>
        new[] { "Ascending", "Descending", "Symmetrical" }
            .Where(kind => configuration?.GetValue<bool>($"TechnicalChart:Patterns:{kind}Triangle") == true)
            .ToHashSet(StringComparer.Ordinal);

    [HttpGet("triangles/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> TriangleStatus([FromServices] StructureAccess access)
    {
        var types = TriangleAccess();
        return Ok(new { enabled = types.Count > 0 && await CanReadStructureAsync(access), kinds = types,
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("triangles")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Triangles([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var types = TriangleAccess();
        return await ScanReversal(request, access, actor, query, types, ct);
    }

    private HashSet<string> FlagAccess() =>
        new[] { "Flag", "Pennant" }
            .Where(kind => configuration?.GetValue<bool>($"TechnicalChart:Patterns:{kind}") == true)
            .ToHashSet(StringComparer.Ordinal);

    [HttpGet("flags/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> FlagStatus([FromServices] StructureAccess access)
    {
        var types = FlagAccess();
        return Ok(new { enabled = types.Count > 0 && await CanReadStructureAsync(access), kinds = types,
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("flags")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Flags([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var types = FlagAccess();
        if (types.Count == 0 || !await CanReadStructureAsync(access)) return NotFound();
        if (request.PriceSource is not ("Close" or "Last") || string.IsNullOrWhiteSpace(request.Symbol) || request.Symbol.Length > 40 ||
            request.Version is not { Length: 16 } || !request.Version.All(Uri.IsHexDigit) ||
            request.Basis != "Adjusted" || request.Timeframe is not ("Daily" or "Weekly" or "Monthly"))
            return BadRequest();
        return new JsonResult(await query.TrianglesAsync(request, actor.Actor, types, HttpContext.TraceIdentifier, ct, flags: true), ResponseJson);
    }

    private HashSet<string> RectangleAccess() =>
        new[] { "Rectangle" }
            .Where(kind => configuration?.GetValue<bool>($"TechnicalChart:Patterns:{kind}") == true)
            .ToHashSet(StringComparer.Ordinal);

    [HttpGet("rectangles/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RectangleStatus([FromServices] StructureAccess access)
    {
        var types = RectangleAccess();
        return Ok(new { enabled = types.Count > 0 && await CanReadStructureAsync(access), kinds = types,
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("rectangles")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Rectangles([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var types = RectangleAccess();
        return await ScanReversal(request, access, actor, query, types, ct);
    }

    private HashSet<string> ShoulderAccess() =>
        new[] { "HeadShoulders", "InverseHeadShoulders" }
            .Where(kind => configuration?.GetValue<bool>($"TechnicalChart:Patterns:{kind}") == true)
            .ToHashSet(StringComparer.Ordinal);

    [HttpGet("shoulders/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ShoulderStatus([FromServices] StructureAccess access)
    {
        var types = ShoulderAccess();
        return Ok(new { enabled = types.Count > 0 && await CanReadStructureAsync(access), kinds = types,
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("shoulders")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Shoulders([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var types = ShoulderAccess();
        return await ScanReversal(request, access, actor, query, types, ct);
    }

    private HashSet<string> WedgeAccess() =>
        new[] { "RisingWedge", "FallingWedge" }
            .Where(kind => configuration?.GetValue<bool>($"TechnicalChart:Patterns:{kind}") == true)
            .ToHashSet(StringComparer.Ordinal);

    [HttpGet("wedges/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> WedgeStatus([FromServices] StructureAccess access)
    {
        var types = WedgeAccess();
        return Ok(new { enabled = types.Count > 0 && await CanReadStructureAsync(access), kinds = types,
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("wedges")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Wedges([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var types = WedgeAccess();
        return await ScanReversal(request, access, actor, query, types, ct);
    }

    private async Task<IActionResult> ScanReversal(DivergenceRequest request, StructureAccess access,
        ICurrentActorContext actor, ChartStructureQuery query, HashSet<string> types, CancellationToken ct)
    {
        if (types.Count == 0 || !await CanReadStructureAsync(access)) return NotFound();
        if (request.PriceSource is not ("Close" or "Last") || string.IsNullOrWhiteSpace(request.Symbol) || request.Symbol.Length > 40 ||
            request.Version is not { Length: 16 } || !request.Version.All(Uri.IsHexDigit) ||
            request.Basis != "Adjusted" || request.Timeframe is not ("Daily" or "Weekly" or "Monthly"))
            return BadRequest();
        return new JsonResult(await query.TrianglesAsync(request, actor.Actor, types, HttpContext.TraceIdentifier, ct), ResponseJson);
    }

    [HttpGet("patterns/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PatternStatus([FromServices] StructureAccess access)
    {
        var (tops, bottoms) = PatternAccess();
        return Ok(new { enabled = (tops || bottoms) && await CanReadStructureAsync(access),
            credits = ChartStructureBilling.Price });
    }

    [HttpPost("patterns")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Patterns([FromBody] DivergenceRequest request,
        [FromServices] StructureAccess access, [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query, CancellationToken ct)
    {
        var (tops, bottoms) = PatternAccess();
        if ((!tops && !bottoms) || !await CanReadStructureAsync(access)) return NotFound();
        if (request.PriceSource is not ("Close" or "Last") || string.IsNullOrWhiteSpace(request.Symbol) || request.Symbol.Length > 40 ||
            request.Version is not { Length: 16 } || !request.Version.All(Uri.IsHexDigit) ||
            request.Basis != "Adjusted" || request.Timeframe is not ("Daily" or "Weekly" or "Monthly"))
            return BadRequest();
        return new JsonResult(await query.PatternsAsync(request, actor.Actor, tops, bottoms, HttpContext.TraceIdentifier, ct), ResponseJson);
    }

    [HttpGet("structure/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> StructureStatus([FromServices] StructureAccess access)
    {
        var enabled = await CanReadStructureAsync(access);
        return Ok(new { enabled, creditsPerSymbolPerDay = ChartStructureBilling.Price });
    }

    [HttpPost("structure")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> OpenStructure(
        [FromBody] ChartStructureRequest request,
        [FromServices] StructureAccess access,
        [FromServices] ICurrentActorContext actor,
        [FromServices] ChartStructureQuery query,
        CancellationToken cancellationToken)
    {
        if (!await CanReadStructureAsync(access)) return NotFound();
        if (request.PriceSource is not ("Close" or "Last") || string.IsNullOrWhiteSpace(request.Symbol) || request.Symbol.Length > 40 ||
            request.Version is not { Length: 16 } || !request.Version.All(Uri.IsHexDigit))
            return BadRequest();
        var result = await query.OpenAsync(request, actor.Actor, HttpContext.TraceIdentifier, cancellationToken);
        return new JsonResult(result, ResponseJson);
    }

    private async Task<bool> CanReadStructureAsync(StructureAccess access) =>
        await IsOpenAsync() && (access.Audience == ChartAudience.All ||
            access.Audience == ChartAudience.Admins &&
            (await authorization.AuthorizeAsync(User, AuthorizationPolicies.DataAdmin)).Succeeded);

    [HttpPost("layouts")]
    [RequestSizeLimit(100000)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Layouts([FromBody] LayoutRequest request,
        [FromServices] ChartLayoutService layouts, [FromServices] ICurrentActorContext actor,
        [FromServices] IConfiguration config,
        [FromServices] FinancialCopilot.Application.FinancialData.Technical.Overview.ITechnicalInstrumentLookup instruments,
        CancellationToken ct)
    {
        if (!config.GetValue<bool>("TechnicalChart:LayoutsEnabled") || !await IsOpenAsync()) return NotFound();
        if (request.Action == "autosave" || (request.Action is "create" or "replace" && request.Kind != "template"))
        {
            if (!ChartDocument.ValidContext(request.Context)) return BadRequest();
            var code = long.Parse(request.Context!.Split('/')[0]);
            if (await instruments.FindByCodeAsync(code, ct) is null) return BadRequest();
        }
        var result = await layouts.ExecuteAsync(actor.Actor, request, ct,
            config.GetValue<bool>("TechnicalChart:AdvancedDrawingsEnabled"));
        return StatusCode(result.Status, result.Value);
    }

    private async Task<bool> IsOpenAsync() =>
        settings.Audience switch
        {
            ChartAudience.All => true,
            ChartAudience.Admins => (await authorization.AuthorizeAsync(User, AuthorizationPolicies.DataAdmin)).Succeeded,
            _ => false
        };

    internal static TechnicalTimeframe? ParseTimeframe(string? value) => (value ?? "D").Trim().ToUpperInvariant() switch
    {
        "D" or "DAILY" => TechnicalTimeframe.Daily,
        "W" or "WEEKLY" => TechnicalTimeframe.Weekly,
        "M" or "MONTHLY" => TechnicalTimeframe.Monthly,
        _ => null
    };

    internal static ChartPriceBasis? ParseBasis(string? value) => (value ?? "adjusted").Trim().ToLowerInvariant() switch
    {
        "adjusted" => ChartPriceBasis.Adjusted,
        "raw" => ChartPriceBasis.Raw,
        _ => null
    };
}

public sealed record ChartStatusResponse(bool Enabled)
{
    public bool AdvancedDrawings { get; init; }
}
