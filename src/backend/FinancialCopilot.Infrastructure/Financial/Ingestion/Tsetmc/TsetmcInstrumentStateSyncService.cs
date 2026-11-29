using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;

/// <summary>
/// Writes the day's price band (StaticThresholds) and trading status (InstrumentsState) of every option
/// contract that has not expired and of its underlying (Feature 169). Other instruments are ignored, so
/// the table stays bounded; rows older than two years are deleted by the same run.
/// <para>
/// A failed flow is reported and skipped: the instruments it covers keep the rows they have.
/// </para>
/// </summary>
public sealed class TsetmcInstrumentStateSyncService(
    FinancialIngestionDbContext dbContext,
    ITsetmcInstrumentStateWebServiceClient client,
    IOptions<TsetmcWebServiceOptions> options,
    TimeProvider timeProvider,
    ILogger<TsetmcInstrumentStateSyncService> logger) : IInstrumentTradingStateSyncService
{
    public const string SyncStateKey = "Tsetmc_InstrumentState";
    public const int MaximumRowsRemovedPerRun = 10_000;

    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);
    private readonly TsetmcWebServiceOptions _options = options.Value;

    public bool IsOperational =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.UserName) &&
        !string.IsNullOrWhiteSpace(_options.Password);

    public async Task<InstrumentTradingStateSyncResult> SynchronizeAsync(CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(started.ToOffset(MarketOffset).DateTime);

        var tracked = await TrackedInstrumentsAsync(today, cancellationToken);

        int bandRows = 0, stateRows = 0, malformed = 0, ignored = 0;
        var failedFlows = new List<byte>();
        var bands = new Dictionary<long, TsetmcPriceBandRecord>();
        var states = new Dictionary<long, TsetmcInstrumentStateRecord>();
        foreach (var flow in _options.EffectiveInstrumentStateFlows)
        {
            IReadOnlyList<TsetmcPriceBandRecord> flowBands;
            IReadOnlyList<TsetmcInstrumentStateRecord> flowStates;
            try
            {
                flowBands = await client.GetPriceBandsAsync(flow, cancellationToken);
                flowStates = await client.GetInstrumentStatesAsync(flow, cancellationToken);
            }
            catch (FinancialProviderException exception)
            {
                logger.LogError(exception, "TSETMC instrument state flow {Flow} failed at the provider.", flow);
                failedFlows.Add(flow);
                continue;
            }

            bandRows += flowBands.Count;
            stateRows += flowStates.Count;
            foreach (var band in flowBands)
            {
                if (!tracked.ContainsKey(band.InsCode)) { ignored++; continue; }
                if (DailyPriceBand.TryCreate(band.LowerLimit, band.UpperLimit) is null) { malformed++; continue; }
                if (!bands.TryGetValue(band.InsCode, out var current) || IsLater(band.Date, band.Time, current.Date, current.Time))
                    bands[band.InsCode] = band;
            }

            foreach (var state in flowStates)
            {
                if (!tracked.ContainsKey(state.InsCode)) { ignored++; continue; }
                if (string.IsNullOrWhiteSpace(state.StateCode) ||
                    state.StateCode.Trim().Length > InstrumentTradingStatusCodes.MaximumCodeLength) { malformed++; continue; }
                if (!states.TryGetValue(state.InsCode, out var current) || IsLater(state.Date, state.Time, current.Date, current.Time))
                    states[state.InsCode] = state;
            }
        }

        var instrumentIds = bands.Keys.Concat(states.Keys).Distinct().Select(code => tracked[code]).ToArray();
        var existing = await dbContext.InstrumentTradingStates
            .Where(row => row.TradingDate == today && instrumentIds.Contains(row.TradingInstrumentId))
            .ToDictionaryAsync(row => row.TradingInstrumentId, cancellationToken);

        var now = timeProvider.GetUtcNow();
        foreach (var (code, instrumentId) in tracked)
        {
            var hasBand = bands.TryGetValue(code, out var band);
            var hasState = states.TryGetValue(code, out var state);
            if (!hasBand && !hasState) continue;

            if (!existing.TryGetValue(instrumentId, out var row))
            {
                row = new InstrumentTradingStateRow { Id = Guid.NewGuid(), TradingInstrumentId = instrumentId, TradingDate = today };
                dbContext.InstrumentTradingStates.Add(row);
                existing[instrumentId] = row;
            }

            if (hasBand)
            {
                row.LowerLimit = band!.LowerLimit;
                row.UpperLimit = band.UpperLimit;
                row.BandDate = band.Date;
            }

            if (hasState)
            {
                row.StatusCode = state!.StateCode.Trim().ToUpperInvariant();
                row.Status = InstrumentTradingStatusCodes.FromTsetmcCode(state.StateCode).ToString();
                row.StatusSince = state.Date;
            }

            row.ObservedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // Steady-state cleanup, bounded per run: a day's rows are a few thousand at most.
        var cutoff = today.AddDays(-InstrumentTradingStateRow.RetentionDays);
        var expired = await dbContext.InstrumentTradingStates
            .Where(row => row.TradingDate < cutoff)
            .OrderBy(row => row.TradingDate)
            .Take(MaximumRowsRemovedPerRun)
            .ToListAsync(cancellationToken);
        dbContext.InstrumentTradingStates.RemoveRange(expired);
        await dbContext.SaveChangesAsync(cancellationToken);
        var removed = expired.Count;

        if (failedFlows.Count < _options.EffectiveInstrumentStateFlows.Count)
            await StampAsync(started, timeProvider.GetUtcNow(), cancellationToken);

        var result = new InstrumentTradingStateSyncResult(
            today, bandRows, stateRows, malformed, ignored, existing.Count, removed, failedFlows,
            timeProvider.GetUtcNow() - started);
        logger.LogInformation(
            "TSETMC instrument states synced for {Date}: {Bands} band rows, {States} state rows, {Malformed} malformed, {Ignored} ignored, {Updated} instruments updated, {Removed} old rows removed, failed flows [{Failed}] in {Duration}.",
            today, bandRows, stateRows, malformed, ignored, result.InstrumentsUpdated, removed,
            string.Join(", ", failedFlows), result.Duration);
        return result;
    }

    /// <summary>
    /// Instrument code → catalog id of unexpired option contracts and their underlyings: the ids the
    /// option tables point to, so the rows join with the chain.
    /// </summary>
    private async Task<Dictionary<long, Guid>> TrackedInstrumentsAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var contracts = await dbContext.OptionContracts.AsNoTracking()
            .Where(row => row.ExpiryDate >= today)
            .Select(row => new { row.TradingInstrumentId, row.UnderlyingInstrumentId })
            .ToListAsync(cancellationToken);
        var ids = contracts.Select(row => row.TradingInstrumentId)
            .Concat(contracts.Select(row => row.UnderlyingInstrumentId))
            .Distinct()
            .ToArray();
        var instruments = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => ids.Contains(row.Id) && row.InstrumentCode > 0)
            .Select(row => new { row.InstrumentCode, row.Id })
            .ToListAsync(cancellationToken);
        return instruments
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.First().Id);
    }

    private static bool IsLater(DateOnly? date, TimeOnly? time, DateOnly? otherDate, TimeOnly? otherTime) =>
        (date ?? DateOnly.MinValue, time ?? TimeOnly.MinValue).CompareTo((otherDate ?? DateOnly.MinValue, otherTime ?? TimeOnly.MinValue)) > 0;

    private async Task StampAsync(DateTimeOffset started, DateTimeOffset completed, CancellationToken cancellationToken)
    {
        var state = await dbContext.StockMarketSyncStates.SingleOrDefaultAsync(row => row.Dataset == SyncStateKey, cancellationToken);
        if (state is null)
        {
            state = new StockMarketSyncStateRow { Dataset = SyncStateKey };
            dbContext.StockMarketSyncStates.Add(state);
        }

        state.LogicalVendor = ProviderSources.TsetmcWebService.Vendor.ToString();
        state.PhysicalSource = ProviderSources.TsetmcWebService.Source.ToString();
        state.SourceMode = ProviderSources.TsetmcWebService.DefaultMode.ToString();
        state.LastRunStartedAt = started;
        state.LastRunCompletedAt = completed;
        state.Watermark = completed;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Stand-in used when the TSETMC feed is disabled or has no credentials.</summary>
public sealed class NullInstrumentTradingStateSyncService : IInstrumentTradingStateSyncService
{
    public bool IsOperational => false;

    public Task<InstrumentTradingStateSyncResult> SynchronizeAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("TsetmcWebService is not operational.");
}
