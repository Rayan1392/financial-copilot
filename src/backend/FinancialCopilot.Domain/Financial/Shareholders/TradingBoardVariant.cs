namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>What <see cref="TradingBoardVariant"/> needs to know about one instrument of a company share.</summary>
public sealed record TradingBoardIdentity(string Symbol, string Isin, Guid? CompanyId);

/// <summary>
/// BUG-106: TSETMC lists one company share on other trading boards (block, wholesale, negotiated) as separate instruments
/// whose symbol is the main symbol followed only by digits (شستا۲, ذوب۴). Such an instrument is a variant of the main one
/// when both belong to the same issuer (ISIN issuer code, characters 5–8, or the same catalog company).
/// </summary>
public static class TradingBoardVariant
{
    public static bool IsVariantOf(TradingBoardIdentity candidate, TradingBoardIdentity main)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(main);
        var symbol = Normalize(candidate.Symbol);
        var mainSymbol = Normalize(main.Symbol);
        if (mainSymbol.Length == 0 || symbol.Length <= mainSymbol.Length ||
            !symbol.StartsWith(mainSymbol, StringComparison.Ordinal) ||
            !symbol[mainSymbol.Length..].All(char.IsDigit) || char.IsDigit(mainSymbol[^1]))
            return false;
        return SameIssuer(candidate, main);
    }

    /// <summary>The items that are not a variant of another item; a variant whose main symbol is absent stays.</summary>
    public static IReadOnlyList<T> MainBoardOnly<T>(IReadOnlyCollection<T> items, Func<T, TradingBoardIdentity> identity)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(identity);
        var identities = items.Select(item => (Item: item, Identity: identity(item))).ToArray();
        var bySymbol = identities
            .GroupBy(entry => Normalize(entry.Identity.Symbol), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Identity).ToArray(), StringComparer.Ordinal);
        return identities
            .Where(entry => !IsVariant(entry.Identity, bySymbol))
            .Select(entry => entry.Item)
            .ToArray();
    }

    private static bool IsVariant(TradingBoardIdentity candidate, IReadOnlyDictionary<string, TradingBoardIdentity[]> bySymbol)
    {
        var symbol = Normalize(candidate.Symbol);
        var end = symbol.Length;
        while (end > 0 && char.IsDigit(symbol[end - 1])) end--;
        return end > 0 && end < symbol.Length &&
               bySymbol.TryGetValue(symbol[..end], out var mains) &&
               mains.Any(main => IsVariantOf(candidate, main));
    }

    private static bool SameIssuer(TradingBoardIdentity candidate, TradingBoardIdentity main) =>
        candidate.CompanyId is { } company && main.CompanyId == company ||
        IssuerCode(candidate.Isin) is { } issuer && issuer == IssuerCode(main.Isin);

    private static string? IssuerCode(string? isin) =>
        OrdinaryShareIsin.Matches(isin) ? isin![4..8] : null;

    private static string Normalize(string? symbol) =>
        new((symbol ?? string.Empty)
            .Replace('ي', 'ی').Replace('ك', 'ک')
            .Where(character => !char.IsWhiteSpace(character) && character != '‌')
            .Select(character => char.IsDigit(character) ? (char)('0' + (int)char.GetNumericValue(character)) : character)
            .ToArray());
}
