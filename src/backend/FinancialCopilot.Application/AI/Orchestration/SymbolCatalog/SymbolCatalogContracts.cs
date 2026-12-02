namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Which stored value of a company a catalog key was built from.</summary>
public enum SymbolCatalogKeyKind
{
    Ticker,
    CompanyName,
    CompanyNameEnglish,
    TseSymbol,
    CompanySymbol,
    EnTicker,
    CompanySymbolEnglish,
    CompanySymbolPinglish
}

public sealed record SymbolCatalogKey(string Normalized, SymbolCatalogKeyKind Kind)
{
    /// <summary>A trading symbol as users type it. Mistyped-symbol correction compares with these keys only.</summary>
    public bool IsTradingSymbol =>
        Kind is SymbolCatalogKeyKind.Ticker or SymbolCatalogKeyKind.TseSymbol or SymbolCatalogKeyKind.CompanySymbol;
}

/// <summary>One company as the catalog loader reads it. <paramref name="ProviderTier"/>: lower is preferred.</summary>
public sealed record SymbolCatalogCompany(
    Guid CanonicalId,
    string ExternalCompanyId,
    string Name,
    int ProviderTier,
    bool IsCanonicalProvider,
    string? Ticker = null,
    string? NameEnglish = null,
    string? TseSymbol = null,
    string? CompanySymbol = null,
    string? EnTicker = null,
    string? CompanySymbolEnglish = null,
    string? CompanySymbolPinglish = null);

public sealed class SymbolCatalogEntry
{
    public SymbolCatalogEntry(SymbolCatalogCompany company)
    {
        CanonicalId = company.CanonicalId;
        ExternalCompanyId = company.ExternalCompanyId;
        CompanyName = company.Name;
        ProviderTier = company.ProviderTier;
        IsCanonicalProvider = company.IsCanonicalProvider;
        DisplaySymbol = new[] { company.Ticker, company.TseSymbol, company.CompanySymbol, company.EnTicker, company.ExternalCompanyId }
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "—";
        Keys = new (string? Value, SymbolCatalogKeyKind Kind)[]
            {
                (company.Ticker, SymbolCatalogKeyKind.Ticker),
                (company.Name, SymbolCatalogKeyKind.CompanyName),
                (company.NameEnglish, SymbolCatalogKeyKind.CompanyNameEnglish),
                (company.TseSymbol, SymbolCatalogKeyKind.TseSymbol),
                (company.CompanySymbol, SymbolCatalogKeyKind.CompanySymbol),
                (company.EnTicker, SymbolCatalogKeyKind.EnTicker),
                (company.CompanySymbolEnglish, SymbolCatalogKeyKind.CompanySymbolEnglish),
                (company.CompanySymbolPinglish, SymbolCatalogKeyKind.CompanySymbolPinglish)
            }
            .Select(item => new SymbolCatalogKey(SymbolCatalogSnapshot.NormalizeIdentity(item.Value), item.Kind))
            .Where(key => key.Normalized.Length > 0)
            .ToArray();
    }

    public Guid CanonicalId { get; }
    public string ExternalCompanyId { get; }
    public string DisplaySymbol { get; }
    public string CompanyName { get; }
    public int ProviderTier { get; }
    public bool IsCanonicalProvider { get; }
    public IReadOnlyList<SymbolCatalogKey> Keys { get; }
}

public sealed record SymbolCatalogKeyMatch(SymbolCatalogEntry Entry, SymbolCatalogKey Key);

/// <summary>A distinct trading symbol and the best (lowest) provider tier of the companies that carry it.</summary>
public sealed record SymbolCatalogTradingSymbol(string Normalized, int BestTier);

/// <summary>Immutable in-memory view of the companies that can be named in a question.</summary>
public sealed class SymbolCatalogSnapshot
{
    private readonly Dictionary<string, List<SymbolCatalogKeyMatch>> _byKey = new(StringComparer.OrdinalIgnoreCase);

    public SymbolCatalogSnapshot(IEnumerable<SymbolCatalogCompany> companies, DateTimeOffset loadedAt)
    {
        Entries = companies.Select(company => new SymbolCatalogEntry(company)).ToArray();
        LoadedAt = loadedAt;
        var tradingSymbols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Entries)
        foreach (var key in entry.Keys)
        {
            if (!_byKey.TryGetValue(key.Normalized, out var matches))
                _byKey[key.Normalized] = matches = [];
            matches.Add(new SymbolCatalogKeyMatch(entry, key));
            if (key.IsTradingSymbol &&
                (!tradingSymbols.TryGetValue(key.Normalized, out var tier) || entry.ProviderTier < tier))
                tradingSymbols[key.Normalized] = entry.ProviderTier;
        }

        TradingSymbols = tradingSymbols
            .Select(item => new SymbolCatalogTradingSymbol(item.Key, item.Value))
            .ToArray();
    }

    public IReadOnlyList<SymbolCatalogEntry> Entries { get; }

    public DateTimeOffset LoadedAt { get; }

    public IReadOnlyList<SymbolCatalogTradingSymbol> TradingSymbols { get; }

    /// <summary>Every company key equal to the normalized identity, in catalog order.</summary>
    public IReadOnlyList<SymbolCatalogKeyMatch> FindExact(string normalizedIdentity) =>
        _byKey.TryGetValue(normalizedIdentity, out var matches) ? matches : [];

    /// <summary>The identity form catalog keys and mentions are compared in: normalized, without spaces.</summary>
    public static string NormalizeIdentity(string? value) =>
        QueryNormalization.Normalize(value).Replace(" ", string.Empty, StringComparison.Ordinal);
}

/// <summary>
/// The companies a question can name. Implementations cache the snapshot; callers treat it as read-only and may
/// call this for every message.
/// </summary>
public interface ISymbolCatalog
{
    ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
}
