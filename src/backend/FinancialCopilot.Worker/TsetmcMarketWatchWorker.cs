using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.MarketCalendar;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Worker;

public sealed class TsetmcMarketWatchWorkerOptions
{
    public const string SectionName = "TsetmcMarketWatchWorker";

    /// <summary>
    /// Last moment of the reads on a trading day, in minutes after the day's close. The owner asked for 12:45 on
    /// 2026-12-01 (15 minutes after the 12:30 close): the records after the close are kept in view. Feature 207: an offset,
    /// so it follows the close of <see cref="TehranMarketHours"/> (12:45 until 1405/10/07, 13:15 from 1405/10/08).
    /// </summary>
    public int SessionEndMinutesAfterClose { get; init; } = 15;

    /// <summary>The last moment of the reads on <paramref name="day"/>.</summary>
    public TimeOnly SessionEndOn(DateOnly day) => TsetmcMarketWatchWorker.WebServiceCloseOn(day).AddMinutes(SessionEndMinutesAfterClose);

    /// <summary>From the close to five hours after it (17:30 for the 12:30 close).</summary>
    public bool HasValidSessionEnd => SessionEndMinutesAfterClose is >= 0 and <= 300;
}

/// <summary>
/// Feature 177: reads the public TSETMC market watch beside the web service. It runs apart from
/// <see cref="TsetmcPollingWorker"/>, so a slow or failing market watch cannot delay the web-service polling.
///
/// Saturday to Wednesday, from 09:00 Tehran to the configured end: one read per poll interval. While the web
/// service is polling (until the day's close: 12:30, from 1405/10/08 13:00) the session is compared with what it stored, on the comparison interval.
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
    private static readonly TimeSpan IrstOffset = TimeSpan.FromHours(3.5);

    /// <summary>The close of the web service's polling on <paramref name="day"/> (Feature 207: by date).</summary>
    internal static TimeOnly WebServiceCloseOn(DateOnly day) => TehranMarketHours.On(day).Close;

    /// <summary>Attempts of the single read of a day without a session.</summary>
    private const int MaximumOffDayAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        MarketWatchSchedule schedule;
        using (var scope = scopeFactory.CreateScope())
            schedule = scope.ServiceProvider.GetRequiredService<IMarketWatchSession>().Schedule;
        if (!schedule.Enabled || (!schedule.ShadowEnabled && !schedule.TotalSharesEnabled)) return;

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

            var hours = TehranMarketHours.On(today);
            if (tradingDay && time >= hours.Open && time <= workerOptions.Value.SessionEndOn(today))
            {
                var read = await ReadAsync(fullOnly: !schedule.ShadowEnabled, stoppingToken);
                // After the web service's close its rows only grow older; a comparison would count that as a difference.
                // A provider date that is not today is recorded once: the session then stops for the day.
                if (schedule.ShadowEnabled && read is { Outcome: MarketWatchReadOutcome.Accepted } &&
                    (!read.IsProviderDateToday || (time <= hours.Close && nextCompare <= utcNow)))
                {
                    await CompareAsync(stoppingToken);
                    nextCompare = timeProvider.GetUtcNow().Add(schedule.ShadowCompareInterval);
                }
            }
            else if (!tradingDay && time >= hours.Open)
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
