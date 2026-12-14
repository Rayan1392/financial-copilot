using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 1 D1: the catalogue code of a typed symbol. TSETMC stores Arabic «ي»/«ك», users type Persian
/// «ی»/«ک», so both spellings are tried. Several codes can share a symbol (old and new codes, odd-lot boards): the one
/// with a current snapshot wins, then the active one, then the newest synchronised.
/// </summary>
public sealed class EfCoreTechnicalInstrumentLookup(FinancialIngestionDbContext dbContext) : ITechnicalInstrumentLookup
{
    public async Task<TechnicalInstrumentRef?> FindAsync(string symbol, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            return null;
        var spellings = Spellings(symbol.Trim());
        var candidates = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => spellings.Contains(row.Symbol))
            .Select(row => new { row.InstrumentCode, row.Symbol, row.Name, row.IsActive, row.LastSynchronizedAt })
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0)
            return null;

        var codes = candidates.Select(row => row.InstrumentCode).Distinct().ToList();
        var withSnapshot = (await dbContext.TechnicalDailySnapshots.AsNoTracking()
                .Where(row => codes.Contains(row.InsCode) && row.SupersededAt == null && row.Timeframe == "Daily")
                .Select(row => new { row.InsCode, row.TradingDate })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InsCode)
            .ToDictionary(group => group.Key, group => group.Max(row => row.TradingDate));

        var best = candidates
            .OrderByDescending(row => withSnapshot.TryGetValue(row.InstrumentCode, out var date) ? date.DayNumber : -1)
            .ThenByDescending(row => row.IsActive)
            .ThenByDescending(row => row.LastSynchronizedAt)
            .First();
        return new TechnicalInstrumentRef(best.InstrumentCode, PersianLetters(best.Symbol), PersianLetters(best.Name));
    }

    internal static List<string> Spellings(string symbol) =>
        new[] { symbol, PersianLetters(symbol), ArabicLetters(symbol) }.Distinct(StringComparer.Ordinal).ToList();

    private static string PersianLetters(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک');

    private static string ArabicLetters(string text) => text.Replace('ی', 'ي').Replace('ک', 'ك');
}
