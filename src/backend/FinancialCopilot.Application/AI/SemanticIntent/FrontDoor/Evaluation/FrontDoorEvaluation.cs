using System.Diagnostics;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;

public static class FrontDoorEvalStates
{
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
    public const string StoppedCallCap = "stopped_call_cap";
    public const string StoppedCostCap = "stopped_cost_cap";
    public const string StoppedTimeCap = "stopped_time_cap";
    public const string Failed = "failed";
}

/// <summary>Report header (FR-9, review R14): everything needed to reproduce and compare a run, no question text.</summary>
public sealed record FrontDoorEvalHeader(
    string RunId,
    string Dataset,
    string? DatasetHash,
    string? GoldHash,
    string PromptHash,
    int CatalogVersion,
    string SchemaVersion,
    string? ModelKey,
    int OfferedIntents,
    int ExecutableIntents,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string State,
    int Requested,
    int Done,
    int ProviderCalls,
    decimal CostUsd,
    string? CircuitState);

/// <summary>The private report (S7: the owner saves it before turning the endpoint off; it is never logged).</summary>
public sealed record FrontDoorEvalReport(
    FrontDoorEvalHeader Header,
    FrontDoorEvalMetrics? Overall,
    IReadOnlyDictionary<string, FrontDoorEvalMetrics> ByDomain,
    IReadOnlyList<FrontDoorEvalItemResult> Items);

/// <summary>Pause between items; a port so tests need not wait.</summary>
public interface IFrontDoorEvalPacer
{
    Task PauseAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class TimeProviderPacer(TimeProvider timeProvider) : IFrontDoorEvalPacer
{
    public Task PauseAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        delay <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, timeProvider, cancellationToken);
}

/// <summary>
/// Feature 217 FR-9: runs a dataset through the reader one item at a time, enforces the call, cost and time caps over
/// every provider call (S5), then scores. The reader sees only <see cref="FrontDoorReaderInput"/>; gold and legacy
/// outcomes stay here and in the scorer (S1).
/// </summary>
public sealed class FrontDoorEvaluation(
    FrontDoorReader reader,
    FrontDoorScorer scorer,
    IFrontDoorPromptSource prompts,
    SemanticFrontDoorOptions options,
    IFrontDoorEvalPacer pacer,
    TimeProvider timeProvider)
{
    public async Task<FrontDoorEvalReport> RunAsync(
        string runId,
        FrontDoorEvalRequest request,
        Guid tenantId,
        Action<FrontDoorEvalReport> publish,
        CancellationToken cancellationToken)
    {
        var items = request.Items!;
        var prompt = prompts.Current;
        var started = timeProvider.GetUtcNow();
        var clock = Stopwatch.StartNew();
        var results = new List<FrontDoorEvalItemResult>();
        var calls = 0;
        var cost = 0m;
        var state = FrontDoorEvalStates.Running;

        FrontDoorEvalReport Report(bool final)
        {
            var header = new FrontDoorEvalHeader(
                runId, request.Dataset!, request.DatasetHash, request.GoldHash, prompt.Hash, prompt.CatalogVersion,
                FrontDoorEnvelope.CurrentSchemaVersion, options.ModelKey, prompt.Intents.Count,
                prompt.Intents.Count(intent => intent.Executable), started, final ? timeProvider.GetUtcNow() : null, state,
                items.Count, results.Count, calls, cost, reader.CircuitState);
            if (!final)
                return new FrontDoorEvalReport(header, null, new Dictionary<string, FrontDoorEvalMetrics>(), results.ToArray());
            var scoredItems = items.Where(item => results.Any(result => result.Id == item.Id)).ToArray();
            var byDomain = results.GroupBy(result => result.Domain, StringComparer.Ordinal)
                .ToDictionary(group => group.Key,
                    group => scorer.Aggregate(group.ToArray(), scoredItems.Where(item => item.Gold.Domain == group.Key).ToArray()),
                    StringComparer.Ordinal);
            return new FrontDoorEvalReport(header, scorer.Aggregate(results, scoredItems), byDomain, results.ToArray());
        }

        try
        {
            foreach (var item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (clock.Elapsed >= TimeSpan.FromMinutes(options.MaxRunMinutes)) { state = FrontDoorEvalStates.StoppedTimeCap; break; }

                // The worst case of one reading: first call and repair, each possibly with the fallback provider (S5).
                var worstCase = (1 + options.MaxRepairs) * AiProviderFallbackAttempts * item.Repeat;
                if (calls + worstCase > options.MaxProviderCallsPerRun) { state = FrontDoorEvalStates.StoppedCallCap; break; }
                if (cost >= options.MaxCostUsdPerRun) { state = FrontDoorEvalStates.StoppedCostCap; break; }

                var input = new FrontDoorReaderInput(item.Question, FrontDoorEvalRequestRules.ToSnapshot(item.Snapshot), tenantId,
                    runId + ":" + item.Id);
                var readings = new List<FrontDoorReading>();
                for (var attempt = 0; attempt < item.Repeat; attempt++)
                {
                    var reading = await reader.ReadAsync(input, cancellationToken);
                    calls += reading.ProviderCalls;
                    cost += reading.CostUsd;
                    readings.Add(reading);
                }

                results.Add(scorer.Score(item, readings));
                publish(Report(final: false));
                await pacer.PauseAsync(TimeSpan.FromMilliseconds(options.DelayBetweenItemsMilliseconds), cancellationToken);
            }

            if (state == FrontDoorEvalStates.Running)
                state = FrontDoorEvalStates.Completed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            state = FrontDoorEvalStates.Cancelled;
        }

        var report = Report(final: true);
        publish(report);
        return report;
    }

    private static int AiProviderFallbackAttempts => ModelProviders.AiProviderFallback.MaxProviderAttempts;
}
