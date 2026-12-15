using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 1 settings, section <c>TechnicalSnapshots</c>. The nightly snapshot run follows the adjusted-bar
/// refresh and is off until <see cref="Enabled"/> is set (the admin page can always start one).
/// </summary>
public sealed class TechnicalSnapshotsOptions
{
    public const string SectionName = "TechnicalSnapshots";

    /// <summary>Run after the nightly adjusted-bar refresh (needs <c>TechnicalBars:Enabled</c>).</summary>
    public bool Enabled { get; init; }

    /// <summary>Crossings found in the newest bars of this many bars are stored.</summary>
    public int SignalLookbackBars { get; init; } = 60;

    /// <summary>OQ-487: a gauge shows its needle with at least this share of applicable votes.</summary>
    public double GaugeCoverageShare { get; init; } = 0.8;

    public int TrendMaLength { get; init; } = 50;

    /// <summary>OQ-488: a crossing is confirmed after this many closes beyond the line…</summary>
    public int ConfirmCloses { get; init; } = 2;

    /// <summary>…or one close this many percent beyond it.</summary>
    public double ConfirmGapPercent { get; init; } = 1.0;

    /// <summary>History read per instrument (bars, newest first).</summary>
    public int MaxBars { get; init; } = 3000;

    /// <summary>A confirmed InsCode link is not joined when the price jumps more than this at the seam.</summary>
    public decimal MaxJoinJumpPercent { get; init; } = 25m;

    public int DelayBetweenInstrumentsMs { get; init; } = 20;

    /// <summary>A run started by the other process less than this many hours ago and not finished makes a new run skip.</summary>
    public int StaleRunHours { get; init; } = 6;

    public bool IsValid =>
        SignalLookbackBars is >= 5 and <= 500 && GaugeCoverageShare is > 0 and <= 1 && TrendMaLength is >= 2 and <= 250 &&
        ConfirmCloses is >= 1 and <= 10 && ConfirmGapPercent is >= 0 and <= 20 && MaxBars is >= 260 and <= 10000 &&
        MaxJoinJumpPercent is > 0 and <= 100 && DelayBetweenInstrumentsMs is >= 0 and <= 5000 && StaleRunHours is >= 1 and <= 48;

    public TechnicalSnapshotSettings ToSettings() => new(
        SignalLookbackBars,
        new RatingSettings(GaugeCoverageShare, TrendMaLength),
        new CrossConfirmation(ConfirmCloses, ConfirmGapPercent));

    public TechnicalInputSettings ToInputSettings() => new(MaxBars, MaxJoinJumpPercent);
}

/// <summary>
/// Feature 199 phase 1 C2: iterates the analysed universe (B11 classes; ineligible instruments are stored with
/// <c>Eligible = false</c> so the card can explain why), one scope and one failure per instrument. Excluded classes are
/// skipped. The run and its counters are stored in <c>TechnicalSnapshotRuns</c>.
/// </summary>
public sealed class TechnicalSnapshotRunner(
    IServiceScopeFactory scopeFactory,
    IOptions<TechnicalSnapshotsOptions> options,
    IHostApplicationLifetime lifetime,
    TimeProvider timeProvider,
    ILogger<TechnicalSnapshotRunner> logger) : ITechnicalSnapshotRunner
{
    private readonly TechnicalSnapshotsOptions _options = options.Value;
    private readonly Lock _gate = new();
    private Task? _background;
    private int _running;

    public bool Running => Volatile.Read(ref _running) == 1;

    public TechnicalSnapshotStartOutcome Start(string trigger, int historyDays = 0, bool refreshInputs = false)
    {
        lock (_gate)
        {
            if (Running || _background is { IsCompleted: false })
                return TechnicalSnapshotStartOutcome.AlreadyRunning;
            var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
            _background = Task.Run(async () =>
            {
                try
                {
                    await RunAllAsync(asOf, trigger, lifetime.ApplicationStopping, historyDays, refreshInputs);
                }
                catch (OperationCanceledException)
                {
                    logger.LogWarning("Technical snapshot run ({Trigger}) stopped with the host.", trigger);
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Technical snapshot run ({Trigger}) failed.", trigger);
                }
            });
            return TechnicalSnapshotStartOutcome.Started;
        }
    }

    public async Task<TechnicalSnapshotRunResult?> RunAllAsync(
        DateOnly asOf, string trigger, CancellationToken cancellationToken, int historyDays = 0, bool refreshInputs = false)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            return null;
        try
        {
            return await RunCoreAsync(asOf, trigger, historyDays, refreshInputs, cancellationToken);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    private async Task<TechnicalSnapshotRunResult?> RunCoreAsync(
        DateOnly asOf, string trigger, int historyDays, bool refreshInputs, CancellationToken cancellationToken)
    {
        IReadOnlyList<UniverseInstrument> instruments;
        Guid runId;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ITechnicalSnapshotStore>();
            var now = timeProvider.GetUtcNow();
            var last = (await store.ListRunsAsync(1, cancellationToken)).FirstOrDefault();
            if (last is { Status: "Running" } && now - last.StartedAt < TimeSpan.FromHours(_options.StaleRunHours))
            {
                logger.LogWarning("Technical snapshot run ({Trigger}) skipped: run {RunId} started at {StartedAt} is still running.",
                    trigger, last.Id, last.StartedAt);
                return null;
            }

            if (refreshInputs)
                await SyncDailyTradesAsync(scope.ServiceProvider, trigger, cancellationToken);

            instruments = (await scope.ServiceProvider.GetRequiredService<TechnicalUniverseService>().EvaluateAsync(asOf, cancellationToken))
                .Where(instrument => instrument.Exclusion == TechnicalUniverseExclusion.None)
                .ToList();
            runId = await store.StartRunAsync(asOf, trigger, instruments.Count, now, cancellationToken);
        }

        logger.LogInformation("Technical snapshot run {RunId} ({Trigger}) started for {Instruments} instruments as of {AsOf}, {HistoryDays} history days.",
            runId, trigger, instruments.Count, asOf, historyDays);
        int written = 0, unchanged = 0, noBars = 0, failed = 0, signals = 0;
        var failures = new List<string>();
        string? error = null;
        try
        {
            foreach (var instrument in instruments)
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    if (refreshInputs)
                        await scope.ServiceProvider.GetRequiredService<AdjustedBarRefresher>()
                            .RefreshAsync(instrument.InsCode, asOf, force: false, cancellationToken);
                    var (outcome, signalRows) = await scope.ServiceProvider.GetRequiredService<TechnicalSnapshotService>()
                        .RunOneAsync(instrument, cancellationToken, historyDays);
                    signals += signalRows;
                    switch (outcome)
                    {
                        case null: noBars++; break;
                        case SnapshotWriteOutcome.Written: written++; break;
                        default: unchanged++; break;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failed++;
                    failures.Add($"{instrument.InsCode} {instrument.Symbol}: {exception.GetType().Name}: {exception.Message}");
                    logger.LogError(exception, "Technical snapshot of {InsCode} ({Symbol}) failed.", instrument.InsCode, instrument.Symbol);
                }

                if (_options.DelayBetweenInstrumentsMs > 0)
                    await Task.Delay(TimeSpan.FromMilliseconds(_options.DelayBetweenInstrumentsMs), timeProvider, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            error = "Stopped with the host.";
            throw;
        }
        finally
        {
            var counts = new TechnicalSnapshotRunCounts(written, unchanged, noBars, failed, signals, failures);
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ITechnicalSnapshotStore>()
                .FinishRunAsync(runId, counts, error, timeProvider.GetUtcNow(), CancellationToken.None);
            logger.LogInformation(
                "Technical snapshot run {RunId} finished: {Written} written, {Unchanged} unchanged, {NoBars} without bars, {Failed} failed, {Signals} signal rows.",
                runId, written, unchanged, noBars, failed, signals);
        }

        return new TechnicalSnapshotRunResult(runId, new TechnicalSnapshotRunCounts(written, unchanged, noBars, failed, signals, failures));
    }

    /// <summary>
    /// The end-of-day read can miss a session (2026-12-14 was absent until a manual read the next day), so a full refresh
    /// re-reads it first. A failed read is logged and the run goes on with the stored days.
    /// </summary>
    private async Task SyncDailyTradesAsync(IServiceProvider services, string trigger, CancellationToken cancellationToken)
    {
        try
        {
            var result = await services.GetRequiredService<ITsetmcDirectFeedSyncService>().SynchronizeDailyTradesAsync(cancellationToken);
            logger.LogInformation("Technical full refresh ({Trigger}): daily trades {Fetched} fetched, {Persisted} persisted in {Duration}.",
                trigger, result.RowsFetched, result.RowsPersisted, result.Duration);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Technical full refresh ({Trigger}): daily trades read failed; continuing with stored days.", trigger);
        }
    }
}
