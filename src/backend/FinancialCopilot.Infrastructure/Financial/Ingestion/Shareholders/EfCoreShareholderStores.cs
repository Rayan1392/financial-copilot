using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>Feature 181: active ordinary shares of the market catalog (<see cref="OrdinaryShareIsin"/>).</summary>
public sealed class EfCoreShareholderInstrumentCatalog(FinancialIngestionDbContext db) : IShareholderInstrumentCatalog
{
    public async Task<IReadOnlyList<ShareholderInstrument>> ListOrdinarySharesAsync(CancellationToken cancellationToken)
    {
        var rows = await OrdinaryShares().ToListAsync(cancellationToken);
        return rows
            .Where(row => OrdinaryShareIsin.Matches(row.InstrumentIsin))
            .GroupBy(row => row.InstrumentCode)
            .Select(group => group.OrderByDescending(row => row.LastSynchronizedAt).First())
            .OrderBy(row => row.Symbol, StringComparer.Ordinal)
            .ThenBy(row => row.InstrumentCode)
            .Select(ToInstrument)
            .ToArray();
    }

    public async Task<ShareholderInstrument?> FindOrdinaryShareAsync(long instrumentCode, CancellationToken cancellationToken)
    {
        var rows = await OrdinaryShares().Where(row => row.InstrumentCode == instrumentCode).ToListAsync(cancellationToken);
        var row = rows.Where(item => OrdinaryShareIsin.Matches(item.InstrumentIsin))
            .OrderByDescending(item => item.LastSynchronizedAt)
            .FirstOrDefault();
        return row is null ? null : ToInstrument(row);
    }

    public async Task<IReadOnlyList<ShareholderInstrument>> SearchOrdinarySharesAsync(
        string query, int limit, CancellationToken cancellationToken)
    {
        // The catalog may spell names with Arabic «ي»/«ك»; search both spellings.
        var persian = query.Replace('ي', 'ی').Replace('ك', 'ک');
        var arabic = persian.Replace('ی', 'ي').Replace('ک', 'ك');
        var rows = await OrdinaryShares()
            .Where(row => row.Symbol.Contains(persian) || row.Name.Contains(persian) ||
                          row.Symbol.Contains(arabic) || row.Name.Contains(arabic))
            .OrderBy(row => row.Symbol)
            .Take(limit * 4)
            .ToListAsync(cancellationToken);
        return rows
            .Where(row => OrdinaryShareIsin.Matches(row.InstrumentIsin))
            .DistinctBy(row => row.InstrumentCode)
            .OrderBy(row => row.Symbol.StartsWith(persian, StringComparison.Ordinal) || row.Symbol.StartsWith(arabic, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(row => row.Symbol.Length)
            .ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .Take(limit)
            .Select(ToInstrument)
            .ToArray();
    }

    // The prefixes of OrdinaryShareIsin, written out so the query is a plain index-friendly LIKE.
    private IQueryable<TradingInstrumentRow> OrdinaryShares() =>
        db.TradingInstruments.AsNoTracking().Where(row => row.IsActive &&
            (row.InstrumentIsin.StartsWith("IRO1") || row.InstrumentIsin.StartsWith("IRO3") ||
             row.InstrumentIsin.StartsWith("IRO5") || row.InstrumentIsin.StartsWith("IRO7")));

    private static ShareholderInstrument ToInstrument(TradingInstrumentRow row) =>
        new(row.Id, row.InstrumentCode, row.Symbol, row.Name, row.InstrumentIsin);
}

/// <summary>Feature 181: change-only snapshots, one per instrument and Tehran day.</summary>
public sealed class EfCoreShareholdingSnapshotStore(
    FinancialIngestionDbContext db,
    ILogger<EfCoreShareholdingSnapshotStore>? logger = null) : IShareholdingSnapshotStore, IShareholdingHistoryStore
{
    public async Task<ShareholdingBaseline> GetBaselineAsync(long instrumentCode, DateOnly day, CancellationToken cancellationToken)
    {
        var rows = await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.InstrumentCode == instrumentCode && row.ObservedOn <= day)
            .OrderByDescending(row => row.ObservedOn)
            .Take(2)
            .Select(row => new StoredShareholdingSnapshot(row.ObservedOn, row.Fingerprint, row.HolderCount))
            .ToListAsync(cancellationToken);
        var sameDay = rows.FirstOrDefault(row => row.ObservedOn == day);
        var earlier = rows.FirstOrDefault(row => row.ObservedOn < day);
        return new ShareholdingBaseline(earlier, sameDay);
    }

    public async Task<IReadOnlyList<StoredIndividualSnapshot>> ListIndividualSnapshotsAsync(CancellationToken cancellationToken)
    {
        var key = PersianSymbolNormalizer.Normalize("شخص حقیقی");
        return await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.Holdings.Any(holding => holding.HolderNameKey == key))
            .OrderBy(row => row.InstrumentCode).ThenBy(row => row.ObservedOn)
            .Select(row => new StoredIndividualSnapshot(row.InstrumentCode, row.ObservedOn, row.ProviderDate, row.Fingerprint))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> RewriteIndividualsAsync(
        long instrumentCode, DateOnly observedOn, ShareholderList list, CancellationToken cancellationToken)
    {
        if (!list.HasSeveralIndividuals) return false;
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                var snapshot = await db.MajorShareholderSnapshots
                    .Include(row => row.Holdings)
                    .SingleOrDefaultAsync(row => row.InstrumentCode == instrumentCode && row.ObservedOn == observedOn &&
                                                 row.Fingerprint == list.LegacyFingerprint, cancellationToken);
                if (snapshot is null) return false;

                db.MajorShareholderHoldings.RemoveRange(snapshot.Holdings);
                snapshot.Fingerprint = list.Fingerprint;
                snapshot.HolderCount = list.Holdings.Count;
                snapshot.TotalPercent = list.TotalPercent;
                db.MajorShareholderHoldings.AddRange(Holdings(snapshot.Id, list));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            });
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task ApplyAsync(ShareholdingWrite write, CancellationToken cancellationToken)
    {
        if (write.Action == ShareholdingSnapshotAction.None) return;
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                if (write.Action is ShareholdingSnapshotAction.ReplaceDay or ShareholdingSnapshotAction.RemoveDay)
                {
                    var existing = await db.MajorShareholderSnapshots
                        .Include(row => row.Holdings)
                        .Where(row => row.InstrumentCode == write.Instrument.InstrumentCode && row.ObservedOn == write.ObservedOn)
                        .ToListAsync(cancellationToken);
                    db.MajorShareholderSnapshots.RemoveRange(existing);
                    await db.SaveChangesAsync(cancellationToken);
                }

                if (write.Action is ShareholdingSnapshotAction.Insert or ShareholdingSnapshotAction.ReplaceDay)
                {
                    var row = NewRow(write.Instrument, write.ObservedOn, null, write.List, write.FetchedAt, write.SyncRunId);
                    row.ConfirmedThrough = write.Session;
                    db.MajorShareholderSnapshots.Add(row);
                    await db.SaveChangesAsync(cancellationToken);
                }
                else if (write.Action == ShareholdingSnapshotAction.RemoveDay && write.Session is { } session)
                {
                    // The earlier snapshot is the newest again, and its list held through this session.
                    await ConfirmLatestBeforeAsync(write.Instrument.InstrumentCode, write.ObservedOn, session, cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
                                                  })
        {
            throw new ShareholdingWriteConflictException(
                $"Another read stored the list of {write.Instrument.Symbol} for {write.ObservedOn:yyyy-MM-dd} at the same time.", exception);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task ConfirmAsync(long instrumentCode, DateOnly observedOn, DateOnly session, CancellationToken cancellationToken)
    {
        try
        {
            await db.MajorShareholderSnapshots
                .Where(row => row.InstrumentCode == instrumentCode && row.ObservedOn == observedOn &&
                              (row.ConfirmedThrough == null || row.ConfirmedThrough < session))
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ConfirmedThrough, session), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception,
                "Major shareholders: the confirmed session could not be stored. InstrumentCode={InstrumentCode} ObservedOn={ObservedOn} Session={Session}",
                instrumentCode, observedOn, session);
        }
    }

    public async Task<IReadOnlySet<long>> ListHeldThroughAsync(DateOnly session, CancellationToken cancellationToken)
    {
        var codes = await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.ConfirmedThrough != null && row.ConfirmedThrough >= session)
            .Select(row => row.InstrumentCode)
            .Distinct()
            .ToListAsync(cancellationToken);
        return codes.ToHashSet();
    }

    public async Task<IReadOnlySet<long>> ListListedAsync(CancellationToken cancellationToken)
    {
        var codes = await db.MajorShareholderSnapshots.AsNoTracking()
            .Select(row => row.InstrumentCode)
            .Distinct()
            .ToListAsync(cancellationToken);
        return codes.ToHashSet();
    }

    /// <summary>One statement that only moves forward the confirmed session of the newest snapshot before <paramref name="day"/>.</summary>
    private Task<int> ConfirmLatestBeforeAsync(long instrumentCode, DateOnly day, DateOnly session, CancellationToken cancellationToken)
    {
        var latestBefore = db.MajorShareholderSnapshots
            .Where(row => row.InstrumentCode == instrumentCode && row.ObservedOn < day)
            .OrderByDescending(row => row.ObservedOn)
            .Select(row => row.Id)
            .Take(1);
        return db.MajorShareholderSnapshots
            .Where(row => latestBefore.Contains(row.Id) && (row.ConfirmedThrough == null || row.ConfirmedThrough < session))
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ConfirmedThrough, session), cancellationToken);
    }

    public async Task<(IReadOnlyList<StoredShareholdingList> Latest, IReadOnlyList<DateOnly> Dates)> GetHistoryAsync(
        long instrumentCode, int maximumDates, CancellationToken cancellationToken)
    {
        var dates = await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.InstrumentCode == instrumentCode)
            .OrderByDescending(row => row.ObservedOn)
            .Select(row => row.ObservedOn)
            .Take(maximumDates)
            .ToListAsync(cancellationToken);
        if (dates.Count == 0) return ([], dates);

        var newest = dates.Take(2).ToArray();
        var rows = await db.MajorShareholderSnapshots.AsNoTracking()
            .Include(row => row.Holdings)
            .Where(row => row.InstrumentCode == instrumentCode && newest.Contains(row.ObservedOn))
            .ToListAsync(cancellationToken);
        var sessions = await RunSessionsAsync(rows.Select(row => row.SyncRunId), cancellationToken);
        var lists = rows
            .OrderByDescending(row => row.ObservedOn)
            .Select(row => new StoredShareholdingList(
                row.ObservedOn,
                row.FetchedAt,
                row.Holdings
                    .OrderByDescending(holding => holding.NumberOfShares)
                    .ThenBy(holding => holding.HolderNameKey, StringComparer.Ordinal)
                    .Select(ToHolding)
                    .ToArray(),
                row.ProviderDate,
                sessions.GetValueOrDefault(row.SyncRunId),
                row.ConfirmedThrough))
            .ToArray();
        return (lists, dates);
    }

    public async Task<StoredShareholdingSnapshot?> GetOldestAsync(long instrumentCode, CancellationToken cancellationToken) =>
        await db.MajorShareholderSnapshots.AsNoTracking()
            .Where(row => row.InstrumentCode == instrumentCode)
            .OrderBy(row => row.ObservedOn)
            .Select(row => new StoredShareholdingSnapshot(row.ObservedOn, row.Fingerprint, row.HolderCount))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Change «history-backfill»: the snapshots of earlier days and the removal of the redundant stored one, together.</summary>
    public async Task ApplyHistoryAsync(ShareholdingHistoryWrite write, CancellationToken cancellationToken)
    {
        if (write.Snapshots.Count == 0) return;
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                DateOnly? carried = null;
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                if (write.RemoveStoredDay is { } day && write.Snapshots.Count > 0)
                {
                    // Only the list the newest of these snapshots repeats: a read that replaced that day's snapshot
                    // in the meantime (a same-day manual read) keeps its list.
                    var repeated = write.Snapshots[^1].List.Fingerprint;
                    var redundant = await db.MajorShareholderSnapshots
                        .Include(row => row.Holdings)
                        .Where(row => row.InstrumentCode == write.Instrument.InstrumentCode && row.ObservedOn == day &&
                                      row.Fingerprint == repeated)
                        .ToListAsync(cancellationToken);
                    // Change 181 «latest-session-date»: the newest backfilled snapshot now holds the removed one's list,
                    // so it takes over the session that list was confirmed through (else the session of its run).
                    var sessions = await RunSessionsAsync(redundant.Select(row => row.SyncRunId), cancellationToken);
                    foreach (var row in redundant)
                        carried = ShareholdingConfirmation.Next(carried, row.ConfirmedThrough ?? sessions.GetValueOrDefault(row.SyncRunId));
                    db.MajorShareholderSnapshots.RemoveRange(redundant);
                    await db.SaveChangesAsync(cancellationToken);
                }

                var rows = write.Snapshots.Select(snapshot =>
                    NewRow(write.Instrument, snapshot.ObservedOn, snapshot.ProviderDate, snapshot.List, write.FetchedAt, write.SyncRunId)).ToArray();
                rows[^1].ConfirmedThrough = carried;
                db.MajorShareholderSnapshots.AddRange(rows);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
                                                  })
        {
            throw new ShareholdingWriteConflictException(
                $"Another write stored a list of {write.Instrument.Symbol} for one of the same days at the same time.", exception);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>The session each run recorded; runs without one are left out.</summary>
    private async Task<Dictionary<Guid, DateOnly?>> RunSessionsAsync(IEnumerable<Guid> runIds, CancellationToken cancellationToken)
    {
        var ids = runIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        return await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => ids.Contains(run.Id) && run.AfterSession != null)
            .Select(run => new { run.Id, run.AfterSession })
            .ToDictionaryAsync(run => run.Id, run => run.AfterSession, cancellationToken);
    }

    private static MajorShareholderSnapshotRow NewRow(
        ShareholderInstrument instrument, DateOnly observedOn, DateOnly? providerDate, ShareholderList list,
        DateTimeOffset fetchedAt, Guid syncRunId)
    {
        var snapshotId = Guid.NewGuid();
        return new MajorShareholderSnapshotRow
        {
            Id = snapshotId,
            TradingInstrumentId = instrument.TradingInstrumentId,
            InstrumentCode = instrument.InstrumentCode,
            ObservedOn = observedOn,
            ProviderDate = providerDate,
            FetchedAt = fetchedAt,
            Fingerprint = list.Fingerprint,
            HolderCount = list.Holdings.Count,
            TotalPercent = list.TotalPercent,
            SyncRunId = syncRunId,
            Holdings = Holdings(snapshotId, list)
        };
    }

    private static List<MajorShareholderHoldingRow> Holdings(Guid snapshotId, ShareholderList list) =>
        list.Holdings.Select(holding => new MajorShareholderHoldingRow
        {
            Id = Guid.NewGuid(),
            SnapshotId = snapshotId,
            HolderName = Truncate(holding.Name.Display, 300),
            HolderNameKey = Truncate(holding.Name.Key, 300),
            NumberOfShares = decimal.Round(holding.Shares),
            Percent = decimal.Round(holding.Percent, 3)
        }).ToList();

    /// <summary>A stored holder; the key is the stored one, so a later change of folding cannot split a holder in two.</summary>
    private static MajorShareholding ToHolding(MajorShareholderHoldingRow row) =>
        new(ShareholderName.Stored(row.HolderName, row.HolderNameKey), row.NumberOfShares, row.Percent);

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
