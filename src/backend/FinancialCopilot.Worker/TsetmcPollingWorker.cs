using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.OptionPractice;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

public sealed class TsetmcPollingOptions
{
    public const string SectionName = "TsetmcPolling";

    public bool Enabled { get; init; }

    /// <summary>How often the intraday loop wakes to check whether it should fire (seconds).</summary>
    public int IntradayTickSeconds { get; init; } = 30;

    /// <summary>Minimum gap between consecutive intraday syncs (seconds). Default 60s.</summary>
    public int IntradayIntervalSeconds { get; init; } = 60;

    /// <summary>Feature 167: poll option contract terms and open interest. Off by default.</summary>
    public bool OptionContractsEnabled { get; init; }

    /// <summary>Minimum gap between option contract syncs inside the intraday window (seconds).</summary>
    public int OptionContractsIntervalSeconds { get; init; } = 300;

    /// <summary>Feature 167: poll the option order book. Off by default.</summary>
    public bool OptionOrderBookEnabled { get; init; }

    /// <summary>Minimum gap between option order-book syncs inside the intraday window (seconds).</summary>
    public int OptionOrderBookIntervalSeconds { get; init; } = 60;

    /// <summary>
    /// Feature 169: read the price-adjustment history (AdjPrice) once a day after the end-of-day
    /// datasets. Off by default.
    /// </summary>
    public bool AdjPriceEnabled { get; init; }

    /// <summary>
    /// Feature 169: poll the daily price band and trading status of option contracts and their
    /// underlyings inside the intraday window, and once after the end-of-day datasets. Off by default.
    /// </summary>
    public bool InstrumentStateEnabled { get; init; }

    /// <summary>Minimum gap between trading-state syncs inside the intraday window (seconds).</summary>
    public int InstrumentStateIntervalSeconds { get; init; } = 300;

    /// <summary>
    /// Feature 172: compute the daily option analytics snapshot once a day, after every other end-of-day dataset.
    /// Off by default.
    /// </summary>
    public bool OptionAnalyticsSnapshotEnabled { get; init; }

    public const int MinimumIntervalSeconds = 10;

    public bool HasValidIntervals =>
        IntradayTickSeconds > 0 && IntradayIntervalSeconds > 0 &&
        OptionContractsIntervalSeconds >= MinimumIntervalSeconds &&
        OptionOrderBookIntervalSeconds >= MinimumIntervalSeconds &&
        InstrumentStateIntervalSeconds >= MinimumIntervalSeconds;
}

/// <summary>
/// Polls the TSETMC web service on the Iranian equity market schedule:
///
/// Intraday trades + intraday indices
///   — Saturday through Wednesday, 09:00–12:30 IRST, every <see cref="TsetmcPollingOptions.IntradayIntervalSeconds"/> seconds.
///
/// Daily trades + daily indices (end-of-day snapshots)
///   — Saturday through Tuesday: fired once at 17:00 IRST.
///   — Wednesday: fired once at 20:00 IRST.
///
/// Option contracts (terms, open interest) and option order book — Feature 167
///   — inside the intraday window, each on its own interval and only when its switch is on.
///   — contracts once more after the end-of-day instruments sync, so new listings get their terms.
///   Each runs in its own scope; a failure is logged and does not delay trades, indices or the other.
///
/// Price-adjustment history (AdjPrice) — Feature 169
///   — once a day after the end-of-day datasets, only when its switch is on.
///
/// Price band and trading status of option contracts and underlyings — Feature 169
///   — inside the intraday window on its own interval, and once after the end-of-day datasets,
///   only when its switch is on.
///
/// Daily option analytics snapshot — Feature 172
///   — once a day, last: it reads the day's trades, contracts, adjustments and trading states.
///   Only when its switch is on.
///
/// Option practice session check — Feature 174
///   — right after an order-book sync that succeeded, only when its switch is on.
///
/// Option practice end-of-day run — Feature 174
///   — right after a snapshot that returned a trading date, only when its switch is on.
///
/// IRST = Iran Standard Time = UTC+03:30.
/// All schedule evaluation is done in IRST so Daylight Saving does not apply
/// (Iran does not observe DST since 2005).
/// </summary>
public sealed class TsetmcPollingWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TsetmcPollingOptions> pollingOptions,
    TimeProvider timeProvider,
    ILogger<TsetmcPollingWorker> logger,
    OptionPracticeOptions? practiceOptions = null) : BackgroundService
{
    // Iran Standard Time offset — fixed, no DST.
    private static readonly TimeSpan IrstOffset = TimeSpan.FromHours(3.5);
    private static readonly TimeOnly IntradayOpen = new(9, 0);
    private static readonly TimeOnly IntradayClose = new(12, 30);
    private static readonly TimeOnly EodWeekday = new(17, 0);   // Sat–Tue
    private static readonly TimeOnly EodWednesday = new(20, 0); // Wed

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!pollingOptions.Value.Enabled) return;

        DateTimeOffset nextIntraday = DateTimeOffset.MinValue;
        DateTimeOffset nextOptionContracts = DateTimeOffset.MinValue;
        DateTimeOffset nextOptionOrderBook = DateTimeOffset.MinValue;
        DateTimeOffset nextInstrumentState = DateTimeOffset.MinValue;
        DateOnly lastEodDate = DateOnly.MinValue;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(
            Math.Max(10, pollingOptions.Value.IntradayTickSeconds)));

        do
        {
            var utcNow = timeProvider.GetUtcNow();
            var irstNow = utcNow.ToOffset(IrstOffset);
            var today = DateOnly.FromDateTime(irstNow.DateTime);
            var timeNow = TimeOnly.FromDateTime(irstNow.DateTime);
            var dow = irstNow.DayOfWeek; // Saturday=6, Sunday=0..Friday=5 in .NET DayOfWeek

            // ── Intraday: Sat(6)–Wed(3), 09:00–12:30 ──────────────────────────
            if (IsIranTradingDay(dow) && timeNow >= IntradayOpen && timeNow <= IntradayClose)
            {
                if (nextIntraday <= utcNow)
                {
                    await RunIntradayAsync(stoppingToken);
                    nextIntraday = timeProvider.GetUtcNow().AddSeconds(
                        Math.Max(10, pollingOptions.Value.IntradayIntervalSeconds));
                }

                if (pollingOptions.Value.OptionContractsEnabled && nextOptionContracts <= utcNow)
                {
                    await RunOptionContractsAsync(stoppingToken);
                    nextOptionContracts = timeProvider.GetUtcNow().AddSeconds(Math.Max(
                        TsetmcPollingOptions.MinimumIntervalSeconds, pollingOptions.Value.OptionContractsIntervalSeconds));
                }

                if (pollingOptions.Value.OptionOrderBookEnabled && nextOptionOrderBook <= utcNow)
                {
                    // Taken before the sync: every book it stores is newer than an order created before this moment.
                    var syncStartedAt = timeProvider.GetUtcNow();
                    var synchronized = await RunOptionDatasetAsync(
                        "OptionOrderBook", svc => svc.SynchronizeOrderBookAsync(stoppingToken), stoppingToken);
                    if (synchronized && practiceOptions is { ChecksSession: true })
                        await RunPracticeSessionCheckAsync(syncStartedAt, stoppingToken);
                    nextOptionOrderBook = timeProvider.GetUtcNow().AddSeconds(Math.Max(
                        TsetmcPollingOptions.MinimumIntervalSeconds, pollingOptions.Value.OptionOrderBookIntervalSeconds));
                }

                if (pollingOptions.Value.InstrumentStateEnabled && nextInstrumentState <= utcNow)
                {
                    await RunInstrumentStateAsync(stoppingToken);
                    nextInstrumentState = timeProvider.GetUtcNow().AddSeconds(Math.Max(
                        TsetmcPollingOptions.MinimumIntervalSeconds, pollingOptions.Value.InstrumentStateIntervalSeconds));
                }
            }
            else
            {
                // Reset so the next session starts immediately when the window opens.
                nextIntraday = DateTimeOffset.MinValue;
                nextOptionContracts = DateTimeOffset.MinValue;
                nextOptionOrderBook = DateTimeOffset.MinValue;
                nextInstrumentState = DateTimeOffset.MinValue;
            }

            // ── End-of-day: once per calendar day, after the designated cut-off ─
            if (IsEodWindow(dow, timeNow) && lastEodDate != today)
            {
                await RunEodAsync(stoppingToken);
                if (pollingOptions.Value.OptionContractsEnabled)
                    await RunOptionContractsAsync(stoppingToken);
                if (pollingOptions.Value.AdjPriceEnabled)
                    await RunAdjPriceAsync(stoppingToken);
                if (pollingOptions.Value.InstrumentStateEnabled)
                    await RunInstrumentStateAsync(stoppingToken);
                if (pollingOptions.Value.OptionAnalyticsSnapshotEnabled)
                {
                    var snapshotDate = await RunOptionAnalyticsSnapshotAsync(stoppingToken);
                    if (practiceOptions is { EndOfDayEnabled: true } && snapshotDate is { } practiceDate)
                        await RunPracticeEndOfDayAsync(practiceDate, stoppingToken);
                }
                lastEodDate = today;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns true for the five trading days of the Iranian week: Sat(6)–Wed(3).
    /// Thu(4) and Fri(5) are the weekend.
    /// </summary>
    private static bool IsIranTradingDay(DayOfWeek dow) =>
        dow is DayOfWeek.Saturday or DayOfWeek.Sunday or DayOfWeek.Monday
               or DayOfWeek.Tuesday or DayOfWeek.Wednesday;

    /// <summary>
    /// End-of-day window: at or after 17:00 on Sat–Tue, at or after 20:00 on Wed.
    /// </summary>
    private static bool IsEodWindow(DayOfWeek dow, TimeOnly time) =>
        dow switch
        {
            DayOfWeek.Saturday or DayOfWeek.Sunday or DayOfWeek.Monday or DayOfWeek.Tuesday
                => time >= EodWeekday,
            DayOfWeek.Wednesday => time >= EodWednesday,
            _ => false
        };

    private async Task RunIntradayAsync(CancellationToken ct)
    {
        await RunDatasetAsync("IntradayTrades", async svc =>
        {
            if (!svc.IsOperational) return;
            var r = await svc.SynchronizeIntradayTradesAsync(ct);
            logger.LogInformation(
                "TSETMC intraday trades synced: {Fetched} fetched, {Persisted} persisted in {Duration}.",
                r.RowsFetched, r.RowsPersisted, r.Duration);
        }, ct);

        await RunDatasetAsync("IntradayIndices", async svc =>
        {
            if (!svc.IsOperational) return;
            var r = await svc.SynchronizeIntradayIndicesAsync(ct);
            logger.LogInformation(
                "TSETMC intraday indices synced: {Fetched} fetched, {Persisted} persisted in {Duration}.",
                r.RowsFetched, r.RowsPersisted, r.Duration);
        }, ct);
    }

    private async Task RunEodAsync(CancellationToken ct)
    {
        await RunDatasetAsync("Instruments", async svc =>
        {
            if (!svc.IsOperational) return;
            var r = await svc.SynchronizeInstrumentsAsync(ct);
            if (r.InstrumentCoverage is { IsComplete: false } coverage)
            {
                logger.LogWarning(
                    "TSETMC instruments sync incomplete: {Fetched} fetched, {Persisted} persisted, {SuccessfulFlows} successful flows, failed flows {FailedFlows}, {RejectedInstruments} rejected.",
                    r.RowsFetched, r.RowsPersisted, coverage.SuccessfulFlows,
                    string.Join(", ", coverage.FailedFlows), coverage.RejectedInstruments);
                return;
            }
            logger.LogInformation(
                "TSETMC instruments synced: {Fetched} fetched, {Persisted} persisted in {Duration}.",
                r.RowsFetched, r.RowsPersisted, r.Duration);
        }, ct);

        await RunDatasetAsync("DailyTrades", async svc =>
        {
            if (!svc.IsOperational) return;
            var r = await svc.SynchronizeDailyTradesAsync(ct);
            logger.LogInformation(
                "TSETMC daily trades synced: {Fetched} fetched, {Persisted} persisted in {Duration}.",
                r.RowsFetched, r.RowsPersisted, r.Duration);
        }, ct);

        await RunDatasetAsync("DailyIndices", async svc =>
        {
            if (!svc.IsOperational) return;
            var r = await svc.SynchronizeDailyIndicesAsync(ct);
            logger.LogInformation(
                "TSETMC daily indices synced: {Fetched} fetched, {Persisted} persisted in {Duration}.",
                r.RowsFetched, r.RowsPersisted, r.Duration);
        }, ct);
    }

    private Task RunOptionContractsAsync(CancellationToken ct) =>
        RunOptionDatasetAsync("OptionContracts", svc => svc.SynchronizeContractsAsync(ct), ct);

    /// <summary>
    /// Feature 169: every configured AdjPrice flow, after the instruments sync so new codes resolve.
    /// The sync logs each flow's counts and failures itself; a failed flow does not stop the others.
    /// </summary>
    private async Task RunAdjPriceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IPriceAdjustmentSyncService>();
            if (!svc.IsOperational) return;
            var result = await svc.SynchronizeAsync(null, ct);
            if (!result.AllSucceeded)
                logger.LogWarning(
                    "TSETMC AdjPrice sync finished with failed flows: {Flows}.",
                    string.Join(", ", result.Flows
                        .Where(flow => flow.Outcome != PriceAdjustmentFlowOutcome.Succeeded)
                        .Select(flow => $"{flow.Flow}:{flow.Outcome}")));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TSETMC polling AdjPrice failed.");
        }
    }

    /// <summary>
    /// Feature 172: the daily option analytics snapshot of the latest trading date. A failed underlying is counted and
    /// does not stop the others; a failure of the whole run is logged and swallowed so the loop keeps going.
    /// </summary>
    /// <returns>The trading date of the snapshot; null when it failed or there was no data.</returns>
    private async Task<DateOnly?> RunOptionAnalyticsSnapshotAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var useCase = scope.ServiceProvider.GetRequiredService<IOptionDailyAnalyticsSnapshotUseCase>();
            var result = await useCase.ExecuteAsync(null, ct);
            var level = result.UnderlyingsFailed > 0 ? LogLevel.Warning : LogLevel.Information;
            logger.Log(level,
                "Option analytics snapshot {TradingDate}: {Underlyings} underlyings ({Skipped} skipped, {Failed} failed), {Contracts} contracts, {Inserted} inserted, {Updated} updated, {Unchanged} unchanged, {IvMissing} without IV, {Expired} expired rows removed in {Duration}. Failures: {Failures}",
                result.TradingDate, result.Underlyings, result.UnderlyingsSkipped, result.UnderlyingsFailed, result.Contracts,
                result.Inserted, result.Updated, result.Unchanged, result.ImpliedVolatilityMissing, result.RowsExpired, result.Duration,
                string.Join("; ", result.Failures.Select(failure => failure.UnderlyingSymbol + ": " + failure.Error)));
            return result.TradingDate;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Option analytics snapshot failed.");
            return null;
        }
    }

    /// <summary>
    /// Feature 174: the pending practice orders against the books that have just been synchronized. Bounded in orders and
    /// time by the use case; a failure is logged and swallowed so the loop keeps going.
    /// </summary>
    private async Task RunPracticeSessionCheckAsync(DateTimeOffset syncStartedAt, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var useCase = scope.ServiceProvider.GetRequiredService<IRunPracticeSessionCheckUseCase>();
            var result = await useCase.ExecuteAsync(syncStartedAt, ct);
            if (result.IsEmpty) return;
            logger.Log(result.AccountsFailed > 0 || result.TimedOut ? LogLevel.Warning : LogLevel.Information,
                "Option practice session check: {Contracts} contracts, {Processed} accounts, {Skipped} skipped, {Failed} failed, orders {Orders}, timed out {TimedOut}, in {Duration}. Failures: {Failures}",
                result.ContractsChecked, result.AccountsProcessed, result.AccountsSkipped, result.AccountsFailed,
                Reasons(result.Orders), result.TimedOut, result.Duration, Failures(result.Failures));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Option practice session check failed.");
        }
    }

    private static string Reasons<TOutcome>(IReadOnlyDictionary<TOutcome, int> orders) where TOutcome : notnull =>
        orders.Count == 0 ? "none" : string.Join(", ", orders.Select(item => item.Key + "=" + item.Value));

    private static string Failures(IReadOnlyList<PracticeAccountFailure> failures) =>
        string.Join("; ", failures.Select(failure => failure.AccountId + ": " + failure.Error));

    /// <summary>
    /// Feature 174: the practice accounts of the snapshot's date. A failed account is counted and left for the next run;
    /// a failure of the whole run is logged and swallowed so the loop keeps going.
    /// </summary>
    private async Task RunPracticeEndOfDayAsync(DateOnly date, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var useCase = scope.ServiceProvider.GetRequiredService<IRunPracticeEndOfDayUseCase>();
            var result = await useCase.ExecuteAsync(date, ct);
            logger.Log(result.AccountsFailed > 0 || result.TimedOut ? LogLevel.Warning : LogLevel.Information,
                "Option practice end-of-day {Date}: {Processed} accounts, {Failed} failed, orders {Orders}, {Expiries} closed without a sale, {Cleaned} old rows removed, timed out {TimedOut}, in {Duration}. Failures: {Failures}",
                result.Date, result.AccountsProcessed, result.AccountsFailed, Reasons(result.Orders), result.Expiries, result.RowsCleaned,
                result.TimedOut, result.Duration, Failures(result.Failures));
            if (result.IsBehind)
                logger.LogWarning(
                    "Option practice is behind: newest processed date {Date}, newest option snapshot {Snapshot}.",
                    result.Date, result.NewestSnapshotDate);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Option practice end-of-day run failed.");
        }
    }

    /// <summary>Feature 169: price band and trading status; the sync logs its own counts.</summary>
    private async Task RunInstrumentStateAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IInstrumentTradingStateSyncService>();
            if (!svc.IsOperational) return;
            await svc.SynchronizeAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TSETMC polling instrument states failed.");
        }
    }

    /// <summary>
    /// Runs one option dataset in its own scope. The sync service logs its own counts; a failure
    /// (including the provider's 403 page) is logged here and swallowed so the loop keeps going.
    /// </summary>
    /// <returns>True when the sync ran and did not fail.</returns>
    private async Task<bool> RunOptionDatasetAsync(
        string dataset,
        Func<IOptionMarketSyncService, Task> action,
        CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IOptionMarketSyncService>();
            if (!svc.IsOperational) return false;
            await action(svc);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TSETMC polling {Dataset} failed.", dataset);
            return false;
        }
    }

    private async Task RunDatasetAsync(
        string dataset,
        Func<ITsetmcDirectFeedSyncService, Task> action,
        CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<ITsetmcDirectFeedSyncService>();
            await action(svc);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TSETMC polling {Dataset} failed.", dataset);
        }
    }
}
