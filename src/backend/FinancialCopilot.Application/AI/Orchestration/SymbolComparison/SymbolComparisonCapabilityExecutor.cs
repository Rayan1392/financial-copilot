using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 212: reads every column at once (each in its own scope, see <see cref="ISymbolComparisonColumnReader"/>).
/// More than three symbols answer with the free chips reply (OQ-572); no column with data is a free no-data answer.
/// </summary>
public sealed class SymbolComparisonCapabilityExecutor(ISymbolComparisonColumnReader columns) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => SymbolComparisonCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbols = SymbolComparisonIntentRules.ParseSlot(frame.Value(QuerySlotType.MetricSet));
        if (symbols.Count < 2)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        if (symbols.Count > SymbolComparisonCapability.MaxColumns)
            return Success(frame, new SymbolComparisonCard(SymbolComparisonCard.CurrentVersion,
                SymbolComparisonTextComposer.OverflowIntro, symbols, []));

        var read = await Task.WhenAll(symbols.Select(symbol => columns.ReadAsync(symbol, context.CorrelationId, cancellationToken)));
        var present = read.OfType<SymbolComparisonColumn>().ToArray();
        var card = new SymbolComparisonCard(
            SymbolComparisonCard.CurrentVersion,
            SymbolComparisonTextComposer.Intro(present.Select(column => column.Snapshot.Symbol).ToArray(), present.Any(column => column.HasData())),
            present.Select(column => column.Snapshot.Symbol).ToArray(),
            present);
        if (!card.HasData())
            return NoData(frame, card);

        var answered = Success(frame, card);
        return present.Length == symbols.Count && present.All(column => column.IsComplete())
            ? answered
            : answered with { Status = CapabilityExecutionStatus.Partial };
    }
}
