using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 196 task 10.1: the admin tab «درک پرسش اختیار» — the Semantic Intent Layer's turn log, per day and split by
/// entry and chunked vs single (C7), and its recent turns. Read-only; codes and numbers only, never question text.
/// </summary>
[ApiController]
[Route("api/v1/admin/ai/semantic-intent")]
[Authorize]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminSemanticIntentController(
    ICurrentActorContext actorContext,
    ISemanticIntentTurnQueries queries,
    SemanticIntentOptions options,
    TimeProvider time) : ControllerBase
{
    [HttpGet("summary")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminSemanticIntentSummaryHttpResponse>> GetSummary(
        [FromQuery] DateOnly? fromDay = null,
        [FromQuery] DateOnly? toDay = null,
        [FromQuery] string? entry = null,
        [FromQuery] bool? shadow = null,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var to = toDay ?? today;
        var query = new SemanticIntentSummaryQuery(fromDay ?? to.AddDays(-13), to, ParseEnum<IntentEntry>(entry, "entry"), shadow);
        foreach (var error in SemanticIntentTurnQueryRules.Validate(query)) ModelState.AddModelError(error.Key, error.Value);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var rows = await queries.GetDailySummaryAsync(actorContext.Actor.TenantId, query, cancellationToken);
        return Ok(new AdminSemanticIntentSummaryHttpResponse(
            options.Mode.ToString(), options.CanaryPercent, query.FromDay, query.ToDay,
            rows.Select(row => new AdminSemanticIntentDayHttp(
                row.Day, row.Entry.ToString(), row.Chunked, row.Shadow, row.Turns, row.LlmCalls, row.FailedCalls, row.Fallbacks,
                row.FastPaths, row.LatencyP50Milliseconds, row.LatencyP95Milliseconds, row.InputTokens, row.OutputTokens,
                row.CostUsd, row.TurnsWithoutCost, row.HallucinatedFields)).ToArray()));
    }

    [HttpGet("turns")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminSemanticIntentTurnsHttpResponse>> GetTurns(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        [FromQuery] string? entry = null,
        [FromQuery] string? path = null,
        [FromQuery] string? outcome = null,
        [FromQuery] bool? shadow = null,
        [FromQuery] bool? fallback = null,
        CancellationToken cancellationToken = default)
    {
        var query = new SemanticIntentTurnsQuery(
            page, pageSize, fromUtc, toUtc,
            ParseEnum<IntentEntry>(entry, "entry"),
            ParseEnum<IntentExtractionPath>(path, "path"),
            ParseEnum<SemanticIntentOutcome>(outcome, "outcome"),
            shadow, fallback);
        foreach (var error in SemanticIntentTurnQueryRules.Validate(query)) ModelState.AddModelError(error.Key, error.Value);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var result = await queries.GetTurnsAsync(actorContext.Actor.TenantId, query, cancellationToken);
        return Ok(new AdminSemanticIntentTurnsHttpResponse(
            result.Items.Select(item => new AdminSemanticIntentTurnHttp(
                item.Id, item.TurnStartedAt, item.ConversationId, item.CorrelationId, item.QueryHash, item.Mode.ToString(),
                item.Shadow, item.PackCode, item.Entry.ToString(), item.Outcome.ToString(), item.Path.ToString(), item.LlmCalls,
                item.FailedCalls, item.Chunks, item.InputTokens, item.OutputTokens, item.EstimatedCostUsd,
                item.LatencyMilliseconds, item.SchemaValid, item.HallucinatedFields, item.IntentsAsked, item.IntentsExecuted,
                item.PrimaryIntent, item.PrimaryCapability, item.FallbackReason, item.LowConfidence)).ToArray(),
            result.Page, result.PageSize, result.TotalCount));
    }

    private TEnum? ParseEnum<TEnum>(string? value, string name) where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)) return parsed;
        ModelState.AddModelError(name, $"Use one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
        return null;
    }
}

public sealed record AdminSemanticIntentSummaryHttpResponse(
    string Mode,
    int CanaryPercent,
    DateOnly FromDay,
    DateOnly ToDay,
    IReadOnlyList<AdminSemanticIntentDayHttp> Days);

public sealed record AdminSemanticIntentDayHttp(
    DateOnly Day, string Entry, bool Chunked, bool Shadow, int Turns, int LlmCalls, int FailedCalls, int Fallbacks,
    int FastPaths, double? LatencyP50Milliseconds, double? LatencyP95Milliseconds, long InputTokens, long OutputTokens,
    decimal CostUsd, int TurnsWithoutCost, int HallucinatedFields);

public sealed record AdminSemanticIntentTurnHttp(
    Guid Id, DateTimeOffset TurnStartedAt, Guid? ConversationId, string CorrelationId, string QueryHash, string Mode,
    bool Shadow, string? PackCode, string Entry, string Outcome, string Path, int LlmCalls, int FailedCalls, int Chunks,
    int? InputTokens, int? OutputTokens, decimal? EstimatedCostUsd, long LatencyMilliseconds, bool? SchemaValid,
    int HallucinatedFields, int IntentsAsked, int IntentsExecuted, string? PrimaryIntent, string? PrimaryCapability,
    string? FallbackReason, bool LowConfidence);

public sealed record AdminSemanticIntentTurnsHttpResponse(
    IReadOnlyList<AdminSemanticIntentTurnHttp> Items, int Page, int PageSize, int TotalCount);
