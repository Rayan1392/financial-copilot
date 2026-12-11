using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 199 phase 0 (B2): drives the active historical backfill run, one slice of dates per scope. Idle when no
/// administrator has started a run. A slice that made progress is followed at once by the next; otherwise the worker
/// waits <see cref="TechnicalBackfillOptions.TickSeconds"/>. State lives in the run row, so a restart resumes.
/// </summary>
public sealed class HistoricalBackfillWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TechnicalBackfillOptions> options,
    ILogger<HistoricalBackfillWorker> logger) : BackgroundService
{
    private readonly TechnicalBackfillOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Technical historical backfill worker is disabled.");
            return;
        }

        var tick = TimeSpan.FromSeconds(_options.TickSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            var outcome = HistoricalBackfillSliceOutcome.Idle;
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IHistoricalBackfillProcessor>();
                outcome = await processor.ProcessNextSliceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Technical historical backfill slice failed.");
            }

            if (outcome == HistoricalBackfillSliceOutcome.Progressed)
                continue;

            try
            {
                await Task.Delay(tick, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
