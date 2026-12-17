namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 212: one column from the same use case as the symbol-only card, so a column's number equals the number the
/// user sees after opening that symbol's card. Change «card-v2»: the card's valuation section (one gauge read for P/E,
/// P/S and the equilibrium range) also fills the column's P/E, which answers stored before it carry on their own.
/// </summary>
public sealed class SymbolComparisonColumnReader(ISymbolSnapshotUseCase snapshots) : ISymbolComparisonColumnReader
{
    public async Task<SymbolComparisonColumn?> ReadAsync(string symbol, string correlationId, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.ExecuteAsync(symbol, correlationId, cancellationToken);
        return snapshot is null ? null : new SymbolComparisonColumn(snapshot, PeOf(snapshot.Valuation));
    }

    public static SymbolComparisonPe PeOf(SymbolSnapshotValuation? valuation) => valuation switch
    {
        null => new SymbolComparisonPe(SymbolSnapshotSectionStatus.UnavailableForProvider),
        { Status: SymbolSnapshotSectionStatus.Available, Pe: { } pe } =>
            new SymbolComparisonPe(SymbolSnapshotSectionStatus.Available, pe.Current, pe.DistanceToAveragePercent, pe.Position),
        { Status: SymbolSnapshotSectionStatus.Available } => new SymbolComparisonPe(SymbolSnapshotSectionStatus.NoData),
        _ => new SymbolComparisonPe(valuation.Status)
    };
}
