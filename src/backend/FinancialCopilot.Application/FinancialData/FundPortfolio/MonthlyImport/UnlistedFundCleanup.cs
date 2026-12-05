using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Change 179 «unlisted-funds» (OQ-373 a): a fund the Codal fetch registered before this change with its Codal symbol in
/// <c>FundSymbol</c> and no market instrument.
/// </summary>
public sealed record UnlistedFundCleanupCandidate(
    Guid FundId,
    string FundName,
    string FundSymbol,
    string? CodalSymbol,
    IReadOnlyList<string> Aliases);

/// <summary>
/// What the cleanup does to one fund: <c>FundSymbol</c> becomes null, <c>CodalSymbolAfter</c> is written, and
/// <c>AliasAdded</c> (the old symbol, when it differs from the Codal symbol: an umbrella sub-fund) joins its aliases.
/// <c>CatalogHasFundUnit</c>: the catalog now has a fund unit with the old symbol (link it by hand on the fund page, OQ-374).
/// </summary>
public sealed record UnlistedFundCleanupItem(
    Guid FundId,
    string FundName,
    string CurrentSymbol,
    string? CodalSymbolBefore,
    string CodalSymbolAfter,
    string? AliasAdded,
    bool CatalogHasFundUnit);

public sealed record UnlistedFundCleanupReport(bool Applied, int Changed, IReadOnlyList<UnlistedFundCleanupItem> Items);

public interface IUnlistedFundCleanupStore
{
    /// <summary>Monthly-disclosure funds with a symbol and no market instrument.</summary>
    Task<IReadOnlyList<UnlistedFundCleanupCandidate>> GetCandidatesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Applies the plan in one transaction. A row is changed only while it still has the planned symbol and no instrument;
    /// returns the rows changed.
    /// </summary>
    Task<int> ApplyAsync(IReadOnlyList<UnlistedFundCleanupItem> plan, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public interface IRunUnlistedFundCleanupUseCase
{
    Task<UnlistedFundCleanupReport> ExecuteAsync(bool apply, CancellationToken cancellationToken);
}

/// <summary>The cleanup rule itself (no I/O).</summary>
public static class UnlistedFundCleanup
{
    public static UnlistedFundCleanupItem Plan(UnlistedFundCleanupCandidate candidate, bool catalogHasFundUnit)
    {
        var symbol = candidate.FundSymbol.Trim();
        var codalBefore = string.IsNullOrWhiteSpace(candidate.CodalSymbol) ? null : candidate.CodalSymbol.Trim();
        var codalAfter = codalBefore ?? symbol;
        var keepAsAlias = UnlistedFundRules.Key(symbol) != UnlistedFundRules.Key(codalAfter) &&
                          FundAlias.TryCreate(symbol, out var alias) &&
                          !candidate.Aliases.Contains(alias!.Value, StringComparer.Ordinal);
        return new UnlistedFundCleanupItem(candidate.FundId, candidate.FundName, symbol, codalBefore, codalAfter,
            keepAsAlias ? FundSecurityName.Normalize(symbol) : null, catalogHasFundUnit);
    }
}

public sealed class RunUnlistedFundCleanupUseCase(
    IUnlistedFundCleanupStore store,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IRunUnlistedFundCleanupUseCase
{
    public async Task<UnlistedFundCleanupReport> ExecuteAsync(bool apply, CancellationToken cancellationToken)
    {
        var candidates = await store.GetCandidatesAsync(cancellationToken);
        var plan = new List<UnlistedFundCleanupItem>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var units = await catalog.SearchAsync(candidate.FundSymbol, FundInstrumentSearchKind.Fund, 10, cancellationToken);
            var hasUnit = units.Any(unit => UnlistedFundRules.Key(unit.Symbol) == UnlistedFundRules.Key(candidate.FundSymbol));
            plan.Add(UnlistedFundCleanup.Plan(candidate, hasUnit));
        }

        if (!apply || plan.Count == 0) return new(false, 0, plan);
        var changed = await store.ApplyAsync(plan, clock.GetUtcNow(), cancellationToken);
        if (changed > 0) notifier.FundsChanged();
        return new(true, changed, plan);
    }
}
