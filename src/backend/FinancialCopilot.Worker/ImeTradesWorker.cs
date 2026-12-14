using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

/// <summary>
/// Feature 205 Slice A: the IME daily reads (Saturday–Wednesday: today's trades in the afternoon, the three previous
/// days in the morning) of the physical and, unless <c>ImeTrades:ExportEnabled</c> is off, the export statistics
/// (each market has its own slot state), and the daily purge of raw bodies older than the retention. Idle unless
/// <c>ImeTrades:Enabled</c>. Slot state lives in the request rows, so a restart neither repeats nor skips a read.
/// </summary>
public sealed class ImeTradesWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ImeTradesOptions> options,
    TimeProvider timeProvider,
    ILogger<ImeTradesWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private readonly ImeTradesOptions _options = options.Value;
    private DateOnly? _lastPurge;
    private int _consecutiveEmptyOrFailed;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("IME trades worker is disabled (ImeTrades:Enabled=false).");
            return;
        }

        logger.LogInformation("IME trades worker started: afternoon read {Afternoon}, morning read {Morning} (Tehran, Saturday–Wednesday).",
            _options.AfternoonReadTehran, _options.MorningReadTehran);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var market in Markets())
                {
                    await RunDueSlotAsync(market, ImeImportKind.ScheduledMorning, _options.MorningRead, stoppingToken);
                    await RunDueSlotAsync(market, ImeImportKind.ScheduledAfternoon, _options.AfternoonRead, stoppingToken);
                }

                await PurgeOncePerDayAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "IME trades worker cycle failed.");
            }

            try
            {
                await Task.Delay(Tick, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private IEnumerable<ImeMarket> Markets() =>
        _options.ExportEnabled ? [ImeMarket.Physical, ImeMarket.Export] : [ImeMarket.Physical];

    private async Task RunDueSlotAsync(ImeMarket market, ImeImportKind kind, TimeOnly slotTime, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var today = ImeSchedule.TehranDate(now);
        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IImeTradeStore>();
        var attempts = await store.RequestsOfDayAsync(market, kind, today, cancellationToken);
        if (!ImeSchedule.IsDue(now, slotTime, attempts, TimeSpan.FromMinutes(_options.ScheduleRetryMinutes), _options.ScheduleMaxAttemptsPerSlot))
            return;

        var importer = scope.ServiceProvider.GetRequiredService<ImportImeTradesUseCase>();
        var result = await importer.ExecuteAsync(market, ImeSchedule.RangeOf(kind, today), kind, "schedule", cancellationToken);
        Log(result);

        // The export floor has quiet days; only the physical floors' afternoon read watches for an empty market.
        if (market == ImeMarket.Physical && kind == ImeImportKind.ScheduledAfternoon)
        {
            _consecutiveEmptyOrFailed = result.Status == ImeImportStatus.Succeeded && result.Counts.RowsReceived > 0 ? 0 : _consecutiveEmptyOrFailed + 1;
            if (_consecutiveEmptyOrFailed >= 2)
                logger.LogWarning("IME afternoon read has been empty or failed on {Count} trading days in a row; check reachability of {BaseUrl}.",
                    _consecutiveEmptyOrFailed, _options.BaseUrl);
        }
    }

    private async Task PurgeOncePerDayAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var today = ImeSchedule.TehranDate(now);
        if (_lastPurge == today) return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IImeTradeStore>();
        var before = now.AddDays(-_options.RawBodyRetentionDays);
        var total = 0;
        for (var batch = 0; batch < 20; batch++)
        {
            var purged = await store.PurgeRawBodiesAsync(before, 200, now, cancellationToken);
            total += purged;
            if (purged < 200) break;
        }

        _lastPurge = today;
        if (total > 0)
            logger.LogInformation("IME raw response bodies purged: {Count} request(s) older than {Days} days.", total, _options.RawBodyRetentionDays);
    }

    private void Log(ImeImportResult result)
    {
        var counts = result.Counts;
        if (result.Status == ImeImportStatus.Succeeded)
            logger.LogInformation(
                "IME import {Market} {Kind} {From}..{To}: {Received} rows, {Inserted} new, {Existing} existing, {Rejected} rejected, " +
                "{Mapped} mapped, {Unmapped} unmapped, {Conflict} in conflict, {NewProducers} new producer(s), {NewConflicts} new conflict(s) {Codes}, " +
                "{Mismatch} price/total mismatch(es).",
                result.Market, result.Kind, result.Range.From, result.Range.To, counts.RowsReceived, counts.RowsInserted, counts.RowsExisting, counts.RowsRejected,
                counts.MappedRows, counts.UnmappedRows, counts.ConflictRows, counts.NewProducers, counts.NewConflicts,
                string.Join(",", counts.NewConflictCodes ?? []), counts.MismatchRows);
        else
            logger.LogWarning("IME import {Market} {Kind} {From}..{To} failed: {Error}", result.Market, result.Kind, result.Range.From, result.Range.To, result.Error);
    }
}
