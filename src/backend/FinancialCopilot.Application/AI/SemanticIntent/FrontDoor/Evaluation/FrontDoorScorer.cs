using System.Globalization;
using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;

/// <summary>A rate with its 95% Wilson interval; <see cref="Insufficient"/> when the denominator is below 30 (review R10).</summary>
public sealed record FrontDoorRate(int Numerator, int Denominator, decimal? Value, decimal? Low, decimal? High)
{
    public const int MinimumSample = 30;

    public bool Insufficient => Denominator < MinimumSample;

    public static FrontDoorRate Of(int numerator, int denominator)
    {
        if (denominator <= 0)
            return new FrontDoorRate(numerator, 0, null, null, null);
        const double z = 1.959964;
        var p = (double)numerator / denominator;
        var n = (double)denominator;
        var centre = (p + z * z / (2 * n)) / (1 + z * z / n);
        var margin = z * Math.Sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / (1 + z * z / n);
        return new FrontDoorRate(numerator, denominator, Round(p), Round(Math.Max(0, centre - margin)), Round(Math.Min(1, centre + margin)));
    }

    private static decimal Round(double value) => Math.Round((decimal)value, 4);
}

/// <summary>The scored result of one item. Holds the reading for the owner's review; never logged.</summary>
public sealed record FrontDoorEvalItemResult(
    string Id,
    string Domain,
    string GoldOutcome,
    IReadOnlyList<string> PredictedTypes,
    bool? IntentCorrect,
    int CriticalChecked,
    int CriticalCorrect,
    IReadOnlyDictionary<string, int> CriticalErrorsByCategory,
    bool? WrongEntity,
    string? PredictedClarification,
    bool? ClarificationCorrect,
    bool FalseClarification,
    bool UnsupportedPredicted,
    bool SemanticCorrect,
    bool? LegacyCorrect,
    bool Regression,
    bool Recognized,
    bool Validated,
    bool Executable,
    bool RepairUsed,
    string? FailureCode,
    bool TechnicalFailure,
    long LatencyMilliseconds,
    int ProviderCalls,
    decimal CostUsd,
    int InputTokens,
    int OutputTokens,
    IReadOnlyList<string> Providers,
    bool? Consistent,
    bool BareSymbol,
    bool IncompleteContext,
    IReadOnlyList<string> ValidationErrors,
    string? ReadingJson);

/// <summary>The metrics of FR-10 for one subset of items.</summary>
public sealed record FrontDoorEvalMetrics(
    int Items,
    FrontDoorRate IntentAccuracy,
    FrontDoorRate ExactSemanticMatch,
    FrontDoorRate CriticalParameterAccuracy,
    IReadOnlyDictionary<string, FrontDoorRate> CriticalParameterAccuracyByCategory,
    FrontDoorRate WrongEntityRate,
    FrontDoorRate CorrectClarification,
    FrontDoorRate FalseClarification,
    FrontDoorRate UnsupportedDetection,
    FrontDoorRate Regression,
    FrontDoorRate RepairRate,
    FrontDoorRate TechnicalFailure,
    FrontDoorRate SemanticReach,
    FrontDoorRate LegacyReach,
    FrontDoorRate FrontDoorReachOnLegacyItems,
    decimal? ReachImprovementPoints,
    FrontDoorRate ExecutableCoverage,
    FrontDoorRate? Consistency,
    long? LatencyP50Milliseconds,
    long? LatencyP95Milliseconds,
    long? BareSymbolLatencyP50Milliseconds,
    long? BareSymbolLatencyP95Milliseconds,
    int ProviderCalls,
    decimal CostUsd,
    decimal? CostPerReadingUsd,
    int InputTokens,
    int OutputTokens,
    IReadOnlyDictionary<string, int> ProductionOutcomes,
    IReadOnlyDictionary<string, int> NonRoutingCauses);

/// <summary>
/// Feature 217 FR-10: scores readings against frozen gold labels and today's logged outcome. Gold reaches only this class,
/// never the reader (S1). Definitions and denominators: user story §Metrics.
/// </summary>
public sealed class FrontDoorScorer(FrontDoorIntentCatalog catalog)
{
    public const string Entity = "entity";
    public const string MetricCategory = "metric";
    public const string Amount = "amount";
    public const string PeriodCategory = "period";
    public const string Other = "other";

    public FrontDoorEvalItemResult Score(FrontDoorEvalItem item, IReadOnlyList<FrontDoorReading> readings)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (readings.Count == 0)
            throw new ArgumentException("At least one reading is needed.", nameof(readings));
        var reading = readings[0];
        var gold = item.Gold;
        var predicted = reading.Envelope?.Intents ?? [];
        var predictedTypes = predicted.Select(intent => intent.Type).OrderBy(type => type, StringComparer.Ordinal).ToArray();

        bool? intentCorrect = null;
        var criticalChecked = 0;
        var criticalCorrect = 0;
        var errors = new Dictionary<string, int>(StringComparer.Ordinal);
        bool? wrongEntity = null;
        if (gold.Outcome == FrontDoorEvalOutcomes.Intents)
        {
            // Several acceptable readings (review R8): score against the one with matching intent types first, then the most hits.
            var best = gold.Acceptable!
                .Select(acceptable =>
                {
                    var goldTypes = acceptable.Intents.Select(intent => intent.Type).OrderBy(type => type, StringComparer.Ordinal).ToArray();
                    var (checkedCount, hits, categoryErrors, entityWrong) = CompareParameters(acceptable, reading);
                    return (Correct: goldTypes.SequenceEqual(predictedTypes, StringComparer.Ordinal), Checked: checkedCount, Hits: hits,
                        Errors: categoryErrors, WrongEntity: entityWrong);
                })
                .OrderByDescending(candidate => candidate.Correct)
                .ThenByDescending(candidate => candidate.Hits)
                .ThenBy(candidate => candidate.Checked - candidate.Hits)
                .First();

            intentCorrect = best.Correct;
            criticalChecked = best.Checked;
            criticalCorrect = best.Hits;
            errors = best.Errors;
            wrongEntity = best.WrongEntity;
        }

        var predictedClarification = reading.Envelope?.Clarification?.Item;
        bool? clarificationCorrect = gold.Outcome == FrontDoorEvalOutcomes.Clarification
            ? predictedClarification is not null && string.Equals(predictedClarification, gold.ClarificationItem, StringComparison.OrdinalIgnoreCase)
            : null;
        var falseClarification = gold.Outcome == FrontDoorEvalOutcomes.Intents && predictedClarification is not null;
        var unsupported = reading.UnsupportedOnly;
        var semanticCorrect = gold.Outcome switch
        {
            FrontDoorEvalOutcomes.Intents => intentCorrect == true && criticalCorrect == criticalChecked && !falseClarification,
            FrontDoorEvalOutcomes.Clarification => clarificationCorrect == true,
            _ => unsupported
        };
        bool? legacyCorrect = gold.Legacy is { } legacy ? FrontDoorEvalOutcomes.IsLegacyCorrect(legacy.Class) : null;
        bool? consistent = readings.Count > 1
            ? readings.Select(Signature).Distinct(StringComparer.Ordinal).Count() == 1
            : null;

        return new FrontDoorEvalItemResult(
            item.Id,
            gold.Domain,
            gold.Outcome,
            predictedTypes,
            intentCorrect,
            criticalChecked,
            criticalCorrect,
            errors,
            wrongEntity,
            predictedClarification,
            clarificationCorrect,
            falseClarification,
            unsupported,
            semanticCorrect,
            legacyCorrect,
            legacyCorrect == true && !semanticCorrect,
            reading.Recognized,
            reading.Validated,
            reading.Executable,
            reading.RepairUsed,
            reading.FailureCode,
            reading.Envelope is null && reading.FailureCode is not null,
            (long)reading.Latency.TotalMilliseconds,
            readings.Sum(one => one.ProviderCalls),
            readings.Sum(one => one.CostUsd),
            readings.Sum(one => one.Calls.Sum(call => call.Usage.InputTokens ?? 0)),
            readings.Sum(one => one.Calls.Sum(call => call.Usage.OutputTokens ?? 0)),
            readings.SelectMany(one => one.Calls).Select(call => call.Usage.ProviderKey).Where(key => key is not null)
                .Select(key => key!).Distinct(StringComparer.Ordinal).ToArray(),
            consistent,
            gold.BareSymbol,
            item.Snapshot.IncompleteContext,
            reading.Checks.SelectMany(check => check.IntentErrors.Select(error => check.Type + ": " + error)
                .Concat(check.Parameters.Where(parameter => parameter.Error is not null).Select(parameter => check.Type + "." + parameter.Name + ": " + parameter.Error)))
                .ToArray(),
            reading.Envelope is null ? null : FrontDoorEnvelopeJson.Write(reading.Envelope));
    }

    public FrontDoorEvalMetrics Aggregate(IReadOnlyList<FrontDoorEvalItemResult> results, IReadOnlyList<FrontDoorEvalItem> items)
    {
        var byId = items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var intentItems = results.Where(result => result.GoldOutcome == FrontDoorEvalOutcomes.Intents).ToArray();
        var categories = new[] { Entity, MetricCategory, Amount, PeriodCategory, Other };
        var byCategory = new Dictionary<string, FrontDoorRate>(StringComparer.Ordinal);
        foreach (var category in categories)
        {
            var checkedCount = 0;
            var errorCount = 0;
            foreach (var result in intentItems)
            {
                var gold = byId[result.Id].Gold;
                checkedCount += CategoryCount(gold, category);
                errorCount += result.CriticalErrorsByCategory.GetValueOrDefault(category);
            }

            byCategory[category] = FrontDoorRate.Of(checkedCount - errorCount, checkedCount);
        }

        var legacyItems = results.Where(result => result.LegacyCorrect is not null).ToArray();
        var legacyReach = FrontDoorRate.Of(legacyItems.Count(result => result.LegacyCorrect == true), legacyItems.Length);
        var frontDoorOnLegacy = FrontDoorRate.Of(legacyItems.Count(result => result.SemanticCorrect), legacyItems.Length);
        var repeated = results.Where(result => result.Consistent is not null).ToArray();
        var latencies = results.Where(result => !result.TechnicalFailure).Select(result => result.LatencyMilliseconds).ToArray();
        var bare = results.Where(result => result.BareSymbol && !result.TechnicalFailure).Select(result => result.LatencyMilliseconds).ToArray();
        var cost = results.Sum(result => result.CostUsd);
        return new FrontDoorEvalMetrics(
            results.Count,
            FrontDoorRate.Of(intentItems.Count(result => result.IntentCorrect == true), intentItems.Length),
            FrontDoorRate.Of(results.Count(result => result.SemanticCorrect), results.Count),
            FrontDoorRate.Of(intentItems.Sum(result => result.CriticalCorrect), intentItems.Sum(result => result.CriticalChecked)),
            byCategory,
            FrontDoorRate.Of(intentItems.Count(result => result.WrongEntity == true), intentItems.Count(result => result.WrongEntity is not null)),
            FrontDoorRate.Of(results.Count(result => result.ClarificationCorrect == true), results.Count(result => result.GoldOutcome == FrontDoorEvalOutcomes.Clarification)),
            FrontDoorRate.Of(intentItems.Count(result => result.FalseClarification), intentItems.Length),
            FrontDoorRate.Of(results.Count(result => result.GoldOutcome == FrontDoorEvalOutcomes.Unsupported && result.UnsupportedPredicted),
                results.Count(result => result.GoldOutcome == FrontDoorEvalOutcomes.Unsupported)),
            FrontDoorRate.Of(results.Count(result => result.Regression), results.Count(result => result.LegacyCorrect == true)),
            FrontDoorRate.Of(results.Count(result => result.RepairUsed), results.Count),
            FrontDoorRate.Of(results.Count(result => result.TechnicalFailure), results.Count),
            FrontDoorRate.Of(results.Count(result => result.SemanticCorrect), results.Count),
            legacyReach,
            frontDoorOnLegacy,
            legacyReach.Value is { } legacyValue && frontDoorOnLegacy.Value is { } frontDoorValue ? Math.Round((frontDoorValue - legacyValue) * 100m, 2) : null,
            FrontDoorRate.Of(results.Count(result => result.SemanticCorrect && result.Executable), results.Count),
            repeated.Length == 0 ? null : FrontDoorRate.Of(repeated.Count(result => result.Consistent == true), repeated.Length),
            Percentile(latencies, 0.50),
            Percentile(latencies, 0.95),
            Percentile(bare, 0.50),
            Percentile(bare, 0.95),
            results.Sum(result => result.ProviderCalls),
            cost,
            results.Count == 0 ? null : Math.Round(cost / results.Count, 6),
            results.Sum(result => result.InputTokens),
            results.Sum(result => result.OutputTokens),
            Count(items.Select(item => item.Gold.Legacy?.ProductionOutcome)),
            Count(items.Select(item => item.Gold.Legacy?.NonRoutingCause)));
    }

    private (int Checked, int Hits, Dictionary<string, int> Errors, bool? WrongEntity) CompareParameters(
        FrontDoorGoldReading acceptable, FrontDoorReading reading)
    {
        var errors = new Dictionary<string, int>(StringComparer.Ordinal);
        var checkedCount = 0;
        var hits = 0;
        bool? wrongEntity = null;
        var used = new HashSet<string>(StringComparer.Ordinal);
        var predicted = reading.Envelope?.Intents ?? [];
        foreach (var goldIntent in acceptable.Intents)
        {
            var match = predicted.FirstOrDefault(intent => intent.Type == goldIntent.Type && !used.Contains(intent.Id));
            if (match is not null)
                used.Add(match.Id);
            var check = match is null ? null : reading.Checks.FirstOrDefault(item => item.IntentId == match.Id);
            foreach (var group in (goldIntent.Parameters ?? []).GroupBy(parameter => parameter.Name, StringComparer.Ordinal))
            {
                var type = catalog.Find(goldIntent.Type)?.Parameter(group.Key)?.Type;
                var category = CategoryOf(type);
                var expected = group.Select(parameter => parameter.Value).ToArray();
                // The validator checks the fields of an intent in order, so field i has check i.
                var actual = match is null
                    ? []
                    : match.Parameters
                        .Select((field, index) => (field, check: check is not null && index < check.Parameters.Count ? check.Parameters[index] : null))
                        .Where(pair => pair.field.Name == group.Key)
                        .Select(pair => Comparable(pair.field, pair.check, type))
                        .ToArray();
                checkedCount += expected.Length;
                var matched = expected.Count(value => actual.Any(candidate => Same(type, value, candidate)));
                hits += matched;
                if (matched < expected.Length)
                    errors[category] = errors.GetValueOrDefault(category) + expected.Length - matched;
                if (category == Entity)
                    wrongEntity = (wrongEntity ?? false) || (actual.Length > 0 && matched < expected.Length);
            }
        }

        return (checkedCount, hits, errors, wrongEntity);
    }

    private static string Comparable(FrontDoorField field, FrontDoorParameterCheck? check, FrontDoorParameterType? type) => type switch
    {
        FrontDoorParameterType.Symbol => check?.ResolvedValue ?? field.Text ?? field.Evidence ?? string.Empty,
        FrontDoorParameterType.Number => field.Number is { } number ? FrontDoorNumbers.Canonical(number) : string.Empty,
        FrontDoorParameterType.Condition => check?.ResolvedValue ?? (field.Value ?? string.Empty).Trim() + " " + (field.Number is { } number ? FrontDoorNumbers.Canonical(number) : string.Empty),
        FrontDoorParameterType.Metric => check?.ResolvedValue ?? field.Value ?? string.Empty,
        FrontDoorParameterType.Fund or FrontDoorParameterType.Holder or FrontDoorParameterType.Name => field.Text ?? field.Evidence ?? string.Empty,
        _ => field.Value ?? field.Text ?? string.Empty
    };

    /// <summary>Whether a gold value and a read value mean the same for the parameter's type.</summary>
    public static bool Same(FrontDoorParameterType? type, string expected, string actual)
    {
        switch (type)
        {
            case FrontDoorParameterType.Number:
                return FrontDoorNumbers.TryParseCanonical(expected, out var expectedKind, out var expectedValue) &&
                       FrontDoorNumbers.TryParseCanonical(actual, out var actualKind, out var actualValue) &&
                       FrontDoorNumbers.Equivalent(expectedKind, expectedValue, actualKind, actualValue);
            case FrontDoorParameterType.Condition:
            {
                var left = SplitCondition(expected);
                var right = SplitCondition(actual);
                return left is not null && right is not null &&
                       string.Equals(left.Value.Head, right.Value.Head, StringComparison.OrdinalIgnoreCase) &&
                       Same(FrontDoorParameterType.Number, left.Value.Number, right.Value.Number);
            }
            case FrontDoorParameterType.Expression:
                return string.Equals(Squeeze(expected), Squeeze(actual), StringComparison.OrdinalIgnoreCase);
            case FrontDoorParameterType.Symbol or FrontDoorParameterType.Fund or FrontDoorParameterType.Holder or FrontDoorParameterType.Name:
                return string.Equals(Squeeze(IntentEvidence.Normalize(expected)), Squeeze(IntentEvidence.Normalize(actual)), StringComparison.Ordinal);
            default:
                return string.Equals(expected.Trim(), actual.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static (string Head, string Number)? SplitCondition(string text)
    {
        var parts = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 3 ? null : (string.Join(' ', parts[..^1]).ToUpperInvariant(), parts[^1]);
    }

    private static string Squeeze(string text) => new(text.Where(character => !char.IsWhiteSpace(character)).ToArray());

    private int CategoryCount(FrontDoorGold gold, string category)
    {
        if (gold.Acceptable is not { Count: > 0 } acceptable)
            return 0;
        return acceptable[0].Intents.Sum(intent => (intent.Parameters ?? [])
            .Count(parameter => CategoryOf(catalog.Find(intent.Type)?.Parameter(parameter.Name)?.Type) == category));
    }

    private static string CategoryOf(FrontDoorParameterType? type) => type switch
    {
        FrontDoorParameterType.Symbol or FrontDoorParameterType.Fund or FrontDoorParameterType.Holder => Entity,
        FrontDoorParameterType.Metric => MetricCategory,
        FrontDoorParameterType.Number or FrontDoorParameterType.Condition or FrontDoorParameterType.Expression => Amount,
        FrontDoorParameterType.Period => PeriodCategory,
        _ => Other
    };

    private static string Signature(FrontDoorReading reading) =>
        reading.Envelope is null
            ? "failure"
            : string.Join('|', reading.Envelope.Intents.Select(intent => intent.Type + "(" + string.Join(',', intent.Parameters
                  .Select(field => field.Name + "=" + (field.Value ?? field.Text) + (field.Number is { } number ? "#" + FrontDoorNumbers.Canonical(number) : string.Empty))
                  .OrderBy(text => text, StringComparer.Ordinal)) + ")").OrderBy(text => text, StringComparer.Ordinal)) +
              "|c=" + reading.Envelope.Clarification?.Item + "|u=" + reading.Envelope.UnsupportedParts.Count.ToString(CultureInfo.InvariantCulture);

    private static long? Percentile(long[] values, double percentile)
    {
        if (values.Length == 0)
            return null;
        var sorted = values.Order().ToArray();
        var index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

    private static IReadOnlyDictionary<string, int> Count(IEnumerable<string?> values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value)).GroupBy(value => value!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
}
