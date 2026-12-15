using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.Technical.Bands;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 199 B13 inputs over the catalogue, the daily trades and the index days. Read-only.</summary>
public sealed class EfCoreBandSamplingSource(
    FinancialIngestionDbContext dbContext,
    IFundClassificationStore? fundClassifications = null) : IBandSamplingSource
{
    /// <param name="isinPrefix">A market prefix («IRO1») or an ETF band group («IRT1:LEV»): then only funds of that type.</param>
    public async Task<IReadOnlyList<BandReference>> ReferencesAsync(string isinPrefix, int count, CancellationToken cancellationToken)
    {
        var (market, categories) = BandGroupRules.Parse(isinPrefix.Trim().ToUpperInvariant());
        var prefix = market;
        HashSet<long>? allowed = null;
        if (categories.Count > 0)
        {
            if (fundClassifications is null)
                return [];
            var ids = (await fundClassifications.LoadAllAsync(cancellationToken))
                .Where(item => item.Key.TradingInstrumentId is not null && categories.Contains(item.Category))
                .Select(item => item.Key.TradingInstrumentId!.Value)
                .ToList();
            allowed = (await dbContext.TradingInstruments.AsNoTracking()
                    .Where(row => ids.Contains(row.Id))
                    .Select(row => row.InstrumentCode)
                    .ToListAsync(cancellationToken))
                .ToHashSet();
        }

        var stats = await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                           join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                           where instrument.MarketCode == TechnicalUniverseRules.NormalBoard && instrument.InstrumentIsin.StartsWith(prefix)
                                 && trade.ClosingPrice > 0 && trade.PriceYesterday > 0
                           group trade.TradingDate by new { instrument.InstrumentCode, instrument.Symbol } into byCode
                           select new { byCode.Key.InstrumentCode, byCode.Key.Symbol, Days = byCode.Distinct().Count(), First = byCode.Min(), Last = byCode.Max() })
            .ToListAsync(cancellationToken);
        return stats
            .Where(item => allowed is null || allowed.Contains(item.InstrumentCode))
            .GroupBy(item => item.InstrumentCode)
            .Select(group => group.OrderByDescending(item => item.Days).First())
            .OrderByDescending(item => item.Days).ThenBy(item => item.First).ThenBy(item => item.InstrumentCode)
            .Take(count)
            .Select(item => new BandReference(item.InstrumentCode, item.Symbol, item.Days, item.First, item.Last))
            .ToList();
    }

    public async Task<IReadOnlyList<DateOnly>> MarketDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await dbContext.DailyIndexSnapshots.AsNoTracking()
            .Where(row => row.TradingDate >= from && row.TradingDate <= to)
            .Select(row => row.TradingDate)
            .Distinct()
            .OrderBy(date => date)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>> BasePricesAsync(
        IReadOnlyCollection<long> insCodes, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken)
    {
        var codes = insCodes.Distinct().ToArray();
        var rows = await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                          join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                          where codes.Contains(instrument.InstrumentCode) && trade.TradingDate >= firstDay && trade.TradingDate <= lastDay
                                && trade.ClosingPrice > 0 && trade.PriceYesterday > 0
                          select new { instrument.InstrumentCode, trade.TradingDate, trade.PriceYesterday })
            .ToListAsync(cancellationToken);
        // Several providers may store a day; the higher base price wins, as in the Feature 169 reader.
        return rows
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyDictionary<DateOnly, decimal>)group.GroupBy(row => row.TradingDate)
                    .ToDictionary(day => day.Key, day => day.Max(row => row.PriceYesterday)));
    }
}

/// <summary>Feature 199 B13 applied band periods (table «TechnicalBandPeriods»).</summary>
public sealed class EfCoreBandPeriodStore(FinancialIngestionDbContext dbContext, TimeProvider timeProvider) : IBandPeriodStore
{
    public async Task<IReadOnlyList<AppliedBandPeriod>> ListCurrentAsync(CancellationToken cancellationToken) =>
        (await dbContext.TechnicalBandPeriods.AsNoTracking()
            .Where(row => row.SupersededAt == null)
            .ToListAsync(cancellationToken))
        .OrderBy(row => row.Market, StringComparer.Ordinal).ThenBy(row => row.From)
        .Select(row => new AppliedBandPeriod(row.Market, row.From, row.To, row.Percent, row.AppliedAt, row.AppliedBy, row.Source))
        .ToList();

    public async Task ReplaceAsync(string market, IReadOnlyList<PriceBandPeriod> periods, string actor, string source, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var current = await dbContext.TechnicalBandPeriods.Where(row => row.Market == market && row.SupersededAt == null).ToListAsync(cancellationToken);
        foreach (var row in current)
            row.SupersededAt = now;
        dbContext.TechnicalBandPeriods.AddRange(periods.Select(period => new TechnicalBandPeriodRow
        {
            Id = Guid.NewGuid(), Market = market, From = period.From, To = period.To, Percent = period.Percent,
            Source = source.Length > 128 ? source[..128] : source, AppliedBy = actor.Length > 256 ? actor[..256] : actor, AppliedAt = now
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Feature 199 B13: one band sampling at a time in the background of the API process. The latest report is kept in
/// memory and the periods found are logged when it ends. Stopping the host cancels the run.
/// </summary>
public sealed class BandSamplingRunner(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<BandSamplingRunner> logger) : IBandSamplingRunner
{
    private static readonly JsonSerializerOptions LogJson = new() { WriteIndented = false };

    private readonly Lock _gate = new();
    private Task? _run;
    private CancellationTokenSource? _cancellation;
    private BandSamplingReport? _report;
    private string? _error;

    public BandSamplingStatus Status
    {
        get
        {
            lock (_gate)
                return new BandSamplingStatus(_run is { IsCompleted: false }, _report, _error);
        }
    }

    public (BandSamplingStartOutcome Outcome, string? Reason) Start(BandSamplingRequest request, string actor)
    {
        if (BandSampler.Validate(request) is { } invalid)
            return (BandSamplingStartOutcome.Invalid, invalid);

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (BandSamplingStartOutcome.AlreadyRunning, null);
            _cancellation?.Dispose();
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            _report = null;
            _error = null;
            var token = _cancellation.Token;
            _run = Task.Run(() => RunAsync(request, actor, token), CancellationToken.None);
            return (BandSamplingStartOutcome.Started, null);
        }
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_run is not { IsCompleted: false } || _cancellation is null)
                return false;
            _cancellation.Cancel();
            return true;
        }
    }

    private async Task RunAsync(BandSamplingRequest request, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Band sampling started by {Actor}: {Request}.", actor, JsonSerializer.Serialize(request, LogJson));
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sampler = scope.ServiceProvider.GetRequiredService<BandSampler>();
            var report = await sampler.RunAsync(request, Publish, cancellationToken);
            logger.LogInformation(
                "Band sampling finished: {Calls} calls, call limit reached {LimitReached}, cancelled {Cancelled}. Periods: {Periods}",
                report.CallsMade, report.StoppedAtCallLimit, report.Cancelled,
                JsonSerializer.Serialize(report.Markets.Select(market => new { market.Market, market.Periods }), LogJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Band sampling failed.");
            lock (_gate)
                _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private void Publish(BandSamplingReport report)
    {
        lock (_gate)
            _report = report;
    }
}
