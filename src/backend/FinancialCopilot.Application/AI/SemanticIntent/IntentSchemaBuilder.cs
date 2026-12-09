using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>
/// The strict JSON schema and the static prompt of a pack's extraction call (design §5, C1). Every property is required
/// and nullable where absent (OpenAI strict <c>json_schema</c>); parameters are a list of named fields so an intent carries
/// only the values the user wrote, each with its own status, words, evidence and role.
/// </summary>
public static class IntentSchemaBuilder
{
    public const string ContractNamePrefix = "SemanticIntent_";

    public static readonly IReadOnlyList<string> RequiredFields =
        ["schema_version", "intents", "shared", "overflow", "follow_up", "unsupported_parts", "confidence"];

    public static string ContractName(IIntentDomainPack pack) => ContractNamePrefix + pack.Code + "_v" + IntentEnvelope.CurrentSchemaVersion;

    public static string Schema(IIntentDomainPack pack, int maxIntents)
    {
        var parameterNames = pack.Parameters.Select(parameter => (JsonNode)parameter.Name).ToArray();
        JsonObject Field() => new()
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("name", "status", "text", "value", "evidence", "role"),
            ["properties"] = new JsonObject
            {
                ["name"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(parameterNames.Select(node => node!.DeepClone()).ToArray()) },
                ["status"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("stated", "absent", "ambiguous", "inherited") },
                ["text"] = Nullable(300),
                ["value"] = Nullable(40),
                ["evidence"] = Nullable(300),
                ["role"] = Nullable(40)
            }
        };

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray(RequiredFields.Select(field => (JsonNode)field).ToArray()),
            ["properties"] = new JsonObject
            {
                ["schema_version"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(IntentEnvelope.CurrentSchemaVersion) },
                ["intents"] = new JsonObject
                {
                    ["type"] = "array",
                    ["maxItems"] = maxIntents,
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["additionalProperties"] = false,
                        ["required"] = new JsonArray("type", "role", "params", "inherits_shared"),
                        ["properties"] = new JsonObject
                        {
                            ["type"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JsonArray(pack.IntentTypes.Select(type => (JsonNode)type.Type).ToArray())
                            },
                            ["role"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("primary", "secondary") },
                            ["params"] = new JsonObject { ["type"] = "array", ["items"] = Field() },
                            ["inherits_shared"] = new JsonObject
                            {
                                ["type"] = "array",
                                ["items"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(parameterNames.Select(node => node!.DeepClone()).ToArray()) }
                            }
                        }
                    }
                },
                ["shared"] = new JsonObject { ["type"] = "array", ["items"] = Field() },
                ["overflow"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("more_intents", "truncated_output"),
                    ["properties"] = new JsonObject
                    {
                        ["more_intents"] = new JsonObject { ["type"] = "boolean" },
                        ["truncated_output"] = new JsonObject { ["type"] = "boolean" }
                    }
                },
                ["follow_up"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("is_follow_up", "changes"),
                    ["properties"] = new JsonObject
                    {
                        ["is_follow_up"] = new JsonObject { ["type"] = "boolean" },
                        ["changes"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } }
                    }
                },
                ["unsupported_parts"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                ["confidence"] = new JsonObject { ["type"] = "number", ["minimum"] = 0, ["maximum"] = 1 }
            }
        };
        return schema.ToJsonString(new JsonSerializerOptions { WriteIndented = false });

        static JsonObject Nullable(int maxLength) => new()
        {
            ["type"] = new JsonArray("string", "null"),
            ["maxLength"] = maxLength
        };
    }

    /// <summary>
    /// The static system prompt (no per-turn text, so providers can cache it): the layer's rules, then the pack's
    /// intents, parameters and guide. Today's date and the previous frame go in the user message.
    /// </summary>
    public static string SystemPrompt(IIntentDomainPack pack, int maxIntents)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Return exactly one JSON object that follows the schema. You read a user's question; you never answer it.");
        builder.AppendLine("Rules:");
        builder.AppendLine("- List every intent the user asked, in the order asked; exactly one is primary. Never drop an intent.");
        builder.AppendLine($"- If more than {maxIntents} intents are asked or your output would be cut, list the first ones and set overflow.more_intents or overflow.truncated_output.");
        builder.AppendLine("- params are per intent: an intent may name its own underlying, contract, expiry or scenario. A value said once for several intents goes in shared and each intent that uses it lists the name in inherits_shared.");
        builder.AppendLine("- text is the words of the value exactly as the user wrote them (never a number you computed or converted). evidence is the phrase you read it from, copied from the message. value is only for parameters with a closed list.");
        builder.AppendLine("- status: stated = written in this message; absent = not written (do not include absent fields unless needed); ambiguous = written but more than one reading is possible; inherited = taken from the previous frame. Never guess a value.");
        builder.AppendLine("- If a part of the question is not covered by the intents, copy its words into unsupported_parts.");
        builder.AppendLine("- follow_up.is_follow_up is true only when the message changes or repeats the previous frame; changes lists the parameter names it changes.");
        builder.AppendLine("- confidence is how sure you are of the whole reading (0-1).");
        builder.AppendLine();
        builder.AppendLine("Intents:");
        foreach (var type in pack.IntentTypes)
            builder.Append("- ").Append(type.Type).Append(": ").Append(type.Description).Append(" Example: «").Append(type.Example)
                .Append("». Parameters: ").AppendLine(string.Join(", ", type.Parameters));
        builder.AppendLine();
        builder.AppendLine("Parameters:");
        foreach (var parameter in pack.Parameters)
        {
            builder.Append("- ").Append(parameter.Name).Append(": ").Append(parameter.Description);
            if (parameter.IsChoice)
                builder.Append(" value one of: ").Append(string.Join('|', parameter.Values!)).Append('.');
            if (parameter.Roles is { Count: > 0 } roles)
                builder.Append(" role one of: ").Append(string.Join('|', roles)).Append('.');
            builder.AppendLine();
        }

        builder.AppendLine();
        builder.Append(pack.PromptGuide);
        return builder.ToString();
    }

    /// <summary>The per-turn user message: date, previous frame (follow-ups), what earlier passes already read, then the text.</summary>
    public static string UserMessage(string text, DateOnly today, string? previousFrame, IReadOnlyList<string> alreadyRead, string? jalaliToday = null)
    {
        var builder = new StringBuilder();
        builder.Append("Today: ").Append(today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        if (jalaliToday is not null)
            builder.Append(" (").Append(jalaliToday).Append(')');
        builder.AppendLine();
        if (!string.IsNullOrWhiteSpace(previousFrame))
            builder.Append("Previous frame: ").AppendLine(previousFrame);
        if (alreadyRead.Count > 0)
            builder.Append("Already read in an earlier pass (list only the intents after these): ").AppendLine(string.Join(", ", alreadyRead));
        builder.AppendLine("Question:");
        builder.Append(text);
        return builder.ToString();
    }
}
