using FinancialCopilot.Application.AI.SemanticIntent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.AI.SemanticIntent;

/// <summary>
/// Feature 196 (G4): reads the Shadow queue one item at a time, after the answer was decided. A reading only extracts,
/// validates and plans; it never runs a financial tool, writes conversation state, stores a snapshot or charges credits.
/// </summary>
public sealed class SemanticIntentShadowWorker(
    SemanticIntentShadowQueue queue,
    SemanticIntentCoordinator coordinator,
    ILogger<SemanticIntentShadowWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var work in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await coordinator.AnalyzeAsync(work.Pack, work.Detection, work.Turn, shadow: true, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Semantic intent shadow reading failed. CorrelationId={CorrelationId}", work.Turn.CorrelationId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
