using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.AI.SemanticIntent.FrontDoor;

/// <summary>
/// Feature 217 FR-9: runs one eval at a time in the background of the API process. The report stays in memory only
/// (S7: the owner saves it before turning the endpoint off or restarting); logs carry the run id, counts, codes and
/// metrics, never a question, an answer, a label or a reading. Stopping the host cancels the run.
/// </summary>
public sealed class FrontDoorEvalRunner(
    FrontDoorEvaluation evaluation,
    SemanticFrontDoorOptions options,
    IHostApplicationLifetime lifetime,
    TimeProvider timeProvider,
    ILogger<FrontDoorEvalRunner> logger) : IFrontDoorEvalRunner
{
    private readonly Lock _gate = new();
    private Task? _run;
    private CancellationTokenSource? _cancellation;
    private FrontDoorEvalReport? _report;
    private string? _error;

    public FrontDoorEvalStatus Status
    {
        get
        {
            lock (_gate)
                return new FrontDoorEvalStatus(_run is { IsCompleted: false }, _report, _error);
        }
    }

    public (FrontDoorEvalStartOutcome Outcome, string? Reason, string? RunId) Start(FrontDoorEvalRequest request, Guid tenantId, string actor)
    {
        if (FrontDoorEvalRequestRules.Validate(request, options.MaxItemsPerRun) is { } invalid)
            return (FrontDoorEvalStartOutcome.Invalid, invalid, null);

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (FrontDoorEvalStartOutcome.AlreadyRunning, null, null);

            _cancellation?.Dispose();
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            _report = null;
            _error = null;
            var runId = "fd-" + timeProvider.GetUtcNow().ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) +
                        "-" + Guid.NewGuid().ToString("N")[..6];
            var token = _cancellation.Token;
            _run = Task.Run(() => RunAsync(runId, request, tenantId, actor, token), CancellationToken.None);
            return (FrontDoorEvalStartOutcome.Started, null, runId);
        }
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_run is not { IsCompleted: false } || _cancellation is null)
                return false;
            _cancellation.Cancel();
            return true;
        }
    }

    private async Task RunAsync(string runId, FrontDoorEvalRequest request, Guid tenantId, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Front door eval {RunId} started by {Actor}: dataset {Dataset}, {Count} items.",
            runId, actor, request.Dataset, request.Items!.Count);
        try
        {
            var report = await evaluation.RunAsync(runId, request, tenantId, Publish, cancellationToken);
            var overall = report.Overall;
            logger.LogInformation(
                "Front door eval {RunId} {State}: {Done}/{Requested} items, {Calls} provider calls, cost {Cost} USD, prompt {PromptHash}, " +
                "semantic reach {Reach}, legacy reach {LegacyReach}, technical failure {Failure}, p95 {P95} ms.",
                runId, report.Header.State, report.Header.Done, report.Header.Requested, report.Header.ProviderCalls, report.Header.CostUsd,
                report.Header.PromptHash, overall?.SemanticReach.Value, overall?.LegacyReach.Value, overall?.TechnicalFailure.Value,
                overall?.LatencyP95Milliseconds);
        }
        catch (Exception ex)
        {
            // The type only: an exception message could carry text of the request.
            logger.LogError("Front door eval {RunId} failed: {ExceptionType}.", runId, ex.GetType().Name);
            lock (_gate)
                _error = ex.GetType().Name;
        }
    }

    private void Publish(FrontDoorEvalReport report)
    {
        lock (_gate)
            _report = report;
    }
}
