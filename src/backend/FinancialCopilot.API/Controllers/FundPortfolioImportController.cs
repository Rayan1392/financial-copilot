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

public sealed record FundReprocessBody(bool Apply);

public sealed record FundImportConfirmBody(Guid? FundId, FundImportNewFundBody? NewFund, IReadOnlyList<FundImportMappingBody>? Mappings, bool ReplaceExisting);

/// <summary>Feature 179: manual import of a monthly portfolio disclosure, in two steps (preview, then confirm).</summary>
[ApiController]
[Route("api/v1/admin/fund-portfolio-imports")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class FundPortfolioImportController(
    IPreviewFundPortfolioImportUseCase preview,
    IConfirmFundPortfolioImportUseCase confirm,
    IGetFundImportFundContextUseCase fundContext,
    ICurrentActorContext actor) : ControllerBase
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
            HttpContext.TraceIdentifier);
        var result = await confirm.ExecuteAsync(request, cancellationToken);
        return result.Failure == FundImportFailure.None ? FundAdminProblems.Json(result) : FundAdminProblems.Refuse(this, result.Failure, result.Message);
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

    public static ObjectResult Refuse(ControllerBase controller, FundImportFailure failure, string? message)
    {
        var status = failure switch
        {
            FundImportFailure.PreviewNotFound or FundImportFailure.FundNotFound or FundImportFailure.ReportNotFound => StatusCodes.Status404NotFound,
            FundImportFailure.PreviewNotYours => StatusCodes.Status403Forbidden,
            FundImportFailure.PreviewExpired => StatusCodes.Status410Gone,
            FundImportFailure.MonthExists or FundImportFailure.AliasTaken or FundImportFailure.SymbolTaken => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        var problem = new ProblemDetails { Status = status, Title = message ?? failure.ToString(), Detail = message };
        problem.Extensions["code"] = Code(failure);
        return controller.StatusCode(status, problem);
    }

    /// <summary>MonthExists → MONTH_EXISTS.</summary>
    public static string Code(FundImportFailure failure) =>
        string.Concat(failure.ToString().Select((ch, index) => index > 0 && char.IsUpper(ch) ? "_" + ch : ch.ToString())).ToUpperInvariant();
}
