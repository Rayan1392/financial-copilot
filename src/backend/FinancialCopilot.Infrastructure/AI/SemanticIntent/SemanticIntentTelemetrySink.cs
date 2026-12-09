using System.Diagnostics;
using System.Diagnostics.Metrics;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Infrastructure.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.SemanticIntent;

/// <summary>
/// Feature 196 task 1.10 (C5, C7): one structured log line and metrics per turn the layer took part in, split by entry,
/// path and shadow. Cost is estimated from the configured <c>ModelPrices</c>, for logs only (never a charge). Holds the
/// question's hash, never its text. Task 10.1: the record also goes to the turn log behind the admin tab, through a
/// bounded queue that never makes the turn wait.
/// </summary>
public sealed class LoggingSemanticIntentTelemetrySink(
    IOptions<UsageBasedCreditBillingOptions> creditOptions,
    UsageBasedCreditCalculator calculator,
    ILogger<LoggingSemanticIntentTelemetrySink> logger,
    SemanticIntentTurnQueue? turnLog = null,
    TimeProvider? time = null) : ISemanticIntentTelemetrySink
{
    private static readonly Meter Meter = new("FinancialCopilot.SemanticIntent");
    private static readonly Counter<long> Turns = Meter.CreateCounter<long>("semantic_intent.turns");
    private static readonly Counter<long> LlmCalls = Meter.CreateCounter<long>("semantic_intent.llm_calls");
    private static readonly Counter<long> Hallucinated = Meter.CreateCounter<long>("semantic_intent.hallucinated_fields");
    private static readonly Histogram<double> LatencyMs = Meter.CreateHistogram<double>("semantic_intent.latency_ms");
    private static readonly Histogram<double> CostUsd = Meter.CreateHistogram<double>("semantic_intent.cost_usd");

    public void Record(SemanticIntentTelemetry telemetry)
    {
        try
        {
            var cost = EstimateUsd(creditOptions.Value.ToPolicy(), calculator, telemetry.Calls);
            var tags = new TagList
            {
                { "entry", telemetry.Entry.ToString() },
                { "outcome", telemetry.Outcome.ToString() },
                { "path", telemetry.Path.ToString() },
                { "shadow", telemetry.Shadow },
                { "chunked", telemetry.Chunks > 1 }
            };
            Turns.Add(1, tags);
            LlmCalls.Add(telemetry.LlmCalls, tags);
            Hallucinated.Add(telemetry.HallucinatedFields, tags);
            if (telemetry.Outcome == SemanticIntentOutcome.Planned)
                LatencyMs.Record(telemetry.LatencyMilliseconds, tags);
            if (cost is { } usd)
                CostUsd.Record((double)usd, tags);
            if (turnLog is not null && SemanticIntentTurnEntry.From(telemetry, cost, (time ?? TimeProvider.System).GetUtcNow()) is { } entry)
                turnLog.TryEnqueue(entry);

            logger.LogInformation(
                "Semantic intent turn. Mode={Mode} Shadow={Shadow} Pack={Pack} Entry={Entry} Outcome={Outcome} Path={Path} " +
                "LlmCalls={LlmCalls} Chunks={Chunks} InputTokens={InputTokens} CachedInputTokens={CachedInputTokens} " +
                "OutputTokens={OutputTokens} EstimatedCostUsd={EstimatedCostUsd} SchemaValid={SchemaValid} " +
                "HallucinatedFields={HallucinatedFields} DroppedFields={DroppedFields} IntentsAsked={IntentsAsked} " +
                "IntentsExecuted={IntentsExecuted} PrimaryIntent={PrimaryIntent} PrimaryCapability={PrimaryCapability} " +
                "FallbackReason={FallbackReason} Circuit={Circuit} LatencyMs={LatencyMs} UnreadParts={UnreadParts} " +
                "LowConfidence={LowConfidence} ShadowDropped={ShadowDropped} QueryHash={QueryHash} CorrelationId={CorrelationId}",
                telemetry.Mode, telemetry.Shadow, telemetry.PackCode, telemetry.Entry, telemetry.Outcome, telemetry.Path,
                telemetry.LlmCalls, telemetry.Chunks, Sum(telemetry.Calls, call => call.InputTokens),
                Sum(telemetry.Calls, call => call.CachedInputTokens), Sum(telemetry.Calls, call => call.OutputTokens), cost,
                telemetry.SchemaValid, telemetry.HallucinatedFields, telemetry.DroppedFields, telemetry.IntentsAsked,
                telemetry.IntentsExecuted, telemetry.PrimaryIntent, telemetry.PrimaryCapability, telemetry.FallbackReason,
                telemetry.CircuitState, telemetry.LatencyMilliseconds, string.Join(',', telemetry.UnreadParts),
                telemetry.LowConfidence, telemetry.ShadowDropped, telemetry.QueryHash, telemetry.CorrelationId);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Telemetry never breaks a turn.
            logger.LogWarning(exception, "Semantic intent telemetry failed. CorrelationId={CorrelationId}", telemetry.CorrelationId);
        }
    }

    /// <summary>Token cost of the turn's calls from <c>ModelPrices</c>; null when a call's price or usage is unknown.</summary>
    internal static decimal? EstimateUsd(UsageBasedCreditPolicy policy, UsageBasedCreditCalculator calculator, IReadOnlyList<IntentCallUsage> calls)
    {
        if (calls.Count == 0)
            return 0m;
        if (calls.Any(call => call.ProviderKey is null || call.ModelKey is null || policy.FindPrice(call.ProviderKey, call.ModelKey) is null))
            return null;
        var priced = calls;
        var charge = calculator.Calculate(policy, priced.Select(call => new ModelCallUsage(
            call.ProviderKey!,
            call.ModelKey!,
            call.InputTokens,
            call.CachedInputTokens,
            call.OutputTokens,
            call.ProviderReportedCost,
            call.ProviderReportedCurrency)).ToArray());
        return charge.CostComplete ? charge.ActualCost : null;
    }

    private static int? Sum(IReadOnlyList<IntentCallUsage> calls, Func<IntentCallUsage, int?> selector) =>
        calls.Count == 0 ? 0 : calls.Select(selector).Any(value => value is null) ? null : calls.Sum(call => selector(call)!.Value);
}
