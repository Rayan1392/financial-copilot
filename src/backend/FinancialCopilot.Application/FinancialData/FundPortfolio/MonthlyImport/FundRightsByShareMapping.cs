using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Change unresolved-backfill, follow-up 2026-12-05: a rights name that no rule matched («آریا دانا (تقدم)») takes the rights
/// row of the share its base name is saved to («آریا دانا» → ولانا gives ولاناح). Used by the live import and the backfill
/// alike, so the two never disagree. A base name saved to no symbol, to «no listed symbol», or to a rights symbol gives nothing.
/// </summary>
public static class FundRightsByShareMapping
{
    public static async Task<IReadOnlyDictionary<string, FundSecurityResolution>> ResolveAsync(
        IReadOnlyCollection<string> rightsNames,
        IFundPortfolioImportStore store,
        FundSecurityResolver resolver,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, FundSecurityResolution>(StringComparer.Ordinal);
        if (rightsNames.Count == 0) return result;

        var baseOf = rightsNames.Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Base: FundSecurityName.Normalize(FundSecurityNameRules.Clean(name).Name)))
            .Where(pair => pair.Base.Length > 0 && !string.Equals(pair.Base, pair.Name, StringComparison.Ordinal))
            .ToArray();
        if (baseOf.Length == 0) return result;

        var mappings = await store.GetMappingsAsync(baseOf.Select(pair => pair.Base).Distinct(StringComparer.Ordinal).ToArray(), cancellationToken);
        foreach (var (name, baseName) in baseOf)
        {
            if (!mappings.TryGetValue(baseName, out var mapping) || mapping.NoListedSymbol ||
                mapping.TradingInstrumentId is not { } shareId || string.IsNullOrWhiteSpace(mapping.Symbol)) continue;
            var share = new FundInstrumentRef(shareId, mapping.Symbol, baseName, string.Empty);
            if (resolver.RightsOfShare(name, share) is { Instrument: not null } rights) result[name] = rights;
        }

        return result;
    }
}
