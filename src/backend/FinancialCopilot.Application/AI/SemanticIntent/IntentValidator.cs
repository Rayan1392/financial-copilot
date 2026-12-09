namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>The validated reading of one turn, with every field the validator removed and why.</summary>
public sealed record IntentValidationResult(
    IntentEnvelope Envelope,
    IntentPackReading Reading,
    IReadOnlyList<IntentDroppedField> Dropped,
    int HallucinatedFields);

/// <summary>
/// The shared validator pipeline (task 1.5): schema (known intent types and parameters, closed-list values, roles) →
/// evidence rule (words must be in the message or the previous frame) → the pack's own rules. A field that fails is set
/// to absent and recorded; nothing is upgraded or guessed.
/// </summary>
public static class IntentValidator
{
    public const string NotInMessage = "not_in_message";
    public const string UnknownParameter = "unknown_parameter";
    public const string UnknownValue = "unknown_value";
    public const string UnknownIntent = "unknown_intent";
    public const string NotForIntent = "not_for_intent";

    public static IntentValidationResult Validate(IIntentDomainPack pack, IntentEnvelope envelope, IntentTurnContext turn)
    {
        var dropped = new List<IntentDroppedField>();
        var hallucinated = 0;
        var parameters = pack.Parameters.ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);
        var types = pack.IntentTypes.ToDictionary(type => type.Type, StringComparer.Ordinal);

        IReadOnlyDictionary<string, IReadOnlyList<IntentField>> Clean(string scope, IReadOnlyDictionary<string, IReadOnlyList<IntentField>> fields, IntentTypeSpec? type)
        {
            var result = new Dictionary<string, IReadOnlyList<IntentField>>(StringComparer.Ordinal);
            foreach (var (name, values) in fields)
            {
                if (!parameters.TryGetValue(name, out var spec))
                {
                    dropped.Add(new IntentDroppedField(scope, name, UnknownParameter));
                    continue;
                }

                if (type is not null && !type.Parameters.Contains(name, StringComparer.Ordinal))
                {
                    dropped.Add(new IntentDroppedField(scope, name, NotForIntent));
                    continue;
                }

                var kept = new List<IntentField>();
                foreach (var field in values)
                {
                    if (field.Status == IntentFieldStatus.Absent)
                        continue;
                    var sources = field.Status == IntentFieldStatus.Inherited
                        ? new[] { turn.Message, turn.PreviousFrame }
                        : new[] { turn.Message };
                    if (field.Text is { } text && !IntentEvidence.IsGrounded(text, sources) ||
                        field.Evidence is { } evidence && !IntentEvidence.IsGrounded(evidence, sources))
                    {
                        dropped.Add(new IntentDroppedField(scope, name, NotInMessage));
                        hallucinated++;
                        continue;
                    }

                    var value = field.Value;
                    if (value is not null && (!spec.IsChoice || !spec.Values!.Contains(value, StringComparer.Ordinal)))
                    {
                        dropped.Add(new IntentDroppedField(scope, name, UnknownValue));
                        value = null;
                    }

                    var role = field.Role is { } written && spec.Roles is { Count: > 0 } roles && roles.Contains(written, StringComparer.Ordinal)
                        ? written
                        : null;
                    var cleaned = field with { Value = value, Role = role };
                    if (cleaned.HasValue)
                        kept.Add(cleaned);
                }

                if (kept.Count > 0)
                    result[name] = kept;
            }

            return result;
        }

        var intents = new List<IntentItem>();
        foreach (var intent in envelope.Intents)
        {
            if (!types.TryGetValue(intent.Type, out var type))
            {
                dropped.Add(new IntentDroppedField(intent.Type, "type", UnknownIntent));
                continue;
            }

            intents.Add(intent with
            {
                Parameters = Clean(intent.Type, intent.Parameters, type),
                InheritsShared = intent.InheritsShared.Where(parameters.ContainsKey).Distinct(StringComparer.Ordinal).ToArray()
            });
        }

        if (intents.Count > 0 && intents.All(intent => intent.Role != IntentRole.Primary))
            intents[0] = intents[0] with { Role = IntentRole.Primary };
        var cleanedEnvelope = envelope with { Shared = Clean("shared", envelope.Shared, null), Intents = intents };
        var reading = pack.Validate(cleanedEnvelope, turn, dropped);
        return new IntentValidationResult(cleanedEnvelope, reading, dropped, hallucinated);
    }
}
