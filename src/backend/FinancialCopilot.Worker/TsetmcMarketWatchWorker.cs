using FinancialCopilot.Application.FinancialData.Ingestion;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

public sealed class TsetmcMarketWatchWorkerOptions
{
    public const string SectionName = "TsetmcMarketWatchWorker";

    /// <summary>
    /// Last moment (Tehran, HH:mm) of the reads on a trading day. The owner asked for 12:45 on 2026-12-01: the
    /// records after the 12:30 close are kept in view.
    /// </summary>
    public string SessionEndTehran { get; init; } = "12:45";

    public TimeOnly? SessionEnd =>
        TimeOnly.TryParseExact(SessionEndTehran, "HH:mm", out var time) ? time : null;

    public bool HasValidSessionEnd =>
        SessionEnd is { } end && end >= TsetmcMarketWatchWorker.WebServiceClose && end <= new TimeOnly(18, 0);
}

/// <summary>
/// Feature 177: reads the public TSETMC market watch beside the web service. It runs apart from
/// <see cref="TsetmcPollingWorker"/>, so a slow or failing market watch cannot delay the web-service polling.
///
/// Saturday to Wednesday, from 09:00 Tehran to the configured end: one read per poll interval. While the web
/// service is polling (until 12:30) the session is compared with what it stored, on the comparison interval.
/// Thursday and Friday: one full read with its date check after 09:00, to see what the provider reports on a day
/// without a session.
///
/// With only the share count switched on, only full reads are made.
/// </summary>
public sealed class TsetmcMarketWatchWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TsetmcMarketWatchWorkerOptions> workerOptions,
    TimeProvider timeProvider,
    ILogger<TsetmcMarketWatchWorker> logger) : BackgroundService
{
    internal static readonly TimeOnly WebServiceClose = new(12, 30);
    private static readonly TimeSpan IrstOffset = TimeSpan.FromHours(3.5);
    private static readonly TimeOnly SessionOpen = new(9, 0);

    /// <summary>Attempts of the single read of a day without a session.</summary>
    private const int MaximumOffDayAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        MarketWatchSchedule schedule;
        using (var scope = scopeFactory.CreateScope())
            schedule = scope.ServiceProvider.GetRequiredService<IMarketWatchSession>().Schedule;
        if (!schedule.Enabled || (!schedule.ShadowEnabled && !schedule.TotalSharesEnabled)) return;

        var sessionEnd = workerOptions.Value.SessionEnd ?? WebServiceClose;
        var nextCompare = DateTimeOffset.MinValue;
        var offDay = DateOnly.MinValue;
        var offDayAttempts = 0;
        var cleanedOn = DateOnly.MinValue;

        using var timer = new PeriodicTimer(schedule.PollInterval);
        do
        {
            var utcNow = timeProvider.GetUtcNow();
            var local = utcNow.ToOffset(IrstOffset);
            var today = DateOnly.FromDateTime(local.DateTime);
            var time = TimeOnly.FromDateTime(local.DateTime);
            var tradingDay = local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday or DayOfWeek.Monday
                or DayOfWeek.Tuesday or DayOfWeek.Wednesday;

            if (tradingDay && time >= SessionOpen && time <= sessionEnd)
            {
                var read = await ReadAsync(fullOnly: !schedule.ShadowEnabled, stoppingToken);
                // After the web service's close its rows only grow older; a comparison would count that as a difference.
                // A provider date that is not today is recorded once: the session then stops for the day.
                if (schedule.ShadowEnabled && read is { Outcome: MarketWatchReadOutcome.Accepted } &&
                    (!read.IsProviderDateToday || (time <= WebServiceClose && nextCompare <= utcNow)))
                {
                    await CompareAsync(stoppingToken);
                    nextCompare = timeProvider.GetUtcNow().Add(schedule.ShadowCompareInterval);
                }
            }
            else if (!tradingDay && time >= SessionOpen)
            {
                if (offDay != today) (offDay, offDayAttempts) = (today, 0);
                if (offDayAttempts < MaximumOffDayAttempts)
                {
                    offDayAttempts++;
                    var read = await ReadAsync(fullOnly: true, stoppingToken);
                    if (read?.Outcome is MarketWatchReadOutcome.Accepted or MarketWatchReadOutcome.Skipped)
                        offDayAttempts = MaximumOffDayAttempts;
                    if (schedule.ShadowEnabled && read?.Outcome == MarketWatchReadOutcome.Accepted)
                        await CompareAsync(stoppingToken);
                }
            }

            if (schedule.ShadowEnabled && cleanedOn != today)
            {
                await RemoveOldAsync(stoppingToken);
                cleanedOn = today;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<MarketWatchReadResult?> ReadAsync(bool fullOnly, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMarketWatchSession>().ReadAsync(fullOnly, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Market watch read failed.");
            return null;
        }
    }

    private async Task CompareAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<IMarketWatchShadowComparer>().CompareAsync(ct);
            if (result is null) return;
            logger.LogInformation(
                "Market watch shadow comparison {TradingDate} (provider date {ProviderDate}): {Instruments} instruments, {Matched} matched, {Equal} equal, {Different} different, market watch newer {MarketWatchNewer}, web service newer {WebServiceNewer}, only market watch {OnlyMarketWatch}, only web service {OnlyWebService}, book {BookDifferent}/{BookCompared} different, bands {BandsDifferent}/{BandsCompared} different.",
                result.TradingDate, result.ProviderDate, result.InstrumentsRead, result.Matched, result.Equal, result.Different,
                result.MarketWatchNewer, result.WebServiceNewer, result.OnlyMarketWatch, result.OnlyWebService,
                result.BookLevelsDifferent, result.BookLevelsCompared, result.BandsDifferent, result.BandsCompared);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Market watch shadow comparison failed.");
        }
    }

    private async Task RemoveOldAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var removed = await scope.ServiceProvider.GetRequiredService<IMarketWatchShadowComparer>().RemoveOldComparisonsAsync(ct);
            if (removed > 0)
                logger.LogInformation("Market watch shadow comparison: {Removed} old rows removed.", removed);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Removing old market watch comparisons failed.");
        }
    }
}
