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

    public async Task<TechnicalInstrumentRef?> FindByCodeAsync(long insCode, CancellationToken cancellationToken)
    {
        var row = await dbContext.TradingInstruments.AsNoTracking()
            .Where(item => item.InstrumentCode == insCode)
            .OrderByDescending(item => item.IsActive)
            .ThenByDescending(item => item.LastSynchronizedAt)
            .Select(item => new { item.InstrumentCode, item.Symbol, item.Name, item.MarketCode, item.InstrumentIsin })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
            return null;
        var isIndex = row.MarketCode == IndexMarketCode || row.InstrumentIsin.StartsWith("IRX", StringComparison.Ordinal);
        return isIndex
            ? new TechnicalInstrumentRef(row.InstrumentCode, IndexDisplay(row.Symbol), IndexDisplay(row.Symbol), IsIndex: true)
            : new TechnicalInstrumentRef(row.InstrumentCode, PersianLetters(row.Symbol), PersianLetters(row.Name));
    }

    /// <summary>
    /// Change "index gauges". Index codes are TSETMC market "ID" (ISIN prefix IRX); their symbols carry a trailing «6»
    /// («شاخص كل6», «34-خودرو6»). A total index is taken by ISIN in the name's order, preferring a code with a current
    /// snapshot. An industry index matches its name without the leading number and the «6»: an exact name wins; otherwise
    /// every name that contains the typed words (test codes «تست…» are never offered).
    /// </summary>
    public async Task<IReadOnlyList<TechnicalInstrumentRef>> FindIndexAsync(TechnicalIndexName name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        var indices = (await dbContext.TradingInstruments.AsNoTracking()
                .Where(row => row.MarketCode == IndexMarketCode || row.InstrumentIsin.StartsWith("IRX"))
                .Select(row => new { row.InstrumentCode, row.InstrumentIsin, row.Symbol, row.IsActive, row.LastSynchronizedAt })
                .ToListAsync(cancellationToken))
            .Where(row => !IndexName(row.Symbol).Contains("تست", StringComparison.Ordinal))
            .ToList();
        if (indices.Count == 0)
            return [];

        var codes = indices.Select(row => row.InstrumentCode).Distinct().ToList();
        var withSnapshot = (await dbContext.TechnicalDailySnapshots.AsNoTracking()
                .Where(row => codes.Contains(row.InsCode) && row.SupersededAt == null && row.Timeframe == "Daily")
                .Select(row => row.InsCode)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        if (name.IndustryText is null)
        {
            var best = indices
                .Where(row => name.Isins.Contains(row.InstrumentIsin, StringComparer.Ordinal))
                .OrderByDescending(row => withSnapshot.Contains(row.InstrumentCode))
                .ThenBy(row => IndexOf(name.Isins, row.InstrumentIsin))
                .ThenByDescending(row => row.IsActive)
                .ThenByDescending(row => row.LastSynchronizedAt)
                .FirstOrDefault();
            return best is null ? [] : [new TechnicalInstrumentRef(best.InstrumentCode, name.DisplayFa, name.DisplayFa, IsIndex: true)];
        }

        var typed = Compact(name.IndustryText);
        var industries = indices
            .Where(row => !row.InstrumentIsin.StartsWith("IRX6XTPI", StringComparison.Ordinal) &&
                          !row.InstrumentIsin.StartsWith("IRXYXTPI", StringComparison.Ordinal))
            .GroupBy(row => IndexName(row.Symbol), StringComparer.Ordinal)
            .Select(group => group
                .OrderByDescending(row => withSnapshot.Contains(row.InstrumentCode))
                .ThenByDescending(row => row.IsActive)
                .ThenByDescending(row => row.LastSynchronizedAt)
                .First())
            .ToList();
        var exact = industries.Where(row => Compact(IndexName(row.Symbol)) == typed).ToList();
        var matches = exact.Count > 0
            ? exact
            : industries.Where(row => Compact(IndexName(row.Symbol)).Contains(typed, StringComparison.Ordinal)).ToList();
        return matches
            .OrderByDescending(row => withSnapshot.Contains(row.InstrumentCode))
            .ThenBy(row => IndexName(row.Symbol), StringComparer.Ordinal)
            .Take(MaxIndexCandidates)
            .Select(row => new TechnicalInstrumentRef(row.InstrumentCode, IndexDisplay(row.Symbol), IndexDisplay(row.Symbol), IsIndex: true))
            .ToList();
    }

    public const string IndexMarketCode = "ID";
    public const int MaxIndexCandidates = 6;

    /// <summary>«34-خودرو6» → «خودرو»; «شاخص كل6» → «شاخص کل».</summary>
    internal static string IndexName(string symbol)
    {
        var text = PersianLetters(symbol).Trim();
        if (text.EndsWith('6'))
            text = text[..^1].TrimEnd();
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash > 0 && text[..dash].Trim().All(char.IsAsciiDigit))
            text = text[(dash + 1)..].Trim();
        return text;
    }

    internal static string IndexDisplay(string symbol)
    {
        var name = IndexName(symbol);
        return name.StartsWith("شاخص", StringComparison.Ordinal) ? name : "شاخص " + name;
    }

    /// <summary>Letters only, so «فلزات اساسي» and «فلزات‌اساسی» compare equal.</summary>
    private static string Compact(string text) =>
        new(PersianLetters(text).Where(char.IsLetter).ToArray());

    private static int IndexOf(IReadOnlyList<string> isins, string isin)
    {
        for (var index = 0; index < isins.Count; index++)
            if (string.Equals(isins[index], isin, StringComparison.Ordinal))
                return index;
        return int.MaxValue;
    }

    internal static List<string> Spellings(string symbol) =>
        new[] { symbol, PersianLetters(symbol), ArabicLetters(symbol) }.Distinct(StringComparer.Ordinal).ToList();

    private static string PersianLetters(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک');

    private static string ArabicLetters(string text) => text.Replace('ی', 'ي').Replace('ک', 'ك');
}
