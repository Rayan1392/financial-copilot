using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>
/// Feature 182 requirements 8, 10, 14 (with the confirmed session of change 181 «latest-session-date»): the stored major-shareholder lists of one share for the chat answer. Read only,
/// no tracking, bounded: the company's active ordinary-share instruments, the days of their snapshots (at most
/// <see cref="MaximumSnapshotDays"/> an instrument), and the few snapshots the answer asks for.
/// </summary>
public sealed class EfCoreMajorShareholdersReader(FinancialIngestionDbContext db) : IMajorShareholdersReader
{
    /// <summary>More than a year of daily changes; older days do not matter to the longest window (90 days).</summary>
    public const int MaximumSnapshotDays = 400;

    public async Task<MajorShareholdersLookup> FindInstrumentAsync(Guid? companyId, string symbol, CancellationToken cancellationToken)
    {
        var rows = companyId is { } id
            ? await OrdinaryShares().Where(row => row.NormalizedCompanyId == id).ToListAsync(cancellationToken)
            : [];
        if (rows.Count == 0)
        {
            // The resolver gave only a symbol, or the company's catalog rows are not linked to it.
            var spellings = Spellings(symbol);
            rows = await OrdinaryShares().Where(row => spellings.Contains(row.Symbol)).ToListAsync(cancellationToken);
        }

        var shares = rows.Where(row => OrdinaryShareIsin.Matches(row.InstrumentIsin)).ToArray();
        if (shares.Length == 0) return new MajorShareholdersLookup(false, null);

        var codes = shares.Select(row => row.InstrumentCode).Distinct().ToArray();
        var days = new Dictionary<long, IReadOnlyList<DateOnly>>();
        var confirmed = new Dictionary<long, DateOnly?>();
        foreach (var code in codes)
        {
            var found = await db.MajorShareholderSnapshots.AsNoTracking()
                .Where(row => row.InstrumentCode == code)
                .OrderByDescending(row => row.ObservedOn)
                .Select(row => new { row.ObservedOn, row.ConfirmedThrough })
                .Take(MaximumSnapshotDays)
                .ToListAsync(cancellationToken);
            if (found.Count == 0) continue;
            days[code] = found.Select(row => row.ObservedOn).ToArray();
            confirmed[code] = found[0].ConfirmedThrough;
        }

        if (days.Count == 0) return new MajorShareholdersLookup(true, null);

        // The instrument with the newest list stands for the share; the lower code breaks a tie.
        var chosen = days.OrderByDescending(pair => pair.Value[0]).ThenBy(pair => pair.Key).First();
        var company = companyId ?? shares.Select(row => row.NormalizedCompanyId).FirstOrDefault(value => value is not null);
        var companyName = company is { } companyKey
            ? await db.Companies.AsNoTracking().Where(row => row.Id == companyKey).Select(row => row.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        if (string.IsNullOrWhiteSpace(companyName))
            companyName = shares.Where(row => row.InstrumentCode == chosen.Key).Select(row => row.Name).FirstOrDefault(name => name.Length > 0);

        return new MajorShareholdersLookup(true, new MajorShareholdersInstrument(
            chosen.Key, string.IsNullOrWhiteSpace(companyName) ? symbol : Persian(companyName), chosen.Value, confirmed[chosen.Key]));
    }

    public async Task<IReadOnlyList<MajorShareholdersSnapshot>> LoadAsync(
        long instrumentCode, IReadOnlyCollection<DateOnly> days, CancellationToken cancellationToken)
    {
        if (days.Count == 0) return [];
        var wanted = days.Distinct().ToArray();
        var rows = await db.MajorShareholderSnapshots.AsNoTracking()
            .Include(row => row.Holdings)
            .Where(row => row.InstrumentCode == instrumentCode && wanted.Contains(row.ObservedOn))
            .ToListAsync(cancellationToken);
        var runIds = rows.Select(row => row.SyncRunId).Distinct().ToArray();
        var sessions = await db.MajorShareholderSyncRuns.AsNoTracking()
            .Where(run => runIds.Contains(run.Id) && run.AfterSession != null)
            .Select(run => new { run.Id, run.AfterSession })
            .ToDictionaryAsync(run => run.Id, run => run.AfterSession, cancellationToken);

        return rows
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
            .ToArray();
    }

    // The prefixes of OrdinaryShareIsin, written out so the query is a plain index-friendly LIKE (as in the catalog of Feature 181).
    private IQueryable<TradingInstrumentRow> OrdinaryShares() =>
        db.TradingInstruments.AsNoTracking().Where(row => row.IsActive &&
            (row.InstrumentIsin.StartsWith("IRO1") || row.InstrumentIsin.StartsWith("IRO3") ||
             row.InstrumentIsin.StartsWith("IRO5") || row.InstrumentIsin.StartsWith("IRO7")));

    /// <summary>The catalog writes symbols with Arabic «ي» and «ك»; the resolver gives Persian letters.</summary>
    private static string[] Spellings(string symbol)
    {
        var persian = Persian(symbol.Trim());
        return new[] { symbol.Trim(), persian, persian.Replace('ی', 'ي').Replace('ک', 'ك') }.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string Persian(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک');
}
