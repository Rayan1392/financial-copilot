using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;

/// <summary>
/// Change 182 «holder-holdings» requirements 8 and 10: the newest major-shareholder list of every active ordinary share
/// and the newest closing prices. Read only, no tracking; three bounded queries (instruments, company names, the holdings
/// of the newest lists — about one row per holding of ~700 shares).
/// </summary>
public sealed class EfCoreShareholderHoldingsReader(FinancialIngestionDbContext db) : IShareholderHoldingsReader
{
    public async Task<IReadOnlyList<CurrentHolding>> LoadCurrentAsync(CancellationToken cancellationToken)
    {
        var active = (await db.TradingInstruments.AsNoTracking()
                .Where(row => row.IsActive &&
                    (row.InstrumentIsin.StartsWith("IRO1") || row.InstrumentIsin.StartsWith("IRO3") ||
                     row.InstrumentIsin.StartsWith("IRO5") || row.InstrumentIsin.StartsWith("IRO7")))
                .Select(row => new { row.InstrumentCode, row.InstrumentIsin, row.Symbol, row.Name, row.NormalizedCompanyId })
                .ToListAsync(cancellationToken))
            .Where(row => OrdinaryShareIsin.Matches(row.InstrumentIsin))
            .GroupBy(row => row.InstrumentCode)
            .Select(group => group.OrderBy(row => row.Symbol, StringComparer.Ordinal).First())
            .ToArray();
        // BUG-106: one row per company share; drop the other trading boards' instruments (شستا۲, ذوب۴).
        var instruments = TradingBoardVariant
            .MainBoardOnly(active, row => new TradingBoardIdentity(row.Symbol, row.InstrumentIsin, row.NormalizedCompanyId))
            .ToDictionary(row => row.InstrumentCode);
        if (instruments.Count == 0) return [];

        var companyIds = instruments.Values.Select(row => row.NormalizedCompanyId).OfType<Guid>().Distinct().ToArray();
        var companies = await db.Companies.AsNoTracking()
            .Where(row => companyIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Name })
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);

        var newest = db.MajorShareholderSnapshots
            .GroupBy(row => row.InstrumentCode)
            .Select(group => new { InstrumentCode = group.Key, ObservedOn = group.Max(row => row.ObservedOn) });
        var rows = await (
                from snapshot in db.MajorShareholderSnapshots.AsNoTracking()
                join latest in newest on new { snapshot.InstrumentCode, snapshot.ObservedOn } equals new { latest.InstrumentCode, latest.ObservedOn }
                join holding in db.MajorShareholderHoldings.AsNoTracking() on snapshot.Id equals holding.SnapshotId
                select new
                {
                    snapshot.InstrumentCode,
                    snapshot.ObservedOn,
                    snapshot.ConfirmedThrough,
                    holding.HolderName,
                    holding.HolderNameKey,
                    holding.NumberOfShares,
                    holding.Percent
                })
            .ToListAsync(cancellationToken);

        return rows
            .Where(row => instruments.ContainsKey(row.InstrumentCode))
            .Select(row =>
            {
                var instrument = instruments[row.InstrumentCode];
                var company = instrument.NormalizedCompanyId is { } id && companies.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name)
                    ? name
                    : instrument.Name;
                return new CurrentHolding(
                    row.HolderNameKey,
                    row.HolderName,
                    row.InstrumentCode,
                    Persian(instrument.Symbol.Trim()),
                    Persian(company.Trim()),
                    row.NumberOfShares,
                    row.Percent,
                    row.ConfirmedThrough is { } confirmed && confirmed > row.ObservedOn ? confirmed : row.ObservedOn);
            })
            .ToArray();
    }

    public async Task<IReadOnlyList<InstrumentClosingPrice>> LoadClosingPricesAsync(
        IReadOnlyCollection<long> instrumentCodes, DateOnly since, CancellationToken cancellationToken)
    {
        if (instrumentCodes.Count == 0) return [];
        var codes = instrumentCodes.Distinct().ToArray();
        var rows = await (
                from trade in db.DailyInstrumentTrades.AsNoTracking()
                join instrument in db.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                where codes.Contains(instrument.InstrumentCode) && trade.ClosingPrice > 0 && trade.TradingDate >= since
                select new { instrument.InstrumentCode, trade.TradingDate, trade.ClosingPrice })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.InstrumentCode)
            .Select(group => group.OrderByDescending(row => row.TradingDate).First())
            .Select(row => new InstrumentClosingPrice(row.InstrumentCode, row.TradingDate, row.ClosingPrice))
            .ToArray();
    }

    private static string Persian(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک');
}

/// <summary>
/// Change 182 «holder-holdings» requirement 9: one shared copy of the newest lists for <see cref="Lifetime"/>. The lists
/// change once a day, so a ten-minute copy is fresh enough; one load at a time (callers that miss together wait for it).
/// A failed load is not cached.
/// </summary>
public sealed class ShareholderHoldingsCache(TimeProvider timeProvider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset LoadedAt, IReadOnlyList<CurrentHolding> Holdings)? _entry;

    public async Task<IReadOnlyList<CurrentHolding>> GetAsync(
        Func<CancellationToken, Task<IReadOnlyList<CurrentHolding>>> load, CancellationToken cancellationToken)
    {
        if (Fresh() is { } cached) return cached;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (Fresh() is { } loaded) return loaded;
            var holdings = await load(cancellationToken);
            _entry = (timeProvider.GetUtcNow(), holdings);
            return holdings;
        }
        finally
        {
            _gate.Release();
        }
    }

    private IReadOnlyList<CurrentHolding>? Fresh() =>
        _entry is { } entry && timeProvider.GetUtcNow() - entry.LoadedAt < Lifetime ? entry.Holdings : null;
}

/// <summary>The reader the answer uses: the lists through the shared cache, the prices straight from the database.</summary>
public sealed class CachedShareholderHoldingsReader(EfCoreShareholderHoldingsReader inner, ShareholderHoldingsCache cache)
    : IShareholderHoldingsReader
{
    public Task<IReadOnlyList<CurrentHolding>> LoadCurrentAsync(CancellationToken cancellationToken) =>
        cache.GetAsync(inner.LoadCurrentAsync, cancellationToken);

    public Task<IReadOnlyList<InstrumentClosingPrice>> LoadClosingPricesAsync(
        IReadOnlyCollection<long> instrumentCodes, DateOnly since, CancellationToken cancellationToken) =>
        inner.LoadClosingPricesAsync(instrumentCodes, since, cancellationToken);
}

/// <summary>Change 182 «holder-holdings» requirement 25: one structured log line per answer; no user text.</summary>
internal sealed class ShareholderHoldingsTelemetry(ILogger<ShareholderHoldingsTelemetry> logger) : IShareholderHoldingsObserver
{
    public void Answered(ShareholderHoldingsAnswerLog answer) =>
        logger.LogInformation(
            "Shareholder holdings answer. Capability={Capability} QueryLength={QueryLength} MatchedHolders={MatchedHolders} Rows={Rows} Outcome={Outcome} DurationMs={DurationMs} CorrelationId={CorrelationId}",
            ShareholderHoldingsCapability.Code,
            answer.QueryLength,
            answer.MatchedHolders,
            answer.Rows,
            answer.Outcome,
            Math.Round(answer.DurationMs, 1),
            answer.CorrelationId);
}
