using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>How a symbol written by the user resolves (Feature 178 path: exact, mistyped with candidates, or not found).</summary>
public enum EntityResolution
{
    Resolved,
    Mistyped,
    NotFound,

    /// <summary>Phase 0 does not resolve this kind (funds, holders, names); only its evidence is checked.</summary>
    NotChecked
}

public sealed record EntityCheck(EntityResolution Resolution, string? ResolvedValue, IReadOnlyList<string> Candidates);

/// <summary>Port of the entity resolution the validators use; the symbol catalog adapter lives beside it.</summary>
public interface IFrontDoorEntityLookup
{
    ValueTask<EntityCheck> CheckSymbolAsync(string written, CancellationToken cancellationToken);
}

/// <summary>
/// Symbol check over the in-memory symbol catalog (Feature 178): an exact trading symbol or company key, else up to three
/// close trading symbols (the "did you mean" candidates), else not found.
/// </summary>
public sealed class SymbolCatalogEntityLookup(ISymbolCatalog catalog, int maxCandidates = 3) : IFrontDoorEntityLookup
{
    // The Feature 178 default (CanonicalEntityResolutionOptions.FuzzyCandidateThreshold).
    private const decimal CandidateThreshold = 0.72m;

    public async ValueTask<EntityCheck> CheckSymbolAsync(string written, CancellationToken cancellationToken)
    {
        var snapshot = await catalog.GetSnapshotAsync(cancellationToken);
        var identity = SymbolCatalogSnapshot.NormalizeIdentity(written);
        if (identity.Length == 0)
            return new EntityCheck(EntityResolution.NotFound, null, []);
        var exact = snapshot.FindExact(identity);
        if (exact.Count > 0)
        {
            var best = exact.OrderByDescending(match => match.Entry.IsCanonicalProvider).ThenBy(match => match.Entry.ProviderTier).First();
            return new EntityCheck(EntityResolution.Resolved, best.Entry.DisplaySymbol, []);
        }

        var candidates = snapshot.TradingSymbols
            .Select(symbol => (symbol.Normalized, Score: SymbolSimilarity.Score(identity, symbol.Normalized)))
            .Where(item => item.Score >= CandidateThreshold)
            .OrderByDescending(item => item.Score).ThenBy(item => item.Normalized, StringComparer.Ordinal)
            .Take(maxCandidates)
            .Select(item => item.Normalized)
            .ToArray();
        return candidates.Length > 0
            ? new EntityCheck(EntityResolution.Mistyped, null, candidates)
            : new EntityCheck(EntityResolution.NotFound, null, []);
    }
}

/// <summary>The check of one parameter value. <see cref="Error"/> null means valid.</summary>
public sealed record FrontDoorParameterCheck(
    string IntentId,
    string Name,
    FrontDoorParameterType? Type,
    string? Error,
    string? ResolvedValue = null,
    EntityResolution? Resolution = null,
    IReadOnlyList<string>? Candidates = null)
{
    public bool Valid => Error is null;
}

/// <summary>The check of one intent: its parameters and its dependency references.</summary>
public sealed record FrontDoorIntentCheck(
    string IntentId,
    string Type,
    bool Known,
    bool Executable,
    IReadOnlyList<FrontDoorParameterCheck> Parameters,
    IReadOnlyList<string> IntentErrors,
    IReadOnlyList<string> MissingRequired)
{
    public bool Valid => Known && IntentErrors.Count == 0 && Parameters.All(parameter => parameter.Valid);
}

/// <summary>
/// Feature 217 FR-2: validators of the closed parameter types. A parameter validator sees one value (the model's value,
/// its words and evidence) plus the texts evidence may come from; it returns a typed value or a named error and never
/// chooses or changes the intent (review R1). Intent-level checks cover unknown types and dependency references (S3).
/// </summary>
public sealed class FrontDoorValidator(IFrontDoorEntityLookup entities, FrontDoorMetricCatalog metrics)
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex PeriodValue = new(
        @"^(?:(?<year>1[34]\d\d)(?:-(?:Q(?<quarter>[1-4])|(?<month>0[1-9]|1[0-2])(?:-(?<day>0[1-9]|[12]\d|3[01]))?))?|last_n_(?:days|months|years):(?<count>[1-9]\d{0,3}))$",
        RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex ReferencePattern = new(@"^(?<id>i[1-9]\d?)\.result(?:\.[a-z_]+)?$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly string[] ConditionOperators = ["<=", ">=", "<", ">", "="];

    /// <summary>Errors a repair call may fix (the model's own mistakes, not facts about the data).</summary>
    public static readonly IReadOnlySet<string> RepairableErrors = new HashSet<string>(StringComparer.Ordinal)
    {
        "unknown_intent", "unknown_parameter", "evidence_missing", "evidence_not_found", "value_missing", "enum_invalid",
        "unknown_metric", "period_invalid", "expression_invalid", "number_missing", "number_mismatch", "number_not_in_evidence",
        "condition_invalid", "reference_invalid", "dependency_unknown", "dependency_self", "dependency_cycle"
    };

    public async Task<IReadOnlyList<FrontDoorIntentCheck>> ValidateAsync(
        FrontDoorEnvelope envelope,
        IReadOnlyList<FrontDoorOfferedIntent> offered,
        string question,
        ConversationStateSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var sources = new List<string> { question };
        sources.AddRange(snapshot.Bounded().EvidenceSources());
        var ids = envelope.Intents.Select(intent => intent.Id).ToArray();
        var checks = new List<FrontDoorIntentCheck>();
        foreach (var intent in envelope.Intents)
        {
            var definition = offered.FirstOrDefault(item => item.Definition.Code == intent.Type);
            var intentErrors = DependencyErrors(intent, envelope).ToList();
            if (ids.Count(id => id == intent.Id) > 1)
                intentErrors.Add("duplicate_id");
            if (definition is null)
            {
                checks.Add(new FrontDoorIntentCheck(intent.Id, intent.Type, false, false, [],
                    intentErrors.Prepend("unknown_intent").ToArray(), []));
                continue;
            }

            var parameters = new List<FrontDoorParameterCheck>();
            foreach (var field in intent.Parameters)
                parameters.Add(await CheckAsync(intent, field, definition.Definition, envelope, sources, snapshot.AsOf, cancellationToken));
            var given = intent.Parameters.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
            var missing = definition.Definition.Parameters
                .Where(parameter => parameter.Required && !given.Contains(parameter.Name))
                .Select(parameter => parameter.Name)
                .ToArray();
            checks.Add(new FrontDoorIntentCheck(intent.Id, intent.Type, true, definition.Executable, parameters, intentErrors, missing));
        }

        return checks;
    }

    private async Task<FrontDoorParameterCheck> CheckAsync(
        FrontDoorIntent intent,
        FrontDoorField field,
        FrontDoorIntentDefinition definition,
        FrontDoorEnvelope envelope,
        IReadOnlyList<string> sources,
        DateOnly asOf,
        CancellationToken cancellationToken)
    {
        var parameter = definition.Parameter(field.Name);
        if (parameter is null)
            return new FrontDoorParameterCheck(intent.Id, field.Name, null, "unknown_parameter");
        FrontDoorParameterCheck Fail(string error) => new(intent.Id, field.Name, parameter.Type, error);

        if (field.Reference is { Length: > 0 } reference)
            return ReferenceValid(reference, intent, envelope) ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, reference) : Fail("reference_invalid");

        // S2: the evidence must be written in the question or in the earlier turns the reader was given.
        if (parameter.Type != FrontDoorParameterType.Enum || field.Evidence is not null)
        {
            if (string.IsNullOrWhiteSpace(field.Evidence))
                return Fail("evidence_missing");
            if (!IntentEvidence.IsGrounded(field.Evidence, sources.ToArray()))
                return Fail("evidence_not_found");
        }

        switch (parameter.Type)
        {
            case FrontDoorParameterType.Symbol:
            {
                var written = field.Text ?? field.Evidence;
                if (string.IsNullOrWhiteSpace(written))
                    return Fail("value_missing");
                var check = await entities.CheckSymbolAsync(written, cancellationToken);
                return check.Resolution == EntityResolution.NotFound
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, "symbol_not_found", null, check.Resolution, check.Candidates)
                    : new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, check.ResolvedValue, check.Resolution, check.Candidates);
            }
            case FrontDoorParameterType.Fund or FrontDoorParameterType.Holder or FrontDoorParameterType.Name:
                return string.IsNullOrWhiteSpace(field.Text ?? field.Evidence)
                    ? Fail("value_missing")
                    : new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, (field.Text ?? field.Evidence)!.Trim(), EntityResolution.NotChecked);
            case FrontDoorParameterType.Period:
                return PeriodValid(field.Value, asOf) ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, field.Value) : Fail("period_invalid");
            case FrontDoorParameterType.Metric:
                return metrics.Find(field.Value) is { } metric
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, metric.Code)
                    : Fail("unknown_metric");
            case FrontDoorParameterType.Enum:
                return field.Value is { } value && parameter.Values!.Contains(value, StringComparer.Ordinal)
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, value)
                    : Fail("enum_invalid");
            case FrontDoorParameterType.Expression:
            {
                if (string.IsNullOrWhiteSpace(field.Value))
                    return Fail("value_missing");
                var parsed = parameter.ValueExpression ? FilterExpressionParser.ParseValue(field.Value) : FilterExpressionParser.Parse(field.Value);
                return parsed.Error is null
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, field.Value.Trim())
                    : Fail("expression_invalid");
            }
            case FrontDoorParameterType.Number:
            {
                var error = FrontDoorNumbers.Check(field.Number, field.Evidence);
                return error is null
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null, FrontDoorNumbers.Canonical(field.Number!))
                    : Fail(error);
            }
            case FrontDoorParameterType.Condition:
            {
                if (!TrySplitCondition(field.Value, out var code, out var op) || metrics.Find(code) is not { } conditionMetric)
                    return Fail("condition_invalid");
                var error = FrontDoorNumbers.Check(field.Number, field.Evidence);
                return error is null
                    ? new FrontDoorParameterCheck(intent.Id, field.Name, parameter.Type, null,
                        conditionMetric.Code + " " + op + " " + FrontDoorNumbers.Canonical(field.Number!))
                    : Fail(error);
            }
            default:
                return Fail("unknown_parameter");
        }
    }

    private static bool PeriodValid(string? value, DateOnly asOf)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var match = PeriodValue.Match(value.Trim());
        if (!match.Success)
            return false;
        if (!match.Groups["year"].Success)
            return true;
        var year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
        var thisYear = new PersianCalendar().GetYear(asOf.ToDateTime(TimeOnly.MinValue));
        return year >= 1370 && year <= thisYear + 1;
    }

    private static bool TrySplitCondition(string? value, out string code, out string op)
    {
        code = string.Empty;
        op = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var text = value.Trim();
        foreach (var candidate in ConditionOperators)
        {
            var index = text.IndexOf(candidate, StringComparison.Ordinal);
            if (index <= 0)
                continue;
            code = text[..index].Trim();
            op = candidate;
            return text[(index + candidate.Length)..].Trim().Length == 0 || decimal.TryParse(text[(index + candidate.Length)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        }

        return false;
    }

    private static bool ReferenceValid(string reference, FrontDoorIntent intent, FrontDoorEnvelope envelope)
    {
        var match = ReferencePattern.Match(reference.Trim());
        if (!match.Success)
            return false;
        var target = match.Groups["id"].Value;
        return target != intent.Id && intent.DependsOn.Contains(target, StringComparer.Ordinal) &&
               envelope.Intents.Any(other => other.Id == target);
    }

    /// <summary>S3: unknown, self and circular dependency references are errors; nothing is executed.</summary>
    private static IEnumerable<string> DependencyErrors(FrontDoorIntent intent, FrontDoorEnvelope envelope)
    {
        foreach (var target in intent.DependsOn)
        {
            if (target == intent.Id)
                yield return "dependency_self";
            else if (envelope.Intents.All(other => other.Id != target))
                yield return "dependency_unknown";
        }

        if (InCycle(intent.Id, envelope))
            yield return "dependency_cycle";
    }

    private static bool InCycle(string start, FrontDoorEnvelope envelope)
    {
        var edges = envelope.Intents.GroupBy(intent => intent.Id).ToDictionary(group => group.Key, group => group.First().DependsOn);
        var stack = new Stack<string>(edges.GetValueOrDefault(start) ?? []);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (stack.Count > 0)
        {
            var next = stack.Pop();
            if (next == start)
                return true;
            if (!seen.Add(next))
                continue;
            foreach (var further in edges.GetValueOrDefault(next) ?? [])
                stack.Push(further);
        }

        return false;
    }
}
