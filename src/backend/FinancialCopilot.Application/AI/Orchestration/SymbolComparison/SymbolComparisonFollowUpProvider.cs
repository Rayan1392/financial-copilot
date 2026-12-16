using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 212 follow-ups. A comparison: each symbol's own card, then «تحلیل تکنیکال X» for each symbol whose column has
/// the technical section. More than three symbols (OQ-572): «مقایسهٔ» the first three (sent as a bare list, so it routes
/// back here), then each symbol's card.
/// </summary>
public sealed class SymbolComparisonFollowUpProvider(
    IConversationalCapabilityRegistry registry,
    IChatCapabilityAvailability? availability = null) : IFollowUpSuggestionProvider
{
    public const string RelevanceReason = "symbol_comparison_follow_up";

    public int Order => 11;

    public bool CanHandle(FollowUpSuggestionContext context) => context.SymbolComparison is not null;

    public Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken) =>
        Task.FromResult(Build(context.SymbolComparison!));

    public IReadOnlyCollection<SuggestedAction> Build(SymbolComparisonCard card)
    {
        var actions = new List<SuggestedAction>();
        if (card.IsOverflow)
        {
            var firstThree = card.Symbols.Take(SymbolComparisonCapability.MaxColumns).ToArray();
            actions.Add(Action(SymbolComparisonCapability.Code, $"مقایسهٔ {SymbolComparisonTextComposer.JoinFa(firstThree)}",
                SymbolComparisonTextComposer.JoinFa(firstThree), firstThree[0]));
            actions.AddRange(card.Symbols.Select(symbol => Action(SymbolSnapshotCapability.Code, symbol, symbol, symbol)));
        }
        else
        {
            actions.AddRange(card.Columns.Where(column => column.HasData())
                .Select(column => Action(SymbolSnapshotCapability.Code, column.Snapshot.Symbol, column.Snapshot.Symbol, column.Snapshot.Symbol)));
            if (IsAvailable(TechnicalOverviewCapability.Code, CapabilityExecutionRoutes.TechnicalOverview))
                actions.AddRange(card.Columns
                    .Where(column => column.Snapshot.Technical?.Status == SymbolSnapshotSectionStatus.Available)
                    .Select(column => Action(TechnicalOverviewCapability.Code, $"تحلیل تکنیکال {column.Snapshot.Symbol}",
                        $"تحلیل تکنیکال {column.Snapshot.Symbol}", column.Snapshot.Symbol)));
        }

        return actions.Take(FollowUpSuggestionPipeline.MaximumSymbolComparisonActions).ToArray();
    }

    private bool IsAvailable(string capability, string route) =>
        registry.Find(capability) is { Enabled: true } && (availability?.Evaluate(route).IsAvailable ?? false);

    private SuggestedAction Action(string capability, string label, string message, string symbol) => new(
        ActionId(capability, message),
        SuggestedActionKind.RunRelatedCapability,
        label,
        message,
        capability,
        new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = symbol },
        RelevanceReason,
        registry.Version);

    private string ActionId(string capability, string message)
    {
        var input = string.Join('\n', RelevanceReason, capability, registry.Version, message);
        return "symbol-comparison:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }
}
