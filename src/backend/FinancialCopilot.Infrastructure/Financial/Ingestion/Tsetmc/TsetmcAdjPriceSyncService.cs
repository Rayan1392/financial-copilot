using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;

/// <summary>
/// Stores TSETMC's price-adjustment history (AdjPrice) per flow in <c>PriceAdjustmentEvents</c>
/// (Feature 169). The reconciliation rules live in <see cref="PriceAdjustmentReconciliation"/>; this
/// adapter loads the stored rows of one flow, applies the plan and the watermark in one save, and
/// never touches raw trade rows.
/// <para>
/// A provider failure, an empty response or a response that shrank by more than 20% leaves the stored
/// events and the flow's watermark untouched; the other flows still run.
/// </para>
/// </summary>
public sealed class TsetmcAdjPriceSyncService(
    FinancialIngestionDbContext dbContext,
    ITsetmcAdjPriceWebServiceClient client,
    IOptions<TsetmcWebServiceOptions> options,
    TimeProvider timeProvider,
    ILogger<TsetmcAdjPriceSyncService> logger,
    IPriceAdjustmentEvaluator evaluator) : IPriceAdjustmentSyncService
{
    public const string SyncStatePrefix = "Tsetmc_AdjPrice_Flow";

    private static readonly string SupersededStatus = PriceAdjustmentEventStatus.Superseded.ToString();
    private static readonly string MissingStatus = PriceAdjustmentEventStatus.MissingFromSource.ToString();

    private readonly TsetmcWebServiceOptions _options = options.Value;

    public bool IsOperational =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.UserName) &&
        !string.IsNullOrWhiteSpace(_options.Password);

    public IReadOnlyList<byte> ConfiguredFlows => _options.EffectiveAdjPriceFlows;

    public async Task<PriceAdjustmentSyncResult> SynchronizeAsync(byte? flow, CancellationToken cancellationToken)
    {
        if (flow is { } requested && !TsetmcWebServiceOptions.ValidAdjPriceFlows.Contains(requested))
            throw new ArgumentOutOfRangeException(nameof(flow), requested, "AdjPrice flows are 1, 2, 3 and 4.");

        IReadOnlyList<byte> flows = flow is { } single ? [single] : ConfiguredFlows;
        var results = new List<PriceAdjustmentFlowSyncResult>(flows.Count);
        foreach (var item in flows)
        {
            results.Add(await SynchronizeFlowAsync(item, cancellationToken));
            dbContext.ChangeTracker.Clear();
        }

        if (results.All(result => result.Outcome != PriceAdjustmentFlowOutcome.Succeeded))
            return new PriceAdjustmentSyncResult(results);

        // Stage 2: evaluate every stored event (ex-date, status) now that the source rows changed. A failed
        // evaluation keeps the earlier statuses and is reported; the applied flows stay applied.
        try
        {
            var evaluation = await evaluator.EvaluateAsync(cancellationToken);
            return new PriceAdjustmentSyncResult(results, evaluation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Price adjustment evaluation failed after the AdjPrice sync; statuses unchanged.");
            return new PriceAdjustmentSyncResult(results, null, exception.Message);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    private async Task<PriceAdjustmentFlowSyncResult> SynchronizeFlowAsync(byte flow, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var state = await LoadStateAsync(flow, cancellationToken);
        state.LastRunStartedAt = started;
        state.LastRunCompletedAt = null;
        await dbContext.SaveChangesAsync(cancellationToken);

        IReadOnlyList<TsetmcAdjPriceRecord> records;
        try
        {
            records = await client.GetAdjPriceAsync(flow, cancellationToken);
        }
        catch (FinancialProviderException exception)
        {
            logger.LogError(exception, "TSETMC AdjPrice flow {Flow} failed at the provider; stored events unchanged.", flow);
            return await FailAsync(flow, state, PriceAdjustmentFlowOutcome.ProviderFailed, started, 0, 0, exception.Message,
                cancellationToken);
        }

        var malformed = records.Count(record => record.InsCode <= 0 || record.Date is null);
        var incoming = records
            .Where(record => record.InsCode > 0 && record.Date is not null)
            .Select(record => new PriceAdjustmentSourceRow(
                record.InsCode, record.Date!.Value, record.AdjustedPrice, record.UnadjustedPrice))
            .ToArray();

        var storedRows = await dbContext.PriceAdjustmentEvents
            .Where(row => row.Source == PriceAdjustmentEventRow.TsetmcAdjPriceSource &&
                          row.Flow == flow &&
                          row.Status != SupersededStatus)
            .ToListAsync(cancellationToken);
        var storedGroups = storedRows
            .GroupBy(row => new PriceAdjustmentGroupKey(row.InsCode, row.SourceDate))
            .Select(group => new StoredPriceAdjustmentGroup(
                group.Key,
                group.Max(row => row.Revision),
                group.All(row => row.Status == MissingStatus),
                group.Select(row => new StoredPriceAdjustmentRow(
                    row.Id, row.GroupOrdinal, row.AdjustedPrice, row.UnadjustedPrice)).ToArray()))
            .ToArray();

        var plan = PriceAdjustmentReconciliation.Plan(incoming, storedGroups);
        if (plan.IsRefused)
        {
            var outcome = plan.Refusal == PriceAdjustmentReconciliationRefusal.EmptyResponse
                ? PriceAdjustmentFlowOutcome.EmptyResponse
                : PriceAdjustmentFlowOutcome.ResponseShrank;
            var reason = outcome == PriceAdjustmentFlowOutcome.EmptyResponse
                ? $"AdjPrice flow {flow} returned no usable rows ({records.Count} read, {malformed} malformed)."
                : $"AdjPrice flow {flow} returned {incoming.Length - plan.DuplicateRows} distinct rows against {plan.BaselineRows} stored; more than {PriceAdjustmentReconciliation.MaximumShrinkRatio:P0} fewer.";
            logger.LogError("TSETMC AdjPrice flow {Flow} refused: {Reason} Stored events unchanged.", flow, reason);
            return await FailAsync(flow, state, outcome, started, records.Count, malformed, reason, cancellationToken,
                plan.BaselineRows);
        }

        var now = timeProvider.GetUtcNow();
        var instrumentIds = await InstrumentIdsByCodeAsync(
            incoming.Select(row => row.InsCode).Concat(storedRows.Select(row => row.InsCode)).Distinct().ToArray(),
            cancellationToken);
        var storedById = storedRows.ToDictionary(row => row.Id);

        foreach (var group in plan.NewGroups)
            foreach (var planned in group.Rows)
                Add(flow, group.Revision, planned, instrumentIds, now);

        foreach (var group in plan.RevisedGroups)
        {
            foreach (var id in group.SupersededRowIds)
                storedById[id].Status = SupersededStatus;
            foreach (var planned in group.Rows)
                Add(flow, group.Revision, planned, instrumentIds, now);
        }

        foreach (var group in plan.UnchangedGroups)
        {
            foreach (var stored in group.Rows)
            {
                var row = storedById[stored.Id];
                row.LastSeenAt = now;
                if (group.ReappearedAfterMissing)
                    row.Status = new PriceAdjustmentSourceRow(
                        row.InsCode, row.SourceDate, row.AdjustedPrice, row.UnadjustedPrice).InitialStatus.ToString();
            }
        }

        foreach (var group in plan.MissingGroups)
            foreach (var stored in group.Rows)
                storedById[stored.Id].Status = MissingStatus;

        // Rows stored before their instrument reached the catalog get their link now.
        foreach (var row in storedRows.Where(row => row.TradingInstrumentId is null && row.Status != SupersededStatus))
            if (instrumentIds.TryGetValue(row.InsCode, out var instrumentId))
                row.TradingInstrumentId = instrumentId;

        var completed = timeProvider.GetUtcNow();
        state.LastRunCompletedAt = completed;
        state.Watermark = completed;
        await dbContext.SaveChangesAsync(cancellationToken);

        var unresolved = await dbContext.PriceAdjustmentEvents.CountAsync(
            row => row.Source == PriceAdjustmentEventRow.TsetmcAdjPriceSource && row.Flow == flow &&
                   row.Status != SupersededStatus && row.TradingInstrumentId == null,
            cancellationToken);

        var result = new PriceAdjustmentFlowSyncResult(
            flow, PriceAdjustmentFlowOutcome.Succeeded, records.Count, malformed, plan.DuplicateRows, plan.BaselineRows,
            plan.NewGroups.Count, plan.RevisedGroups.Count, plan.UnchangedGroups.Count, plan.MissingGroups.Count,
            plan.UnchangedGroups.Count(group => group.ReappearedAfterMissing), plan.RowsRejected, unresolved, null,
            completed - started);
        logger.LogInformation(
            "TSETMC AdjPrice flow {Flow} synced: {Read} read, {Malformed} malformed, {Duplicates} duplicate; groups {New} new, {Revised} revised, {Unchanged} unchanged, {Missing} missing, {Reappeared} reappeared; {Rejected} rows rejected, {Unresolved} unresolved in {Duration}.",
            flow, result.RowsRead, result.RowsMalformed, result.RowsDuplicate, result.GroupsNew, result.GroupsRevised,
            result.GroupsUnchanged, result.GroupsMissing, result.GroupsReappeared, result.RowsRejected,
            result.RowsUnresolved, result.Duration);
        return result;
    }

    private void Add(
        byte flow,
        int revision,
        PlannedPriceAdjustmentRow planned,
        IReadOnlyDictionary<long, Guid> instrumentIds,
        DateTimeOffset now)
    {
        var source = planned.Source;
        dbContext.PriceAdjustmentEvents.Add(new PriceAdjustmentEventRow
        {
            Id = Guid.NewGuid(),
            Source = PriceAdjustmentEventRow.TsetmcAdjPriceSource,
            Flow = flow,
            InsCode = source.InsCode,
            TradingInstrumentId = instrumentIds.TryGetValue(source.InsCode, out var id) ? id : null,
            SourceDate = source.SourceDate,
            GroupOrdinal = planned.GroupOrdinal,
            AdjustedPrice = source.AdjustedPrice,
            UnadjustedPrice = source.UnadjustedPrice,
            Factor = source.Factor,
            Status = source.InitialStatus.ToString(),
            Revision = revision,
            SupersedesId = planned.SupersedesId,
            FirstSeenAt = now,
            LastSeenAt = now
        });
    }

    private async Task<PriceAdjustmentFlowSyncResult> FailAsync(
        byte flow,
        StockMarketSyncStateRow state,
        PriceAdjustmentFlowOutcome outcome,
        DateTimeOffset started,
        int rowsRead,
        int malformed,
        string error,
        CancellationToken cancellationToken,
        int baselineRows = 0)
    {
        // Drop anything half-applied; the completion stamp without a watermark is the only write.
        dbContext.ChangeTracker.Clear();
        var fresh = await LoadStateAsync(flow, cancellationToken);
        fresh.LastRunStartedAt = state.LastRunStartedAt;
        fresh.LastRunCompletedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);

        return new PriceAdjustmentFlowSyncResult(
            flow, outcome, rowsRead, malformed, 0, baselineRows, 0, 0, 0, 0, 0, 0, 0, error,
            timeProvider.GetUtcNow() - started);
    }

    private async Task<StockMarketSyncStateRow> LoadStateAsync(byte flow, CancellationToken cancellationToken)
    {
        var key = SyncStatePrefix + flow;
        var state = await dbContext.StockMarketSyncStates.SingleOrDefaultAsync(row => row.Dataset == key, cancellationToken);
        if (state is null)
        {
            state = new StockMarketSyncStateRow { Dataset = key };
            dbContext.StockMarketSyncStates.Add(state);
        }

        state.LogicalVendor = ProviderSources.TsetmcWebService.Vendor.ToString();
        state.PhysicalSource = ProviderSources.TsetmcWebService.Source.ToString();
        state.SourceMode = ProviderSources.TsetmcWebService.DefaultMode.ToString();
        return state;
    }

    private async Task<Dictionary<long, Guid>> InstrumentIdsByCodeAsync(
        IReadOnlyCollection<long> codes,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => codes.Contains(row.InstrumentCode))
            .Select(row => new { row.InstrumentCode, row.Id, row.LastSynchronizedAt })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.LastSynchronizedAt).First().Id);
    }
}

/// <summary>Stand-in used when the TSETMC feed is disabled or has no credentials.</summary>
public sealed class NullPriceAdjustmentSyncService : IPriceAdjustmentSyncService
{
    public bool IsOperational => false;

    public IReadOnlyList<byte> ConfiguredFlows => [];

    public Task<PriceAdjustmentSyncResult> SynchronizeAsync(byte? flow, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("TsetmcWebService is not operational.");
}
