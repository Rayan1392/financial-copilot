using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>One row of the market catalog as the fund import sees it.</summary>
public sealed record FundCatalogEntry(FundInstrumentRef Instrument, string? CompanyName, string? MarketCode, bool IsActive);

/// <summary>
/// Feature 179 requirement 10, as changed by BUG-092: matches the names of a monthly disclosure to market instruments.
/// A name is matched only when exactly one security fits. The steps run in order and the first step with any candidate
/// decides, so a name that is ambiguous in one step is left to the admin instead of being matched by a looser step:
/// <list type="number">
/// <item>active rows with the same normalized name (instrument name, or company name for an ordinary share);</item>
/// <item>active rows with the same <see cref="FundSecurityName.CompactKey"/>;</item>
/// <item>inactive ordinary-share rows (ISIN «IRO…»), by normalized name, then by compact key.</item>
/// </list>
/// Rows of one security count as one candidate: ordinary shares with the same issuer code (ISIN characters 5–8, the
/// same for the IRO1 and IRO3 lines and for the other market boards), anything else with the same symbol. The row used
/// is the active one on the normal board («NO»), then the one whose ISIN ends in «0001».
/// </summary>
public sealed class FundSecurityMatchIndex
{
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByCompact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByCompact = new(StringComparer.Ordinal);

    public FundSecurityMatchIndex(IEnumerable<FundCatalogEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (!entry.IsActive && !IsOrdinaryShare(entry.Instrument)) continue;
            var (byName, byCompact) = entry.IsActive ? (_activeByName, _activeByCompact) : (_inactiveByName, _inactiveByCompact);
            foreach (var name in NamesOf(entry))
            {
                Add(byName, FundSecurityName.Normalize(name), entry);
                Add(byCompact, FundSecurityName.CompactKey(name), entry);
            }
        }
    }

    /// <summary>The matched instrument of each name that has exactly one security; other names are left out.</summary>
    public IReadOnlyDictionary<string, FundInstrumentRef> Match(IEnumerable<string> normalizedNames)
    {
        var result = new Dictionary<string, FundInstrumentRef>(StringComparer.Ordinal);
        foreach (var name in normalizedNames.Distinct(StringComparer.Ordinal))
            if (MatchOne(name) is { } instrument)
                result[name] = instrument;
        return result;
    }

    private FundInstrumentRef? MatchOne(string normalizedName)
    {
        if (normalizedName.Length == 0) return null;
        var compact = FundSecurityName.CompactKey(normalizedName);
        var steps = new[]
        {
            Lookup(_activeByName, normalizedName),
            Lookup(_activeByCompact, compact),
            Lookup(_inactiveByName, normalizedName),
            Lookup(_inactiveByCompact, compact)
        };

        foreach (var candidates in steps)
        {
            if (candidates.Count == 0) continue;
            var securities = candidates.GroupBy(SecurityKey, StringComparer.Ordinal).ToArray();
            return securities.Length == 1 ? Preferred(securities[0]).Instrument : null;
        }

        return null;
    }

    private static IEnumerable<string> NamesOf(FundCatalogEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.Instrument.Name)) yield return entry.Instrument.Name;
        // A company name stands for its ordinary share only, never for its rights or other lines.
        if (!string.IsNullOrWhiteSpace(entry.CompanyName) && IsOrdinaryShare(entry.Instrument)) yield return entry.CompanyName;
    }

    private static bool IsOrdinaryShare(FundInstrumentRef instrument) =>
        instrument.Isin.StartsWith("IRO", StringComparison.OrdinalIgnoreCase);

    private static string SecurityKey(FundCatalogEntry entry) =>
        IsOrdinaryShare(entry.Instrument) && entry.Instrument.Isin.Length >= 8
            ? "issuer:" + entry.Instrument.Isin.Substring(4, 4).ToUpperInvariant()
            : "symbol:" + FundSecurityName.Normalize(entry.Instrument.Symbol);

    private static FundCatalogEntry Preferred(IEnumerable<FundCatalogEntry> rows) =>
        rows.OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => string.Equals(row.MarketCode, "NO", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(row => row.Instrument.Isin.EndsWith("0001", StringComparison.Ordinal))
            .ThenBy(row => row.Instrument.Symbol.Length)
            .ThenBy(row => row.Instrument.Symbol, StringComparer.Ordinal)
            .First();

    private static IReadOnlyList<FundCatalogEntry> Lookup(Dictionary<string, List<FundCatalogEntry>> map, string key) =>
        key.Length > 0 && map.TryGetValue(key, out var list) ? list : [];

    private static void Add(Dictionary<string, List<FundCatalogEntry>> map, string key, FundCatalogEntry entry)
    {
        if (key.Length == 0) return;
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        if (!list.Contains(entry)) list.Add(entry);
    }
}
