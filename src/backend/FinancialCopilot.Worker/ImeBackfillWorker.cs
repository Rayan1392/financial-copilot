using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 205 Slice A: drives the IME monthly backfill an administrator started, one Shamsi month per step with a
/// pause between months, never during the trading session. Idle unless <c>ImeTrades:BackfillEnabled</c>. State lives
/// in the run and month rows, so a restart resumes.
/// </summary>
public sealed class ImeBackfillWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ImeTradesOptions> options,
    TimeProvider timeProvider,
    ILogger<ImeBackfillWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdleTick = TimeSpan.FromSeconds(30);
    private readonly ImeTradesOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackfillEnabled)
        {
            logger.LogInformation("IME backfill worker is disabled (ImeTrades:BackfillEnabled=false).");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var step = ImeBackfillStep.Idle;
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                step = await scope.ServiceProvider.GetRequiredService<ImeBackfillService>().StepAsync(stoppingToken);
                if (step == ImeBackfillStep.Finished)
                    logger.LogInformation("IME backfill run finished.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "IME backfill step failed.");
            }

            var pause = step == ImeBackfillStep.Progressed ? TimeSpan.FromSeconds(_options.BackfillPauseSeconds) : IdleTick;
            try
            {
                await Task.Delay(pause, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
