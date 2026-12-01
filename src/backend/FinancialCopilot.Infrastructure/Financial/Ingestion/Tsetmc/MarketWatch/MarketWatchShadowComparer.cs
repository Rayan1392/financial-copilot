using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177, shadow mode: compares what the market watch session holds with what the web service stored, and
/// stores one summary row. It reads prices, the option order book and the price band; it writes only
/// <c>MarketWatchShadowComparisons</c>.
///
/// The market watch is read more often than the web service, so only instruments that both report with the same
/// time are compared field by field; the others are counted by which source is ahead.
/// </summary>
public sealed class MarketWatchShadowComparer(
    FinancialIngestionDbContext dbContext,
    MarketWatchSessionState state,
    IOptions<TsetmcMarketWatchOptions> options,
    IOptions<TsetmcWebServiceOptions> webServiceOptions,
    TimeProvider timeProvider) : IMarketWatchShadowComparer
{
    /// <summary>Web-service rows received longer ago than this are not the web service's present view.</summary>
    private static readonly TimeSpan WebServiceWindow = TimeSpan.FromMinutes(5);

    public async Task<MarketWatchComparisonResult?> CompareAsync(CancellationToken cancellationToken)
    {
        var snapshot = state.Snapshot();
        if (snapshot.LastAcceptedAt is null) return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(MarketWatchSession.MarketOffset).DateTime);
        var row = new MarketWatchShadowComparisonRow
        {
            Id = Guid.NewGuid(),
            ComparedAt = now,
            TradingDate = today,
            ProviderDate = snapshot.ProviderDate,
            ReadKind = snapshot.LastReadKind.ToString(),
            ReadDurationMs = (int)Math.Min(int.MaxValue, snapshot.LastReadDuration.TotalMilliseconds),
            InstrumentsRead = snapshot.Instruments.Count,
            RowsSkipped = snapshot.LastRowsSkipped
        };

        // On a day that is not the provider's day the rows belong to an earlier session; only the dates are recorded.
        if (snapshot.ProviderDate == today)
        {
            var samples = new List<Sample>();
            await ComparePricesAsync(snapshot, row, samples, today, now, cancellationToken);
            await CompareBookAsync(snapshot, row, samples, now, cancellationToken);
            await CompareBandsAsync(snapshot, row, samples, today, cancellationToken);
            row.SampleDifferences = JsonSerializer.Serialize(samples);
        }

        dbContext.MarketWatchShadowComparisons.Add(row);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new MarketWatchComparisonResult(
            row.TradingDate, row.ProviderDate, row.InstrumentsRead, row.Matched, row.Equal, row.Different,
            row.MarketWatchNewer, row.WebServiceNewer, row.OnlyMarketWatch, row.OnlyWebService,
            row.BookLevelsCompared, row.BookLevelsDifferent, row.BandsCompared, row.BandsDifferent);
    }

    public Task<int> RemoveOldComparisonsAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().AddDays(-options.Value.ShadowRetentionDays);
        return dbContext.MarketWatchShadowComparisons.Where(row => row.ComparedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task ComparePricesAsync(
        MarketWatchSnapshot snapshot, MarketWatchShadowComparisonRow row, List<Sample> samples,
        DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Every web-service poll stamps the rows it returned, so the recent rows are its present view.
        var since = now - WebServiceWindow;
        var provider = webServiceOptions.Value.ProviderName;
        var stored = await (
                from trade in dbContext.IntradayTradeSnapshots.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                where trade.ProviderName == provider && trade.TradingDate == today && trade.ReceivedAt >= since &&
                      trade.TradingTime != null
                select new
                {
                    instrument.InstrumentCode, instrument.Symbol, trade.TradingTime, trade.ClosingPrice,
                    trade.LastTradedPrice, trade.TotalTransactions, trade.Volume, trade.TotalCapital
                })
            .ToListAsync(cancellationToken);
        var webService = stored
            .GroupBy(item => item.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.TradingTime)!);
        var marketWatch = snapshot.Instruments.ToDictionary(item => item.InsCode);

        foreach (var (code, ws) in webService)
        {
            if (!marketWatch.TryGetValue(code, out var instrument))
            {
                row.OnlyWebService++;
                continue;
            }

            var mw = MarketWatchTranslation.ToIntradayTrade(instrument.Price, instrument.Yesterday, today);
            var time = ws.TradingTime!.Value;
            if (mw.TradingTime > time) { row.MarketWatchNewer++; continue; }
            if (mw.TradingTime < time) { row.WebServiceNewer++; continue; }

            row.Matched++;
            var equal =
                Same(samples, "price", code, ws.Symbol, "ClosingPrice", ws.ClosingPrice, mw.ClosingPrice) &
                Same(samples, "price", code, ws.Symbol, "LastTradedPrice", ws.LastTradedPrice, mw.LastTradedPrice) &
                Same(samples, "price", code, ws.Symbol, "TotalTransactions", ws.TotalTransactions, mw.TotalTransactions) &
                Same(samples, "price", code, ws.Symbol, "Volume", ws.Volume, mw.Volume) &
                Same(samples, "price", code, ws.Symbol, "TotalCapital", ws.TotalCapital, mw.TotalCapital);
            if (equal) row.Equal++;
            else row.Different++;
        }

        foreach (var instrument in snapshot.Instruments.Where(item => !webService.ContainsKey(item.InsCode)))
        {
            if (instrument.Price.TradedToday) row.OnlyMarketWatch++;
            else row.OnlyMarketWatchNotTraded++;
        }
    }

    private async Task CompareBookAsync(
        MarketWatchSnapshot snapshot, MarketWatchShadowComparisonRow row, List<Sample> samples,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = now - WebServiceWindow;
        var stored = await (
                from level in dbContext.OptionOrderBookLevels.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking() on level.TradingInstrumentId equals instrument.Id
                where level.ObservedAt >= since
                select new { instrument.InstrumentCode, instrument.Symbol, Level = level })
            .ToListAsync(cancellationToken);
        var marketWatch = snapshot.Levels.ToDictionary(level => (level.InsCode, level.Level));

        foreach (var item in stored)
        {
            row.BookLevelsCompared++;
            marketWatch.TryGetValue((item.InstrumentCode, item.Level.Level), out var mw);
            var name = $"L{item.Level.Level}.";
            var equal =
                Same(samples, "book", item.InstrumentCode, item.Symbol, name + "BidPrice", item.Level.BidPrice ?? 0, mw?.BidPrice ?? 0) &
                Same(samples, "book", item.InstrumentCode, item.Symbol, name + "BidVolume", item.Level.BidVolume ?? 0, mw?.BidVolume ?? 0) &
                Same(samples, "book", item.InstrumentCode, item.Symbol, name + "AskPrice", item.Level.AskPrice ?? 0, mw?.AskPrice ?? 0) &
                Same(samples, "book", item.InstrumentCode, item.Symbol, name + "AskVolume", item.Level.AskVolume ?? 0, mw?.AskVolume ?? 0);
            if (!equal) row.BookLevelsDifferent++;
        }
    }

    private async Task CompareBandsAsync(
        MarketWatchSnapshot snapshot, MarketWatchShadowComparisonRow row, List<Sample> samples,
        DateOnly today, CancellationToken cancellationToken)
    {
        var stored = await (
                from band in dbContext.InstrumentTradingStates.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking() on band.TradingInstrumentId equals instrument.Id
                where band.TradingDate == today && band.LowerLimit != null && band.UpperLimit != null
                select new { instrument.InstrumentCode, instrument.Symbol, band.LowerLimit, band.UpperLimit })
            .ToListAsync(cancellationToken);
        var marketWatch = snapshot.Instruments.ToDictionary(item => item.InsCode);

        foreach (var item in stored)
        {
            if (!marketWatch.TryGetValue(item.InstrumentCode, out var instrument)) continue;
            var mw = MarketWatchTranslation.ToPriceBand(instrument, today);
            row.BandsCompared++;
            var equal =
                Same(samples, "band", item.InstrumentCode, item.Symbol, "LowerLimit", item.LowerLimit ?? 0, mw.LowerLimit ?? 0) &
                Same(samples, "band", item.InstrumentCode, item.Symbol, "UpperLimit", item.UpperLimit ?? 0, mw.UpperLimit ?? 0);
            if (!equal) row.BandsDifferent++;
        }
    }

    private static bool Same(
        List<Sample> samples, string kind, long insCode, string symbol, string field, decimal webService, decimal marketWatch)
    {
        if (webService == marketWatch) return true;
        if (samples.Count < MarketWatchShadowComparisonRow.MaximumSamples)
            samples.Add(new Sample(kind, insCode, symbol, field, webService, marketWatch));
        return false;
    }

    private sealed record Sample(string Kind, long InsCode, string Symbol, string Field, decimal WebService, decimal MarketWatch);
}
