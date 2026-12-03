using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>One row of the market catalog as the fund import sees it.</summary>
public sealed record FundCatalogEntry(
    FundInstrumentRef Instrument,
    string? CompanyName,
    string? MarketCode,
    bool IsActive,
    Guid? CompanyId = null);

/// <summary>
/// Feature 179 requirement 10, as changed by BUG-092 and BUG-095: matches the names of a monthly disclosure to market
/// instruments. A name is matched only when exactly one security fits. For each name the first rule with any candidate
/// decides, so a name that is ambiguous in one rule is left to the admin instead of being matched by a looser one:
/// <list type="number">
/// <item>a parenthesized word that is a symbol («ملی صنایع مس ایران (فملی)» → فملی), any row, active or not;</item>
/// <item>active rows with the same normalized name (instrument name, or company name);</item>
/// <item>active rows with the same <see cref="FundSecurityName.CompactKey"/>;</item>
/// <item>inactive rows of a share by normalized name, then by compact key.</item>
/// </list>
/// Rules 2–4 run on the full name, and on the <see cref="FundSecurityName.BaseName"/> when the full name has no
/// candidate at all. A company name stands for the company's share rows: rows linked to the company whose ISIN is
/// empty or «IRO…» (no ISIN is needed, BUG-095); never its rights or bonds. Inactive rows count when they are such a
/// share row or have an «IRO…» ISIN. Rows whose symbol is only digits are TSETMC codes and are ignored.
/// Candidates are one security when they share a company or an issuer code (ISIN characters 5–8 of an «IRO…» row, the
/// same for the IRO1 and IRO3 lines and the other boards); a row with neither goes by its symbol. The row used: active, a share row, the normal
/// board («NO»), an ISIN ending in «0001», then the shortest symbol.
/// </summary>
public sealed class FundSecurityMatchIndex
{
    private readonly Dictionary<string, List<FundCatalogEntry>> _bySymbol = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByCompact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByCompact = new(StringComparer.Ordinal);

    public FundSecurityMatchIndex(IEnumerable<FundCatalogEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (FundSecurityName.IsCodeSymbol(entry.Instrument.Symbol)) continue;
            Add(_bySymbol, FundSecurityName.Normalize(entry.Instrument.Symbol), entry);
            if (!entry.IsActive && !IsOrdinaryShare(entry.Instrument) && !IsCompanyShareRow(entry)) continue;
            var (byName, byCompact) = entry.IsActive ? (_activeByName, _activeByCompact) : (_inactiveByName, _inactiveByCompact);
            foreach (var name in NamesOf(entry))
            {
                Add(byName, FundSecurityName.Normalize(name), entry);
                Add(byCompact, FundSecurityName.CompactKey(name), entry);
            }
        }
    }

    /// <summary>Whether a row may be offered and matched as a security at all (BUG-095: not a TSETMC code).</summary>
    public static bool IsListedRow(FundCatalogEntry entry) => !FundSecurityName.IsCodeSymbol(entry.Instrument.Symbol);

    /// <summary>
    /// Whether an inactive row may be matched and offered in the picker: a share row of a company, or an «IRO…» row.
    /// Active rows always may.
    /// </summary>
    public static bool IsMatchableRow(FundCatalogEntry entry) =>
        IsListedRow(entry) && (entry.IsActive || IsOrdinaryShare(entry.Instrument) || IsCompanyShareRow(entry));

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

        var symbolCandidates = FundSecurityName.ParenthesizedWords(normalizedName)
            .SelectMany(word => Lookup(_bySymbol, word)).Distinct().ToArray();
        if (symbolCandidates.Length > 0) return Decide(symbolCandidates);

        var (found, instrument) = MatchByName(normalizedName);
        if (found) return instrument;

        var baseName = FundSecurityName.BaseName(normalizedName);
        return baseName.Length > 0 && !string.Equals(baseName, normalizedName, StringComparison.Ordinal)
            ? MatchByName(baseName).Instrument
            : null;
    }

    /// <summary>The name steps; <c>Found</c> is false when no step had a candidate.</summary>
    private (bool Found, FundInstrumentRef? Instrument) MatchByName(string normalizedName)
    {
        var compact = FundSecurityName.CompactKey(normalizedName);
        var steps = new[]
        {
            Lookup(_activeByName, normalizedName),
            Lookup(_activeByCompact, compact),
            Lookup(_inactiveByName, normalizedName),
            Lookup(_inactiveByCompact, compact)
        };

        foreach (var candidates in steps)
            if (candidates.Count > 0)
                return (true, Decide(candidates));

        return (false, null);
    }

    /// <summary>The preferred row when the candidates are one security, else null (the admin chooses).</summary>
    private static FundInstrumentRef? Decide(IReadOnlyList<FundCatalogEntry> candidates)
    {
        var securities = Securities(candidates);
        return securities.Count == 1 ? Preferred(securities[0]).Instrument : null;
    }

    /// <summary>
    /// Groups candidates that share a company or an issuer code. A row with neither (no company, no «IRO…» ISIN) joins
    /// the one group that has its symbol; when no group or several groups have it, the rows with that symbol are a
    /// security of their own. Two companies that use one symbol therefore stay two securities.
    /// </summary>
    private static List<List<FundCatalogEntry>> Securities(IReadOnlyList<FundCatalogEntry> candidates)
    {
        var groups = new List<(HashSet<string> Keys, List<FundCatalogEntry> Rows)>();
        var symbolOnly = new List<FundCatalogEntry>();
        foreach (var candidate in candidates.Distinct())
        {
            var keys = KeysOf(candidate).ToHashSet(StringComparer.Ordinal);
            if (keys.Count == 0)
            {
                symbolOnly.Add(candidate);
                continue;
            }

            var rows = new List<FundCatalogEntry> { candidate };
            for (var index = groups.Count - 1; index >= 0; index--)
            {
                if (!groups[index].Keys.Overlaps(keys)) continue;
                keys.UnionWith(groups[index].Keys);
                rows.AddRange(groups[index].Rows);
                groups.RemoveAt(index);
            }

            groups.Add((keys, rows));
        }

        foreach (var sameSymbol in symbolOnly.GroupBy(row => FundSecurityName.Normalize(row.Instrument.Symbol), StringComparer.Ordinal))
        {
            var owners = groups
                .Where(group => group.Rows.Any(row => FundSecurityName.Normalize(row.Instrument.Symbol) == sameSymbol.Key))
                .ToList();
            if (owners.Count == 1) owners[0].Rows.AddRange(sameSymbol);
            else groups.Add(([], sameSymbol.ToList()));
        }

        return groups.Select(group => group.Rows).ToList();
    }

    /// <summary>The keys that make two rows one security: the issuer code of an «IRO…» row, the company of a share row.</summary>
    private static IEnumerable<string> KeysOf(FundCatalogEntry entry)
    {
        if (IsOrdinaryShare(entry.Instrument) && entry.Instrument.Isin.Length >= 8)
            yield return "issuer:" + entry.Instrument.Isin.Substring(4, 4).ToUpperInvariant();
        if (IsShareLike(entry.Instrument) && entry.CompanyId is { } company)
            yield return "company:" + company.ToString("N");
    }

    private static IEnumerable<string> NamesOf(FundCatalogEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.Instrument.Name)) yield return entry.Instrument.Name;
        // A company name stands for its share rows only, never for its rights, bonds or other lines.
        if (!string.IsNullOrWhiteSpace(entry.CompanyName) && IsShareLike(entry.Instrument)) yield return entry.CompanyName;
    }

    private static bool IsOrdinaryShare(FundInstrumentRef instrument) =>
        instrument.Isin.StartsWith("IRO", StringComparison.OrdinalIgnoreCase);

    /// <summary>An «IRO…» row, or a row without an ISIN, which the catalog keeps for many shares (BUG-095).</summary>
    private static bool IsShareLike(FundInstrumentRef instrument) =>
        string.IsNullOrWhiteSpace(instrument.Isin) || IsOrdinaryShare(instrument);

    private static bool IsCompanyShareRow(FundCatalogEntry entry) =>
        (entry.CompanyId is not null || !string.IsNullOrWhiteSpace(entry.CompanyName)) && IsShareLike(entry.Instrument);

    private static FundCatalogEntry Preferred(IEnumerable<FundCatalogEntry> rows) =>
        rows.OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => IsShareLike(row.Instrument))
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
