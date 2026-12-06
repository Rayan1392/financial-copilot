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
    private readonly Dictionary<Guid, FundCatalogEntry> _byId = new();
    private readonly Dictionary<string, List<FundCatalogEntry>> _fundUnitsBySymbol = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _fundUnitsByCore = new(StringComparer.Ordinal);
    private readonly List<BondRow> _bonds = [];
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _activeByCompact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FundCatalogEntry>> _inactiveByCompact = new(StringComparer.Ordinal);

    public FundSecurityMatchIndex(IEnumerable<FundCatalogEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (FundSecurityName.IsCodeSymbol(entry.Instrument.Symbol)) continue;
            var symbol = FundSecurityName.Normalize(entry.Instrument.Symbol);
            Add(_bySymbol, symbol, entry);
            _byId.TryAdd(entry.Instrument.TradingInstrumentId, entry);
            if (entry.Instrument.Isin.StartsWith("IRT", StringComparison.OrdinalIgnoreCase))
            {
                Add(_fundUnitsBySymbol, symbol, entry);
                if (FundUnitName.CoreKey(entry.Instrument.Name) is { Length: > 0 } core) Add(_fundUnitsByCore, core, entry);
            }
            else if (!IsOrdinaryShare(entry.Instrument) && FundSecurityNameRules.BondKinds(entry.Instrument.Name) is { Count: > 0 } kinds)
                _bonds.Add(new BondRow(entry, kinds, FundSecurityNameRules.Numbers(entry.Instrument.Name + " " + entry.Instrument.Symbol).ToHashSet(StringComparer.Ordinal)));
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
        var bySymbol = ByParenthesizedSymbol(normalizedName);
        return bySymbol.Found ? bySymbol.Instrument : ByName(normalizedName).Instrument;
    }

    /// <summary>Rule 1: a parenthesized word of the name that is a symbol, any row.</summary>
    public FundIndexMatch ByParenthesizedSymbol(string normalizedName)
    {
        if (normalizedName.Length == 0) return FundIndexMatch.None;
        var candidates = FundSecurityName.ParenthesizedWords(normalizedName)
            .SelectMany(word => Lookup(_bySymbol, word)).Distinct().ToArray();
        return Decide(candidates);
    }

    /// <summary>Rules 2–4 on the full name, then on its base name when the full name had no candidate.</summary>
    public FundIndexMatch ByName(string normalizedName)
    {
        if (normalizedName.Length == 0) return FundIndexMatch.None;
        var match = MatchByName(normalizedName);
        if (match.Found) return match;
        var baseName = FundSecurityName.BaseName(normalizedName);
        return baseName.Length > 0 && !string.Equals(baseName, normalizedName, StringComparison.Ordinal)
            ? MatchByName(baseName)
            : FundIndexMatch.None;
    }

    /// <summary>The rows whose symbol is exactly <paramref name="symbol"/>, decided as one security or not.</summary>
    public FundIndexMatch BySymbol(string symbol) => Decide(Lookup(_bySymbol, FundSecurityName.Normalize(symbol)));

    /// <summary>Change unresolved-backfill (Q1): fund-unit rows («IRT…») whose symbol is one of the words.</summary>
    public FundIndexMatch FundUnitBySymbolWord(IEnumerable<string> words) =>
        Decide(words.Select(FundSecurityName.Normalize).Distinct(StringComparer.Ordinal).SelectMany(word => Lookup(_fundUnitsBySymbol, word)).ToArray());

    /// <summary>
    /// BUG-114: catalog fund-unit rows («IRT…») whose name has this <see cref="FundUnitName.CoreKey"/>, decided as one
    /// security (numbered board variants such as «اهرم2» are never candidates).
    /// </summary>
    public FundIndexMatch FundUnitByCore(string coreKey) =>
        coreKey.Length == 0 ? FundIndexMatch.None : Decide(Lookup(_fundUnitsByCore, coreKey));

    /// <summary>
    /// Change unresolved-backfill rule e: bond rows that share a kind word with the name and whose name or symbol holds every
    /// one of <paramref name="numbers"/>. Rows of one symbol are one security.
    /// </summary>
    public FundIndexMatch ByBondNumbers(IReadOnlyCollection<string> kinds, IReadOnlyCollection<string> numbers)
    {
        if (kinds.Count == 0 || numbers.Count == 0) return FundIndexMatch.None;
        var rows = _bonds.Where(bond => bond.Kinds.Any(kinds.Contains) && numbers.All(bond.Numbers.Contains)).Select(bond => bond.Entry).ToArray();
        if (rows.Length == 0) return FundIndexMatch.None;
        var securities = WithoutBoardVariantsAndRights(rows)
            .GroupBy(row => SymbolKey(row.Instrument.Symbol), StringComparer.Ordinal)
            .Select(group => PreferredRow(group).Instrument).ToArray();
        return new FundIndexMatch(true, securities.Length == 1 ? securities[0] : null, securities);
    }

    /// <summary>The catalog row with this id, when it is a listed row.</summary>
    public FundInstrumentRef? Instrument(Guid tradingInstrumentId) =>
        _byId.TryGetValue(tradingInstrumentId, out var entry) ? entry.Instrument : null;

    /// <summary>The name steps; <c>Found</c> is false when no step had a candidate.</summary>
    private FundIndexMatch MatchByName(string normalizedName)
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
                return Decide(candidates);

        return FundIndexMatch.None;
    }

    /// <summary>The preferred row when the candidates are one security, else null (the admin chooses).</summary>
    private static FundIndexMatch Decide(IReadOnlyList<FundCatalogEntry> candidates)
    {
        if (candidates.Count == 0) return FundIndexMatch.None;
        var securities = OnePerSymbol(Securities(WithoutBoardVariantsAndRights(candidates)).Select(PreferredRow))
            .Select(row => row.Instrument).ToArray();
        return new FundIndexMatch(true, securities.Length == 1 ? securities[0] : null, securities);
    }

    /// <summary>
    /// Change unresolved-backfill, follow-up 2026-12-05 (owner: never offer numbered symbols): drops a candidate whose
    /// symbol is another candidate's symbol plus one digit (TSETMC board variants such as شگلح۲, انار۳, فاران۰۶۲ next to
    /// شگلح, انار, فاران۰۶) when both belong to one issuer, then a rights row («…ح») whose share is also a candidate.
    /// The rights rule still finds the rights row through the share's symbol, and a name in parentheses still picks it.
    /// </summary>
    internal static IReadOnlyList<FundCatalogEntry> WithoutBoardVariantsAndRights(IReadOnlyList<FundCatalogEntry> candidates)
    {
        var rows = candidates.Distinct().ToArray();
        var bySymbol = rows.GroupBy(row => SymbolKey(row.Instrument.Symbol), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        bool IsBoardVariant(FundCatalogEntry row)
        {
            var symbol = SymbolKey(row.Instrument.Symbol);
            return symbol.Length > 1 && char.IsDigit(symbol[^1]) &&
                   bySymbol.TryGetValue(symbol[..^1], out var mains) && mains.Any(main => SameIssuer(row, main));
        }

        var mainBoard = rows.Where(row => !IsBoardVariant(row)).ToArray();
        var mainSymbols = mainBoard.Select(row => SymbolKey(row.Instrument.Symbol)).ToHashSet(StringComparer.Ordinal);
        return mainBoard
            .Where(row => SymbolKey(row.Instrument.Symbol) is var symbol &&
                          !(symbol.Length > 1 && symbol.EndsWith(RightsSuffix, StringComparison.Ordinal) && mainSymbols.Contains(symbol[..^1])))
            .ToArray();
    }

    /// <summary>
    /// Securities that came out with the same symbol and the same name (instrument or company name) are one security: the
    /// catalog keeps duplicate rows of one share under two company records. A symbol whose rows carry different names
    /// (an old company whose symbol was reused, BUG-095) stays several securities for the admin.
    /// </summary>
    private static IEnumerable<FundCatalogEntry> OnePerSymbol(IEnumerable<FundCatalogEntry> preferredRows)
    {
        var kept = new List<(FundCatalogEntry Row, HashSet<string> Names)>();
        foreach (var row in preferredRows)
        {
            var names = NamesOf(row).Append(row.Instrument.Name).Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(FundSecurityName.CompactKey).Where(key => key.Length > 0).ToHashSet(StringComparer.Ordinal);
            var same = kept.FindIndex(other => SymbolKey(other.Row.Instrument.Symbol) == SymbolKey(row.Instrument.Symbol) && other.Names.Overlaps(names));
            if (same < 0) { kept.Add((row, names)); continue; }
            names.UnionWith(kept[same].Names);
            kept[same] = (PreferredRow([kept[same].Row, row]), names);
        }

        return kept.Select(entry => entry.Row);
    }

    private const string RightsSuffix = "ح";

    private static string SymbolKey(string symbol) =>
        new(FundSecurityName.Normalize(symbol)
            .Where(character => !char.IsWhiteSpace(character) && character != '\u200c')
            .Select(character => char.IsDigit(character) ? (char)('0' + (int)char.GetNumericValue(character)) : character)
            .ToArray());

    /// <summary>One issuer: the same catalog company, or the same ISIN issuer code (characters 5–8), or neither row has an ISIN.</summary>
    private static bool SameIssuer(FundCatalogEntry variant, FundCatalogEntry main)
    {
        if (variant.CompanyId is { } company && main.CompanyId == company) return true;
        var (isin, mainIsin) = (variant.Instrument.Isin ?? string.Empty, main.Instrument.Isin ?? string.Empty);
        if (isin.Length == 0 && mainIsin.Length == 0) return true;
        return isin.Length >= 8 && mainIsin.Length >= 8 &&
               string.Equals(isin.Substring(4, 4), mainIsin.Substring(4, 4), StringComparison.OrdinalIgnoreCase);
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

    /// <summary>The row used for a security: active, a share row, the normal board, an ISIN ending in «0001», the shortest symbol.</summary>
    public static FundCatalogEntry PreferredRow(IEnumerable<FundCatalogEntry> rows) =>
        rows.OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => IsShareLike(row.Instrument))
            .ThenByDescending(row => string.Equals(row.MarketCode, "NO", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(row => row.Instrument.Isin.EndsWith("0001", StringComparison.Ordinal))
            .ThenBy(row => row.Instrument.Symbol.Length)
            .ThenBy(row => row.Instrument.Symbol, StringComparer.Ordinal)
            .First();

    private static IReadOnlyList<FundCatalogEntry> Lookup(Dictionary<string, List<FundCatalogEntry>> map, string key) =>
        key.Length > 0 && map.TryGetValue(key, out var list) ? list : [];

    private sealed record BondRow(FundCatalogEntry Entry, IReadOnlyList<string> Kinds, HashSet<string> Numbers);

    private static void Add(Dictionary<string, List<FundCatalogEntry>> map, string key, FundCatalogEntry entry)
    {
        if (key.Length == 0) return;
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        if (!list.Contains(entry)) list.Add(entry);
    }
}

/// <summary>
/// What one rule of <see cref="FundSecurityMatchIndex"/> found: <c>Found</c> when it had any candidate, <c>Instrument</c> when
/// the candidates are one security, and the preferred row of each candidate security.
/// </summary>
public sealed record FundIndexMatch(bool Found, FundInstrumentRef? Instrument, IReadOnlyList<FundInstrumentRef> Candidates)
{
    public static readonly FundIndexMatch None = new(false, null, []);
}
