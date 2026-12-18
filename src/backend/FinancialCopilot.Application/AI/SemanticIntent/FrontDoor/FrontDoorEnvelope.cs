using System.Globalization;
using System.Text.Json;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>A number as the model read it (FR-2a): kind, normalized value (amounts in rials), unit and scale words.</summary>
public sealed record FrontDoorNumber(NumberKind Kind, decimal Value, string? Unit, string? Scale);

/// <summary>
/// One parameter value. <see cref="Text"/> is the value's words as written, <see cref="Value"/> a closed value (enum value,
/// metric code, «metric operator» of a condition, or an expression), <see cref="Number"/> the number when the type needs
/// one, <see cref="Reference"/> a reference to an earlier intent's result («i1.symbols»).
/// </summary>
public sealed record FrontDoorField(
    string Name,
    IntentFieldStatus Status,
    string? Text,
    string? Value,
    string? Evidence,
    FrontDoorNumber? Number,
    string? Reference);

public sealed record FrontDoorIntent(
    string Id,
    string Type,
    IReadOnlyList<FrontDoorField> Parameters,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<string> Missing);

public sealed record FrontDoorClarification(string Item, string Question);

/// <summary>A part of the message no intent covers. Reason: <c>not_supported</c>, <c>limit</c> (over the intent limit) or <c>unclear</c>.</summary>
public sealed record FrontDoorUnsupportedPart(string Text, string Reason);

/// <summary>
/// Feature 217 D-1 (OQ-644): the front door's reading of one message. A new, independently versioned contract that
/// reuses Feature 196's <see cref="IntentFieldStatus"/>; F196's <see cref="IntentEnvelope"/> is not changed.
/// </summary>
public sealed record FrontDoorEnvelope(
    string SchemaVersion,
    IReadOnlyList<FrontDoorIntent> Intents,
    IReadOnlyList<string> Subjects,
    bool IsFollowUp,
    IReadOnlyList<string> FollowUpChanges,
    IReadOnlyList<FrontDoorUnsupportedPart> UnsupportedParts,
    FrontDoorClarification? Clarification,
    string Language)
{
    public const string CurrentSchemaVersion = "fd1";

    public const int MaxIntents = 6;

    public static readonly IReadOnlyList<string> UnsupportedReasons = ["not_supported", "limit", "unclear"];
}

/// <summary>Reads the model's JSON into a <see cref="FrontDoorEnvelope"/>; any shape error makes the whole response invalid.</summary>
public static class FrontDoorEnvelopeReader
{
    public static FrontDoorEnvelope? TryRead(string? json, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(json))
            return Fail("empty", out error);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Fail("not_object", out error);
            if (String(root, "schema_version") is { } version && version != FrontDoorEnvelope.CurrentSchemaVersion)
                return Fail("schema_version", out error);
            if (!root.TryGetProperty("intents", out var intentsElement) || intentsElement.ValueKind != JsonValueKind.Array)
                return Fail("intents_missing", out error);

            var intents = new List<FrontDoorIntent>();
            foreach (var item in intentsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || String(item, "type") is not { Length: > 0 } type)
                    return Fail("intent_type_missing", out error);
                var id = String(item, "id") is { Length: > 0 } given ? given : "i" + (intents.Count + 1).ToString(CultureInfo.InvariantCulture);
                var fields = new List<FrontDoorField>();
                if (item.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Array)
                {
                    foreach (var field in parameters.EnumerateArray())
                    {
                        var read = ReadField(field);
                        if (read is null)
                            return Fail("param_invalid", out error);
                        fields.Add(read);
                    }
                }
                else if (item.TryGetProperty("params", out var other) && other.ValueKind != JsonValueKind.Null)
                    return Fail("params_invalid", out error);

                intents.Add(new FrontDoorIntent(id.Trim(), type.Trim(), fields, Strings(item, "depends_on"), Strings(item, "missing")));
            }

            var unsupported = new List<FrontDoorUnsupportedPart>();
            if (root.TryGetProperty("unsupported_parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.ValueKind == JsonValueKind.String && part.GetString() is { Length: > 0 } plain)
                        unsupported.Add(new FrontDoorUnsupportedPart(plain, "not_supported"));
                    else if (part.ValueKind == JsonValueKind.Object && String(part, "text") is { Length: > 0 } text)
                        unsupported.Add(new FrontDoorUnsupportedPart(text, String(part, "reason") ?? "not_supported"));
                }

            FrontDoorClarification? clarification = null;
            if (root.TryGetProperty("clarification", out var clarify) && clarify.ValueKind == JsonValueKind.Object &&
                String(clarify, "item") is { Length: > 0 } missingItem)
                clarification = new FrontDoorClarification(missingItem, String(clarify, "question") ?? string.Empty);

            var followUp = false;
            IReadOnlyList<string> changes = [];
            if (root.TryGetProperty("follow_up", out var follow) && follow.ValueKind == JsonValueKind.Object)
            {
                followUp = follow.TryGetProperty("is_follow_up", out var flag) && flag.ValueKind == JsonValueKind.True;
                changes = Strings(follow, "changes");
            }

            return new FrontDoorEnvelope(
                FrontDoorEnvelope.CurrentSchemaVersion, intents, Strings(root, "subjects"), followUp, changes, unsupported,
                clarification, String(root, "language") ?? "fa");
        }
        catch (JsonException)
        {
            return Fail("invalid_json", out error);
        }
    }

    private static FrontDoorField? ReadField(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.Object || String(field, "name") is not { Length: > 0 } name)
            return null;
        var status = String(field, "status") switch
        {
            "stated" or null => IntentFieldStatus.Stated,
            "absent" => IntentFieldStatus.Absent,
            "ambiguous" => IntentFieldStatus.Ambiguous,
            "inherited" => IntentFieldStatus.Inherited,
            _ => (IntentFieldStatus?)null
        };
        if (status is null)
            return null;
        FrontDoorNumber? number = null;
        if (String(field, "number_kind") is { } kindText)
        {
            if (!Enum.TryParse<NumberKind>(kindText, ignoreCase: true, out var kind) ||
                !field.TryGetProperty("number_value", out var valueElement) || valueElement.ValueKind != JsonValueKind.Number ||
                !valueElement.TryGetDecimal(out var value))
                return null;
            number = new FrontDoorNumber(kind, value, String(field, "unit"), String(field, "scale"));
        }

        return new FrontDoorField(name.Trim(), status.Value, String(field, "text"), String(field, "value"), String(field, "evidence"),
            number, String(field, "ref"));
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IReadOnlyList<string> Strings(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!).Where(text => text.Length > 0).ToArray()
            : [];

    private static FrontDoorEnvelope? Fail(string reason, out string? error)
    {
        error = reason;
        return null;
    }
}
