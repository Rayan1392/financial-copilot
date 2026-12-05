using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

public sealed record FundImportNewFundBody(Guid TradingInstrumentId, string? OfficialName, IReadOnlyList<string>? Aliases);

/// <summary>One name's choice; <c>NoListedSymbol</c> is «نماد بورسی ندارد» (BUG-095).</summary>
public sealed record FundImportMappingBody(string RawName, Guid? TradingInstrumentId, string? LinkedName, bool NoListedSymbol = false);

/// <summary>
/// Change unresolved-backfill: <c>Apply</c> false is a dry run that writes nothing; <c>ExcludedNames</c> are the names the
/// admin unticked (at most 5,000).
/// </summary>
public sealed record FundSymbolBackfillBody(bool Apply, IReadOnlyList<string>? ExcludedNames = null);
public sealed record FundReprocessBody(bool Apply);

/// <summary>Change manual-choices: the admin's choices for stored «نیاز به بررسی» names (at most 1,000).</summary>
public sealed record FundSymbolChoiceBody(string Name, Guid? TradingInstrumentId, bool NoListedSymbol = false);
public sealed record FundSymbolChoicesBody(IReadOnlyList<FundSymbolChoiceBody>? Choices);

/// <summary>Change unlisted-funds: a new fund with no exchange symbol («این صندوق نماد بورسی ندارد»).</summary>
public sealed record FundImportUnlistedFundBody(string? FundName, string? CodalSymbol, string? OfficialName, IReadOnlyList<string>? Aliases);

public sealed record FundImportConfirmBody(
    Guid? FundId,
    FundImportNewFundBody? NewFund,
    IReadOnlyList<FundImportMappingBody>? Mappings,
    bool ReplaceExisting,
    FundImportUnlistedFundBody? UnlistedFund = null);

/// <summary>Change unlisted-funds: <c>Apply</c> false is a dry run that writes nothing.</summary>
public sealed record UnlistedFundCleanupBody(bool Apply);

/// <summary>Feature 179: manual import of a monthly portfolio disclosure, in two steps (preview, then confirm).</summary>
[ApiController]
[Route("api/v1/admin/fund-portfolio-imports")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class FundPortfolioImportController(
    IPreviewFundPortfolioImportUseCase preview,
    IConfirmFundPortfolioImportUseCase confirm,
    IGetFundImportFundContextUseCase fundContext,
    IBackfillFundSecuritySymbolsUseCase backfill,
    IApplyFundSymbolChoicesUseCase symbolChoices,
    IRunUnlistedFundCleanupUseCase unlistedCleanup,
    ICurrentActorContext actor,
    ILogger<FundPortfolioImportController> logger) : ControllerBase
{
    private const long MultipartLimit = FundMonthlyDisclosureProfile.MaxFileBytes + 64 * 1024;
    private static readonly TimeSpan ReprocessTimeout = TimeSpan.FromSeconds(120);

    [HttpPost("preview")]
    [RequestSizeLimit(MultipartLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = MultipartLimit)]
    public async Task<ActionResult<FundImportPreview>> Preview([FromForm] IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
            return FundAdminProblems.Refuse(this, FundImportFailure.InvalidFile, "فایل اکسل را انتخاب کنید.");
        if (file.Length > FundMonthlyDisclosureProfile.MaxFileBytes)
            return FundAdminProblems.Refuse(this, FundImportFailure.InvalidFile, "حجم فایل بیش از ۱۰ مگابایت است.");

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, cancellationToken);
        var result = await preview.ExecuteAsync(buffer.ToArray(), Path.GetFileName(file.FileName), file.ContentType, ActorId, cancellationToken);
        return result.Preview is null ? FundAdminProblems.Refuse(this, result.Failure, result.Message) : FundAdminProblems.Json(result.Preview);
    }

    /// <summary>
    /// Change fund-selection-by-symbol: the same-month report and previous-month checks for the fund the admin chose
    /// (no <paramref name="fundId"/>: a new fund).
    /// </summary>
    [HttpGet("{previewId:guid}/fund-context")]
    public async Task<ActionResult<FundImportFundContext>> FundContext(Guid previewId, [FromQuery] Guid? fundId, CancellationToken cancellationToken)
    {
        var result = await fundContext.ExecuteAsync(previewId, fundId, ActorId, cancellationToken);
        return result.Context is null ? FundAdminProblems.Refuse(this, result.Failure, result.Message) : FundAdminProblems.Json(result.Context);
    }

    /// <summary>
    /// Change portfolio-accuracy (BUG-107): re-reads every active monthly report from its stored workbook and corrects
    /// the derived values of its lines. <c>apply = false</c> (default) only reports what would change.
    /// </summary>
    [HttpPost("reprocess")]
    public async Task<ActionResult<FundReprocessResult>> Reprocess(
        [FromBody] FundReprocessBody? body,
        [FromServices] IReprocessStoredFundReportsUseCase reprocess,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReprocessTimeout);
        var result = await reprocess.ExecuteAsync(body?.Apply == true, ActorId, HttpContext.TraceIdentifier, timeout.Token);
        return FundAdminProblems.Json(result);
    }

    /// <summary>
    /// BUG-110 (OQ-370): «بازخوانی کامل» — re-reads every active monthly report from its stored workbook with today's
    /// reader; a report that reads differently (pages of a multi-sheet table, a commodity sheet, deposits) is written
    /// again as a new superseding revision. <c>apply = false</c> (default) only lists the reports.
    /// </summary>
    [HttpPost("rebuild")]
    public async Task<ActionResult<FundRebuildResult>> Rebuild(
        [FromBody] FundReprocessBody? body,
        [FromServices] IRebuildStoredFundReportsUseCase rebuild,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReprocessTimeout);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await rebuild.ExecuteAsync(body?.Apply == true, ActorId, HttpContext.TraceIdentifier, timeout.Token);
        foreach (var item in result.Items)
            logger.LogInformation("Fund report rebuild {Mode}: {Fund} {Month} lines {Before}→{After}, value {ValueBefore}→{ValueAfter}, sheets added {Sheets}. CorrelationId={CorrelationId}",
                result.Mode, item.FundName, item.Month, item.LinesBefore, item.LinesAfter, item.ValueBefore, item.ValueAfter,
                string.Join("، ", item.SheetsAdded), HttpContext.TraceIdentifier);
        logger.LogInformation("Fund report rebuild {Mode} finished in {ElapsedMs} ms: {Reports} reports, {Changed} to rebuild, {Review} for review. CorrelationId={CorrelationId}",
            result.Mode, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, result.Reports, result.ReportsChanged,
            result.NeedsReview.Count, HttpContext.TraceIdentifier);
        return FundAdminProblems.Json(result);
    }

    [HttpPost("{previewId:guid}/confirm")]
    public async Task<ActionResult<FundImportConfirmResult>> Confirm(Guid previewId, [FromBody] FundImportConfirmBody body, CancellationToken cancellationToken)
    {
        var request = new FundImportConfirmRequest(
            previewId,
            body.FundId,
            body.NewFund is null ? null : new FundImportNewFund(body.NewFund.TradingInstrumentId, body.NewFund.OfficialName, body.NewFund.Aliases ?? []),
            (body.Mappings ?? []).Take(1_000).Select(mapping => new FundImportMappingChoice(mapping.RawName, mapping.TradingInstrumentId, mapping.LinkedName, mapping.NoListedSymbol)).ToArray(),
            body.ReplaceExisting,
            ActorId,
            HttpContext.TraceIdentifier,
            UnlistedFund: body.UnlistedFund is { } unlisted
                ? new FundImportUnlistedFund(unlisted.FundName, unlisted.CodalSymbol, unlisted.OfficialName, (unlisted.Aliases ?? []).Take(50).ToArray())
                : null);
        var result = await confirm.ExecuteAsync(request, cancellationToken);
        if (result.Failure == FundImportFailure.None) return FundAdminProblems.Json(result);
        return FundAdminProblems.Refuse(this, result.Failure, result.Message,
            result.Failure == FundImportFailure.FundExists ? result.FundId : null);
    }

    /// <summary>
    /// Change unlisted-funds (OQ-373 a): funds registered from Codal before this change with the Codal symbol in their
    /// symbol and no market instrument. A dry run (<c>apply</c> false) only lists them; apply moves the symbol to the Codal
    /// symbol (an umbrella sub-fund keeps it as an alias). Running it again changes nothing.
    /// </summary>
    [HttpPost("unlisted-fund-cleanup")]
    public async Task<ActionResult<UnlistedFundCleanupReport>> UnlistedFundCleanup([FromBody] UnlistedFundCleanupBody body, CancellationToken cancellationToken)
    {
        var report = await unlistedCleanup.ExecuteAsync(body.Apply, cancellationToken);
        foreach (var item in report.Items)
            logger.LogInformation(
                "Unlisted fund cleanup {Mode}: fund {FundId} symbol {Symbol} → Codal symbol {CodalSymbol}, alias added {Alias}, catalog has unit {HasUnit}. CorrelationId={CorrelationId}",
                report.Applied ? "apply" : "dry-run", item.FundId, item.CurrentSymbol, item.CodalSymbolAfter, item.AliasAdded ?? "-",
                item.CatalogHasFundUnit, HttpContext.TraceIdentifier);
        logger.LogInformation("Unlisted fund cleanup {Mode}: {Count} funds listed, {Changed} changed. CorrelationId={CorrelationId}",
            report.Applied ? "apply" : "dry-run", report.Items.Count, report.Changed, HttpContext.TraceIdentifier);
        return FundAdminProblems.Json(report);
    }

    /// <summary>
    /// Change unresolved-backfill: matches the stored lines that still have no symbol. A dry run (<c>apply</c> false) only
    /// reports; apply fills null instruments and saves the mappings. 409 <c>BACKFILL_RUNNING</c> while another apply runs.
    /// </summary>
    [HttpPost("symbol-backfill")]
    public async Task<ActionResult<FundSymbolBackfillReport>> SymbolBackfill([FromBody] FundSymbolBackfillBody body, CancellationToken cancellationToken)
    {
        var correlationId = HttpContext.TraceIdentifier;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await backfill.ExecuteAsync(body.Apply, (body.ExcludedNames ?? []).Take(5_000).ToArray(), ActorId, correlationId, cancellationToken);
        if (result.Report is not { } report)
            return FundAdminProblems.Refuse(this, FundImportFailure.BackfillRunning, result.Message);

        foreach (var item in report.Matched)
            logger.LogInformation("Fund symbol backfill {Mode} matched {Name} by {Rule} to {Symbol} ({Lines} lines, {Snapshots} snapshot rows). CorrelationId={CorrelationId}",
                report.Applied ? "apply" : "dry-run", item.Name, item.Rule, item.Symbol, item.Lines, item.SnapshotRows, correlationId);
        logger.LogInformation(
            "Fund symbol backfill {Mode} finished in {ElapsedMs} ms: {Rules}; needs review {Review}; skipped no-listed-symbol {Skipped}; excluded {Excluded}; status fixed {StatusFixed}. CorrelationId={CorrelationId}",
            report.Applied ? "apply" : "dry-run", (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            string.Join(", ", report.RuleCounts.Select(pair => $"{pair.Key}={pair.Value}")), report.NeedsReview.Count,
            report.SkippedNoListedSymbol, report.Excluded?.Count ?? 0, report.StatusFixedRows, correlationId);
        return FundAdminProblems.Json(report);
    }

    /// <summary>
    /// Change manual-choices: saves the admin's symbol or «نماد بورسی ندارد» for stored names and writes the symbol on the
    /// rows that have none. 400 over 1,000 choices; 409 <c>BACKFILL_RUNNING</c> while an apply runs.
    /// </summary>
    [HttpPost("symbol-backfill/choices")]
    public async Task<ActionResult<FundSymbolChoicesResult>> SymbolChoices([FromBody] FundSymbolChoicesBody body, CancellationToken cancellationToken)
    {
        var choices = (body.Choices ?? []).Select(choice => new FundSymbolChoice(choice.Name ?? string.Empty, choice.TradingInstrumentId, choice.NoListedSymbol)).ToArray();
        if (choices.Length > ApplyFundSymbolChoicesUseCase.MaxChoices)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: $"حداکثر {ApplyFundSymbolChoicesUseCase.MaxChoices} انتخاب در هر بار.");

        var correlationId = HttpContext.TraceIdentifier;
        var result = await symbolChoices.ExecuteAsync(choices, ActorId, correlationId, cancellationToken);
        if (result.Busy) return FundAdminProblems.Refuse(this, FundImportFailure.BackfillRunning, result.Message);

        foreach (var item in result.Applied)
            logger.LogInformation("Fund symbol choice: {Name} set to {Symbol} ({Lines} lines, {Snapshots} snapshot rows). CorrelationId={CorrelationId}",
                item.Name, item.Symbol, item.Lines, item.SnapshotRows, correlationId);
        logger.LogInformation("Fund symbol choices: {Applied} symbols, {NoListed} «no listed symbol», {Rejected} refused. CorrelationId={CorrelationId}",
            result.Applied.Count, result.NoListedSymbol.Count, result.Rejected.Count, correlationId);
        return FundAdminProblems.Json(result);
    }

    private string ActorId => actor.Actor.ActorId.ToString("N");
}

/// <summary>Problem details with a stable <c>code</c> for every refusal of the Feature 179 admin routes.</summary>
internal static class FundAdminProblems
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>200 with enums written as names («NewEntry», «Warning»), which the admin page reads.</summary>
    public static JsonResult Json(object? value) => new(value, SerializerOptions);

    /// <param name="existingFundId">Change unlisted-funds: the registered fund a <c>FUND_EXISTS</c> refusal names.</param>
    public static ObjectResult Refuse(ControllerBase controller, FundImportFailure failure, string? message, Guid? existingFundId = null)
    {
        var status = failure switch
        {
            FundImportFailure.PreviewNotFound or FundImportFailure.FundNotFound or FundImportFailure.ReportNotFound => StatusCodes.Status404NotFound,
            FundImportFailure.PreviewNotYours => StatusCodes.Status403Forbidden,
            FundImportFailure.PreviewExpired => StatusCodes.Status410Gone,
            FundImportFailure.MonthExists or FundImportFailure.AliasTaken or FundImportFailure.SymbolTaken or FundImportFailure.BackfillRunning
                or FundImportFailure.FundExists => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        var problem = new ProblemDetails { Status = status, Title = message ?? failure.ToString(), Detail = message };
        problem.Extensions["code"] = Code(failure);
        if (existingFundId is { } fundId) problem.Extensions["existingFundId"] = fundId;
        return controller.StatusCode(status, problem);
    }

    /// <summary>MonthExists → MONTH_EXISTS.</summary>
    public static string Code(FundImportFailure failure) =>
        string.Concat(failure.ToString().Select((ch, index) => index > 0 && char.IsUpper(ch) ? "_" + ch : ch.ToString())).ToUpperInvariant();
}
