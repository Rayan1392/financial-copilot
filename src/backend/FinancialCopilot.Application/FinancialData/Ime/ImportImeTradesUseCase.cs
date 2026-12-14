using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>
/// The one IME importer (Feature 140 AC-01, Feature 205 Slice A): the afternoon and morning schedule, an
/// administrator's import and the monthly backfill all call it. It records the request, reads IME once, keeps the raw
/// body, validates rows, discovers producers, links trades only through an active manual mapping, and stores new rows
/// by fingerprint. Unmapped or conflicting producers never block storing a valid trade.
/// </summary>
public sealed class ImportImeTradesUseCase(
    IImeTradeSource source,
    IImeTradeStore store,
    IImeProducerRepository producers,
    IImeMonthlySalesProjector monthlySales,
    TimeProvider timeProvider)
{
    /// <summary>The longest range one call may ask for (a Shamsi month is at most 31 days).</summary>
    public const int MaxRangeDays = 31;

    private static readonly SemaphoreSlim OneImportAtATime = new(1, 1);

    public Task<ImeImportResult> ExecuteAsync(
        ImeDateRange range, ImeImportKind kind, string requestedBy, CancellationToken cancellationToken) =>
        ExecuteAsync(ImeMarket.Physical, range, kind, requestedBy, cancellationToken);

    public async Task<ImeImportResult> ExecuteAsync(
        ImeMarket market, ImeDateRange range, ImeImportKind kind, string requestedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(range);
        if (range.Days > MaxRangeDays)
            throw new ArgumentException($"An IME import covers at most {MaxRangeDays} days.", nameof(range));

        await OneImportAtATime.WaitAsync(cancellationToken);
        try
        {
            return await RunAsync(market, range, kind, requestedBy, cancellationToken);
        }
        finally
        {
            OneImportAtATime.Release();
        }
    }

    private async Task<ImeImportResult> RunAsync(
        ImeMarket market, ImeDateRange range, ImeImportKind kind, string requestedBy, CancellationToken cancellationToken)
    {
        var startedAt = timeProvider.GetUtcNow();
        var requestId = await store.BeginRequestAsync(market, kind, range, requestedBy, startedAt, cancellationToken);
        var fetch = await source.FetchAsync(market, range, cancellationToken);
        var empty = new ImeImportCounts(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        if (!fetch.Succeeded || fetch.Rows is null)
        {
            var error = fetch.Error ?? "IME returned no readable rows.";
            await store.CompleteRequestAsync(requestId, fetch, ImeImportStatus.Failed, empty, error, timeProvider.GetUtcNow(), CancellationToken.None);
            return new ImeImportResult(requestId, market, kind, range, ImeImportStatus.Failed, empty, error);
        }

        try
        {
            var counts = await StoreRowsAsync(market, requestId, range, fetch.Rows, cancellationToken);
            await store.CompleteRequestAsync(requestId, fetch, ImeImportStatus.Succeeded, counts, null, timeProvider.GetUtcNow(), CancellationToken.None);
            return new ImeImportResult(requestId, market, kind, range, ImeImportStatus.Succeeded, counts, null)
            {
                ProjectionError = counts.RowsInserted > 0 ? await ProjectAsync(range, cancellationToken) : null
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await store.CompleteRequestAsync(requestId, fetch, ImeImportStatus.Failed, empty, exception.Message, timeProvider.GetUtcNow(), CancellationToken.None);
            return new ImeImportResult(requestId, market, kind, range, ImeImportStatus.Failed, empty, exception.Message);
        }
    }

    /// <summary>
    /// Refreshes the monthly aggregate of the months the import touched. The trades are already stored, so a failure
    /// here is reported on the result (the next import or an admin rebuild repairs it), never turned into a failed import.
    /// </summary>
    private async Task<string?> ProjectAsync(ImeDateRange range, CancellationToken cancellationToken)
    {
        try
        {
            await monthlySales.RecomputeMonthsAsync(range, cancellationToken);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return exception.Message;
        }
    }

    private async Task<ImeImportCounts> StoreRowsAsync(
        ImeMarket market, Guid requestId, ImeDateRange range, IReadOnlyList<ImeTradeObservation> rows, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var fingerprints = ImeTradeRules.Fingerprints(rows, market);
        var existing = await store.ExistingFingerprintsAsync(range, cancellationToken);

        var valid = new List<(ImeTradeObservation Row, DateOnly Date, string Fingerprint, ImeProducerCode? Code)>(rows.Count);
        var rejected = 0;
        for (var index = 0; index < rows.Count; index++)
        {
            var rejection = ImeTradeRules.Validate(rows[index], range, out var date);
            if (rejection != ImeRowRejection.None)
            {
                rejected++;
                continue;
            }

            valid.Add((rows[index], date, fingerprints[index], ImeProducerCode.FromSymbol(rows[index].Symbol)));
        }


        var codes = valid.Where(item => item.Code is not null).Select(item => item.Code!.Value).Distinct(StringComparer.Ordinal).ToList();
        var registry = new Dictionary<string, ImeProducer>(await producers.GetByCodesAsync(codes, cancellationToken), StringComparer.Ordinal);
        var touched = new Dictionary<string, ImeProducer>(StringComparer.Ordinal);
        var newProducers = 0;
        var newConflicts = 0;
        var conflictCodes = new List<string>();

        // Observe in trade-date order so "latest name" follows the market calendar, not the response order.
        foreach (var item in valid.Where(item => item.Code is not null).OrderBy(item => item.Date))
        {
            var seenAt = new DateTimeOffset(item.Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var name = item.Row.ProducerName ?? string.Empty;
            if (!registry.TryGetValue(item.Code!.Value, out var producer))
            {
                producer = ImeProducer.Discover(Guid.NewGuid(), item.Code, name, item.Row.Symbol, seenAt);
                registry[item.Code.Value] = producer;
                newProducers++;
            }
            else if (producer.Observe(name, item.Row.Symbol, seenAt))
            {
                newConflicts++;
                conflictCodes.Add(item.Code.Value);
            }

            touched[item.Code.Value] = producer;
        }

        var toStore = new List<ImeTradeToStore>(valid.Count);
        int mapped = 0, unmapped = 0, conflict = 0, mismatch = 0, alreadyStored = 0;
        foreach (var item in valid)
        {
            if (existing.Contains(item.Fingerprint))
            {
                alreadyStored++;
                continue;
            }

            ImeProducer? producer = null;
            if (item.Code is not null) registry.TryGetValue(item.Code.Value, out producer);
            var companyId = producer?.ResolvedCompanyId;
            if (companyId is not null) mapped++;
            else if (producer?.Status == ImeProducerStatus.Conflict) conflict++;
            else unmapped++;

            var flag = ImeTradeRules.HasPriceTotalMismatch(item.Row, market);
            if (flag) mismatch++;
            var value = ImeTradeValue.ThousandRial(market, item.Row.Currency, item.Row.TotalPrice, item.Row.ExchangeRate);
            toStore.Add(new ImeTradeToStore(market, item.Row, item.Date, item.Fingerprint, item.Code, producer?.Id, companyId, flag, value));
        }

        var inserted = await store.SaveAsync(requestId, toStore, touched.Values.ToList(), now, cancellationToken);
        return new ImeImportCounts(
            rows.Count, rejected, inserted, alreadyStored + (toStore.Count - inserted), mapped, unmapped, conflict, mismatch,
            newProducers, newConflicts, conflictCodes);
    }
}
