namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>
/// Feature 196 task 10.1 (C5, C7): one stored turn of the layer, for the admin tab «درک پرسش اختیار» and the
/// conversation-log filter. Ids, codes and numbers only: never the question text (its hash is kept).
/// </summary>
public sealed record SemanticIntentTurnEntry(
    Guid Id,
    DateTimeOffset OccurredAt,
    DateTimeOffset TurnStartedAt,
    Guid TenantId,
    Guid? ConversationId,
    string CorrelationId,
    string QueryHash,
    SemanticIntentMode Mode,
    bool Shadow,
    string? PackCode,
    IntentEntry Entry,
    SemanticIntentOutcome Outcome,
    IntentExtractionPath Path,
    int LlmCalls,
    int FailedCalls,
    int Chunks,
    int? InputTokens,
    int? CachedInputTokens,
    int? OutputTokens,
    decimal? EstimatedCostUsd,
    long LatencyMilliseconds,
    bool? SchemaValid,
    int HallucinatedFields,
    int IntentsAsked,
    int IntentsExecuted,
    string? PrimaryIntent,
    string? PrimaryCapability,
    string? FallbackReason,
    bool LowConfidence)
{
    /// <summary>The persisted form of a telemetry record; null when it names no tenant (never stored).</summary>
    public static SemanticIntentTurnEntry? From(SemanticIntentTelemetry telemetry, decimal? estimatedCostUsd, DateTimeOffset now)
    {
        if (telemetry.TenantId == Guid.Empty) return null;
        return new SemanticIntentTurnEntry(
            Guid.NewGuid(),
            now,
            telemetry.TurnStartedAt ?? now,
            telemetry.TenantId,
            telemetry.ConversationId,
            Truncate(telemetry.CorrelationId, 200)!,
            telemetry.QueryHash,
            telemetry.Mode,
            telemetry.Shadow,
            Truncate(telemetry.PackCode, 64),
            telemetry.Entry,
            telemetry.Outcome,
            telemetry.Path,
            telemetry.LlmCalls,
            telemetry.Calls.Count(call => call.FailureCode is not null),
            telemetry.Chunks,
            Sum(telemetry.Calls, call => call.InputTokens),
            Sum(telemetry.Calls, call => call.CachedInputTokens),
            Sum(telemetry.Calls, call => call.OutputTokens),
            estimatedCostUsd,
            telemetry.LatencyMilliseconds,
            telemetry.SchemaValid,
            telemetry.HallucinatedFields,
            telemetry.IntentsAsked,
            telemetry.IntentsExecuted,
            Truncate(telemetry.PrimaryIntent, 64),
            Truncate(telemetry.PrimaryCapability, 64),
            Truncate(telemetry.FallbackReason, 64),
            telemetry.LowConfidence);
    }

    private static int? Sum(IReadOnlyList<IntentCallUsage> calls, Func<IntentCallUsage, int?> selector) =>
        calls.Count == 0 ? 0 : calls.Select(selector).Any(value => value is null) ? null : calls.Sum(call => selector(call)!.Value);

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..length];
}

/// <summary>Stores and prunes the turn log. Writes are batched by a background writer; nothing waits on them.</summary>
public interface ISemanticIntentTurnStore
{
    Task AddAsync(IReadOnlyList<SemanticIntentTurnEntry> entries, CancellationToken cancellationToken);

    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

/// <summary>The conversation-log filter by the layer's part in a turn (design §11).</summary>
public enum SemanticIntentLogFilter
{
    /// <summary>Any turn the layer took part in (fast path, shadow, planned).</summary>
    Any,

    FastPath,

    /// <summary>The model read the question (single call or chunked).</summary>
    Llm,

    /// <summary>The model failed or was skipped and the deterministic reading was used.</summary>
    Fallback,

    Shadow
}

public static class SemanticIntentLogFilters
{
    public static SemanticIntentLogFilter? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "any" => SemanticIntentLogFilter.Any,
        "fast_path" => SemanticIntentLogFilter.FastPath,
        "llm" => SemanticIntentLogFilter.Llm,
        "fallback" => SemanticIntentLogFilter.Fallback,
        "shadow" => SemanticIntentLogFilter.Shadow,
        _ => null
    };
}

/// <summary>One day × entry × chunked group of the admin summary (C7: cost and latency split by entry and chunking).</summary>
public sealed record SemanticIntentDailySummaryRow(
    DateOnly Day,
    IntentEntry Entry,
    bool Chunked,
    bool Shadow,
    int Turns,
    int LlmCalls,
    int FailedCalls,
    int Fallbacks,
    int FastPaths,
    double? LatencyP50Milliseconds,
    double? LatencyP95Milliseconds,
    long InputTokens,
    long OutputTokens,
    decimal CostUsd,
    int TurnsWithoutCost,
    int HallucinatedFields);

public sealed record SemanticIntentSummaryQuery(DateOnly FromDay, DateOnly ToDay, IntentEntry? Entry = null, bool? Shadow = null);

public sealed record SemanticIntentTurnsQuery(
    int Page = 1,
    int PageSize = 50,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    IntentEntry? Entry = null,
    IntentExtractionPath? Path = null,
    SemanticIntentOutcome? Outcome = null,
    bool? Shadow = null,
    bool? WithFallback = null);

public sealed record SemanticIntentTurnsPage(
    IReadOnlyList<SemanticIntentTurnEntry> Items,
    int Page,
    int PageSize,
    int TotalCount);

public interface ISemanticIntentTurnQueries
{
    Task<IReadOnlyList<SemanticIntentDailySummaryRow>> GetDailySummaryAsync(
        Guid tenantId, SemanticIntentSummaryQuery query, CancellationToken cancellationToken);

    Task<SemanticIntentTurnsPage> GetTurnsAsync(Guid tenantId, SemanticIntentTurnsQuery query, CancellationToken cancellationToken);
}

public static class SemanticIntentTurnQueryRules
{
    public const int MaximumDays = 90;
    public const int MaximumPageSize = 100;

    public static IReadOnlyDictionary<string, string> Validate(SemanticIntentSummaryQuery query)
    {
        var errors = new Dictionary<string, string>();
        if (query.ToDay < query.FromDay) errors["toDay"] = "The end day is before the start day.";
        else if (query.ToDay.DayNumber - query.FromDay.DayNumber + 1 > MaximumDays)
            errors["fromDay"] = $"At most {MaximumDays} days.";
        return errors;
    }

    public static IReadOnlyDictionary<string, string> Validate(SemanticIntentTurnsQuery query)
    {
        var errors = new Dictionary<string, string>();
        if (query.Page < 1) errors["page"] = "The page starts at 1.";
        if (query.PageSize is < 1 or > MaximumPageSize) errors["pageSize"] = $"The page size is 1 to {MaximumPageSize}.";
        if (query.FromUtc is { } from && query.ToUtc is { } to && to <= from) errors["toUtc"] = "The end is not after the start.";
        return errors;
    }
}
