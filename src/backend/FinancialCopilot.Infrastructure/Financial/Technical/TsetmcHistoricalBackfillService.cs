using System.Globalization;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 0 (B2): fills <c>DailyInstrumentTrades</c> and <c>DailyIndexSnapshots</c> from TSETMC
/// <c>TradeOneDay</c>/<c>IndexB2</c> one market date at a time, oldest first, from a durable cursor.
/// <list type="bullet">
/// <item>Inserts a TSETMC row only where the direct feed has none for that instrument and day (same deterministic id
/// as the live feed); rows of other providers (StockMarketDB bridge) stay beside it, untouched.</item>
/// <item>Never overwrites: a stored value that differs from the provider's is recorded as a discrepancy.</item>
/// <item>Instrument codes unknown to the catalog go to <c>HistoricalOrphanDailyBars</c>; no catalog stubs.</item>
/// <item>A weekday on which every flow is empty is recorded as a holiday in <c>MarketCalendarDays</c>.</item>
/// <item>Does not touch latest quotes, raw payload storage or caches: history does not change "now".</item>
/// <item>A dry run reads and counts only; it writes nothing but its run row.</item>
/// </list>
/// A date is all-or-nothing: when a call fails, nothing of that date is stored and the date is retried later, then
/// skipped into the failed list after <see cref="TechnicalBackfillOptions.MaxAttemptsPerDate"/> attempts.
/// </summary>
public sealed class TsetmcHistoricalBackfillService(
    FinancialIngestionDbContext dbContext,
    ITsetmcWebServiceClient client,
    IOptions<TsetmcWebServiceOptions> tsetmcOptions,
    IOptions<TechnicalBackfillOptions> backfillOptions,
    TimeProvider timeProvider,
    ILogger<TsetmcHistoricalBackfillService> logger,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : IHistoricalBackfillRuns, IHistoricalBackfillProcessor
{
    private const string TradeKind = "Trade";
    private const string IndexKind = "Index";
    private const string IndexSourceKind = "TechnicalBackfill";

    private readonly TsetmcWebServiceOptions _tsetmc = tsetmcOptions.Value;
    private readonly TechnicalBackfillOptions _options = backfillOptions.Value;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    private bool IsOperational =>
        _tsetmc.Enabled && !string.IsNullOrWhiteSpace(_tsetmc.UserName) && !string.IsNullOrWhiteSpace(_tsetmc.Password);

    // ---------------------------------------------------------------- administrator side

    public async Task<HistoricalBackfillStartResult> StartAsync(
        HistoricalBackfillRequest request,
        string requestedBy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsOperational)
            return new(HistoricalBackfillStartOutcome.NotOperational, Reason: "TsetmcWebService is not enabled or has no credentials.");
        if (!_options.Enabled)
            return new(HistoricalBackfillStartOutcome.NotOperational, Reason: "TechnicalBackfill is disabled.");

        var active = await dbContext.HistoricalBackfillRuns.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Active, cancellationToken);
        if (active is not null)
            return new(HistoricalBackfillStartOutcome.AlreadyRunning, ToView(active));

        var now = timeProvider.GetUtcNow();
        var (from, to, error) = HistoricalBackfillPolicy.ResolveRange(
            request, await FirstLiveFeedDateAsync(cancellationToken), HistoricalBackfillPolicy.TehranDate(now));
        if (error is not null)
            return new(HistoricalBackfillStartOutcome.Invalid, Reason: error);

        var run = new HistoricalBackfillRunRow
        {
            Id = Guid.NewGuid(),
            Status = nameof(HistoricalBackfillStatus.Queued),
            Active = true,
            DryRun = request.DryRun,
            FillMissingOhlc = request.FillMissingOhlc,
            ReplaceIndexValues = request.ReplaceIndexValues,
            FromDate = from,
            ToDate = to,
            RequestedBy = Truncate(requestedBy, 256),
            RequestedAt = now,
            UpdatedAt = now
        };
        dbContext.HistoricalBackfillRuns.Add(run);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index on Active lost a race with another start.
            dbContext.Entry(run).State = EntityState.Detached;
            return new(HistoricalBackfillStartOutcome.AlreadyRunning);
        }

        logger.LogInformation(
            "Technical backfill run {RunId} queued by {Actor}: {From}..{To}, dry run {DryRun}, fill missing OHLC {FillOhlc}, replace index values {ReplaceIndex}.",
            run.Id, run.RequestedBy, from, to, run.DryRun, run.FillMissingOhlc, run.ReplaceIndexValues);
        return new(HistoricalBackfillStartOutcome.Started, ToView(run));
    }

    public async Task<IReadOnlyList<HistoricalBackfillRunView>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        var rows = await dbContext.HistoricalBackfillRuns.AsNoTracking()
            .OrderByDescending(row => row.RequestedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);
        return rows.Select(ToView).ToArray();
    }

    public async Task<HistoricalBackfillRunView?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await dbContext.HistoricalBackfillRuns.AsNoTracking()
            .FirstOrDefaultAsync(run => run.Id == id, cancellationToken);
        return row is null ? null : ToView(row);
    }

    public async Task<IReadOnlyList<HistoricalBackfillDiscrepancyView>> DiscrepanciesAsync(
        Guid id,
        int limit,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.HistoricalBackfillDiscrepancies.AsNoTracking()
            .Where(row => row.RunId == id)
            .OrderBy(row => row.Id)
            .Take(Math.Clamp(limit, 1, 1000))
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new HistoricalBackfillDiscrepancyView(
                row.Kind, row.InsCode, row.TradingDate, row.Field, row.ExistingProvider, row.StoredValue, row.ProviderValue))
            .ToArray();
    }

    /// <summary>
    /// Marks the run for cancellation with a single-column update the worker never overwrites; the worker sees it
    /// before its next date.
    /// </summary>
    public async Task<bool> CancelAsync(Guid id, string requestedBy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var actor = Truncate(requestedBy, 256);
        var changed = await dbContext.HistoricalBackfillRuns
            .Where(row => row.Id == id && row.Active && row.CancelRequestedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.CancelRequestedAt, now)
                    .SetProperty(row => row.CancelRequestedBy, actor),
                cancellationToken);
        if (changed > 0)
            logger.LogInformation("Technical backfill run {RunId}: cancellation requested by {Actor}.", id, actor);
        return changed > 0;
    }

    // ---------------------------------------------------------------- worker side

    public async Task<HistoricalBackfillSliceOutcome> ProcessNextSliceAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return HistoricalBackfillSliceOutcome.Idle;

        var run = await dbContext.HistoricalBackfillRuns.FirstOrDefaultAsync(row => row.Active, cancellationToken);
        if (run is null)
            return HistoricalBackfillSliceOutcome.Idle;

        if (run.CancelRequestedAt is not null)
        {
            await FinishAsync(run, HistoricalBackfillStatus.Cancelled, cancellationToken);
            return HistoricalBackfillSliceOutcome.Finished;
        }

        if (!IsOperational)
        {
            run.Error = "TsetmcWebService is not enabled or has no credentials.";
            await FinishAsync(run, HistoricalBackfillStatus.Failed, cancellationToken);
            return HistoricalBackfillSliceOutcome.Finished;
        }

        var quietWindows = HistoricalBackfillPolicy.ParseQuietWindows(_options.QuietWindowsTehran);
        var now = timeProvider.GetUtcNow();
        if (HistoricalBackfillPolicy.IsQuiet(now, quietWindows) || run.RetryAfter > now)
            return HistoricalBackfillSliceOutcome.Waiting;

        if (run.Status == nameof(HistoricalBackfillStatus.Queued))
        {
            run.Status = nameof(HistoricalBackfillStatus.Running);
            run.StartedAt = now;
            run.UpdatedAt = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Technical backfill run {RunId} started ({From}..{To}, dry run {DryRun}).",
                run.Id, run.FromDate, run.ToDate, run.DryRun);
        }

        var callsPerDate = _options.Flows.Length + (_options.IncludeIndices ? 1 : 0);
        for (var processed = 0; processed < _options.DatesPerSlice; processed++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await CancellationRequestedAsync(run.Id, cancellationToken))
            {
                await FinishAsync(run, HistoricalBackfillStatus.Cancelled, cancellationToken);
                return HistoricalBackfillSliceOutcome.Finished;
            }

            if (HistoricalBackfillPolicy.IsQuiet(timeProvider.GetUtcNow(), quietWindows))
                return HistoricalBackfillSliceOutcome.Waiting;

            var date = HistoricalBackfillPolicy.NextDate(run.Cursor, run.FromDate);
            if (date > run.ToDate)
            {
                await FinishAsync(run, HistoricalBackfillStatus.Completed, cancellationToken);
                return HistoricalBackfillSliceOutcome.Finished;
            }

            if (run.Calls + callsPerDate > _options.MaxCallsPerRun)
            {
                run.Error = $"Call budget of {_options.MaxCallsPerRun} reached; start a new run from {date:yyyy-MM-dd}.";
                await FinishAsync(run, HistoricalBackfillStatus.Failed, cancellationToken);
                return HistoricalBackfillSliceOutcome.Finished;
            }

            DateRead read;
            try
            {
                read = await ReadDateAsync(run, date, cancellationToken);
            }
            catch (Exception ex) when (IsProviderFailure(ex, cancellationToken))
            {
                if (await RecordFailedAttemptAsync(run, date, ex, cancellationToken))
                    continue;
                return HistoricalBackfillSliceOutcome.Waiting;
            }

            try
            {
                await StoreDateAsync(run, date, read, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Technical backfill run {RunId} failed while storing {Date}.", run.Id, date);
                DetachAllExcept(run);
                await dbContext.Entry(run).ReloadAsync(cancellationToken);
                run.Error = Truncate($"Storing {date:yyyy-MM-dd} failed: {ex.GetType().Name}: {ex.Message}", 2000);
                await FinishAsync(run, HistoricalBackfillStatus.Failed, cancellationToken);
                return HistoricalBackfillSliceOutcome.Finished;
            }
        }

        return HistoricalBackfillSliceOutcome.Progressed;
    }

    private sealed record DateRead(
        IReadOnlyList<(byte Flow, TsetmcDailyTradeRecord Record)> Trades,
        IReadOnlyList<TsetmcDailyIndexRecord> Indices,
        string FlowCounts);

    private async Task<DateRead> ReadDateAsync(HistoricalBackfillRunRow run, DateOnly date, CancellationToken cancellationToken)
    {
        var trades = new List<(byte, TsetmcDailyTradeRecord)>();
        var counts = new List<string>(_options.Flows.Length);
        foreach (var flow in _options.Flows)
        {
            await PaceAsync(cancellationToken);
            run.Calls++;
            var records = await client.GetDailyTradesAsync(date, flow, cancellationToken);
            trades.AddRange(records.Select(record => (flow, record)));
            counts.Add($"{flow}:{records.Count}");
        }

        IReadOnlyList<TsetmcDailyIndexRecord> indices = [];
        if (_options.IncludeIndices)
        {
            await PaceAsync(cancellationToken);
            run.Calls++;
            indices = await client.GetDailyIndicesAsync(date, cancellationToken);
        }

        return new DateRead(trades, indices, string.Join(" ", counts));
    }

    private async Task StoreDateAsync(HistoricalBackfillRunRow run, DateOnly date, DateRead read, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        // One row per instrument and day; a code repeated across flows keeps its first occurrence.
        var trades = read.Trades
            .Where(item => item.Record.TradingDate == date)
            .GroupBy(item => item.Record.InsCode)
            .Select(group => group.First())
            .ToList();
        var indices = read.Indices
            .Where(record => record.IndexDate == date)
            .GroupBy(record => record.InsCode)
            .Select(group => group.First())
            .ToList();

        var codes = trades.Select(item => item.Record.InsCode).Concat(indices.Select(record => record.InsCode)).Distinct().ToList();
        // Catalog rows of every provider: an instrument may have a bridge row and a direct-feed row.
        var catalog = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => codes.Contains(row.InstrumentCode))
            .Select(row => new { row.Id, row.InstrumentCode, row.LastSynchronizedAt })
            .ToListAsync(cancellationToken);
        var idsByCode = catalog.GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Id).ToArray());
        var preferredId = catalog.GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.LastSynchronizedAt).First().Id);
        var allIds = catalog.Select(row => row.Id).ToList();

        var tradeCount = await StoreTradesAsync(run, date, trades, idsByCode, preferredId, allIds, now, cancellationToken);
        await StoreIndicesAsync(run, date, indices, idsByCode, preferredId, allIds, now, cancellationToken);

        var holiday = trades.Count == 0;
        run.TradeRowsFetched += trades.Count;
        run.IndexRowsFetched += indices.Count;
        run.DatesProcessed++;
        if (holiday) run.Holidays++; else run.TradingDays++;

        if (!run.DryRun)
        {
            var day = await dbContext.MarketCalendarDays.FirstOrDefaultAsync(row => row.TradingDate == date, cancellationToken);
            if (day is null)
            {
                day = new MarketCalendarDayRow { TradingDate = date };
                dbContext.MarketCalendarDays.Add(day);
            }

            day.HasTrades = !holiday;
            day.TradeRows = trades.Count;
            day.IndexRows = indices.Count;
            day.CheckedAt = now;
        }

        run.Cursor = date;
        run.CurrentDateAttempts = 0;
        run.RetryAfter = null;
        run.UpdatedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        DetachAllExcept(run);

        logger.LogInformation(
            "Technical backfill run {RunId} {Date}: {Rows} trade rows (flow:rows {FlowCounts}), {Indices} index rows, " +
            "{Inserted} new trade rows{DryRun}.",
            run.Id, date, trades.Count, read.FlowCounts, indices.Count, tradeCount, run.DryRun ? " (dry run, nothing stored)" : string.Empty);
    }

    private async Task<int> StoreTradesAsync(
        HistoricalBackfillRunRow run,
        DateOnly date,
        IReadOnlyList<(byte Flow, TsetmcDailyTradeRecord Record)> trades,
        IReadOnlyDictionary<long, Guid[]> idsByCode,
        IReadOnlyDictionary<long, Guid> preferredId,
        List<Guid> allIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (trades.Count == 0)
            return 0;

        var stored = (await dbContext.DailyInstrumentTrades.AsNoTracking()
                .Where(row => row.TradingDate == date && allIds.Contains(row.TradingInstrumentId))
                .Select(row => new
                {
                    row.TradingInstrumentId, row.ProviderName, row.ClosingPrice, row.LastTradedPrice, row.PriceYesterday,
                    row.PriceFirst, row.PriceMin, row.PriceMax, row.Volume
                })
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.TradingInstrumentId);
        var externalIds = trades.Select(item => TsetmcDailyTradeIds.For(item.Record.InsCode, date)).ToList();
        var ownRows = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => row.ProviderName == _tsetmc.ProviderName && externalIds.Contains(row.ExternalTradeId))
            .Select(row => new { row.Id, row.ExternalTradeId, row.PriceFirst, row.PriceMin, row.PriceMax })
            .ToListAsync(cancellationToken);
        var ownIds = ownRows.Select(row => row.ExternalTradeId).ToHashSet();
        // Rows of the direct feed stored before open/high/low were read (the 2026-06..11 rows have close only).
        var ownMissingOhlc = ownRows
            .Where(row => row.PriceFirst is null || row.PriceMin is null || row.PriceMax is null)
            .ToDictionary(row => row.ExternalTradeId, row => row.Id);
        var orphanCodes = trades.Select(item => item.Record.InsCode).Where(code => !idsByCode.ContainsKey(code)).ToList();
        var storedOrphans = await StoredOrphanCodesAsync(TradeKind, date, orphanCodes, cancellationToken);

        var inserted = 0;
        var toFill = new Dictionary<Guid, DailyTradeValues>();
        foreach (var (flow, source) in trades)
        {
            if (!idsByCode.TryGetValue(source.InsCode, out var instrumentIds))
            {
                if (storedOrphans.Contains(source.InsCode))
                    continue;
                run.OrphanRows++;
                if (!run.DryRun)
                    dbContext.HistoricalOrphanDailyBars.Add(OrphanTrade(flow, source, now));
                continue;
            }

            var provider = new DailyTradeValues(
                source.ClosingPrice, source.LastTradedPrice, source.PriceYesterday,
                DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceFirst),
                DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceMin),
                DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceMax),
                source.Volume);
            foreach (var existing in instrumentIds.SelectMany(id => stored[id]))
            {
                var differences = HistoricalBackfillPolicy.Compare(
                    new DailyTradeValues(
                        existing.ClosingPrice, existing.LastTradedPrice, existing.PriceYesterday,
                        existing.PriceFirst, existing.PriceMin, existing.PriceMax, existing.Volume),
                    provider);
                foreach (var (field, storedValue, providerValue) in differences)
                    AddDiscrepancy(run, TradeKind, source.InsCode, date, field, existing.ProviderName, storedValue, providerValue, now);
            }

            var externalId = TsetmcDailyTradeIds.For(source.InsCode, date);
            if (ownIds.Contains(externalId))
            {
                run.TradeRowsExisting++;
                if (run.FillMissingOhlc && ownMissingOhlc.TryGetValue(externalId, out var ownRowId) &&
                    (provider.First is not null || provider.Min is not null || provider.Max is not null))
                    toFill[ownRowId] = provider;
                continue;
            }

            run.TradeRowsInserted++;
            inserted++;
            if (run.DryRun)
                continue;
            dbContext.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(),
                ProviderName = _tsetmc.ProviderName,
                ExternalTradeId = externalId,
                TradingInstrumentId = preferredId[source.InsCode],
                TradingDate = date,
                ClosingPrice = source.ClosingPrice,
                LastTradedPrice = source.LastTradedPrice,
                PriceChange = source.PriceChange,
                PriceYesterday = source.PriceYesterday,
                PriceFirst = provider.First,
                PriceMin = provider.Min,
                PriceMax = provider.Max,
                TotalTransactions = source.TotalTransactions,
                Volume = source.Volume,
                TotalCapital = source.TotalCapital,
                MarketValue = 0, // TradeOneDay has no market value
                SourceInsertedAt = now
            });
        }

        await FillMissingOhlcAsync(run, toFill, cancellationToken);
        return inserted;
    }

    /// <summary>
    /// Completes empty open/high/low of stored direct-feed rows with the provider's values. Only null fields are
    /// written, so a stored value never changes; a dry run only counts.
    /// </summary>
    private async Task FillMissingOhlcAsync(
        HistoricalBackfillRunRow run,
        Dictionary<Guid, DailyTradeValues> toFill,
        CancellationToken cancellationToken)
    {
        run.TradeRowsOhlcFilled += toFill.Count;
        if (run.DryRun || toFill.Count == 0)
            return;
        var ids = toFill.Keys.ToList();
        var rows = await dbContext.DailyInstrumentTrades
            .Where(trade => ids.Contains(trade.Id))
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            var provider = toFill[row.Id];
            row.PriceFirst ??= provider.First;
            row.PriceMin ??= provider.Min;
            row.PriceMax ??= provider.Max;
        }
    }

    private async Task StoreIndicesAsync(
        HistoricalBackfillRunRow run,
        DateOnly date,
        IReadOnlyList<TsetmcDailyIndexRecord> indices,
        IReadOnlyDictionary<long, Guid[]> idsByCode,
        IReadOnlyDictionary<long, Guid> preferredId,
        List<Guid> allIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (indices.Count == 0)
            return;

        var stored = (await dbContext.DailyIndexSnapshots.AsNoTracking()
                .Where(row => row.TradingDate == date && allIds.Contains(row.TradingInstrumentId))
                .Select(row => new { row.Id, row.TradingInstrumentId, row.ProviderName, row.Value })
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.TradingInstrumentId);
        var orphanCodes = indices.Select(record => record.InsCode).Where(code => !idsByCode.ContainsKey(code)).ToList();
        var storedOrphans = await StoredOrphanCodesAsync(IndexKind, date, orphanCodes, cancellationToken);
        var toReplace = new Dictionary<Guid, TsetmcDailyIndexRecord>();

        foreach (var source in indices)
        {
            if (!idsByCode.TryGetValue(source.InsCode, out var instrumentIds))
            {
                if (storedOrphans.Contains(source.InsCode))
                    continue;
                run.OrphanRows++;
                if (!run.DryRun)
                    dbContext.HistoricalOrphanDailyBars.Add(OrphanIndex(source, now));
                continue;
            }

            var existing = instrumentIds.SelectMany(id => stored[id]).ToList();
            foreach (var row in existing.Where(row => row.Value is { } value && value != source.Value))
                AddDiscrepancy(run, IndexKind, source.InsCode, date, "Value", row.ProviderName, row.Value, source.Value, now,
                    keep: run.ReplaceIndexValues && row.ProviderName == _tsetmc.ProviderName);

            // DailyIndexSnapshots is unique per (provider, instrument, day).
            var own = existing.FirstOrDefault(row => row.ProviderName == _tsetmc.ProviderName);
            if (own is not null)
            {
                run.IndexRowsExisting++;
                if (run.ReplaceIndexValues && own.Value != source.Value)
                    toReplace[own.Id] = source;
                continue;
            }

            run.IndexRowsInserted++;
            if (run.DryRun)
                continue;
            dbContext.DailyIndexSnapshots.Add(new DailyIndexSnapshotRow
            {
                Id = Guid.NewGuid(),
                ProviderName = _tsetmc.ProviderName,
                TradingInstrumentId = preferredId[source.InsCode],
                TradingDate = date,
                Value = source.Value,
                High = source.High,
                Low = source.Low,
                ChangePercent = source.ChangePercent,
                SourceKind = IndexSourceKind,
                ObservedAt = now
            });
        }

        await ReplaceIndexValuesAsync(run, toReplace, now, cancellationToken);
    }

    /// <summary>
    /// BUG-147: overwrites stored direct-feed index rows with IndexB2's official values. The previous value is in the
    /// discrepancy table (stored regardless of the cap); a dry run only counts.
    /// </summary>
    private async Task ReplaceIndexValuesAsync(
        HistoricalBackfillRunRow run,
        Dictionary<Guid, TsetmcDailyIndexRecord> toReplace,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        run.IndexRowsReplaced += toReplace.Count;
        if (run.DryRun || toReplace.Count == 0)
            return;
        var ids = toReplace.Keys.ToList();
        var rows = await dbContext.DailyIndexSnapshots.Where(row => ids.Contains(row.Id)).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            var source = toReplace[row.Id];
            row.Value = source.Value;
            row.High = source.High ?? row.High;
            row.Low = source.Low ?? row.Low;
            row.ChangePercent = source.ChangePercent ?? row.ChangePercent;
            row.SourceKind = IndexSourceKind;
            row.ObservedAt = now;
        }
    }

    private async Task<HashSet<long>> StoredOrphanCodesAsync(
        string kind,
        DateOnly date,
        List<long> codes,
        CancellationToken cancellationToken)
    {
        if (codes.Count == 0)
            return [];
        return (await dbContext.HistoricalOrphanDailyBars.AsNoTracking()
                .Where(row => row.Kind == kind && row.TradingDate == date && codes.Contains(row.InsCode))
                .Select(row => row.InsCode)
                .ToListAsync(cancellationToken))
            .ToHashSet();
    }

    private HistoricalOrphanDailyBarRow OrphanTrade(byte flow, TsetmcDailyTradeRecord source, DateTimeOffset now) => new()
    {
        Kind = TradeKind,
        InsCode = source.InsCode,
        TradingDate = source.TradingDate,
        Symbol = Truncate(source.Symbol.Trim(), 64),
        Flow = flow,
        ClosingPrice = source.ClosingPrice,
        LastTradedPrice = source.LastTradedPrice,
        PriceYesterday = source.PriceYesterday,
        PriceFirst = DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceFirst),
        PriceMin = DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceMin),
        PriceMax = DailyInstrumentTradeRow.PositivePriceOrNull(source.PriceMax),
        Volume = source.Volume,
        TotalCapital = source.TotalCapital,
        TotalTransactions = source.TotalTransactions,
        ProviderName = _tsetmc.ProviderName,
        ObservedAt = now
    };

    private HistoricalOrphanDailyBarRow OrphanIndex(TsetmcDailyIndexRecord source, DateTimeOffset now) => new()
    {
        Kind = IndexKind,
        InsCode = source.InsCode,
        TradingDate = source.IndexDate,
        ClosingPrice = source.Value,
        PriceMin = source.Low,
        PriceMax = source.High,
        ProviderName = _tsetmc.ProviderName,
        ObservedAt = now
    };

    private void AddDiscrepancy(
        HistoricalBackfillRunRow run,
        string kind,
        long insCode,
        DateOnly date,
        string field,
        string existingProvider,
        decimal? storedValue,
        decimal? providerValue,
        DateTimeOffset now,
        bool keep = false)
    {
        run.Discrepancies++;
        if (run.DryRun || (!keep && run.Discrepancies > _options.MaxDiscrepanciesPerRun))
            return;
        dbContext.HistoricalBackfillDiscrepancies.Add(new HistoricalBackfillDiscrepancyRow
        {
            RunId = run.Id,
            Kind = kind,
            InsCode = insCode,
            TradingDate = date,
            Field = field,
            ExistingProvider = Truncate(existingProvider, 64),
            StoredValue = storedValue,
            ProviderValue = providerValue,
            ObservedAt = now
        });
    }

    /// <summary>Records a failed read of <paramref name="date"/>. True when the date was skipped and the slice may go on.</summary>
    private async Task<bool> RecordFailedAttemptAsync(
        HistoricalBackfillRunRow run,
        DateOnly date,
        Exception error,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        run.CurrentDateAttempts++;
        run.UpdatedAt = now;
        var skip = run.CurrentDateAttempts >= _options.MaxAttemptsPerDate;
        if (skip)
        {
            run.FailedDates++;
            var list = string.IsNullOrEmpty(run.FailedDateList) ? [] : run.FailedDateList.Split(',').ToList();
            if (list.Count < HistoricalBackfillRunRow.MaxFailedDatesStored)
                list.Add(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            run.FailedDateList = string.Join(',', list);
            run.Cursor = date;
            run.CurrentDateAttempts = 0;
            run.RetryAfter = null;
            logger.LogWarning(error, "Technical backfill run {RunId}: {Date} skipped after {Attempts} failed attempts.",
                run.Id, date, _options.MaxAttemptsPerDate);
        }
        else
        {
            run.RetryAfter = now.AddMinutes(_options.RetryAfterMinutes);
            logger.LogWarning(error, "Technical backfill run {RunId}: reading {Date} failed (attempt {Attempt}); retry after {RetryAfter}.",
                run.Id, date, run.CurrentDateAttempts, run.RetryAfter);
        }

        DetachAllExcept(run);
        await dbContext.SaveChangesAsync(cancellationToken);
        return skip;
    }

    private async Task FinishAsync(HistoricalBackfillRunRow run, HistoricalBackfillStatus status, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        run.Status = status.ToString();
        run.Active = false;
        run.FinishedAt = now;
        run.UpdatedAt = now;
        run.RetryAfter = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Technical backfill run {RunId} {Status} at cursor {Cursor}: {Calls} calls, {Dates} dates ({Holidays} holidays, " +
            "{Failed} failed), trades {Fetched} read / {Inserted} new / {Existing} existing, indices {IndexInserted} new, " +
            "{Orphans} orphan rows, {Discrepancies} discrepancies, {OhlcFilled} rows with open/high/low filled, {IndexReplaced} index values replaced. {Error}",
            run.Id, status, run.Cursor, run.Calls, run.DatesProcessed, run.Holidays, run.FailedDates, run.TradeRowsFetched,
            run.TradeRowsInserted, run.TradeRowsExisting, run.IndexRowsInserted, run.OrphanRows, run.Discrepancies,
            run.TradeRowsOhlcFilled, run.IndexRowsReplaced, run.Error);
    }

    private Task<bool> CancellationRequestedAsync(Guid runId, CancellationToken cancellationToken) =>
        dbContext.HistoricalBackfillRuns.AsNoTracking()
            .AnyAsync(row => row.Id == runId && row.CancelRequestedAt != null, cancellationToken);

    /// <summary>
    /// First day the live direct feed stored, ignoring days a backfill run already covered (those rows carry the same
    /// provider name). Null when the feed has stored nothing.
    /// </summary>
    private async Task<DateOnly?> FirstLiveFeedDateAsync(CancellationToken cancellationToken)
    {
        var coveredUntil = await dbContext.HistoricalBackfillRuns.AsNoTracking()
            .Where(row => !row.DryRun && row.Cursor != null)
            .MaxAsync(row => row.Cursor, cancellationToken);
        var query = dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(row => row.ProviderName == _tsetmc.ProviderName);
        if (coveredUntil is { } covered)
            query = query.Where(row => row.TradingDate > covered);
        return await query.MinAsync(row => (DateOnly?)row.TradingDate, cancellationToken);
    }

    private async Task PaceAsync(CancellationToken cancellationToken)
    {
        if (_options.DelayBetweenCallsMs > 0)
            await _delay(TimeSpan.FromMilliseconds(_options.DelayBetweenCallsMs), cancellationToken);
    }

    private void DetachAllExcept(HistoricalBackfillRunRow run)
    {
        foreach (var entry in dbContext.ChangeTracker.Entries().ToList())
        {
            if (!ReferenceEquals(entry.Entity, run))
                entry.State = EntityState.Detached;
        }
    }

    private static bool IsProviderFailure(Exception error, CancellationToken cancellationToken) =>
        error is FinancialProviderException or HttpRequestException or TimeoutException ||
        (error is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private static HistoricalBackfillRunView ToView(HistoricalBackfillRunRow row)
    {
        var status = Enum.Parse<HistoricalBackfillStatus>(row.Status);
        if (row.Active && row.CancelRequestedAt is not null)
            status = HistoricalBackfillStatus.CancelRequested;
        var failed = string.IsNullOrEmpty(row.FailedDateList)
            ? []
            : row.FailedDateList.Split(',')
                .Select(text => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture))
                .ToArray();
        return new HistoricalBackfillRunView(
            row.Id, status, row.DryRun, row.FillMissingOhlc, row.ReplaceIndexValues, row.FromDate, row.ToDate, row.Cursor, row.RequestedBy, row.RequestedAt,
            row.StartedAt, row.FinishedAt, row.Calls, row.DatesProcessed, row.TradingDays, row.Holidays, row.FailedDates,
            failed, row.TradeRowsFetched, row.TradeRowsInserted, row.TradeRowsExisting, row.TradeRowsOhlcFilled,
            row.IndexRowsFetched, row.IndexRowsInserted, row.IndexRowsExisting, row.IndexRowsReplaced, row.OrphanRows, row.Discrepancies,
            row.CurrentDateAttempts, row.RetryAfter, row.Error);
    }
}
