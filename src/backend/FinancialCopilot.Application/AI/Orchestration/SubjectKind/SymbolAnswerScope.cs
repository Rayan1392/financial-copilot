using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>One listed fund the symbol menu treats as a fund (BUG-145 FR-6).</summary>
/// <param name="IsEtf">A fund with an exchange symbol is traded, so it has a shareholder list.</param>
public sealed record SymbolAnswerScopeFund(string Symbol, bool IsEtf);

/// <summary>
/// BUG-145 FR-6: which symbol answers make sense, for the symbol menu. Funds get «پرتفوی X» (and shareholders when traded);
/// industry comparison is offered only for shares in a current peer calculation with P/E, P/S and equilibrium price.
/// Everything else keeps today's menu. Bounded: one entry per listed fund and per comparable share.
/// </summary>
public sealed record SymbolAnswerScope(
    IReadOnlyList<SymbolAnswerScopeFund> Funds,
    IReadOnlyList<string> IndustryComparable,
    DateTimeOffset GeneratedAtUtc);

/// <summary>
/// Shares that are members of their group's current published peer calculation with all three percentages. The adapter
/// caches its answer (the fund catalog has its own five-minute cache).
/// </summary>
public interface IIndustryComparableSymbolsReader
{
    Task<IReadOnlyList<string>> ReadAsync(CancellationToken cancellationToken);
}

public interface IGetSymbolAnswerScopeUseCase
{
    Task<SymbolAnswerScope> ExecuteAsync(CancellationToken cancellationToken);
}

/// <summary>Reads our own tables only (no provider call).</summary>
public sealed class GetSymbolAnswerScopeUseCase(
    IFundAliasCatalog funds,
    IIndustryComparableSymbolsReader industryComparable,
    TimeProvider? timeProvider = null) : IGetSymbolAnswerScopeUseCase
{
    public async Task<SymbolAnswerScope> ExecuteAsync(CancellationToken cancellationToken)
    {
        var fundEntries = await funds.GetAsync(cancellationToken);
        var fundScopes = fundEntries
            .Where(fund => !string.IsNullOrWhiteSpace(fund.Symbol))
            .Select(fund => new SymbolAnswerScopeFund(fund.Symbol!.Trim(), IsEtf: true))
            .DistinctBy(fund => SymbolCatalogSnapshot.NormalizeIdentity(fund.Symbol))
            .OrderBy(fund => fund.Symbol, StringComparer.Ordinal)
            .ToArray();
        var fundKeys = fundScopes.Select(fund => SymbolCatalogSnapshot.NormalizeIdentity(fund.Symbol)).ToHashSet(StringComparer.Ordinal);
        var comparable = (await industryComparable.ReadAsync(cancellationToken))
            .Where(symbol => !string.IsNullOrWhiteSpace(symbol) && !fundKeys.Contains(SymbolCatalogSnapshot.NormalizeIdentity(symbol)))
            .Select(symbol => symbol.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(symbol => symbol, StringComparer.Ordinal)
            .ToArray();

        return new SymbolAnswerScope(fundScopes, comparable, (timeProvider ?? TimeProvider.System).GetUtcNow());
    }
}
