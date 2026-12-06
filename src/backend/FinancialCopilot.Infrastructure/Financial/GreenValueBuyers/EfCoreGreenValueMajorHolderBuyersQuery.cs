using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;

/// <summary>
/// Feature 184 requirement 7: the stored major-shareholder lists (Feature 181) of the all-green shares, read the way
/// Feature 182 reads one share: the instrument of the share's ISIN with the newest list stands for the share, and only
/// the newest list and the window's base are loaded. Read only, no tracking, four bounded queries whatever the number of
/// shares (instruments, snapshot days of the last <see cref="LookbackDays"/> days, the chosen snapshots with their
/// holdings, the sessions of their runs).
/// </summary>
public sealed class EfCoreGreenValueMajorHolderBuyersQuery(FinancialIngestionDbContext db, TimeProvider timeProvider)
    : IGreenValueMajorHolderBuyersQuery
{
    /// <summary>
    /// Snapshots older than this are not read: a list that has not changed for longer is compared from the oldest day
    /// read (reported as a partial window), and a share with no list in that time is not compared.
    /// </summary>
    public const int LookbackDays = 500;

    public async Task<IReadOnlyList<GreenHolderLists>> ReadAsync(
        IReadOnlyCollection<string> isins, ShareholdingWindow window, CancellationToken cancellationToken)
    {
        var wanted = isins.Select(isin => isin.Trim().ToUpperInvariant()).Where(OrdinaryShareIsin.Matches)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0) return [];

        var instruments = (await db.TradingInstruments.AsNoTracking()
                .Where(row => row.IsActive && wanted.Contains(row.InstrumentIsin.Trim().ToUpper()))
                .Select(row => new { Isin = row.InstrumentIsin.Trim().ToUpper(), row.InstrumentCode })
                .ToListAsync(cancellationToken))
            .DistinctBy(row => (row.Isin, row.InstrumentCode))
            .ToArray();
        if (instruments.Length == 0) return [];

        var codes = instruments.Select(row => row.InstrumentCode).Distinct().ToArray();
        var since = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(-LookbackDays);
        var days = (await db.MajorShareholderSnapshots.AsNoTracking()
                .Where(row => codes.Contains(row.InstrumentCode) && row.ObservedOn >= since)
                .Select(row => new { row.InstrumentCode, row.ObservedOn, row.ConfirmedThrough })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.ObservedOn).ToArray());

        // Per share: the instrument with the newest list (the lower code breaks a tie), its days and the two days wanted.
        var chosen = instruments
            .Where(row => days.ContainsKey(row.InstrumentCode))
            .GroupBy(row => row.Isin, StringComparer.Ordinal)
            .Select(group =>
            {
                var code = group.Select(row => row.InstrumentCode).Distinct()
                    .OrderByDescending(item => days[item][0].ObservedOn).ThenBy(item => item).First();
                var snapshotDays = days[code].Select(row => row.ObservedOn).ToArray();
                var needed = new HashSet<DateOnly> { snapshotDays[0] };
                if (ShareholdingWindowBases.Choose(snapshotDays, window, days[code][0].ConfirmedThrough) is { } @base) needed.Add(@base.Date);
                return (Isin: group.Key, Code: code, Days: snapshotDays, Needed: needed);
            })
            .ToArray();
        if (chosen.Length == 0) return [];

        var chosenCodes = chosen.Select(item => item.Code).ToArray();
        var neededDays = chosen.SelectMany(item => item.Needed).Distinct().ToArray();
        var rows = (await db.MajorShareholderSnapshots.AsNoTracking()
                .Include(row => row.Holdings)
                .Where(row => chosenCodes.Contains(row.InstrumentCode) && neededDays.Contains(row.ObservedOn))
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.InstrumentCode);
        var runIds = rows.SelectMany(group => group).Select(row => row.SyncRunId).Distinct().ToArray();
        var sessions = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => runIds.Contains(run.Id) && run.AfterSession != null)
            .Select(run => new { run.Id, run.AfterSession })
            .ToDictionaryAsync(run => run.Id, run => run.AfterSession, cancellationToken);

        return chosen
            .Select(item => new GreenHolderLists(
                item.Isin,
                item.Days,
                rows[item.Code]
                    .Where(row => item.Needed.Contains(row.ObservedOn))
                    .OrderByDescending(row => row.ObservedOn)
                    .Select(row => new MajorShareholdersSnapshot(
                        row.ObservedOn,
                        sessions.GetValueOrDefault(row.SyncRunId),
                        row.ProviderDate,
                        row.Holdings
                            .OrderByDescending(holding => holding.NumberOfShares)
                            .ThenBy(holding => holding.HolderNameKey, StringComparer.Ordinal)
                            .Select(holding => new MajorShareholding(
                                ShareholderName.Stored(holding.HolderName, holding.HolderNameKey), holding.NumberOfShares, holding.Percent))
                            .ToArray(),
                        row.ConfirmedThrough))
                    .ToArray()))
            .ToArray();
    }
}
