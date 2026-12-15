using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 199 B5: once a day at <see cref="TechnicalBarsOptions.RunAtTehran"/>, refreshes the adjusted bars of every
/// instrument with enough stored days. Each instrument is its own scope and failure; a failed one is logged and
/// retried the next night. Off unless <see cref="TechnicalBarsOptions.Enabled"/>. When
/// <see cref="TechnicalSnapshotsOptions.Enabled"/> is also set, the Feature 199 phase 1 snapshot run follows (C2).
/// </summary>
public sealed class AdjustedBarRefreshWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TechnicalBarsOptions> options,
    IOptions<TechnicalSnapshotsOptions> snapshotOptions,
    ITechnicalSnapshotRunner snapshots,
    TimeProvider timeProvider,
    ILogger<AdjustedBarRefreshWorker> logger) : BackgroundService
{
    private readonly TechnicalBarsOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Adjusted bar refresh worker is disabled.");
            return;
        }

        DateOnly? lastRun = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            var today = HistoricalBackfillPolicy.TehranDate(now);
            if (lastRun != today && HistoricalBackfillPolicy.TehranTime(now) >= _options.RunAt)
            {
                lastRun = today;
                try
                {
                    await RefreshAllAsync(today, stoppingToken);
                    if (snapshotOptions.Value.Enabled)
                        await snapshots.RunAllAsync(today, "nightly", stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Adjusted bar refresh failed before it could list instruments.");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RefreshAllAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> codes;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            // The 17:00 end-of-day read missed session 2026-12-14 (TSETMC had it later), so the nightly build re-reads
            // the last stored days first. A failed read is logged; the bars are then built from what is stored.
            try
            {
                var sync = await scope.ServiceProvider.GetRequiredService<ITsetmcDirectFeedSyncService>()
                    .SynchronizeDailyTradesAsync(cancellationToken);
                logger.LogInformation("Adjusted bar refresh: daily trades re-read, {Fetched} fetched, {Persisted} persisted in {Duration}.",
                    sync.RowsFetched, sync.RowsPersisted, sync.Duration);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Adjusted bar refresh: daily trades re-read failed; building from stored days.");
            }

            codes = await scope.ServiceProvider.GetRequiredService<IAdjustedBarInputs>()
                .ListInstrumentCodesAsync(_options.MinimumBars, cancellationToken);
        }

        var started = timeProvider.GetUtcNow();
        var counts = new Dictionary<AdjustedBarRefreshOutcome, int>();
        var failed = 0;
        logger.LogInformation("Adjusted bar refresh started for {Instruments} instruments as of {AsOf}.", codes.Count, asOf);
        foreach (var code in codes)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<AdjustedBarRefresher>()
                    .RefreshAsync(code, asOf, force: false, cancellationToken);
                counts[result.Outcome] = counts.GetValueOrDefault(result.Outcome) + 1;
                if (result.Outcome == AdjustedBarRefreshOutcome.NewGeneration)
                    logger.LogInformation("Adjusted bars {InsCode}: generation {Generation} ({Reason}), {Bars} bars.",
                        code, result.Generation, result.Reason, result.BarsWritten);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                failed++;
                logger.LogError(exception, "Adjusted bar refresh of {InsCode} failed.", code);
            }

            if (_options.DelayBetweenInstrumentsMs > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(_options.DelayBetweenInstrumentsMs), timeProvider, cancellationToken);
        }

        logger.LogInformation(
            "Adjusted bar refresh finished in {Duration}: {Counts}, {Failed} failed.",
            timeProvider.GetUtcNow() - started,
            string.Join(", ", counts.Select(pair => $"{pair.Key} {pair.Value}")),
            failed);
    }
}
