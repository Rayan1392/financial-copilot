using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>One metric code the reader may return, with its Persian name and number kind.</summary>
public sealed record FrontDoorMetric(string Code, string NameEn, string? NameFa, NumberKind Kind);

/// <summary>
/// Feature 217 FR-3: the metric codes of the <c>metric</c> and <c>condition</c> parameters, projected from the canonical
/// financial metric catalog (<see cref="PhaseOneFinancialSemanticCatalog"/>, the single owner). Market-data fields live in
/// the Market Filter Expression and are not repeated here. Codes only: the user's words are never matched in code.
/// </summary>
public sealed class FrontDoorMetricCatalog
{
    private readonly Dictionary<string, FrontDoorMetric> _byCode;

    public FrontDoorMetricCatalog(IEnumerable<FrontDoorMetric> metrics)
    {
        Metrics = metrics.OrderBy(metric => metric.Code, StringComparer.Ordinal).ToArray();
        _byCode = Metrics.ToDictionary(metric => metric.Code, StringComparer.Ordinal);
    }

    public static FrontDoorMetricCatalog Default { get; } = new(PhaseOneFinancialSemanticCatalog.Definitions.Select(definition =>
        new FrontDoorMetric(
            definition.Code.Value,
            definition.DisplayName,
            definition.Aliases.FirstOrDefault(alias => alias.Language.StartsWith("fa", StringComparison.Ordinal))?.Expression,
            KindOf(definition.Unit.Code))));

    public IReadOnlyList<FrontDoorMetric> Metrics { get; }

    public FrontDoorMetric? Find(string? code) =>
        code is not null && _byCode.TryGetValue(code.Trim().ToUpperInvariant(), out var metric) ? metric : null;

    private static NumberKind KindOf(string unitCode) => unitCode switch
    {
        "amount" or "amount-per-share" or "amount-per-unit" => NumberKind.Amount,
        "percent" => NumberKind.Percent,
        "ratio" => NumberKind.Dimensionless,
        "quantity" => NumberKind.Quantity,
        "days" => NumberKind.Count,
        _ => NumberKind.Dimensionless
    };
}
