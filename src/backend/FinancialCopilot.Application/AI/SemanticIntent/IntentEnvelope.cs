using System.Text.Json;

namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>Whether the user gave a value, and how.</summary>
public enum IntentFieldStatus
{
    /// <summary>Written in this message.</summary>
    Stated,

    /// <summary>Not in the message. Never replaced by a guess.</summary>
    Absent,

    /// <summary>Written, but more than one reading is possible.</summary>
    Ambiguous,

    /// <summary>Taken from the previous question of the conversation.</summary>
    Inherited
}

public enum IntentRole
{
    Primary,
    Secondary
}

/// <summary>
/// One value of a parameter as the model read it. <see cref="Text"/> is the words of the value as written (numbers are
/// parsed by the backend, never by the model); <see cref="Value"/> is a closed-list value of the pack's schema
/// («call», «up»); <see cref="Evidence"/> is the phrase the value was read from; <see cref="Role"/> is the pack's role
/// for the value («option_budget», «total_capital»).
/// </summary>
public sealed record IntentField(
    IntentFieldStatus Status,
    string? Text = null,
    string? Value = null,
    string? Evidence = null,
    string? Role = null)
{
    public static readonly IntentField Missing = new(IntentFieldStatus.Absent);

    public bool HasValue => Status is IntentFieldStatus.Stated or IntentFieldStatus.Ambiguous or IntentFieldStatus.Inherited &&
                            (!string.IsNullOrWhiteSpace(Text) || !string.IsNullOrWhiteSpace(Value));
}

/// <summary>
/// One intent of a question with its own parameters (Gate B condition C1): each intent may name its own underlying,
/// contract, expiry and scenario. A value the user said once for several intents is in the envelope's shared block and
/// reaches an intent only through <see cref="InheritsShared"/>.
/// </summary>
public sealed record IntentItem(
    string Type,
    IntentRole Role,
    IReadOnlyDictionary<string, IReadOnlyList<IntentField>> Parameters,
    IReadOnlyList<string> InheritsShared)
{
    /// <summary>The intent's own values of <paramref name="name"/>, else the shared ones when inherited.</summary>
    public IReadOnlyList<IntentField> Values(string name, IntentEnvelope envelope)
    {
        if (Parameters.TryGetValue(name, out var own) && own.Any(field => field.HasValue))
            return own;
        return InheritsShared.Contains(name, StringComparer.Ordinal) &&
               envelope.Shared.TryGetValue(name, out var shared)
            ? shared
            : own ?? [];
    }

    public IntentField First(string name, IntentEnvelope envelope) =>
        Values(name, envelope).FirstOrDefault(field => field.HasValue) ?? IntentField.Missing;
}

/// <summary>What the model could not fit in one response (Gate B condition C6). Never ignored.</summary>
public sealed record IntentOverflow(bool MoreIntents, bool TruncatedOutput)
{
    public static readonly IntentOverflow None = new(false, false);

    public bool Any => MoreIntents || TruncatedOutput;
}

/// <summary>The structured reading of one question by a domain pack's schema (Feature 196 design §5).</summary>
public sealed record IntentEnvelope(
    string SchemaVersion,
    IReadOnlyDictionary<string, IReadOnlyList<IntentField>> Shared,
    IReadOnlyList<IntentItem> Intents,
    IntentOverflow Overflow,
    bool IsFollowUp,
    IReadOnlyList<string> FollowUpChanges,
    IReadOnlyList<string> UnsupportedParts,
    decimal Confidence)
{
    public const string CurrentSchemaVersion = "1";

    public static readonly IntentEnvelope Empty = new(
        CurrentSchemaVersion, new Dictionary<string, IReadOnlyList<IntentField>>(), [], IntentOverflow.None, false, [], [], 0m);

    public IntentItem? Primary => Intents.FirstOrDefault(intent => intent.Role == IntentRole.Primary) ?? Intents.FirstOrDefault();

    /// <summary>Joins the reading of a later chunk or overflow pass; intents keep the order the user asked them in.</summary>
    public IntentEnvelope Append(IntentEnvelope later)
    {
        var shared = new Dictionary<string, IReadOnlyList<IntentField>>(Shared, StringComparer.Ordinal);
        foreach (var (name, values) in later.Shared)
            if (!shared.TryGetValue(name, out var existing) || !existing.Any(field => field.HasValue))
                shared[name] = values;
        var intents = Intents.Concat(later.Intents.Select(intent =>
            Intents.Count > 0 && intent.Role == IntentRole.Primary ? intent with { Role = IntentRole.Secondary } : intent)).ToArray();
        return this with
        {
            Shared = shared,
            Intents = intents,
            Overflow = later.Overflow,
            FollowUpChanges = FollowUpChanges.Concat(later.FollowUpChanges).Distinct(StringComparer.Ordinal).ToArray(),
            UnsupportedParts = UnsupportedParts.Concat(later.UnsupportedParts).Distinct(StringComparer.Ordinal).ToArray(),
            Confidence = Math.Min(Confidence, later.Confidence)
        };
    }
}

/// <summary>Reads the model's JSON into an <see cref="IntentEnvelope"/>; any shape error makes the whole response invalid.</summary>
public static class IntentEnvelopeReader
{
    public static IntentEnvelope? TryRead(string? json, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "empty";
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Fail("not_object", out error);
            var version = root.TryGetProperty("schema_version", out var versionElement) && versionElement.ValueKind == JsonValueKind.String
                ? versionElement.GetString()!
                : IntentEnvelope.CurrentSchemaVersion;
            if (!root.TryGetProperty("intents", out var intentsElement) || intentsElement.ValueKind != JsonValueKind.Array)
                return Fail("intents_missing", out error);
            var intents = new List<IntentItem>();
            foreach (var item in intentsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(type.GetString()))
                    return Fail("intent_type_missing", out error);
                var role = item.TryGetProperty("role", out var roleElement) && roleElement.ValueKind == JsonValueKind.String &&
                           roleElement.GetString() == "primary"
                    ? IntentRole.Primary
                    : IntentRole.Secondary;
                var parameters = item.TryGetProperty("params", out var paramsElement) ? ReadFields(paramsElement) : null;
                if (parameters is null)
                    return Fail("params_invalid", out error);
                intents.Add(new IntentItem(type.GetString()!.Trim(), role, parameters, ReadStrings(item, "inherits_shared")));
            }

            if (intents.Count(intent => intent.Role == IntentRole.Primary) > 1)
                return Fail("several_primary", out error);
            if (intents.Count > 0 && intents.All(intent => intent.Role != IntentRole.Primary))
                intents[0] = intents[0] with { Role = IntentRole.Primary };

            var shared = root.TryGetProperty("shared", out var sharedElement) ? ReadFields(sharedElement) : new Dictionary<string, IReadOnlyList<IntentField>>();
            if (shared is null)
                return Fail("shared_invalid", out error);
            var overflow = IntentOverflow.None;
            if (root.TryGetProperty("overflow", out var overflowElement) && overflowElement.ValueKind == JsonValueKind.Object)
                overflow = new IntentOverflow(Bool(overflowElement, "more_intents"), Bool(overflowElement, "truncated_output"));
            var followUp = false;
            IReadOnlyList<string> changes = [];
            if (root.TryGetProperty("follow_up", out var followElement) && followElement.ValueKind == JsonValueKind.Object)
            {
                followUp = Bool(followElement, "is_follow_up");
                changes = ReadStrings(followElement, "changes");
            }

            var confidence = root.TryGetProperty("confidence", out var confidenceElement) && confidenceElement.ValueKind == JsonValueKind.Number && confidenceElement.TryGetDecimal(out var parsed)
                ? Math.Clamp(parsed, 0m, 1m)
                : 0m;
            return new IntentEnvelope(version, shared, intents, overflow, followUp, changes, ReadStrings(root, "unsupported_parts"), confidence);
        }
        catch (JsonException)
        {
            return Fail("invalid_json", out error);
        }
    }

    private static IntentEnvelope? Fail(string reason, out string? error)
    {
        error = reason;
        return null;
    }

    private static Dictionary<string, IReadOnlyList<IntentField>>? ReadFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Null)
            return new Dictionary<string, IReadOnlyList<IntentField>>(StringComparer.Ordinal);
        var fields = new Dictionary<string, IReadOnlyList<IntentField>>(StringComparer.Ordinal);
        // The strict schema sends a list of named fields: [{ "name": "underlying", "status": "stated", … }].
        if (element.ValueKind == JsonValueKind.Array)
        {
            var named = new Dictionary<string, List<IntentField>>(StringComparer.Ordinal);
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || Trim(String(item, "name")) is not { } name || ReadField(item) is not { } field)
                    return null;
                if (!named.TryGetValue(name, out var list))
                    named[name] = list = [];
                list.Add(field);
            }

            foreach (var (name, list) in named)
                fields[name] = list;
            return fields;
        }

        if (element.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var property in element.EnumerateObject())
        {
            var values = new List<IntentField>();
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var value in property.Value.EnumerateArray())
                    if (ReadField(value) is { } field) values.Add(field);
                    else return null;
            }
            else if (property.Value.ValueKind == JsonValueKind.Object)
            {
                if (ReadField(property.Value) is { } field) values.Add(field);
                else return null;
            }
            else if (property.Value.ValueKind != JsonValueKind.Null)
                return null;

            fields[property.Name] = values;
        }

        return fields;
    }

    private static IntentField? ReadField(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;
        IntentFieldStatus? status = String(element, "status") switch
        {
            "stated" => IntentFieldStatus.Stated,
            "absent" or null => IntentFieldStatus.Absent,
            "ambiguous" => IntentFieldStatus.Ambiguous,
            "inherited" => IntentFieldStatus.Inherited,
            _ => null
        };
        return status is { } known
            ? new IntentField(known, Trim(String(element, "text")), Trim(String(element, "value")), Trim(String(element, "evidence")), Trim(String(element, "role")))
            : null;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> ReadStrings(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                .Select(item => item.GetString()!.Trim())
                .ToArray()
            : [];
}
