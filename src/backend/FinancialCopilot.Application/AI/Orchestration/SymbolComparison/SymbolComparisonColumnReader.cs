using FinancialCopilot.Application.FinancialData.ValuationGauges;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 212: one column from the same use cases as the full answers, so a column's number equals the number the user
/// sees after opening that symbol's card or P/E gauge. The P/E read is isolated: a failure hides only its cell.
/// </summary>
public sealed class SymbolComparisonColumnReader(
    ISymbolSnapshotUseCase snapshots,
    SymbolSnapshotOptions options,
    IValuationGaugeCardsUseCase? gauges = null,
    ICanonicalQueryEntityResolver? entities = null,
    IChatCapabilityAvailability? availability = null) : ISymbolComparisonColumnReader
{
    private static readonly IReadOnlyList<ValuationGaugeKind> PeOnly = [ValuationGaugeKind.Pe];

    public async Task<SymbolComparisonColumn?> ReadAsync(string symbol, string correlationId, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.ExecuteAsync(symbol, correlationId, cancellationToken);
        if (snapshot is null)
            return null;
        var pe = await ReadPeAsync(snapshot, cancellationToken);
        return new SymbolComparisonColumn(snapshot, pe);
    }

    private async Task<SymbolComparisonPe> ReadPeAsync(SymbolSnapshotResult snapshot, CancellationToken cancellationToken)
    {
        if (gauges is null || availability?.Evaluate(CapabilityExecutionRoutes.ValuationGauges).IsAvailable == false)
            return new SymbolComparisonPe(SymbolSnapshotSectionStatus.UnavailableForProvider);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.SectionTimeoutMilliseconds);
        try
        {
            var entity = entities is null
                ? null
                : await entities.ResolveMentionAsync(snapshot.Symbol, timeout.Token) is EntityResolutionResult.Resolved resolved
                    ? resolved.Entity
                    : null;
            var security = new ValuationGaugeSecurity(
                entity?.DisplaySymbol ?? snapshot.Symbol,
                entity?.CanonicalId is { } id && id != Guid.Empty ? id : null,
                entity?.ExternalCompanyId,
                entity?.CompanyName ?? snapshot.CompanyName);
            var result = await gauges.ExecuteAsync(new ValuationGaugeCardsQuery(security, PeOnly), timeout.Token);
            var card = result.Cards.FirstOrDefault(item => item.Kind == ValuationGaugeKind.Pe);
            return card is { Ratio.Current: { } current } && card.IsDisplayable()
                ? new SymbolComparisonPe(SymbolSnapshotSectionStatus.Available, current,
                    card.Insights?.DistanceToAveragePercent, card.Ratio.Position)
                : new SymbolComparisonPe(SymbolSnapshotSectionStatus.NoData);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new SymbolComparisonPe(SymbolSnapshotSectionStatus.Unavailable);
        }
    }
}
